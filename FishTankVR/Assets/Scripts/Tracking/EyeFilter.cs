using System;
using OpenCvSharp;

namespace FishTank
{
    /// <summary>
    /// Adaptive 3D One Euro filter (Casiez et al., 2012) for eye-position stabilization.
    /// Suppresses stationary jitter at low speed while raising cutoff during fast movement.
    /// </summary>
    public sealed class EyeFilter
    {
        private readonly double minCutoffHz;
        private readonly double beta;
        private readonly double dCutoffHz;
        private readonly double resetAfterSeconds;

        private bool initialized;
        private double lastTimestamp;
        private Point3d prevFiltered;
        private Point3d prevDerivative;

        public EyeFilter(double minCutoffHz = 1.2, double beta = 0.008, double dCutoffHz = 1.0,
            double resetAfterSeconds = 0.4)
        {
            if (minCutoffHz <= 0 || beta < 0 || dCutoffHz <= 0 || resetAfterSeconds <= 0)
                throw new ArgumentOutOfRangeException(nameof(minCutoffHz), "Filter parameters must be positive.");
            this.minCutoffHz = minCutoffHz;
            this.beta = beta;
            this.dCutoffHz = dCutoffHz;
            this.resetAfterSeconds = resetAfterSeconds;
        }

        public Point3d Filter(Point3d raw, double timestamp)
        {
            if (!IsFinite(raw) || double.IsNaN(timestamp) || double.IsInfinity(timestamp))
                return raw;

            if (!initialized || timestamp <= lastTimestamp || timestamp - lastTimestamp >= resetAfterSeconds)
            {
                prevFiltered = raw;
                prevDerivative = new Point3d(0, 0, 0);
                lastTimestamp = timestamp;
                initialized = true;
                return raw;
            }

            double dt = timestamp - lastTimestamp;
            double dx = (raw.X - prevFiltered.X) / dt;
            double dy = (raw.Y - prevFiltered.Y) / dt;
            double dz = (raw.Z - prevFiltered.Z) / dt;

            double ad = Alpha(dCutoffHz, dt);
            double edx = ad * dx + (1.0 - ad) * prevDerivative.X;
            double edy = ad * dy + (1.0 - ad) * prevDerivative.Y;
            double edz = ad * dz + (1.0 - ad) * prevDerivative.Z;
            prevDerivative = new Point3d(edx, edy, edz);

            double speed = Math.Sqrt(edx * edx + edy * edy + edz * edz);
            double cutoff = minCutoffHz + beta * speed;
            double a = Alpha(cutoff, dt);

            var filtered = new Point3d(
                a * raw.X + (1.0 - a) * prevFiltered.X,
                a * raw.Y + (1.0 - a) * prevFiltered.Y,
                a * raw.Z + (1.0 - a) * prevFiltered.Z);

            prevFiltered = filtered;
            lastTimestamp = timestamp;
            return filtered;
        }

        public void Reset() => initialized = false;

        private static double Alpha(double cutoffHz, double dt) =>
            1.0 / (1.0 + 1.0 / (2.0 * Math.PI * cutoffHz * dt));

        private static bool IsFinite(Point3d p) =>
            !double.IsNaN(p.X) && !double.IsInfinity(p.X) &&
            !double.IsNaN(p.Y) && !double.IsInfinity(p.Y) &&
            !double.IsNaN(p.Z) && !double.IsInfinity(p.Z);
    }
}
