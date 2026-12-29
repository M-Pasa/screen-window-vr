# Westminster belfry

Open Belfry.blend in Blender 5.3 and press Space in the viewport. The chamber, hammer and service walkway cameras give wide and detail views. The 20 s silent demonstration runs from frames 1 to 601 at 30 fps. The bell hangs still. Its external hammer recoils after contact at 3.8, 8.8, 13.8 and 18.8 seconds. These are demonstration timings.

## Unity integration

The Unity source now loads the FBX and motion data from FishTankVR/Assets/Resources/Belfry. BelfryWorld stages the model as a cutaway and replaces the imported materials with Surface.shader. After rebuilding, copy Belfry.fbx and Belfry.motion.json into that directory as Belfry.fbx and Motion.json respectively, retaining the Unity metadata. See [Unity checks](../../docs/technical-notes.md#m6-worlds).

### Source asset conventions

- Import Belfry.fbx as a Generic model with animation, root motion disabled. It contains 21 mesh objects plus 11 moving pivots. It has no lights or cameras. The gallery is about 9 metres across before diorama scaling. Check the scale against the existing off-axis rig and near/far clips. Keep the tracking and projection code unchanged.
- Use the clip once for preview. The hammer repeats every five seconds. The gears end at different phases, so looping the whole clip will jump. For continuous motion use the signed rates in Belfry.motion.json and the existing VirtualWorldClock.ElapsedSeconds. Preserve each pivot's initial local rotation and apply rotation about its axle. The source axle is local +Z in Blender. Check the converted axis and sign against the first second of the imported clip before driving in Unity. Sample just the hammer track modulo five seconds, or apply the gear rotations after sampling the clip. Avoid two drivers writing the same transform.
- The FBX includes material factors. Rebuild URP materials and lighting or bake the Blender surfaces separately. The procedural nodes, reflections and Cycles lighting in the PNGs are Blender-specific. Set up emissive opal glass and lanterns. Compare Belfry.png, GreatBell.png and Train.png.
- Check the Space pause, scene switching, moving viewpoints and tracking recovery. Measure post-warm-up changed-content FPS in the full composite. Mesh count is not draw call count. The 516,475 triangles may need further reduction.
- The verified round trip used Blender's FBX importer with zero animation offset. Unity import and synthetic rendering have been checked. Live throughput and standalone validation remain open.

## Rebuild from this directory

Run with Blender 5.3 and Windows Times New Roman Bold installed. The build replaces the generated belfry files. Save manual edits separately. The earlier Westminster.blend remains independent.

```powershell
$blender = 'C:/Program Files/Blender Foundation/Blender 5.3/blender.exe'
& $blender -b --factory-startup --python-exit-code 1 -P westminster.py -- bell final
& $blender -b --factory-startup Belfry.blend --python-exit-code 1 -P export_belfry.py
& $blender -b --factory-startup --python-exit-code 1 -P verify_belfry.py
```
