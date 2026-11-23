# Read-only deep study of the Quaternius Ultimate Animated Character Pack (CC0), brief 21.
# Opens each .blend, measures rig, materials, gore islands, face, loops, walk deformation, actions and
# the vertex diff against BaseCharacter. Never saves, never writes next to the reference.
#   tools/blender.sh blender/study_cc0.py -- OUT.jsonl BLENDS_DIR NAME [NAME ...]
import json
import math
import os
import sys
import traceback
from collections import Counter, defaultdict

import bmesh
import bpy
from mathutils import Vector
from mathutils.kdtree import KDTree


def fcurves_of(act):
    try:
        return list(act.fcurves)
    except AttributeError:
        out = []
        for layer in getattr(act, 'layers', []):
            for strip in layer.strips:
                for slot in act.slots:
                    cb = strip.channelbag(slot)
                    if cb:
                        out += list(cb.fcurves)
        return out


def body_and_arm():
    body = max((o for o in bpy.context.scene.objects if o.type == 'MESH'), key=lambda o: len(o.data.vertices))
    arm = next((o for o in bpy.context.scene.objects if o.type == 'ARMATURE'), None)
    return body, arm


def rest(arm):
    if arm.animation_data:
        arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.matrix_basis.identity()
    bpy.context.view_layer.update()


def eval_co(body):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = body.evaluated_get(dg)
    me = ev.to_mesh()
    co = [body.matrix_world @ v.co for v in me.vertices]
    ev.to_mesh_clear()
    return co


def dominant(body):
    names = {g.index: g.name for g in body.vertex_groups}
    dom, wsum = [], []
    for v in body.data.vertices:
        if v.groups:
            g = max(v.groups, key=lambda g: g.weight)
            dom.append(names[g.group])
            wsum.append(len([g for g in v.groups if g.weight > 0.01]))
        else:
            dom.append(None)
            wsum.append(0)
    return dom, wsum


def material_islands(body):
    me = body.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    mats = [m.name if m else None for m in me.materials]
    seen = set()
    isl = defaultdict(list)
    for f in bm.faces:
        if f.index in seen:
            continue
        mi = f.material_index
        stack, comp = [f], []
        seen.add(f.index)
        while stack:
            g = stack.pop()
            comp.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h.index not in seen and h.material_index == mi:
                        seen.add(h.index)
                        stack.append(h)
        isl[mats[mi]].append(comp)
    # vertex -> set of materials (shared verts = welded into the skin, not floating)
    vmats = defaultdict(set)
    for f in bm.faces:
        for v in f.verts:
            vmats[v.index].add(mats[f.material_index])
    boundary = sum(1 for e in bm.edges if e.is_boundary)
    # topological shells (whole connected pieces regardless of material)
    vseen, shells = set(), []
    bm.verts.ensure_lookup_table()
    for v in bm.verts:
        if v.index in vseen:
            continue
        stack, n = [v], 0
        vseen.add(v.index)
        mset = Counter()
        while stack:
            u = stack.pop()
            n += 1
            for m in vmats[u.index]:
                mset[m] += 1
            for e in u.link_edges:
                w = e.other_vert(u)
                if w.index not in vseen:
                    vseen.add(w.index)
                    stack.append(w)
        shells.append((n, dict(mset)))
    mw = body.matrix_world
    out = {}
    for m, comps in isl.items():
        rows = []
        for comp in comps:
            vs = {v.index for f in comp for v in f.verts}
            c = sum((mw @ bm.verts[i].co for i in vs), Vector()) / len(vs)
            welded = sum(1 for i in vs if len(vmats[i]) > 1)
            tri = sum(len(f.verts) - 2 for f in comp)
            pts = [mw @ bm.verts[i].co for i in vs]
            size = [round(max(p[k] for p in pts) - min(p[k] for p in pts), 3) for k in range(3)]
            rows.append(dict(verts=len(vs), tris=tri, centre=[round(x, 3) for x in c], size=size,
                             welded_verts=welded))
        out[m] = dict(islands=len(comps), tris=sum(r['tris'] for r in rows), verts=sum(r['verts'] for r in rows),
                      detail=sorted(rows, key=lambda r: -r['verts'])[:12])
    bm.free()
    shells.sort(key=lambda s: -s[0])
    return out, boundary, shells


def rings_along(body, dom, co, bones, axis_from, axis_to, nbins=60):
    """Count distinct vertex rings along a bone chain: project verts weighted to `bones` onto the axis
    and cluster positions (quad loops sit at a shared axial coordinate)."""
    a, b = axis_from, axis_to
    d = (b - a)
    L = d.length
    d.normalize()
    ts = sorted(round((co[i] - a).dot(d) / L, 3) for i, n in enumerate(dom) if n in bones)
    if not ts:
        return 0, 0
    rings, last = 0, -9
    for t in ts:
        if t - last > 0.02:
            rings += 1
        last = t
    return rings, len(ts)


def crossing_ring(body, co, dom, bones, point, normal):
    n = 0
    for e in body.data.edges:
        i, j = e.vertices
        if dom[i] not in bones and dom[j] not in bones:
            continue
        si = (co[i] - point).dot(normal)
        sj = (co[j] - point).dot(normal)
        if si * sj < 0 and (co[i] - point).length < 0.6:
            n += 1
    return n


def measure(path, base=None):
    bpy.ops.wm.open_mainfile(filepath=path, load_ui=False)
    body, arm = body_and_arm()
    rest(arm)
    me = body.data
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    rec = dict(file=os.path.basename(path), verts=len(me.vertices), tris=tris, faces=len(me.polygons),
               quads=sum(1 for p in me.polygons if len(p.vertices) == 4),
               uv_layers=len(me.uv_layers), color_attrs=[c.name for c in me.color_attributes],
               shape_keys=[k.name for k in me.shape_keys.key_blocks] if me.shape_keys else [],
               modifiers=[(m.type, getattr(m, 'object', None) and m.object.name) for m in body.modifiers],
               parent=(body.parent.name if body.parent else None, body.parent_type, body.parent_bone),
               objects=[(o.name, o.type, o.parent.name if o.parent else None, o.parent_type, o.parent_bone)
                        for o in bpy.context.scene.objects])
    # materials: node setup
    mats = []
    for m in me.materials:
        nodes = sorted({n.type for n in m.node_tree.nodes}) if m and m.use_nodes else []
        bsdf = next((n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None) if m and m.use_nodes else None
        col = [round(x, 3) for x in bsdf.inputs['Base Color'].default_value] if bsdf else None
        lin = col[:3] if col else [0, 0, 0]
        lum = 0.2126 * lin[0] + 0.7152 * lin[1] + 0.0722 * lin[2]
        em = bsdf.inputs['Emission Strength'].default_value if bsdf else 0
        mats.append(dict(name=m.name, nodes=nodes, base=col, lum_linear=round(lum, 3),
                         srgb='#%02x%02x%02x' % tuple(int(255 * (x ** (1 / 2.2))) for x in lin),
                         rough=round(bsdf.inputs['Roughness'].default_value, 2) if bsdf else None,
                         emission=round(em, 2), diffuse=[round(x, 3) for x in m.diffuse_color]))
    rec['materials'] = mats
    islands, boundary, shells = material_islands(body)
    rec['islands'] = islands
    rec['boundary_edges'] = boundary
    rec['shells'] = [dict(verts=n, mats=ms) for n, ms in shells[:25]]
    rec['shell_count'] = len(shells)
    # rig
    bones = arm.data.bones
    mw = arm.matrix_world
    rec['bones'] = [dict(name=b.name, parent=b.parent.name if b.parent else None, deform=b.use_deform,
                         head=[round(x, 3) for x in mw @ b.head_local], tail=[round(x, 3) for x in mw @ b.tail_local])
                    for b in bones]
    rec['constraints'] = [(pb.name, c.type, getattr(c, 'subtarget', ''), getattr(c, 'pole_subtarget', ''),
                           getattr(c, 'chain_count', None)) for pb in arm.pose.bones for c in pb.constraints]
    dom, nw = dominant(body)
    rec['vgroups_used'] = dict(Counter(d for d in dom))
    rec['influences_hist'] = dict(Counter(nw))
    co0 = eval_co(body)
    zs = [c.z for c in co0]
    H = max(zs) - min(zs)
    rec['height'] = round(H, 3)
    # material -> dominant bones (accessory attachment)
    mat_bones = defaultdict(Counter)
    for p in me.polygons:
        mn = me.materials[p.material_index].name
        for i in p.vertices:
            mat_bones[mn][dom[i]] += 1
    rec['material_bones'] = {k: dict(v.most_common(4)) for k, v in mat_bones.items()}
    # loops
    def bh(n):
        return mw @ bones[n].head_local if n in bones else None

    def bt(n):
        return mw @ bones[n].tail_local if n in bones else None
    loops = {}
    names = [b.name for b in bones]

    def find(*keys):
        for n in names:
            low = n.lower()
            if all(k in low for k in keys):
                return n
        return None
    head = find('head')
    if head:
        loops['head_rings_z'] = rings_along(body, dom, co0, {head}, bh(head), bh(head) + Vector((0, 0, 1)))
    lo_leg = find('lowerleg', 'l') or find('lowerleg')
    up_leg = find('upperleg', 'l') or find('upperleg')
    if lo_leg and up_leg:
        knee = bh(lo_leg)
        axis = (bt(lo_leg) - bh(lo_leg)).normalized()
        loops['knee_ring_edges'] = crossing_ring(body, co0, dom, {lo_leg, up_leg}, knee, axis)
        loops['leg_rings'] = rings_along(body, dom, co0, {lo_leg, up_leg}, bh(up_leg), bt(lo_leg))
        loops['knee_z'] = round(knee.z, 3)
    hand = find('hand', 'l') or find('hand')
    if hand:
        loops['hand_verts'] = sum(1 for d in dom if d and d.startswith(hand[:-2] if hand[-2:] in ('.l', '_l') else hand))
        loops['hand_bone'] = hand
    loops['region_verts'] = rec['vgroups_used']
    rec['loops'] = loops
    # actions
    acts = []
    for act in bpy.data.actions:
        fcs = fcurves_of(act)
        frames = sorted({round(k.co.x, 2) for fc in fcs for k in fc.keyframe_points})
        interp = Counter(k.interpolation for fc in fcs for k in fc.keyframe_points)
        keyed = sorted({fc.data_path.split('"')[1] for fc in fcs if '"' in fc.data_path})
        root_loc = {}
        for fc in fcs:
            if fc.data_path.endswith('location') and '"' in fc.data_path:
                bn = fc.data_path.split('"')[1]
                vals = [k.co.y for k in fc.keyframe_points]
                rng = round(max(vals) - min(vals), 3) if vals else 0
                if rng > 1e-3:
                    root_loc.setdefault(bn, {})['xyz'[fc.array_index]] = rng
        acts.append(dict(name=act.name, range=[round(x, 1) for x in act.frame_range], fcurves=len(fcs),
                         keyframes=len(frames), first_keys=frames[:12], interp=dict(interp), bones_keyed=len(keyed),
                         location_ranges=root_loc))
    rec['actions'] = acts
    # walk deformation: rigid displacement vs true strain (edge stretch) per region
    walk = bpy.data.actions.get('Walk')
    if walk:
        ad = arm.animation_data or arm.animation_data_create()
        ad.action = walk
        if hasattr(ad, 'action_slot') and getattr(walk, 'slots', None):
            ad.action_slot = walk.slots[0]
        edges = [tuple(e.vertices) for e in me.edges]
        L0 = [(co0[i] - co0[j]).length for i, j in edges]
        strain = defaultdict(float)
        disp = defaultdict(float)
        f0, f1 = int(walk.frame_range[0]), int(walk.frame_range[1])
        for f in range(f0, f1 + 1, 2):
            bpy.context.scene.frame_set(f)
            co = eval_co(body)
            for (i, j), l0 in zip(edges, L0):
                if l0 > 1e-5:
                    s = abs((co[i] - co[j]).length - l0) / l0
                    k = dom[i]
                    strain[k] = max(strain[k], s)
            for i, c in enumerate(co):
                disp[dom[i]] = max(disp[dom[i]], (c - co0[i]).length / H)
        rec['walk'] = dict(frames=[f0, f1], max_edge_strain={k: round(v, 3) for k, v in strain.items()},
                           max_disp_over_height={k: round(v, 3) for k, v in disp.items()})
        ad.action = None
        rest(arm)
    # diff against base
    if base:
        kd = KDTree(len(base['co']))
        for i, c in enumerate(base['co']):
            kd.insert(Vector(c), i)
        kd.balance()
        kv = KDTree(len(co0))
        for i, c in enumerate(co0):
            kv.insert(c, i)
        kv.balance()
        shared = [kd.find(c)[2] < 1e-3 for c in co0]
        near = [kd.find(c)[2] < 0.05 for c in co0]
        base_kept = sum(1 for c in base['co'] if kv.find(Vector(c))[2] < 1e-3)
        base_moved = sum(1 for c in base['co'] if 1e-3 <= kv.find(Vector(c))[2] < 0.05)
        vmat = {}
        for p in me.polygons:
            for i in p.vertices:
                vmat[i] = me.materials[p.material_index].name
        new_by_mat = Counter(vmat.get(i) for i, s in enumerate(shared) if not s)
        bone_delta = {}
        for b in bones:
            if b.name in base['bones']:
                dlt = (mw @ b.head_local - Vector(base['bones'][b.name])).length
                if dlt > 1e-3:
                    bone_delta[b.name] = round(dlt, 3)
        rec['vs_base'] = dict(variant_verts_identical_pct=round(100 * sum(shared) / len(co0), 1),
                              variant_verts_within_5cm_pct=round(100 * sum(near) / len(co0), 1),
                              base_verts_kept_pct=round(100 * base_kept / len(base['co']), 1),
                              base_verts_moved_pct=round(100 * base_moved / len(base['co']), 1),
                              new_verts_by_material=dict(new_by_mat.most_common()),
                              bone_head_deltas=bone_delta)
    rec['_co'] = [list(c) for c in co0]
    rec['_bones'] = {b.name: list(mw @ b.head_local) for b in bones}
    return rec


def main():
    argv = sys.argv[sys.argv.index('--') + 1:]
    out, root, names = argv[0], argv[1], argv[2:]
    base = None
    with open(out, 'w') as f:
        for n in ['BaseCharacter'] + [x for x in names if x != 'BaseCharacter']:
            try:
                rec = measure(os.path.join(root, n + '.blend'), base)
            except Exception as e:
                traceback.print_exc()
                rec = dict(file=n, error=repr(e))
            if n == 'BaseCharacter' and 'error' not in rec:
                base = dict(co=rec['_co'], bones=rec['_bones'])
            rec.pop('_co', None)
            rec.pop('_bones', None)
            f.write(json.dumps(rec) + '\n')
            print('STUDIED', n, rec.get('tris'), rec.get('error', ''))


if __name__ == '__main__':
    main()
