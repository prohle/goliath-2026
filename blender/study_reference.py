# Read-only measurement of reference character files (craft study, brief 20). Opens or imports each
# file into an empty scene, measures it and prints one JSON line per file. Never saves anything.
#   tools/blender.sh blender/study_reference.py -- OUT.jsonl FILE [FILE ...]
import json
import math
import os
import sys
import traceback
from collections import Counter, defaultdict

import bmesh
import bpy
from mathutils import Vector


def load(path):
    ext = os.path.splitext(path)[1].lower()
    if ext == '.blend':
        bpy.ops.wm.open_mainfile(filepath=path, load_ui=False)
    else:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        if ext in ('.glb', '.gltf'):
            bpy.ops.import_scene.gltf(filepath=path)
        elif ext == '.fbx':
            bpy.ops.import_scene.fbx(filepath=path)
        else:
            raise ValueError(ext)


def region_of(name):
    n = name.lower()
    for key, words in (('head', ('head', 'eye', 'jaw', 'brow', 'ear', 'nose', 'mouth', 'lip', 'face')),
                       ('neck', ('neck',)),
                       ('hand', ('hand', 'finger', 'thumb', 'index', 'middle', 'ring', 'pinky', 'palm', 'wrist')),
                       ('foot', ('foot', 'toe', 'ankle')),
                       ('arm', ('arm', 'shoulder', 'clavicle', 'elbow')),
                       ('leg', ('leg', 'thigh', 'knee', 'shin', 'calf', 'upleg')),
                       ('torso', ('spine', 'chest', 'hips', 'pelvis', 'torso', 'body', 'abdomen', 'root'))):
        if any(w in n for w in words):
            return key
    return 'other'


def mesh_stats(ob, dg):
    ev = ob.evaluated_get(dg)
    me = ev.to_mesh()
    mw = ob.matrix_world
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    quads = sum(1 for p in me.polygons if len(p.vertices) == 4)
    ngons = sum(1 for p in me.polygons if len(p.vertices) > 4)
    poles = Counter()
    bm = bmesh.new()
    bm.from_mesh(me)
    for v in bm.verts:
        poles[len(v.link_edges)] += 1
    sharp = sum(1 for e in bm.edges if e.is_manifold and e.calc_face_angle(0) > math.radians(40))
    bm.free()
    # vertex density per region (dominant deform group) - where the loops concentrate
    groups = {g.index: g.name for g in ob.vertex_groups}
    vreg = []
    for v in me.vertices:
        if v.groups:
            g = max(v.groups, key=lambda g: g.weight)
            vreg.append(region_of(groups.get(g.group, '')))
        else:
            vreg.append('unweighted')
    area = defaultdict(float)
    count = Counter(vreg)
    for p in me.polygons:
        r = Counter(vreg[i] for i in p.vertices).most_common(1)[0][0]
        area[r] += p.area * (mw.to_scale().x ** 2)
    density = {r: round(count[r] / area[r], 1) for r in count if area.get(r, 0) > 1e-6}
    co = [mw @ v.co for v in me.vertices]
    out = dict(name=ob.name, verts=len(me.vertices), tris=tris, quads=quads, ngons=ngons,
               faces=len(me.polygons), uv_layers=len(me.uv_layers),
               materials=[m.name for m in ob.data.materials if m],
               shape_keys=[k.name for k in ob.data.shape_keys.key_blocks] if ob.data.shape_keys else [],
               poles={str(k): v for k, v in sorted(poles.items())}, sharp_edges=sharp,
               modifiers=[m.type for m in ob.modifiers],
               region_verts=dict(count), region_density_per_m2=density,
               zmin=round(min(c.z for c in co), 4) if co else 0, zmax=round(max(c.z for c in co), 4) if co else 0)
    ev.to_mesh_clear()
    return out, co, vreg


def material_stats(mat):
    if not mat or not mat.use_nodes:
        return dict(name=mat.name if mat else None)
    nodes = [n.type for n in mat.node_tree.nodes]
    imgs = [n.image.name for n in mat.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image]
    bsdf = next((n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    vals = {}
    if bsdf:
        for k in ('Base Color', 'Roughness', 'Metallic', 'Emission Strength'):
            if k in bsdf.inputs and not bsdf.inputs[k].is_linked:
                d = bsdf.inputs[k].default_value
                vals[k] = [round(x, 3) for x in d] if hasattr(d, '__len__') else round(d, 3)
            elif k in bsdf.inputs:
                vals[k] = 'linked'
    return dict(name=mat.name, nodes=sorted(set(nodes)), images=imgs, inputs=vals)


def measure(path):
    load(path)
    dg = bpy.context.evaluated_depsgraph_get()
    meshes, allco = [], []
    head_face = 0
    for ob in bpy.context.scene.objects:
        if ob.type != 'MESH':
            continue
        st, co, vreg = mesh_stats(ob, dg)
        meshes.append(st)
        allco += co
    arms = []
    for ob in bpy.context.scene.objects:
        if ob.type != 'ARMATURE':
            continue
        bones = ob.data.bones
        mw = ob.matrix_world
        info = dict(name=ob.name, bones=len(bones), deform=sum(1 for b in bones if b.use_deform),
                    names=[b.name for b in bones][:200])
        pos = {b.name: (mw @ b.head_local, mw @ b.tail_local) for b in bones}
        info['heads'] = {n: [round(x, 3) for x in h] for n, (h, _t) in pos.items()}
        # arm rest angle: upper arm direction vs horizontal
        for b in bones:
            n = b.name.lower()
            if ('upperarm' in n or n.endswith('arm.l') or n in ('arm.l', 'upper_arm.l', 'leftarm', 'arm_l')
                    or 'upper_arm' in n or 'upperarm_l' in n) and ('l' in n[-2:] or 'left' in n):
                h, t = pos[b.name]
                d = (t - h).normalized()
                info['arm_rest_deg_below_horizontal'] = round(math.degrees(math.asin(-d.z)), 1)
                info['arm_bone'] = b.name
                break
        arms.append(info)
    acts = [dict(name=a.name, frames=[round(x) for x in a.frame_range]) for a in bpy.data.actions]
    mats = [material_stats(m) for m in bpy.data.materials if m.users]
    imgs = [dict(name=i.name, size=list(i.size), path=i.filepath) for i in bpy.data.images if i.users]
    h = (max(c.z for c in allco) - min(c.z for c in allco)) if allco else 0
    xs = [c.x for c in allco]
    ys = [c.y for c in allco]
    return dict(file=os.path.basename(path), height=round(h, 4),
                width_x=round(max(xs) - min(xs), 4) if xs else 0, depth_y=round(max(ys) - min(ys), 4) if ys else 0,
                total_tris=sum(m['tris'] for m in meshes), total_verts=sum(m['verts'] for m in meshes),
                meshes=meshes, armatures=arms, actions=acts, materials=mats, images=imgs,
                objects=[(o.name, o.type, o.parent.name if o.parent else None) for o in bpy.context.scene.objects])


def main():
    argv = sys.argv[sys.argv.index('--') + 1:]
    out, files = argv[0], argv[1:]
    with open(out, 'w') as f:
        for p in files:
            try:
                rec = measure(p)
            except Exception as e:
                traceback.print_exc()
                rec = dict(file=os.path.basename(p), error=repr(e))
            f.write(json.dumps(rec) + '\n')
            print('MEASURED', rec.get('file'), rec.get('total_tris'), rec.get('error', ''))


if __name__ == '__main__':
    main()
