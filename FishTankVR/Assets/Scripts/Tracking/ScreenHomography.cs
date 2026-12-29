using System;
using OpenCvSharp;
using UnityEngine;

namespace FishTank
{
    public static class ScreenHomography
    {
        private static readonly Point2f[] UnitCorners =
        {
            new Point2f(0, 0), new Point2f(1, 0), new Point2f(1, 1), new Point2f(0, 1)
        };

        public static bool TryBuild(Point2f[] screenPixels, int width, int height, out Matrix4x4 map)
        {
            map = default;
            if (screenPixels == null || screenPixels.Length != 4 || width <= 0 || height <= 0)
                return false;

            var corners = new Point2f[4];
            for (int i = 0; i < corners.Length; i++)
            {
                Point2f p = screenPixels[i];
                if (float.IsNaN(p.X) || float.IsInfinity(p.X) || float.IsNaN(p.Y) || float.IsInfinity(p.Y))
                    return false;
                corners[i] = new Point2f((p.X + 0.5f) / width, (p.Y + 0.5f) / height);
            }

            for (int i = 0; i < corners.Length; i++)
            {
                Point2f a = corners[(i + 1) % 4] - corners[i];
                Point2f b = corners[(i + 2) % 4] - corners[(i + 1) % 4];
                if (a.X * b.Y - a.Y * b.X <= 0.000001f)
                    return false;
            }

            using (Mat h = Cv2.GetPerspectiveTransform(corners, UnitCorners))
            {
                double weight = h.At<double>(2, 0) * corners[0].X +
                                h.At<double>(2, 1) * corners[0].Y + h.At<double>(2, 2);
                if (Math.Abs(weight) < 1e-8 || double.IsNaN(weight) || double.IsInfinity(weight))
                    return false;

                for (int y = 0; y < 3; y++)
                    for (int x = 0; x < 3; x++)
                    {
                        float value = (float)(h.At<double>(y, x) / weight);
                        if (float.IsNaN(value) || float.IsInfinity(value))
                            return false;
                        map[y, x] = value;
                    }
            }

            foreach (Point2f corner in corners)
                if (map.m20 * corner.X + map.m21 * corner.Y + map.m22 <= 0.00001f)
                    return false;
            return true;
        }
    }
}
