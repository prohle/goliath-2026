"""Brief 32: the two Halloween mascots, procedural, headless, vertex-coloured.

  blender -b --factory-startup --python blender/build_halloween.py

Writes unity/Assets/Art/Creatures/101.glb (the witch on her broom) and 102.glb (the jack-o'-lantern),
the same contract as build_creatures.py: one mesh, COLOR_0 carries the palette on the lit slot "Body",
"Eye" is the glowing slot (its base colour is the glow), "Void" the black interiors. Front is -Y,
up is +Z, the soles (or the broom's underside) at z = 0. No hand modelling, no third-party assets.
"""
import math
import os
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(REPO, 'unity', 'Assets', 'Art', 'Creatures')
COL = 'Col'
BODY, EYE, VOID = 0, 1, 2


def srgb(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)]
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def mix(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


class Part:
    """One piece: a bmesh, a colour function of the vertex position, a material slot."""

    def __init__(self, bm, colour, slot=BODY):
        self.bm = bm
        self.colour = colour
        self.slot = slot


def to_mesh(name, parts):
    me = bpy.data.meshes.new(name)
    out = bmesh.new()
    col = out.loops.layers.float_color.new(COL)
    for p in parts:
        vmap = {}
        for v in p.bm.verts:
            vmap[v] = out.verts.new(v.co)
        for f in p.bm.faces:
            try:
                nf = out.faces.new([vmap[v] for v in f.verts])
            except ValueError:
                continue
            nf.material_index = p.slot
            nf.smooth = True
            for loop in nf.loops:
                c = p.colour(loop.vert.co) if callable(p.colour) else p.colour
                loop[col] = (c[0], c[1], c[2], 1.0)
        p.bm.free()
    out.normal_update()
    out.to_mesh(me)
    out.free()
    return me


def material(name, rgb, emit=0.0, vertex=False):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    b.inputs['Base Color'].default_value = (*rgb, 1.0)
    b.inputs['Roughness'].default_value = 0.6
    if emit > 0:
        for key in ('Emission Color', 'Emission'):
            if key in b.inputs:
                b.inputs[key].default_value = (*rgb, 1.0)
        if 'Emission Strength' in b.inputs:
            b.inputs['Emission Strength'].default_value = emit
    if vertex:
        vc = nt.nodes.new('ShaderNodeVertexColor')
        vc.layer_name = COL
        nt.links.new(vc.outputs['Color'], b.inputs['Base Color'])
    return m


# ------------------------------------------------------------------ primitives

def lathe(profile, segs=24, warp=None):
    """Revolve [(r, z)] around Z. warp(co) -> co bends the result."""
    bm = bmesh.new()
    rings = []
    for r, z in profile:
        ring = []
        for i in range(segs):
            a = i / segs * math.tau
            co = Vector((r * math.cos(a), r * math.sin(a), z))
            ring.append(bm.verts.new(warp(co) if warp else co))
        rings.append(ring)
    for j in range(len(rings) - 1):
        for i in range(segs):
            a, b = rings[j][i], rings[j][(i + 1) % segs]
            c, d = rings[j + 1][(i + 1) % segs], rings[j + 1][i]
            bm.faces.new((a, b, c, d))
    if profile[0][0] > 1e-4:
        bm.faces.new(list(reversed(rings[0])))
    if profile[-1][0] > 1e-4:
        bm.faces.new(rings[-1])
    return bm


def tube(pts, radii, sides=8):
    """A tube through pts with per-point radius."""
    bm = bmesh.new()
    rings = []
    for k, p in enumerate(pts):
        t = (pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)]).normalized()
        n = t.orthogonal().normalized()
        b = t.cross(n)
        ring = [bm.verts.new(p + (n * math.cos(i / sides * math.tau) + b * math.sin(i / sides * math.tau)) * radii[k])
                for i in range(sides)]
        rings.append(ring)
    for j in range(len(rings) - 1):
        for i in range(sides):
            bm.faces.new((rings[j][i], rings[j][(i + 1) % sides], rings[j + 1][(i + 1) % sides], rings[j + 1][i]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    return bm


def sphere(c, r, u=16, v=10, squash=(1, 1, 1)):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
    for vt in bm.verts:
        vt.co = Vector((vt.co.x * r * squash[0], vt.co.y * r * squash[1], vt.co.z * r * squash[2])) + Vector(c)
    return bm


def noise(co, k=13.0):
    return 0.5 + 0.5 * math.sin(co.x * k * 1.7 + 2.1) * math.sin(co.y * k * 2.3 + 0.7) * math.sin(co.z * k * 1.3 + 1.9)


# ------------------------------------------------------------------ the witch

def witch():
    rnd = random.Random(101)
    cloak = srgb('#16231a')
    cloak_hi = srgb('#2c4030')
    skin = srgb('#7d9470')
    skin_dark = srgb('#4e6446')
    wart = srgb('#5a4a2e')
    hat = srgb('#0e0e10')
    band = srgb('#5a1520')
    wood = srgb('#4a3220')
    straw = srgb('#b9985a')
    straw_dark = srgb('#6e5530')
    hair = srgb('#a7a8a0')
    bone = srgb('#d9cfb0')
    blood = srgb('#6e0f12')
    parts = []

    # the broom: a crooked stick under her, front (-Y) to back (+Y)
    stick = [Vector((0.0, -0.62 + 0.13 * k, 0.30 + 0.015 * math.sin(k * 1.3))) for k in range(11)]
    parts.append(Part(tube(stick, [0.018] * len(stick), 8), lambda co: mix(wood, srgb('#2a1c12'), noise(co, 40))))
    # the bristles: ragged straws splaying out of a binding at the back
    parts.append(Part(lathe([(0.045, 0.0), (0.05, 0.05), (0.045, 0.1)], 12,
                            warp=lambda co: Vector((co.x, 0.62 + co.z, 0.30 + co.y))), srgb('#3a2414')))
    for k in range(70):
        a = rnd.random() * math.tau
        spread = 0.04 + 0.09 * rnd.random()
        ln = 0.28 + 0.16 * rnd.random()
        p0 = Vector((0.03 * math.cos(a), 0.68, 0.30 + 0.03 * math.sin(a)))
        p2 = Vector((spread * math.cos(a), 0.68 + ln, 0.30 + spread * math.sin(a) - 0.04 * rnd.random()))
        p1 = (p0 + p2) * 0.5 + Vector((0, 0, -0.02))
        tone = rnd.random()
        parts.append(Part(tube([p0, p1, p2], [0.006, 0.005, 0.0025], 4), mix(straw, straw_dark, tone)))

    # the cloak: a hunched cone seated astride the stick, shoulders forward, ragged hem
    def hunch(co):
        z = co.z
        lean = -0.20 * max(z - 0.28, 0.0)  # the shoulders come forward over the stick
        rag = 0.0
        if z < 0.24:
            rag = 0.03 * math.sin(math.atan2(co.y, co.x) * 9.0)
        return Vector((co.x * 1.05, co.y + lean, z + rag))
    prof = [(0.27, 0.12), (0.26, 0.2), (0.23, 0.32), (0.19, 0.46), (0.15, 0.6), (0.12, 0.72), (0.09, 0.8), (0.05, 0.84)]
    parts.append(Part(lathe(prof, 28, hunch), lambda co: mix(cloak, cloak_hi, noise(co, 22) ** 2)))
    # the cloak's inside (the hem's underside reads black)
    parts.append(Part(lathe([(0.255, 0.125), (0.0, 0.15)], 28, hunch), (0, 0, 0), VOID))

    # the head: hunched forward, grey-green, warts, a hooked nose, a pointed chin
    head_c = Vector((0.0, -0.20, 0.90))
    hb = sphere(head_c, 0.105, 18, 12, (0.95, 1.0, 1.1))
    parts.append(Part(hb, lambda co: wart if noise(co, 55) > 0.93 else mix(skin, skin_dark, noise(co, 18) * 0.7)))
    nose = [head_c + Vector((0, -0.09, 0.0)), head_c + Vector((0, -0.15, -0.01)), head_c + Vector((0, -0.19, -0.04)),
            head_c + Vector((0, -0.2, -0.08))]
    parts.append(Part(tube(nose, [0.028, 0.02, 0.012, 0.005], 8), lambda co: mix(skin, wart, noise(co, 60) * 0.6)))
    parts.append(Part(sphere(head_c + Vector((0.012, -0.165, 0.005)), 0.009, 8, 6), wart))  # the wart
    chin = [head_c + Vector((0, -0.06, -0.08)), head_c + Vector((0, -0.12, -0.12)), head_c + Vector((0, -0.15, -0.15))]
    parts.append(Part(tube(chin, [0.03, 0.016, 0.004], 8), skin_dark))
    # the mouth: a black slit with a bloodied lip
    parts.append(Part(sphere(head_c + Vector((0, -0.094, -0.045)), 0.022, 10, 6, (1.4, 0.4, 0.35)), (0, 0, 0), VOID))
    parts.append(Part(sphere(head_c + Vector((0.0, -0.097, -0.06)), 0.016, 8, 6, (1.3, 0.5, 0.3)), blood))
    # the eyes: sickly glowing, one bigger than the other
    parts.append(Part(sphere(head_c + Vector((-0.038, -0.088, 0.025)), 0.018, 10, 8), (1, 1, 1), EYE))
    parts.append(Part(sphere(head_c + Vector((0.04, -0.086, 0.02)), 0.014, 10, 8), (1, 1, 1), EYE))
    # a weeping sore on the cheek
    parts.append(Part(sphere(head_c + Vector((0.07, -0.06, -0.02)), 0.017, 8, 6, (1, 0.6, 1)), blood))

    # the hat: a wide brim and a tall crooked cone, a blood-red band
    brim_z = head_c.z + 0.07
    parts.append(Part(lathe([(0.0, brim_z), (0.2, brim_z - 0.012), (0.22, brim_z - 0.03), (0.0, brim_z + 0.008)], 28,
                            warp=lambda co: Vector((co.x, co.y + head_c.y + 0.01, co.z + 0.02 * math.sin(math.atan2(co.y, co.x) * 3)))),
                      hat))

    def crook(co):
        h = max(co.z - brim_z, 0.0)
        return Vector((co.x, co.y + head_c.y + 0.35 * (h / 0.38) ** 2.2, co.z))
    parts.append(Part(lathe([(0.1, brim_z), (0.085, brim_z + 0.06), (0.06, brim_z + 0.15), (0.035, brim_z + 0.26),
                             (0.012, brim_z + 0.34), (0.0, brim_z + 0.38)], 20, crook),
                      lambda co: band if co.z < brim_z + 0.035 else mix(hat, srgb('#24242a'), noise(co, 30) * 0.5)))

    # the hair: grey wisps from under the brim
    for k in range(16):
        a = math.pi * (0.15 + 0.7 * rnd.random()) * (1 if k % 2 else -1) + math.pi / 2
        r0 = Vector((0.1 * math.cos(a), head_c.y + 0.1 * math.sin(a) * 0.8 + 0.02, brim_z - 0.02))
        drop = 0.12 + 0.12 * rnd.random()
        pts = [r0, r0 + Vector((0.02 * math.cos(a), 0.02 * math.sin(a) + 0.02, -drop * 0.5)),
               r0 + Vector((0.035 * math.cos(a), 0.035 * math.sin(a) + 0.05, -drop))]
        parts.append(Part(tube(pts, [0.006, 0.004, 0.0015], 4), mix(hair, srgb('#6e6f66'), rnd.random() * 0.5)))

    # the arms forward to the stick, bony hands gripping it (the knuckles burst through)
    for side in (-1, 1):
        sh = Vector((0.11 * side, -0.12, 0.72))
        el = Vector((0.13 * side, -0.27, 0.52))
        hand = Vector((0.035 * side, -0.42, 0.33))
        parts.append(Part(tube([sh, el, hand], [0.045, 0.035, 0.028], 10), cloak))
        parts.append(Part(sphere(hand, 0.028, 10, 8, (1.0, 1.3, 0.9)), skin_dark))
        for f in range(4):
            base = hand + Vector((0.012 * side, -0.01 + 0.012 * f, 0.012))
            tip = hand + Vector((-0.02 * side, -0.016 + 0.012 * f, -0.028))
            parts.append(Part(tube([base, (base + tip) * 0.5 + Vector((0.008 * side, 0, 0.006)), tip],
                                   [0.006, 0.005, 0.002], 5), bone))

    # her boots: pointed toes poking out of the hem either side of the stick
    for side in (-1, 1):
        pts = [Vector((0.15 * side, -0.05, 0.13)), Vector((0.16 * side, -0.16, 0.09)), Vector((0.15 * side, -0.25, 0.12))]
        parts.append(Part(tube(pts, [0.035, 0.028, 0.006], 8), srgb('#1b1210')))

    me = to_mesh('Witch_101', parts)
    return me, [material('Body', (1, 1, 1), vertex=True), material('Eye', srgb('#c8f05a'), emit=4.0),
                material('Void', (0, 0, 0))]


# ------------------------------------------------------------------ the jack-o'-lantern

def pumpkin():
    rnd = random.Random(102)
    orange = srgb('#d8621a')
    deep = srgb('#8e3208')
    rot = srgb('#3c2410')
    mould = srgb('#b8b9a0')
    stem = srgb('#4f5a26')
    stem_dark = srgb('#2a2412')
    R, H = 0.30, 0.42
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=120, v_segments=60, radius=1.0)
    ridges = 9
    for v in bm.verts:
        x, y, z = v.co
        phi = math.atan2(y, x)
        groove = (1 - abs(math.cos(ridges * phi * 0.5))) ** 1.5  # 0 on a ridge's crown, 1 in the groove
        rr = R * (1.0 - 0.09 * groove) * (1.0 + 0.03 * math.sin(phi * 3 + 1.0))
        top = 1.0 - 0.18 * max(z, 0) ** 6  # the dimple under the stem
        v.co = Vector((x * rr, y * rr, (z * H * 0.5) * top + H * 0.5))
    # the carving: faces on the front (-Y) inside the eye triangles and the jagged grin
    def carved(c):
        if c.y > -0.12:
            return False
        u, w = c.x / R, (c.z - H * 0.5) / (H * 0.5)
        for ex in (-0.36, 0.36):  # the triangle eyes, points down, slanted in (an angry brow)
            du = u - ex
            top = 0.5 - 0.12 * (du * (1 if ex > 0 else -1))
            if 0.08 < w < top and abs(du) < 0.21 * (w - 0.08) / 0.38:
                return True
        # the nose: a small triangle
        if abs(u) < 0.09 * (w + 0.02) / 0.14 and -0.02 < w < 0.12:
            return True
        # the grin: a jagged band, teeth up and down
        lo = -0.42 + 0.1 * abs(u) ** 2
        hi = lo + 0.2
        tooth = 0.07 * (1 if int((u + 1) * 5) % 2 == 0 else -1)
        if abs(u) < 0.62 and lo + (tooth if tooth > 0 else 0) < w < hi + (tooth if tooth < 0 else 0):
            return True
        return False
    bm.faces.ensure_lookup_table()
    cut = [f for f in bm.faces if carved(f.calc_center_median())]
    for f in bm.faces:
        f.material_index = BODY
    if cut:
        res = bmesh.ops.inset_region(bm, faces=cut, thickness=0.002, depth=-0.03, use_even_offset=True)
        for f in res['faces']:
            f.material_index = VOID  # the carved walls: black
        for f in cut:
            f.material_index = EYE  # the candlelight behind the holes
    # the colour: ridges bright, grooves deep, rot patches and mould flecks (gross beats cute)
    col = bm.loops.layers.float_color.new(COL)
    rot_spots = [Vector((rnd.uniform(-R, R), rnd.uniform(-R, R), rnd.uniform(0.05, H))) for _ in range(5)]
    for f in bm.faces:
        f.smooth = True
        for loop in f.loops:
            co = loop.vert.co
            phi = math.atan2(co.y, co.x)
            groove = (1 - abs(math.cos(ridges * phi * 0.5))) ** 1.5
            c = mix(orange, deep, 0.75 * groove + 0.25 * noise(co, 20))
            for s in rot_spots:
                d = (co - s).length
                if d < 0.07:
                    c = mix(c, rot, 1.0 - d / 0.07)
            if noise(co, 90) > 0.94:
                c = mould
            if co.z < 0.04:
                c = mix(c, rot, 0.6)
            if f.material_index == EYE:
                c = srgb('#ffc23a')
            elif f.material_index == VOID:
                c = srgb('#1a0a02')
            loop[col] = (c[0], c[1], c[2], 1.0)
    me = bpy.data.meshes.new('Pumpkin_102')
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    # the stem, twisted and broken, and a strand of slime off the lid's cut
    stem_pts = [Vector((0, 0, H * 0.91)), Vector((0.01, 0.0, H * 1.0)), Vector((0.03, 0.01, H * 1.08)), Vector((0.06, 0.015, H * 1.13))]
    sme = to_mesh('stem', [Part(tube(stem_pts, [0.035, 0.03, 0.026, 0.02], 7), lambda co: mix(stem, stem_dark, noise(co, 50))),
                           Part(tube([Vector((0.2, -0.2, H * 0.75)), Vector((0.23, -0.23, H * 0.55)), Vector((0.235, -0.235, H * 0.4))],
                                     [0.008, 0.005, 0.002], 5), srgb('#c8a050'))])
    ob = bpy.data.objects.new('p', me)
    so = bpy.data.objects.new('s', sme)
    return ob, so


# ------------------------------------------------------------------ export

def export(ob, path):
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    me = ob.data
    ca = me.color_attributes.get(COL)
    if ca is not None:
        me.color_attributes.active_color = ca
        try:
            me.color_attributes.render_color_index = list(me.color_attributes).index(ca)
        except (AttributeError, ValueError):
            pass
    kw = dict(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=True,
              export_materials='EXPORT')
    for extra in (dict(export_vertex_color='ACTIVE', export_attributes=False),
                  dict(export_vertex_color='MATERIAL', export_attributes=False),
                  dict(export_vertex_color='MATERIAL'), dict(export_colors=True), {}):
        try:
            bpy.ops.export_scene.gltf(**kw, **extra)
            break
        except TypeError:
            continue
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    print(f'HALLOWEEN {os.path.basename(path)}: {tris} tris, {len(me.vertices)} verts, '
          f'bounds z {min(v.co.z for v in me.vertices):.3f}..{max(v.co.z for v in me.vertices):.3f}')


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    os.makedirs(OUT, exist_ok=True)

    me, mats = witch()
    for m in mats:
        me.materials.append(m)
    ob = bpy.data.objects.new('101_Witch', me)
    scene.collection.objects.link(ob)
    export(ob, os.path.join(OUT, '101.glb'))

    p, s = pumpkin()
    for m in (material('Body', (1, 1, 1), vertex=True), material('Eye', srgb('#ffc23a'), emit=6.0), material('Void', (0, 0, 0))):
        p.data.materials.append(m)
        s.data.materials.append(m)
    scene.collection.objects.link(p)
    scene.collection.objects.link(s)
    bpy.ops.object.select_all(action='DESELECT')
    p.select_set(True)
    s.select_set(True)
    bpy.context.view_layer.objects.active = p
    bpy.ops.object.join()
    p.name = '102_Pumpkin'
    export(p, os.path.join(OUT, '102.glb'))


main()
