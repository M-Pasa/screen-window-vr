using System;
using System.IO;
using System.Linq;
using FishTank;
using OpenCvSharp;
using OpenCvSharp.Aruco;
using UnityEngine;

public class OpenCvSmokeTest : MonoBehaviour
{
    private void Start()
    {
        Debug.Log($"[OpenCvSmokeTest] OpenCVSharp loaded! OpenCV version: {Cv2.GetVersionString()}");

        using (var mat = new Mat(3, 3, MatType.CV_64FC1, Scalar.All(1.0)))
        {
            Debug.Log($"[OpenCvSmokeTest] Created test Mat: {mat.Rows}x{mat.Cols}");
        }

        using (var dict = CvAruco.GetPredefinedDictionary(PredefinedDictionaryType.Dict4X4_50))
        {
            Debug.Log($"[OpenCvSmokeTest] ArUco dictionary loaded: {dict != null}");
        }

        var devices = WebCamTexture.devices;
        Debug.Log($"[OpenCvSmokeTest] Unity WebCamTexture devices found: {devices.Length}");
        for (int i = 0; i < devices.Length; i++)
        {
            Debug.Log($"[OpenCvSmokeTest]   [{i}] {devices[i].name} (isFrontFacing={devices[i].isFrontFacing})");
        }

        if (string.IsNullOrEmpty(GetComponent<TrackingPreview>()?.CameraOnlyDevice))
            CheckProfiles(devices);
    }

    private void CheckProfiles(WebCamDevice[] devices)
    {
        string directory = Profiles.DirectoryFor(Application.dataPath, Application.isEditor);
        try
        {
            string file = GetComponent<TrackingPreview>()?.CameraProfileFile ?? "camera_main.json";
            CameraProfile camera = Profiles.LoadCamera(Path.Combine(directory, file));
            WindowProfile window = Profiles.LoadWindow(Path.Combine(directory, "window_config.json"));
            string corners = string.Join(", ", window.Corners.Clockwise.Select(corner =>
                FormattableString.Invariant($"({corner[0]}, {corner[1]}, {corner[2]})")));
            string ids = string.Join(", ", window.Tracker.Markers.Select(marker => marker.Id));
            Debug.Log(FormattableString.Invariant(
                $"[M1] {window.Name}: {window.WidthMm} x {window.HeightMm} mm. W corners TL/TR/BR/BL: {corners}. Marker IDs: {ids}."));
            Debug.Log(FormattableString.Invariant(
                $"[M1] {file} ('{camera.Name}') expects {camera.Width}x{camera.Height}. Calibration: {camera.Views} views, {camera.RmsPixels:F4} px RMS."));

            int deviceMatches = devices.Count(device => device.name == camera.DeviceName);
            if (deviceMatches != 1)
                Debug.LogWarning($"[M1] Expected one Unity device named '{camera.DeviceName}', found {deviceMatches}. Check camera_device in {file}.");
        }
        catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
        {
            Debug.LogWarning($"[M1] Profile check in '{directory}': {ex.Message}");
        }
    }
}
