# Demonstration guide

This guide covers the Windows player and the calibrated laptop used for the CSE462 demonstration. For installation, camera calibration and build instructions, see the [project README](../README.md#getting-started).

## Before starting

The laptop displays the tracking pattern. The second display shows the Unity camera composite to the audience. Keep the Unity window clear of the pattern so the phone sees only the intended target.

1. Set Windows to **Extend**. Use the laptop as the primary display at its native 1920 × 1080 resolution and the projector or external monitor for the composite.
2. Connect the Galaxy S25 via USB. In Camo select the calibrated lens, 1920 × 1080 and 60 FPS. Keep focus, zoom, crop and orientation consistent with calibration. Close other camera consumers.
3. Open **[Run Display.bat](../Run%20Display.bat)** on the laptop. It starts with green ArUco markers. Use the arrow keys to adjust their shade if outlines remain visible.
4. Open **[Run Unity.bat](../Run%20Unity.bat)** and press **1**. Move the player to the second display with **Win + Shift + Left/Right**. Point the phone at the laptop, then click **Composite** in Unity.
5. Try **1** and move sideways to check alignment. Press **3**, **G** and **K** to put the tea shelf in front of the screen and pass a hand between the tea and the city. Press **P** to hide the controls.

## Display controls

Focus the Python display window. **Space** cycles through the four patterns in the order below. The launcher starts on the last row and wraps to the first. The Unity player reads its profile at startup. Relaunch it when the menu number changes.

| Laptop pattern | Unity menu | Profile | Green key |
| --- | --- | --- | --- |
| Solid green, markerless | 3 | `window_laptop_markerless.json` | Optional. Keep all four edges visible. |
| White with black and white markers | 2 | `window_laptop_fullscreen.json` | Off |
| Green with black and white markers | 2 | `window_laptop_fullscreen.json` | Optional. Thin marker outlines can remain. |
| **Green with dark green markers** | **1** | `window_laptop_green_aruco.json` | **Recommended for hand occlusion** |

- **Left / Down** and **Right / Up** cycle dark cell intensity through 40, 60 and 80 in green ArUco mode. **1 / 2 / 3** select those values directly. The first launch uses 60. The viewer remembers your choice locally in `calibration/output/last_green_tone.txt`. Tone changes need no Unity restart.
- **Esc** or **Q** closes the display. **Alt + F4** closes the focused Unity player.
- For the smaller inset opening, run `& '.\Run Display.bat' --green` in PowerShell and select **4** in Unity. Space then alternates inset green and white. For the measured external monitor with printed bezel markers, select **5** and skip the laptop viewer. Use [green-screen.html](../calibration/green-screen.html) full screen on that monitor if using K.

## Unity controls

| Key | Action |
| --- | --- |
| 1 / 2 / 3 | Tunnel / Clock Tower / Istanbul |
| Space | Pause or resume virtual animation for a parallax comparison |
| F | Toggle One Euro eye filtering |
| G | Toggle the foreground block in Tunnel or tea shelf in Istanbul |
| K | Toggle green keying in Composite |
| P / Esc | Toggle presentation mode / restore controls |

**If tracking drops**, the camera feed returns. Check the selected profile, move back until the screen fits in view and reduce glare. If the green panel looks pale head-on, lower display brightness. For a reliable fallback, use the white pattern with menu **2** and K off.

## Rehearsal checklist

1. **Check registration.** Start with the phone about 60–85 cm from the laptop and all eight markers visible. In Tunnel, move sideways and vertically. The cyan frame should follow the bezel; relative to the stationary window frame, deeper behind-screen blocks shift farther in the direction of camera motion while nearer blocks exhibit larger viewing-angle changes and reveal occluded geometry behind them. The distance is a starting point for this setup, not a guaranteed tracking range.
2. **Demonstrate parallax.** Select Clock Tower and pause animation. Move the camera to reveal parts of the clock faces behind the gears. Resume animation before switching scenes.
3. **Demonstrate occlusion.** In Istanbul, enable the tea shelf and green key. Move a hand across the screen. The hand should obscure the water while the tray remains in front. This uses fixed layer ordering.
4. **Test recovery.** Cover the lens briefly, then bring the entire display back into view. Confirm that the composite returns before handing over the camera.
5. **Check the recording.** Capture the composited camera output. Hide controls with **P** and verify playback, framing and duration.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Space pauses animation instead of changing the pattern | Focus the display window. Its shortcuts are independent of Unity’s. |
| The player shows the raw feed | Select **Composite**, check that camera baseline is off and verify the window profile. Keep the panel in view and avoid reflections. |
| Marker outlines remain visible | With green ArUco and menu 1, change the dark tone in the display window. If the panel looks washed out, reduce display brightness. |
| Markerless tracking stops at a side angle | Bring all four edges back into view. For large movements, use the ArUco profile instead. |
| Camera fails to open | Close other camera applications. Verify the Camo device name and delivered resolution against the camera profile. |

## Logs

Close the player after recording. Standalone logs are in `%USERPROFILE%\AppData\LocalLow\DefaultCompany\FishTankVR\metrics`. The adjacent `Player.log` records the active window and camera profiles. Editor logs go to [metrics](../metrics/). Record the display tone and physical setup separately because the tracking CSV does not contain those settings.
