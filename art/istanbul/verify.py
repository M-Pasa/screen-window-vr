import bpy as b
from pathlib import Path
def sample():
    s=b.context.scene
    names=['Vapur | crossing','Gull 00','Gull wing','Crescent and star']
    result={}
    for f in [1, 107, 361, 509, 721]:
        s.frame_set(f)
        for n in names:
            result[f,n]=b.data.objects[n].matrix_world.copy()
    print('Triangles',sum(len(p.vertices)-2 for o in s.objects if o.type=='MESH' for p in o.data.polygons))
    return result
original=sample()
b.ops.wm.read_factory_settings(use_empty=True)
b.context.scene.render.fps=30
source = Path(__file__).resolve().parent / 'Istanbul.fbx'
if not source.exists():
    source = Path(__file__).resolve().parents[2] / 'FishTankVR/Assets/Resources/Istanbul/Istanbul.fbx'
b.ops.import_scene.fbx(filepath=str(source),anim_offset=0)
actual=sample()
for n in {k[1] for k in original}:
    err=max(abs(original[k][i][j]-actual[k][i][j]) for k in original if k[1]==n for i in range(3) for j in range(4))
    print(n,err)
    assert err < .01
assert actual[721,'Vapur | crossing'].translation.x-actual[1,'Vapur | crossing'].translation.x>10
print('Verified')
