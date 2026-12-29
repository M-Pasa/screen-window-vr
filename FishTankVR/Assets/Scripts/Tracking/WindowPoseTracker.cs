using System;
using System.Collections.Generic;
using System.Linq;
using OpenCvSharp;
using OpenCvSharp.Aruco;

namespace FishTank
{
    public sealed class WindowPose
    {
        public Point3d EyeMm { get; }
        public double RmsPixels { get; }
        public double MaxErrorPixels { get; }
        public Point2f[] ScreenPixels { get; }
        public double[,] RotationMatrix { get; }
        public int? ExcludedMarkerId { get; internal set; }
        public int? SecondExcludedMarkerId { get; internal set; }
        internal double[] Rotation { get; }
        internal double[] Translation { get; }
        internal double Timestamp { get; }
        internal int WorstMarkerIndex { get; }

        internal WindowPose(Point3d eyeMm, double rms, double maxError, Point2f[] screenPixels,
            double[] rotation, double[] translation, double[,] rotationMatrix, double timestamp, int worstMarkerIndex)
        {
            EyeMm = eyeMm;
            RmsPixels = rms;
            MaxErrorPixels = maxError;
            ScreenPixels = screenPixels;
            Rotation = rotation;
            Translation = translation;
            RotationMatrix = rotationMatrix;
            Timestamp = timestamp;
            WorstMarkerIndex = worstMarkerIndex;
        }
    }

    public sealed class WindowPoseTracker : IDisposable
    {
        private const double ReacquireAfterSeconds = 0.4;
        private const double MaxRmsPixels = 4;
        private const double MaxCornerErrorPixels = 10;
        private const double MaxEyeSpeedMmPerSecond = 1000;
        private const double EyeJumpAllowanceMm = 25;
        private const double ConfirmationIntervalSeconds = 0.1;
        private const double TwoMarkerConfirmationDistanceMm = 85;

        private readonly Dictionary<int, Point3f[]> markerCorners;
        private readonly Point3f[] screenCorners;
        private readonly double[,] intrinsics = new double[3, 3];
        private readonly double[] distortion;
        private readonly OpenCvSharp.Aruco.Dictionary dictionary;
        private readonly ArucoDetector detector;
        private readonly bool planar;
        private Mat halfGray;
        private WindowPose previous;
        private WindowPose pending;
        public string LastResult { get; private set; } = "NO_FRAME";

        public WindowPoseTracker(CameraProfile camera, WindowProfile window)
        {
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 3; col++)
                    intrinsics[row, col] = camera.K[row][col];

            distortion = camera.Distortion;
            markerCorners = window.Tracker.Markers.ToDictionary(marker => marker.Id, BuildMarkerCorners);
            screenCorners = window.Corners.Clockwise.Select(point =>
                new Point3f((float)point[0], (float)point[1], (float)point[2])).ToArray();

            planar = window.Tracker.Markers.All(marker =>
                Math.Abs(marker.CenterMm[2] - window.Tracker.Markers[0].CenterMm[2]) < 0.0001);

            dictionary = CvAruco.GetPredefinedDictionary(PredefinedDictionaryType.Dict4X4_50);
            try
            {
                detector = new ArucoDetector(dictionary);
            }
            catch
            {
                dictionary.Dispose();
                throw;
            }
        }

        public void Detect(Mat gray, out Point2f[][] corners, out int[] ids)
        {
            if (gray.Cols >= 1280 && gray.Rows >= 720)
            {
                halfGray ??= new Mat();
                Cv2.Resize(gray, halfGray, new Size(gray.Cols / 2, gray.Rows / 2), 0, 0, InterpolationFlags.Area);
                detector.DetectMarkers(halfGray, out corners, out ids, out _);
                float sx = (float)gray.Cols / halfGray.Cols;
                float sy = (float)gray.Rows / halfGray.Rows;
                var win = new Size(5, 5);
                var zeroZone = new Size(-1, -1);
                var criteria = new TermCriteria(CriteriaTypes.Eps | CriteriaTypes.MaxIter, 15, 0.05);
                for (int i = 0; i < corners.Length; i++)
                {
                    for (int j = 0; j < corners[i].Length; j++)
                        corners[i][j] = new Point2f(corners[i][j].X * sx, corners[i][j].Y * sy);
                    corners[i] = Cv2.CornerSubPix(gray, corners[i], win, zeroZone, criteria);
                }
                return;
            }
            detector.DetectMarkers(gray, out corners, out ids, out _);
        }

        public bool KnowsMarker(int id) => markerCorners.ContainsKey(id);

        public static Point3f[] BuildMarkerCorners(BezelMarker marker)
        {
            float x = (float)marker.CenterMm[0];
            float y = (float)marker.CenterMm[1];
            float z = (float)marker.CenterMm[2];
            float half = (float)(marker.SizeMm / 2);
            return new[]
            {
                new Point3f(x - half, y + half, z),
                new Point3f(x + half, y + half, z),
                new Point3f(x + half, y - half, z),
                new Point3f(x - half, y - half, z)
            };
        }

        public WindowPose Estimate(Point2f[][] corners, int[] ids, double timestamp, out int markerCount)
        {
            if (previous != null && (timestamp < previous.Timestamp ||
                timestamp - previous.Timestamp >= ReacquireAfterSeconds))
                Reset();

            var world = new List<Point3f>();
            var image = new List<Point2f>();
            var orderedIds = new List<int>();
            var seen = new HashSet<int>();
            for (int i = 0; i < ids.Length; i++)
            {
                if (!markerCorners.TryGetValue(ids[i], out Point3f[] measured) || !seen.Add(ids[i]))
                    continue;

                world.AddRange(measured);
                image.AddRange(corners[i]);
                orderedIds.Add(ids[i]);
            }

            markerCount = seen.Count;
            if (markerCount < 2)
                return Reject("INSUFFICIENT_MARKERS");

            WindowPose best = Fit(world.ToArray(), image.ToArray(), timestamp);
            if (best != null && !Acceptable(best) && markerCount >= 4)
            {
                int worst = best.WorstMarkerIndex;
                world.RemoveRange(worst * 4, 4);
                image.RemoveRange(worst * 4, 4);
                best = Fit(world.ToArray(), image.ToArray(), timestamp);
                if (best != null)
                    best.ExcludedMarkerId = orderedIds[worst];

                // A second noisy marker can intermittently invalidate an oblique
                // view. Only retry on an established track with four markers left.
                // Never reuse a previous projection or relax the residual limits.
                if (best != null && !Acceptable(best) && markerCount >= 6 &&
                    previous != null && timestamp > previous.Timestamp &&
                    timestamp - previous.Timestamp <= ConfirmationIntervalSeconds)
                {
                    int next = best.WorstMarkerIndex;
                    world.RemoveRange(next * 4,4);
                    image.RemoveRange(next * 4,4);
                    var retry = Fit(world.ToArray(), image.ToArray(), timestamp);
                    if (Acceptable(retry) && WithinMotionLimit(previous,retry))
                    {
                        retry.ExcludedMarkerId = orderedIds[worst];
                        retry.SecondExcludedMarkerId = orderedIds[next < worst ? next : next + 1];
                        best = retry;
                    }
                }
            }

            if (best == null)
                return Reject("NO_USABLE_POSE");
            if (best.RmsPixels > MaxRmsPixels)
                return Reject("EXCESSIVE_RMS");
            if (best.MaxErrorPixels > MaxCornerErrorPixels)
                return Reject("EXCESSIVE_CORNER_ERROR");

            if (previous != null)
            {
                // Measure from the last accepted observation, including missed frames.
                if (!WithinMotionLimit(previous, best))
                    return Reject("CONTINUITY_REJECTED");

                // For a large move with only two markers, require a second consistent fit.
                if (markerCount == 2 && DistanceSquared(previous, best) >
                    TwoMarkerConfirmationDistanceMm * TwoMarkerConfirmationDistanceMm &&
                    (pending == null || timestamp <= pending.Timestamp ||
                     timestamp - pending.Timestamp > ConfirmationIntervalSeconds ||
                     !WithinMotionLimit(pending, best)))
                {
                    pending = best;
                    LastResult = "AWAITING_CONFIRMATION";
                    return null;
                }
            }

            pending = null;
            LastResult = "VALID";
            previous = best;
            return best;
        }

        private WindowPose Reject(string reason)
        {
            pending = null;
            LastResult = reason;
            return null;
        }

        private static double DistanceSquared(WindowPose a, WindowPose b)
        {
            double dx = a.EyeMm.X - b.EyeMm.X;
            double dy = a.EyeMm.Y - b.EyeMm.Y;
            double dz = a.EyeMm.Z - b.EyeMm.Z;
            return dx * dx + dy * dy + dz * dz;
        }

        private static bool WithinMotionLimit(WindowPose a, WindowPose b)
        {
            double limit = EyeJumpAllowanceMm + MaxEyeSpeedMmPerSecond * (b.Timestamp - a.Timestamp);
            return DistanceSquared(a, b) <= limit * limit;
        }

        private WindowPose Fit(Point3f[] worldPoints, Point2f[] imagePoints, double timestamp)
        {
            using (Mat objectMat = Mat.FromArray(worldPoints))
            using (Mat imageMat = Mat.FromArray(imagePoints))
            using (Mat cameraMat = Mat.FromArray(intrinsics))
            using (Mat distortionMat = Mat.FromArray(distortion))
            {
                WindowPose tracked = previous == null ? null : Solve(
                    objectMat, imageMat, cameraMat, distortionMat, worldPoints, imagePoints, timestamp, previous);
                WindowPose fresh = Solve(
                    objectMat, imageMat, cameraMat, distortionMat, worldPoints, imagePoints, timestamp, null);

                // IPPE can fail at oblique angles even with clean, coplanar measurements.
                // Retry independently only when neither existing solution is usable.
                if (planar && !Acceptable(tracked) && !Acceptable(fresh))
                {
                    WindowPose fallback = Solve(objectMat, imageMat, cameraMat, distortionMat,
                        worldPoints, imagePoints, timestamp, null, directIterative: true);
                    if (fallback != null && (fresh == null || Acceptable(fallback) ||
                        fallback.RmsPixels < fresh.RmsPixels))
                        fresh = fallback;
                }

                // Give a valid fit priority over one with a lower mean but a large individual error.
                if (Acceptable(tracked) != Acceptable(fresh))
                    return Acceptable(tracked) ? tracked : fresh;

                if (previous != null && Acceptable(tracked) && Acceptable(fresh) &&
                    WithinMotionLimit(previous, tracked) != WithinMotionLimit(previous, fresh))
                    return WithinMotionLimit(previous, tracked) ? tracked : fresh;

                // Favor the current track when both fits explain the observed corners equally well.
                return tracked != null && (fresh == null || tracked.RmsPixels <= fresh.RmsPixels + 0.3)
                    ? tracked : fresh;
            }
        }

        public void Reset()
        {
            previous = pending = null;
            LastResult = "NO_FRAME";
        }

        private WindowPose Solve(Mat objectMat, Mat imageMat, Mat cameraMat, Mat distortionMat,
            Point3f[] worldPoints, Point2f[] imagePoints, double timestamp, WindowPose seed,
            bool directIterative = false)
        {
            using (Mat rotation = seed == null ? new Mat() : Mat.FromArray(seed.Rotation))
            using (Mat translation = seed == null ? new Mat() : Mat.FromArray(seed.Translation))
            {
                try
                {
                    if (seed == null && !directIterative)
                    {
                        Cv2.SolvePnP(objectMat, imageMat, cameraMat, distortionMat, rotation, translation,
                            false, planar ? SolvePnPMethod.IPPE : SolvePnPMethod.SQPNP);
                        if (rotation.Empty() || translation.Empty())
                            return null;
                    }

                    Cv2.SolvePnP(objectMat, imageMat, cameraMat, distortionMat, rotation, translation,
                        !directIterative, SolvePnPMethod.Iterative);
                    if (rotation.Empty() || translation.Empty())
                        return null;
                    rotation.GetArray(out double[] r);
                    translation.GetArray(out double[] t);
                    if (r?.Length != 3 || t?.Length != 3 || !r.All(IsFinite) || !t.All(IsFinite))
                        return null;

                    Cv2.Rodrigues(r, out double[,] matrix, out _);
                    var eye = new Point3d(
                        -(matrix[0, 0] * t[0] + matrix[1, 0] * t[1] + matrix[2, 0] * t[2]),
                        -(matrix[0, 1] * t[0] + matrix[1, 1] * t[1] + matrix[2, 1] * t[2]),
                        -(matrix[0, 2] * t[0] + matrix[1, 2] * t[1] + matrix[2, 2] * t[2]));

                    if (eye.Z <= 0 || !IsFinite(eye.X) || !IsFinite(eye.Y) || !IsFinite(eye.Z) ||
                        !worldPoints.All(InFront) || !screenCorners.All(InFront))
                        return null;

                    Cv2.ProjectPoints(worldPoints, r, t, intrinsics, distortion, out Point2f[] fitted, out _);
                    double sumSquared = 0;
                    double maxSquared = 0;
                    int worstMarker = 0;
                    for (int i = 0; i < fitted.Length; i++)
                    {
                        double dx = fitted[i].X - imagePoints[i].X;
                        double dy = fitted[i].Y - imagePoints[i].Y;
                        double squared = dx * dx + dy * dy;
                        sumSquared += squared;
                        if (squared > maxSquared)
                        {
                            maxSquared = squared;
                            worstMarker = i / 4;
                        }
                    }

                    double rms = Math.Sqrt(sumSquared / fitted.Length);
                    double max = Math.Sqrt(maxSquared);
                    if (!IsFinite(rms))
                        return null;

                    Cv2.ProjectPoints(screenCorners, r, t, intrinsics, distortion, out Point2f[] screen, out _);
                    return screen.All(point => IsFinite(point.X) && IsFinite(point.Y))
                        ? new WindowPose(eye, rms, max, screen, r, t, matrix, timestamp, worstMarker)
                        : null;

                    bool InFront(Point3f point) =>
                        matrix[2, 0] * point.X + matrix[2, 1] * point.Y + matrix[2, 2] * point.Z + t[2] > 0;
                }
                catch (OpenCVException)
                {
                    // Degenerate detections can fail to produce a pose.
                    return null;
                }
            }
        }

        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static bool Acceptable(WindowPose pose) =>
            pose != null && pose.RmsPixels <= MaxRmsPixels && pose.MaxErrorPixels <= MaxCornerErrorPixels;

        public void Dispose()
        {
            halfGray?.Dispose();
            detector.Dispose();
            dictionary.Dispose();
        }
    }
}
