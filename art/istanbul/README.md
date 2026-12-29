# Istanbul balcony

Open Istanbul.blend in Blender 5.3. The saved camera shows the Natural view at frame 509. Render with F12 to see the procedural surfaces and lighting. The geography is stylized for depth and framing.

- Istanbul.png and Center.png show the ferry in open water.
- Passing.png shows the crossing at frame 346.
- Left.png and Right.png use the same frame 360. Look for the ferry beside the tower.
- The animation runs from frame 1 to 721 at 30 fps. The ferry makes one crossing over 24 seconds. It is not a seamless loop.

## Handoff

The Blender origin is the window center. Convert Blender (x, y, z) to project W millimeters as 100 × (x, z, −y). The virtual aperture measures 476 × 269 mm. Keep the coast parent's tilt when bringing the model across.

Istanbul.fbx contains meshes and transforms with baked animation. The reimport has approximately 271k triangles after modifiers. The repository keeps the runtime FBX under FishTankVR/Assets/Resources/Istanbul with its own shaders and ferry motion. See the [Unity previews and performance notes](../../docs/technical-notes.md#istanbul).

Run these commands from this folder with Blender 5.3 on PATH. The first regenerates and overwrites the blend, FBX and previews. The second compares selected animated transforms after reimport. It uses the local export when present and otherwise reads the version in Unity.

```sh
blender -b --factory-startup --python-exit-code 1 -P istanbul.py -- final
blender -b --factory-startup Istanbul.blend --python-exit-code 1 -P verify.py
```
