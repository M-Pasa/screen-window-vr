using System;
using UnityEngine;

namespace FishTank
{
    public interface IVirtualWorld : IDisposable
    {
        string Id { get; }
        string DisplayName { get; }
        Color BackgroundColor { get; }
        Color AmbientColor { get; }
        float MaxDepthMm { get; }
        bool IsAnimated { get; }
        GameObject Root { get; }
        void SetActive(bool active);
        void UpdateWorld(double worldTimeSeconds);
    }
}
