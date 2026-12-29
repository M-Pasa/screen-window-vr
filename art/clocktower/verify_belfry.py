"""Smoke test the actual FBX in an empty Blender scene."""
import bpy as b, json
from pathlib import Path
from math import degrees
root=Path(__file__).resolve().parent
b.ops.wm.read_factory_settings(use_empty=True)
s=b.context.scene
s.render.fps=30
b.ops.import_scene.fbx(filepath=str(root/'Belfry.fbx'),anim_offset=0)
data=json.loads((root/'Belfry.motion.json').read_text())
def rotation(o,f):
    s.frame_set(f)
    return o.matrix_world.to_quaternion()
def delta(o,f,g):
    return degrees(rotation(o,f).rotation_difference(rotation(o,g)).angle)
for drive in data['drives']:
    o=s.objects[drive['node']]
    assert o.children and o.animation_data
    d=delta(o,1,31)
    assert abs(d-abs(drive['degreesPerSecond']))<.1,(o.name,d)
    child=o.children[0]
    assert child.type=='MESH' and len(child.data.vertices)>100
    assert abs(delta(child,1,31)-d)<.1
h=s.objects['HourHammer']
assert h.children and h.animation_data
for k in range(4):
    start=103+k*150
    assert abs(delta(h,start,start+12)-14)<.2
    assert delta(h,start+12,start+14)>1
meshes=[o for o in s.objects if o.type=='MESH']
assert len(meshes)==21,len(meshes)
print('PASS: 10 animated wheel meshes, four hammer strikes and rebounds,',len(meshes),'mesh batches,',sum(len(o.data.loop_triangles) for o in meshes),'triangles')
