using System;
using UnityEngine;

namespace FishTank
{
    public static class OffAxisProjection
    {
        public static Vector3 ToUnity(Vector3 windowPoint) =>
            new Vector3(windowPoint.x, windowPoint.y, -windowPoint.z);

        public static Matrix4x4 Build(Vector3 eye, float width, float height, float near, float far)
        {
            if (!(width > 0 && height > 0 && near > 0 && eye.z > near && far > near))
                throw new ArgumentOutOfRangeException(nameof(eye), "Use a window in front of the near plane and positive clipping distances.");

            float left = near * (-width / 2 - eye.x) / eye.z;
            float right = near * (width / 2 - eye.x) / eye.z;
            float bottom = near * (-height / 2 - eye.y) / eye.z;
            float top = near * (height / 2 - eye.y) / eye.z;

            // Unity's CPU projection takes a view looking down -Z and clip depth in [-1, +1].
            Matrix4x4 projection = default;
            projection.m00 = 2 * near / (right - left);
            projection.m02 = (right + left) / (right - left);
            projection.m11 = 2 * near / (top - bottom);
            projection.m12 = (top + bottom) / (top - bottom);
            projection.m22 = -(far + near) / (far - near);
            projection.m23 = -2 * far * near / (far - near);
            projection.m32 = -1;
            return projection;
        }
    }
}
