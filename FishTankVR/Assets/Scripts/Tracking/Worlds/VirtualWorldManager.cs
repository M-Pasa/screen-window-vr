using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace FishTank
{
    public sealed class VirtualWorldManager : IDisposable
    {
        private readonly IVirtualWorld[] worlds;
        private readonly Camera offAxisCamera;
        private readonly AmbientMode savedAmbientMode;
        private readonly Color savedAmbientLight;

        public VirtualWorldClock State { get; }
        public IVirtualWorld ActiveWorld => worlds[State.SelectedIndex];
        public int Count => worlds.Length;
        public string DisplayName(int index) => worlds[index].DisplayName;

        public VirtualWorldManager(Camera offAxisCamera, params IVirtualWorld[] worlds)
        {
            this.offAxisCamera = offAxisCamera;
            this.worlds = worlds;
            State = new VirtualWorldClock(worlds.Length);
            savedAmbientMode = RenderSettings.ambientMode;
            savedAmbientLight = RenderSettings.ambientLight;
            RenderSettings.ambientMode = AmbientMode.Flat;

            for (int i = 0; i < worlds.Length; i++)
                worlds[i].SetActive(i == 0);
            ApplyActiveEnvironment();
        }

        public bool Select(int index)
        {
            int previous = State.SelectedIndex;
            if (!State.Select(index))
                return false;

            worlds[previous].SetActive(false);
            worlds[index].SetActive(true);
            ApplyActiveEnvironment();
            return true;
        }

        public bool Advance(double deltaSeconds)
        {
            bool changed = State.Advance(deltaSeconds, ActiveWorld.IsAnimated);
            if (!State.Paused && ActiveWorld.IsAnimated)
                ActiveWorld.UpdateWorld(State.ElapsedSeconds);
            return changed;
        }

        private void ApplyActiveEnvironment()
        {
            if (offAxisCamera != null)
                offAxisCamera.backgroundColor = ActiveWorld.BackgroundColor;
            RenderSettings.ambientLight = ActiveWorld.AmbientColor;
            ActiveWorld.UpdateWorld(State.ElapsedSeconds);
        }

        public void Dispose()
        {
            RenderSettings.ambientMode = savedAmbientMode;
            RenderSettings.ambientLight = savedAmbientLight;
            foreach (IVirtualWorld world in worlds)
                world?.Dispose();
        }
    }
}
