using System;

namespace FishTank
{
    /// <summary>
    /// Tracks active world selection, environmental pause/resume time, and render-cache invalidation.
    /// </summary>
    public sealed class VirtualWorldClock
    {
        public int SelectedIndex { get; private set; }
        public int WorldCount { get; }
        public bool Paused { get; private set; }
        public double ElapsedSeconds { get; private set; }
        public int RenderVersion { get; private set; }

        public VirtualWorldClock(int worldCount)
        {
            if (worldCount <= 0)
                throw new ArgumentOutOfRangeException(nameof(worldCount), "At least one virtual world is required.");
            WorldCount = worldCount;
        }

        public bool Select(int index)
        {
            if (index < 0 || index >= WorldCount || index == SelectedIndex)
                return false;

            SelectedIndex = index;
            RenderVersion++;
            return true;
        }

        public void TogglePause() => Paused = !Paused;

        public void SetPaused(bool paused) => Paused = paused;

        public void InvalidateRender() => RenderVersion++;

        public bool Advance(double deltaSeconds, bool activeWorldAnimated)
        {
            if (Paused || deltaSeconds <= 0 || double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds))
                return false;

            ElapsedSeconds += deltaSeconds;
            if (!activeWorldAnimated)
                return false;

            RenderVersion++;
            return true;
        }

        public static bool EyeInRange(float eyeZMm, float nearMm, float farMm, float maxWorldDepthMm) =>
            eyeZMm > nearMm && eyeZMm + maxWorldDepthMm < farMm;
    }
}
