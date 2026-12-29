using System.IO;
using FishTank;
using NUnit.Framework;
using UnityEngine;

public sealed class WindowProfileSelectionTests
{
    [Test]
    public void ExternalMonitorAndLaptopDigitalProfilesBothLoadValidly()
    {
        string configs = Profiles.DirectoryFor(Application.dataPath, true);

        WindowProfile external = Profiles.LoadWindow(Path.Combine(configs, "window_config.json"));
        Assert.That(external.Name, Is.EqualTo("main_monitor"));
        Assert.That(external.WidthMm, Is.EqualTo(476.0).Within(0.01));
        Assert.That(external.HeightMm, Is.EqualTo(269.0).Within(0.01));

        WindowProfile laptop = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_digital.json"));
        Assert.That(laptop.Name, Is.EqualTo("laptop_boe0cfd_digital"));
        Assert.That(laptop.WidthMm, Is.EqualTo(284.7292).Within(0.01));
        Assert.That(laptop.HeightMm, Is.EqualTo(133.6111).Within(0.01));
        Assert.That(laptop.Tracker.Markers.Length, Is.EqualTo(8));
        foreach (BezelMarker marker in laptop.Tracker.Markers)
            Assert.That(marker.CenterMm[2], Is.EqualTo(0.0).Within(0.0001));
    }

    [Test]
    public void ResolveWindowProfileFileRespectsDefaultConfiguredAndCliOverride()
    {
        Assert.That(Profiles.ResolveWindowProfileFile(null, null), Is.EqualTo("window_config.json"));
        Assert.That(Profiles.ResolveWindowProfileFile("  ", new string[0]), Is.EqualTo("window_config.json"));
        Assert.That(
            Profiles.ResolveWindowProfileFile("window_laptop_digital.json", new[] { "-batchmode" }),
            Is.EqualTo("window_laptop_digital.json"));
        Assert.That(
            Profiles.ResolveWindowProfileFile("window_config.json", new[] { "--window-profile", "window_laptop_digital.json" }),
            Is.EqualTo("window_laptop_digital.json"));
    }
}
