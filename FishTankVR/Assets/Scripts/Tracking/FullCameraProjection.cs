using System;
using UnityEngine;

namespace FishTank
{
    public static class FullCameraProjection
    {
        public static Quaternion BuildViewRotation(double[,] rotationWtoC)
        {
            if (rotationWtoC == null || rotationWtoC.GetLength(0) != 3 || rotationWtoC.GetLength(1) != 3)
                throw new ArgumentException("Expected a 3x3 W-to-C rotation matrix.", nameof(rotationWtoC));

            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    double value = rotationWtoC[r, c];
                    if (double.IsNaN(value) || double.IsInfinity(value))
                        throw new ArgumentException("Rotation matrix contains non-finite values.", nameof(rotationWtoC));
                }
            }

            Vector3 forward = new Vector3(
                (float)rotationWtoC[2, 0],
                (float)rotationWtoC[2, 1],
                -(float)rotationWtoC[2, 2]).normalized;
            Vector3 up = new Vector3(
                -(float)rotationWtoC[1, 0],
                -(float)rotationWtoC[1, 1],
                (float)rotationWtoC[1, 2]).normalized;

            if (forward.sqrMagnitude < 1e-8f || up.sqrMagnitude < 1e-8f)
                throw new ArgumentException("Degenerate rotation matrix.", nameof(rotationWtoC));

            return Quaternion.LookRotation(forward, up);
        }

        public static Matrix4x4 BuildProjection(CameraProfile profile, float near, float far)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));

            return BuildProjection(
                profile.K[0][0],
                profile.K[1][1],
                profile.K[0][2],
                profile.K[1][2],
                profile.Width,
                profile.Height,
                near,
                far);
        }

        public static Matrix4x4 BuildProjection(
            double fx,
            double fy,
            double cx,
            double cy,
            int width,
            int height,
            float near,
            float far)
        {
            if (!(fx > 0 && fy > 0 && width > 0 && height > 0 && near > 0 && far > near))
                throw new ArgumentOutOfRangeException(nameof(near), "Invalid camera intrinsics or clipping planes.");

            Matrix4x4 projection = default;
            projection.m00 = (float)(2.0 * fx / width);
            projection.m02 = (float)(1.0 - 2.0 * (cx + 0.5) / width);
            projection.m11 = (float)(2.0 * fy / height);
            projection.m12 = (float)(2.0 * (cy + 0.5) / height - 1.0);
            projection.m22 = -(far + near) / (far - near);
            projection.m23 = -2f * far * near / (far - near);
            projection.m32 = -1f;
            return projection;
        }

        public static bool TryConfigure(
            Camera camera,
            double[,] rotationWtoC,
            Vector3 eyeMm,
            CameraProfile profile,
            float near,
            float far)
        {
            if (camera == null || rotationWtoC == null || profile == null || !(eyeMm.z > near) || !(near > 0 && far > near))
                return false;

            if (rotationWtoC.GetLength(0) != 3 || rotationWtoC.GetLength(1) != 3)
                return false;

            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    if (double.IsNaN(rotationWtoC[r, c]) || double.IsInfinity(rotationWtoC[r, c]))
                        return false;

            if (!(profile.K[0][0] > 0 && profile.K[1][1] > 0 && profile.Width > 0 && profile.Height > 0))
                return false;

            camera.transform.SetPositionAndRotation(OffAxisProjection.ToUnity(eyeMm), BuildViewRotation(rotationWtoC));
            camera.projectionMatrix = BuildProjection(profile, near, far);
            return true;
        }

        public static double[,] LookAtRotationWtoC(Vector3 eyeW, Vector3 targetW)
        {
            Vector3 zC = (targetW - eyeW).normalized;
            Vector3 worldUp = Vector3.up;
            Vector3 xC = Vector3.Cross(zC, worldUp).normalized;
            if (xC.sqrMagnitude < 1e-8f)
                xC = Vector3.right;
            Vector3 yC = Vector3.Cross(zC, xC).normalized;

            return new double[,]
            {
                { xC.x, xC.y, xC.z },
                { yC.x, yC.y, yC.z },
                { zC.x, zC.y, zC.z }
            };
        }
    }
}
