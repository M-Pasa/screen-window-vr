"""Run with Blender against Belfry.blend in background, never save the export staging scene."""
import bpy as b
from pathlib import Path
from collections import defaultdict
import json
from math import degrees
from mathutils import Matrix
s=b.context.scene
assert Path(b.data.filepath).name=='Belfry.blend'
out=Path(b.data.filepath).parent
s.frame_set(1)
pivots=[o for o in s.objects if o.name.startswith('Cog_') or o.name=='HourHammer']
assert len(pivots)==11
motion=[]
for o in pivots:
    if o.name=='HourHammer':
        continue
    a=o.rotation_quaternion.copy()
    s.frame_set(31)
    q=a.rotation_difference(o.rotation_quaternion)
    speed=degrees(q.angle)*q.axis.z
    motion.append(dict(node=o.name,teeth=o['teeth'],degreesPerSecond=round(speed,4)))
    s.frame_set(1)
print('Drives:',motion,flush=True)
for child,parent in [(2,1),(3,2),(4,1),(5,4),(6,3),(8,7),(9,8),(10,7)]:
    pair=[m for m in motion if int(m['node'][4:6]) in [child,parent]]
    assert len(pair)==2 and abs(sum(m['degreesPerSecond']*m['teeth'] for m in pair))<.01
# Substitute PBR factors for the procedural Cycles node trees when writing FBX.
for m in list(b.data.materials):
    if not m.node_tree: continue
    bs=m.node_tree.nodes.get('Principled BSDF')
    if not bs: continue
    for inp in bs.inputs:
        for link in list(inp.links):
            m.node_tree.links.remove(link)
    bs.inputs['Base Color'].default_value=m.diffuse_color
    if bs.inputs['Emission Strength'].default_value:
        bs.inputs['Emission Color'].default_value=m.diffuse_color
# Evaluate modifiers once. Collapse static objects by architectural section, moving parts per pivot.
groups=defaultdict(list)
for o in list(s.objects):
    if o.type not in {'MESH','CURVE'}: continue
    groups[o.parent or o.users_collection[0].name].append(o)
    for mod in o.modifiers:
        if mod.type=='BEVEL':
            mod.segments=1
            if mod.width<=.003 and not o.parent:
                mod.show_viewport=False
    if o.type=='CURVE': o.data.bevel_resolution=0
    if o.type=='MESH' and len(o.data.vertices)>64 and not o.parent:
        dec=o.modifiers.new('Game silhouette','DECIMATE')
        dec.decimate_type='DISSOLVE'
        dec.angle_limit=.16 if o.name.startswith(('Collar','Spindle','Cast lettering','Tracery','Quatrefoil')) else .045
b.context.view_layer.update()
dg=b.context.evaluated_depsgraph_get()
batches=[]
for key,src in groups.items():
    parent=None if isinstance(key,str) else key
    inv=parent.matrix_world.inverted() if parent else Matrix.Identity(4)
    meshes=[]
    for o in src:
        ev=o.evaluated_get(dg)
        d=b.data.meshes.new_from_object(ev,depsgraph=dg)
        d.transform(inv@o.matrix_world)
        meshes.append(d)
    batches.append((key,meshes))
print('Built batches',len(batches),flush=True)
b.ops.object.select_all(action='DESELECT')
b.data.batch_remove(ids=[o for src in groups.values() for o in src])
export=list(pivots)
for key,meshes in batches:
    parent=None if isinstance(key,str) else key
    name=parent.name+'_Mesh' if parent else key.replace(' | ','_')
    pieces=[]
    for d in meshes:
        o=b.data.objects.new('Piece',d)
        s.collection.objects.link(o)
        pieces.append(o)
    dest=pieces[0]
    if len(pieces)>1:
        with b.context.temp_override(active_object=dest,object=dest,selected_editable_objects=pieces,selected_objects=pieces):
            assert 'FINISHED' in b.ops.object.join()
    dest.name=name
    dest.parent=parent
    export.append(dest)
b.context.view_layer.update()
b.ops.object.select_all(action='DESELECT')
for o in export: o.select_set(True)
b.context.view_layer.objects.active=export[-1]
print('Triangles',sum(len(o.data.loop_triangles) for o in export if o.type=='MESH'),flush=True)
assert 'FINISHED' in b.ops.export_scene.fbx(filepath=str(out/'Belfry.fbx'),use_selection=True,
    object_types={'MESH','EMPTY'},axis_forward='-Z',axis_up='Y',add_leaf_bones=False,
    apply_scale_options='FBX_SCALE_UNITS',use_custom_props=True,bake_anim=True,
    bake_anim_use_all_actions=False,bake_anim_use_nla_strips=False,bake_anim_step=1,
    bake_anim_simplify_factor=.02)
(out/'Belfry.motion.json').write_text(json.dumps(dict(fps=30,durationSeconds=20,drives=motion,
    hammer='HourHammer',strikeSeconds=[3.8,8.8,13.8,18.8]),indent=2))
