using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace FishTank
{
    [DataContract]
    public sealed class CameraProfile
    {
        [DataMember(Name = "camera_name", IsRequired = true)] public string Name { get; private set; }
        [DataMember(Name = "camera_device")] public string DeviceName { get; private set; }
        [DataMember(Name = "image_width", IsRequired = true)] public int Width { get; private set; }
        [DataMember(Name = "image_height", IsRequired = true)] public int Height { get; private set; }
        [DataMember(Name = "units", IsRequired = true)] public string Units { get; private set; }
        [DataMember(Name = "K", IsRequired = true)] public double[][] K { get; private set; }
        [DataMember(Name = "dist_coeffs", IsRequired = true)] public double[] Distortion { get; private set; }
        [DataMember(Name = "num_frames_used", IsRequired = true)] public int Views { get; private set; }
        [DataMember(Name = "rms_reprojection_error_px", IsRequired = true)] public double RmsPixels { get; private set; }

        // Supply the selected Unity device and the dimensions of a fresh, oriented frame.
        public void ValidateCapture(string deviceName, int width, int height)
        {
            ValidateDevice(deviceName);
            if (width != Width || height != Height)
                throw new InvalidDataException($"Camera frame is {width}x{height}. Profile '{Name}' requires {Width}x{Height}.");
        }

        public void ValidateDevice(string deviceName)
        {
            if (string.IsNullOrWhiteSpace(DeviceName))
                throw new InvalidDataException($"Profile '{Name}' needs camera_device set to the calibrated Unity device name.");
            if (!string.Equals(deviceName, DeviceName, StringComparison.Ordinal))
                throw new InvalidDataException($"Camera '{deviceName}' does not match profile '{Name}' (expects '{DeviceName}').");
        }

        internal void Validate()
        {
            Profiles.Require(!string.IsNullOrWhiteSpace(Name), "camera_name is required.");
            Profiles.Require(Units == "mm", "Camera units must be mm.");
            Profiles.Require(Width > 0 && Height > 0, "Camera image dimensions must be positive.");
            Profiles.Require(Views > 0, "Camera profile must contain retained calibration views.");
            Profiles.Require(Profiles.Finite(RmsPixels) && RmsPixels >= 0, "Calibration RMS must be finite and nonnegative.");

            Profiles.Require(K != null && K.Length == 3, "K must contain three rows.");
            foreach (double[] row in K)
                Profiles.Require(Profiles.FiniteVector(row, 3), "Each K row must contain three finite numbers.");
            Profiles.Require(K[0][0] > 0 && K[1][1] > 0, "K focal lengths must be positive.");
            Profiles.Require(K[0][1] == 0 && K[1][0] == 0 &&
                K[2][0] == 0 && K[2][1] == 0 && K[2][2] == 1,
                "K must be an OpenCV pinhole matrix with zero skew and final row [0, 0, 1].");

            int count = Distortion?.Length ?? 0;
            Profiles.Require((count == 4 || count == 5 || count == 8 || count == 12 || count == 14) &&
                Profiles.FiniteVector(Distortion, count), "dist_coeffs must contain 4, 5, 8, 12 or 14 finite numbers.");
        }
    }

    [DataContract]
    public sealed class WindowProfile
    {
        public const double CornerToleranceMm = 0.1;

        [DataMember(Name = "monitor_name", IsRequired = true)] public string Name { get; private set; }
        [DataMember(Name = "units", IsRequired = true)] public string Units { get; private set; }
        [DataMember(Name = "screen_width_mm", IsRequired = true)] public double WidthMm { get; private set; }
        [DataMember(Name = "screen_height_mm", IsRequired = true)] public double HeightMm { get; private set; }
        [DataMember(Name = "screen_corners_W_mm", IsRequired = true)] public ScreenCorners Corners { get; private set; }
        [DataMember(Name = "tracker", IsRequired = true)] public BezelTracker Tracker { get; private set; }

        internal void Validate()
        {
            Profiles.Require(!string.IsNullOrWhiteSpace(Name), "monitor_name is required.");
            Profiles.Require(Units == "mm", "Window units must be mm.");
            Profiles.Require(Profiles.Positive(WidthMm) && Profiles.Positive(HeightMm), "Screen dimensions must be finite and positive.");
            Profiles.Require(Corners != null, "screen_corners_W_mm is required.");

            double x = WidthMm / 2;
            double y = HeightMm / 2;
            double tolerance = Math.Min(CornerToleranceMm, Math.Min(x, y) / 2);
            ValidateCorner(Corners.TopLeft, -x, y, tolerance, "top_left");
            ValidateCorner(Corners.TopRight, x, y, tolerance, "top_right");
            ValidateCorner(Corners.BottomRight, x, -y, tolerance, "bottom_right");
            ValidateCorner(Corners.BottomLeft, -x, -y, tolerance, "bottom_left");

            Profiles.Require(Tracker != null, "tracker is required.");
            Tracker.Validate();
        }

        public double[][] BuildInternalMarkerMaskRects()
        {
            if (Tracker.IsMarkerless || Tracker.Markers == null || Tracker.SuppressInternalMarkers == false)
                return Array.Empty<double[]>();

            var rects = new List<double[]>();
            double halfW = WidthMm * 0.5;
            double halfH = HeightMm * 0.5;
            double pad = Tracker.MarkerMaskPaddingMm;
            foreach (BezelMarker marker in Tracker.Markers)
            {
                double cx = marker.CenterMm[0];
                double cy = marker.CenterMm[1];
                if (Math.Abs(cx) >= halfW || Math.Abs(cy) >= halfH)
                    continue;

                double half = marker.SizeMm * 0.5 + pad;
                double uMin = Clamp01((cx - half) / WidthMm + 0.5);
                double uMax = Clamp01((cx + half) / WidthMm + 0.5);
                double vMin = Clamp01(0.5 - (cy + half) / HeightMm);
                double vMax = Clamp01(0.5 - (cy - half) / HeightMm);
                rects.Add(new[] { uMin, vMin, uMax, vMax });
            }
            return rects.ToArray();
        }

        private static double Clamp01(double value) => value < 0 ? 0 : (value > 1 ? 1 : value);

        private static void ValidateCorner(double[] corner, double x, double y, double tolerance, string name)
        {
            Profiles.Require(Profiles.FiniteVector(corner, 3) && Math.Abs(corner[0] - x) <= tolerance &&
                Math.Abs(corner[1] - y) <= tolerance && Math.Abs(corner[2]) <= tolerance,
                $"Screen corner '{name}' does not match the centered window dimensions and axes.");
        }
    }

    [DataContract]
    public sealed class ScreenCorners
    {
        [DataMember(Name = "top_left", IsRequired = true)] public double[] TopLeft { get; private set; }
        [DataMember(Name = "top_right", IsRequired = true)] public double[] TopRight { get; private set; }
        [DataMember(Name = "bottom_right", IsRequired = true)] public double[] BottomRight { get; private set; }
        [DataMember(Name = "bottom_left", IsRequired = true)] public double[] BottomLeft { get; private set; }

        public double[][] Clockwise => new[] { TopLeft, TopRight, BottomRight, BottomLeft };
    }

    [DataContract]
    public sealed class BezelTracker
    {
        [DataMember(Name = "mode", IsRequired = true)] public string Mode { get; private set; }
        [DataMember(Name = "dictionary", IsRequired = true)] public string Dictionary { get; private set; }
        [DataMember(Name = "marker_size_mm", IsRequired = true)] public double NominalSizeMm { get; private set; }
        [DataMember(Name = "marker_mask_padding_mm")] public double MarkerMaskPaddingMm { get; private set; }
        [DataMember(Name = "suppress_internal_markers")] public bool? SuppressInternalMarkers { get; private set; }
        [DataMember(Name = "green_marker_key")] public bool GreenMarkerKey { get; private set; }
        [DataMember(Name = "markers", IsRequired = true)] public BezelMarker[] Markers { get; private set; }

        public bool IsMarkerless => Mode == "markerless_green_screen";

        internal void Validate()
        {
            if (IsMarkerless)
            {
                Profiles.Require(string.IsNullOrEmpty(Dictionary), "Markerless tracker dictionary must be empty.");
                Profiles.Require(Profiles.Finite(NominalSizeMm) && NominalSizeMm >= 0, "Markerless nominal size must be finite and nonnegative.");
                Profiles.Require(Profiles.Finite(MarkerMaskPaddingMm) && MarkerMaskPaddingMm == 0, "Markerless marker_mask_padding_mm must be 0.");
                Profiles.Require(Markers == null || Markers.Length == 0, "Markerless tracker must not define ArUco markers.");
                return;
            }

            Profiles.Require(Mode == "aruco_bezel" && Dictionary == "DICT_4X4_50", "Tracker must use aruco_bezel with DICT_4X4_50.");
            Profiles.Require(Profiles.Positive(NominalSizeMm), "Nominal marker size must be finite and positive.");
            Profiles.Require(Profiles.Finite(MarkerMaskPaddingMm) && MarkerMaskPaddingMm >= 0, "marker_mask_padding_mm must be finite and nonnegative.");
            Profiles.Require(Markers != null && Markers.Length > 0, "At least one bezel marker is required.");

            var ids = new HashSet<int>();
            foreach (BezelMarker marker in Markers)
            {
                Profiles.Require(marker != null && marker.Id >= 0 && marker.Id < 50, "Marker IDs must be within 0–49.");
                Profiles.Require(ids.Add(marker.Id), $"Duplicate marker ID {marker.Id}.");
                Profiles.Require(Profiles.FiniteVector(marker.CenterMm, 3), $"Marker {marker.Id} needs three finite center coordinates.");
                Profiles.Require(Profiles.Positive(marker.SizeMm), $"Marker {marker.Id} size must be finite and positive.");
            }
        }
    }

    [DataContract]
    public sealed class BezelMarker
    {
        [DataMember(Name = "id", IsRequired = true)] public int Id { get; private set; }
        [DataMember(Name = "center_W_mm", IsRequired = true)] public double[] CenterMm { get; private set; }
        [DataMember(Name = "size_mm", IsRequired = true)] public double SizeMm { get; private set; }
    }

    public static class Profiles
    {
        public static string DirectoryFor(string unityDataPath, bool isEditor)
        {
            return Path.GetFullPath(isEditor
                ? Path.Combine(unityDataPath, "..", "..", "configs")
                : Path.Combine(unityDataPath, "..", "configs"));
        }

        public static string ResolveWindowProfileFile(string configuredFile, string[] commandLineArgs)
        {
            if (commandLineArgs != null)
            {
                for (int i = 0; i < commandLineArgs.Length - 1; i++)
                {
                    if (string.Equals(commandLineArgs[i], "--window-profile", StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(commandLineArgs[i + 1]))
                        return commandLineArgs[i + 1].Trim();
                }
            }

            return string.IsNullOrWhiteSpace(configuredFile) ? "window_config.json" : configuredFile.Trim();
        }

        public static CameraProfile LoadCamera(string path)
        {
            return Load<CameraProfile>(path, camera => camera.Validate());
        }

        public static WindowProfile LoadWindow(string path)
        {
            return Load<WindowProfile>(path, window => window.Validate());
        }

        private static T Load<T>(string path, Action<T> validate) where T : class
        {
            try
            {
                using (FileStream stream = File.OpenRead(path))
                {
                    var profile = (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
                    Require(profile != null, "Profile must be a JSON object.");
                    validate(profile);
                    return profile;
                }
            }
            catch (Exception ex) when (ex is SerializationException || ex is InvalidDataException)
            {
                throw new InvalidDataException($"Invalid profile '{path}': {ex.Message}", ex);
            }
        }

        internal static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidDataException(message);
        }

        internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        internal static bool Positive(double value) => Finite(value) && value > 0;

        internal static bool FiniteVector(double[] values, int length)
        {
            return values != null && values.Length == length && Array.TrueForAll(values, Finite);
        }
    }
}
