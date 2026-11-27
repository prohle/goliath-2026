# Brief 41, the definition pass: bake depth into a mesh's 'Col' corner colours (the glb's COLOR_0).
# Multiplied into the existing palette, never replacing it; no topology change; no alpha touched.
#   1. ambient occlusion, two scales from one ray fan (tight contact shadow + wide soft occlusion)
#   2. cavity: concave vertices (sockets, wounds, armpits, between ribs/fingers) darken, convex edges lift a hair
#   3. a top-light gradient (up-facing surfaces brighter, undersides darker), mean gain about 1
# Eyes, glow and void slots (kinds passed in `skip_slots`) keep their factor colour.
import math
import time

import bmesh
from mathutils import Vector, bvhtree

COL = 'Col'
RAYS = 24            # hemisphere rays per vertex
AO_NEAR = 0.035      # m, contact-shadow reach (mesh units, before the creature's size scale)
AO_FAR = 0.15        # m, soft occlusion reach
W_NEAR, W_FAR = 0.50, 0.30   # strength of each scale
CAV_DARK, CAV_LIFT = 0.35, 0.07
CAV_GAIN = 2.2       # curvature -> cavity
TOP_LO, TOP_HI = 0.84, 1.12  # top-light gain range (down-facing .. up-facing)
FLOOR = 0.25            # darkest total multiplier


def _dirs():
    g = math.pi * (3 - math.sqrt(5))
    out = []
    for k in range(RAYS):
        r = math.sqrt((k + 0.5) / RAYS)
        out.append(Vector((r * math.cos(g * k), r * math.sin(g * k), math.sqrt(max(0.0, 1 - r * r)))))
    return out


def bake(me, skip_slots=(), strength=1.0):
    """Multiply AO + cavity + top-light into me's 'Col' (creating it white when absent). Returns seconds."""
    t0 = time.time()
    ca = me.color_attributes.get(COL)
    if ca is None:
        ca = me.color_attributes.new(COL, 'FLOAT_COLOR', 'CORNER')
        flat = [1.0] * (len(ca.data) * 4)
        ca.data.foreach_set('color', flat)
    me.calc_loop_triangles()
    co = [v.co.copy() for v in me.vertices]
    bvh = bvhtree.BVHTree.FromPolygons(co, [tuple(t.vertices) for t in me.loop_triangles])
    dirs = _dirs()
    lit_v = set()
    for p in me.polygons:
        if p.material_index not in skip_slots:
            lit_v.update(p.vertices)

    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    gain = [1.0] * len(co)
    for i in lit_v:
        v = me.vertices[i]
        n = v.normal
        if n.length < 0.5:
            continue
        R = n.to_track_quat('Z', 'Y').to_matrix()
        o = co[i] + n * 0.0008
        near = far = 0.0
        for d in dirs:
            hit = bvh.ray_cast(o, R @ d, AO_FAR)
            if hit[0] is not None:
                far += 1 - hit[3] / AO_FAR
                if hit[3] < AO_NEAR:
                    near += 1 - hit[3] / AO_NEAR
        ao = (1 - W_NEAR * near / RAYS) * (1 - W_FAR * far / RAYS)
        # cavity: how far the neighbours sit above the tangent plane, in edge lengths
        bv = bm.verts[i]
        nb = [e.other_vert(bv).co - bv.co for e in bv.link_edges]
        cav = 0.0
        if nb:
            el = sum(x.length for x in nb) / len(nb)
            if el > 1e-7:
                mean = sum(nb, Vector()) / len(nb)
                cav = max(-1.0, min(1.0, mean.dot(n) / el * CAV_GAIN))
        c = 1 - CAV_DARK * cav if cav > 0 else 1 + CAV_LIFT * cav * -1  # concave darkens, convex lifts
        up = max(0.0, min(1.0, n.z * 0.5 + 0.5))
        top = TOP_LO + (TOP_HI - TOP_LO) * up
        k = max(FLOOR, ao * c * top)
        gain[i] = 1 + (k - 1) * strength
    bm.free()
    g = sorted(gain[i] for i in lit_v)
    if g:
        print('BAKE gain p5/p25/p50/p75/p95=' + ' '.join(f'{g[int(q * (len(g) - 1))]:.2f}' for q in (.05, .25, .5, .75, .95)) +
              f' verts={len(g)} h={max(v.co.z for v in me.vertices) - min(v.co.z for v in me.vertices):.2f}')

    flat = [0.0] * (len(ca.data) * 4)
    ca.data.foreach_get('color', flat)
    lv = [0] * len(me.loops)
    me.loops.foreach_get('vertex_index', lv)
    for li, vi in enumerate(lv):
        k = gain[vi]
        if k != 1.0:
            for ch in range(3):
                flat[4 * li + ch] = min(1.0, flat[4 * li + ch] * k)
    ca.data.foreach_set('color', flat)
    me.color_attributes.active_color = ca
    return time.time() - t0
