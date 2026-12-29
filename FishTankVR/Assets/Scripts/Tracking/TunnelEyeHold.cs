namespace FishTank
{
    public sealed class TunnelEyeHold
    {
        private const double HoldSeconds = 0.18;
        private WindowPose pose;
        private double timestamp;

        public void Record(WindowPose validPose, double time)
        {
            pose = validPose;
            timestamp = time;
        }

        public WindowPose Read(double time) =>
            time >= timestamp && time - timestamp <= HoldSeconds ? pose : null;

        public void Clear() => pose = null;
    }
}
