namespace FishTank
{
    public interface IForegroundWorld
    {
        bool ForegroundEnabled { get; }
        bool ForegroundVisible { get; }
        bool ToggleForeground();
        void SetForegroundEnabled(bool enabled);
        bool UpdateForegroundVisibility(float eyeZMm, float nearMm);
    }
}
