# GOLIATH ghost bodies: the 9 silhouettes, built procedurally with bmesh + subdivision.
# Shared by build_bodies.py (glTF export) and render_sheet.py (contact sheet). No assets.
#
# Conventions: Blender units are meters, Z up, the ghost faces -Y, its base sits at z = 0 and a
# size-1.0 ghost is about 1 m tall (tall is 1.5 m). Every body is one mesh with four material
# slots: Body, Eye (emissive), Void (the dark inside of a cowl or socket), Accent (crown, horns).
import json
import math
import os

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

TAU = 2 * math.pi
FRONT = -math.pi / 2
BODIES = ('hood', 'blob', 'skull', 'tall', 'squat', 'spindly', 'crowned', 'horned', 'crawler')
BODY, EYE, VOID, ACCENT = range(4)
SLOTS = ('Body', 'Eye', 'Void', 'Accent')
REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def load_registry():
    with open(os.path.join(REPO, 'data', 'registry.json'), encoding='utf-8') as f:
        return json.load(f)['ghosts']


# ---------------------------------------------------------------------------- small maths

def clamp(x, a=0.0, b=1.0):
    return max(a, min(b, x))


def gauss(x):
    return math.exp(-x * x)


def plateau(x):
    return math.exp(-x ** 4)


def front_angle(th):
    """Signed angle from the ghost's front (-Y); positive is toward +X."""
    return (th - FRONT + math.pi) % TAU - math.pi


def interp(rings, z):
    pts = sorted(rings)
    if z <= pts[0][0]:
        return pts[0][1]
    for (z0, r0), (z1, r1) in zip(pts, pts[1:]):
        if z <= z1:
            return r0 + (r1 - r0) * ((z - z0) / (z1 - z0) if z1 > z0 else 0.0)
    return pts[-1][1]


# ---------------------------------------------------------------------------- mesh builders

def lathe(rings, segs, point, top=None, bottom=None, closed=False):
    """Revolve a (z, r) profile; point(i, z, r, theta) -> (x, y, z) shapes each vertex."""
    bm = bmesh.new()
    grid = [[bm.verts.new(point(i, z, r, TAU * j / segs)) for j in range(segs)]
            for i, (z, r) in enumerate(rings)]
    n = len(grid)
    for i in range(n if closed else n - 1):
        a, b = grid[i], grid[(i + 1) % n]
        for j in range(segs):
            k = (j + 1) % segs
            bm.faces.new((a[j], a[k], b[k], b[j]))
    if top is not None:
        p = bm.verts.new(top)
        for j in range(segs):
            bm.faces.new((grid[-1][j], grid[-1][(j + 1) % segs], p))
    if bottom is not None:
        p = bm.verts.new(bottom)
        for j in range(segs):
            bm.faces.new((grid[0][(j + 1) % segs], grid[0][j], p))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def sweep(points, radii, sides=8, flat=(1.0, 1.0), cap_start=True, cap_end=True):
    """A tube along a polyline with parallel-transported frames; radii per point."""
    pts = [Vector(p) for p in points]
    n = len(pts)
    tans = [(pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized() for i in range(n)]
    up = Vector((0, 0, 1)) if abs(tans[0].z) < 0.9 else Vector((1, 0, 0))
    nrm = (up - tans[0] * up.dot(tans[0])).normalized()
    bm = bmesh.new()
    rings = []
    for i in range(n):
        if i:
            nrm = tans[i - 1].rotation_difference(tans[i]) @ nrm
            nrm = (nrm - tans[i] * nrm.dot(tans[i])).normalized()
        bi = tans[i].cross(nrm)
        rings.append([bm.verts.new(pts[i] + (nrm * math.cos(TAU * j / sides) * flat[0]
                                             + bi * math.sin(TAU * j / sides) * flat[1]) * radii[i])
                      for j in range(sides)])
    for i in range(n - 1):
        for j in range(sides):
            k = (j + 1) % sides
            bm.faces.new((rings[i][j], rings[i][k], rings[i + 1][k], rings[i + 1][j]))
    if cap_end:
        p = bm.verts.new(pts[-1] + tans[-1] * radii[-1] * 0.8)
        for j in range(sides):
            bm.faces.new((rings[-1][j], rings[-1][(j + 1) % sides], p))
    if cap_start:
        p = bm.verts.new(pts[0] - tans[0] * radii[0] * 0.6)
        for j in range(sides):
            bm.faces.new((rings[0][(j + 1) % sides], rings[0][j], p))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def ellipsoid(center, radii, rot=(0, 0, 0), u=12, v=8, keep_above=None):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
    if keep_above is not None:  # an open shell, e.g. an eyelid
        bmesh.ops.delete(bm, geom=[x for x in bm.verts if x.co.z < keep_above], context='VERTS')
    m = Matrix.Translation(center) @ Euler(rot).to_matrix().to_4x4() @ Matrix.Diagonal((*radii, 1))
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts[:])
    return bm


def box(center, half, rot=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=2.0)
    m = Matrix.Translation(center) @ Euler(rot).to_matrix().to_4x4() @ Matrix.Diagonal((*half, 1))
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts[:])
    return bm


def _tmp_object(me):
    ob = bpy.data.objects.new('_tmp', me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def _evaluated(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    return bpy.data.meshes.new_from_object(ob.evaluated_get(dg))


def finish(bm, role=BODY, subd=1, smooth=True, role_fn=None):
    """bmesh -> mesh with subdivision applied, smooth shading and a material role per face."""
    me = bpy.data.meshes.new('_part')
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = smooth
    if subd:
        ob = _tmp_object(me)
        mod = ob.modifiers.new('subd', 'SUBSURF')
        mod.levels = mod.render_levels = subd
        out = _evaluated(ob)
        bpy.data.objects.remove(ob)
        bpy.data.meshes.remove(me)
        me = out
    roles = [role_fn(p.center) if role_fn else role for p in me.polygons]
    me.polygons.foreach_set('material_index', roles)
    return me


def boolean_cut(me, cutter_bm):
    cut_me = bpy.data.meshes.new('_cutter')
    cutter_bm.to_mesh(cut_me)
    cutter_bm.free()
    for p in cut_me.polygons:
        p.use_smooth = True
    ob, cut = _tmp_object(me), _tmp_object(cut_me)
    mod = ob.modifiers.new('cut', 'BOOLEAN')
    mod.operation = 'DIFFERENCE'
    mod.object = cut
    try:
        mod.solver = 'EXACT'
    except TypeError:
        pass
    out = _evaluated(ob)
    for o in (ob, cut):
        bpy.data.objects.remove(o)
    bpy.data.meshes.remove(me)
    bpy.data.meshes.remove(cut_me)
    return out


def merge(name, parts, materials, sharp_deg=48):
    """Copy every part into one mesh, keeping per-face material index and smooth flags, and the
    corner colour layer 'Col' when any part has one (brief 22: the Quest palette)."""
    bm = bmesh.new()
    coloured = any(me.color_attributes.get('Col') is not None for me in parts)
    layer = bm.loops.layers.float_color.new('Col') if coloured else None
    for me in parts:
        verts = [bm.verts.new(v.co) for v in me.vertices]
        cols = None
        ca = me.color_attributes.get('Col') if coloured else None
        if ca is not None:
            n = len(ca.data)
            flat = [0.0] * (n * 4)
            ca.data.foreach_get('color', flat)
            cols = [tuple(flat[4 * i:4 * i + 4]) for i in range(n)]
            point = ca.domain == 'POINT'
        for p in me.polygons:
            try:
                f = bm.faces.new([verts[i] for i in p.vertices])
            except ValueError:  # duplicate face from a boolean seam
                continue
            f.material_index = p.material_index
            f.smooth = p.use_smooth
            if layer is not None:
                for j, lp in enumerate(f.loops):
                    if cols is None:
                        lp[layer] = (1.0, 1.0, 1.0, 1.0)
                    else:
                        lp[layer] = cols[p.vertices[j]] if point else cols[p.loop_start + j]
        bpy.data.meshes.remove(me)
    bm.normal_update()
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    if coloured:
        me.color_attributes.active_color = me.color_attributes.get('Col')
    for m in materials:
        me.materials.append(m)
    if hasattr(me, 'set_sharp_from_angle'):
        me.set_sharp_from_angle(angle=math.radians(sharp_deg))
    return me


def triangles(me):
    me.calc_loop_triangles()
    return len(me.loop_triangles)


# ---------------------------------------------------------------------------- the hooded family

class Hooded:
    """A cloth hood revolved from a profile: creased folds below, a deep face recess (Void),
    a brim over it, shoulders, and per-body lean. hood, tall, crowned, horned and the spindly
    torso are all parameterisations of this one surface."""

    def __init__(self, rings, recess_z, **kw):
        self.rings = rings
        self.recess_z = recess_z
        self.p = dict(recess_depth=0.7, recess_w=0.75, recess_h=0.075, folds=0.12, fold_top=0.6,
                      hem_wave=0.035, hem_tatter=0.0, shoulder=0.10, shoulder_z=0.6, sy=0.86,
                      chest=0.0, chest_z=0.55, brim=0.22, lean=0.0, lean_from=0.0, tip_back=0.10,
                      tip_side=0.04, segs=28)
        self.p.update(kw)
        self.top_z = max(z for z, _ in rings)

    def offset(self, z):
        p = self.p
        t = clamp((z - (self.top_z - 0.22)) / 0.22) ** 2
        lean = clamp((z - p['lean_from']) / max(self.top_z - p['lean_from'], 1e-6)) ** 2
        return (p['tip_side'] * t + 0.012 * math.sin(5 * z),
                p['tip_back'] * t - p['lean'] * lean)

    def radial(self, z, th):
        p = self.p
        d = front_angle(th)
        amp = p['folds'] * clamp((p['fold_top'] - z) / p['fold_top'])
        rf = 1 + amp * (1.1 * abs(math.sin(4 * th + 0.4)) - 0.55) + amp * 0.45 * math.sin(3 * th + 1.3)
        rf *= 1 + p['shoulder'] * gauss((z - p['shoulder_z']) / 0.07) * abs(math.cos(th))
        rf += p['chest'] * gauss(d / 0.85) * gauss((z - p['chest_z']) / 0.11)
        rf *= 1 - p['recess_depth'] * self.opening(d, z)
        rf *= 1 + p['brim'] * gauss(d / 0.75) * gauss((z - (self.recess_z + p['recess_h'] * 1.25)) / 0.035)
        if z < 0.12 and p['hem_tatter']:
            rf *= 1 + p['hem_tatter'] * max(0.0, math.sin(5 * th + 0.5)) ** 3
        return rf

    def opening(self, d, z):
        """An oval, flat-floored cowl opening: 1 inside, 0 outside."""
        e = (d / self.p['recess_w']) ** 2 + ((z - self.recess_z) / self.p['recess_h']) ** 2
        return math.exp(-e * e)

    def point(self, i, z, r, th):
        p = self.p
        rf = self.radial(z, th)
        dz = p['hem_wave'] * math.sin(5 * th + 0.8) * clamp((0.12 - z) / 0.12)
        if p['hem_tatter']:
            dz -= 0.09 * max(0.0, math.sin(5 * th + 0.5)) ** 3 * clamp((0.12 - z) / 0.12)
        ox, oy = self.offset(z)
        return (ox + r * rf * math.cos(th), oy + r * rf * math.sin(th) * p['sy'], z + dz)

    def surface(self, z, th):
        return Vector(self.point(0, z, interp(self.rings[1:], z), th))

    def center(self, z):
        ox, oy = self.offset(z)
        return Vector((ox, oy, z))

    def void_fn(self):
        def fn(c):
            # faces inside the recess, measured against the un-recessed cloth radius
            ox, oy = self.offset(c.z)
            th = math.atan2((c.y - oy) / self.p['sy'], c.x - ox)
            d = front_angle(th)
            return VOID if self.opening(d, c.z) > 0.35 else BODY
        return fn

    def mesh(self, subd=1):
        top = self.center(self.top_z + 0.03)
        bottom = Vector((0, 0, self.rings[0][0] + 0.03))
        bm = lathe(self.rings, self.p['segs'], self.point, top=top, bottom=bottom)
        return finish(bm, subd=subd, role_fn=self.void_fn())

    def eyes(self, a=0.45, dz=-0.005, r=(0.032, 0.02, 0.036), slant=0.0, scale=(1.0, 1.0)):
        out = []
        for side, s in ((1, scale[0]), (-1, scale[1])):
            p = self.surface(self.recess_z + dz, FRONT + side * a) + Vector((0, -0.018, 0))
            out.append(finish(ellipsoid(p, tuple(x * s for x in r), rot=(0, -side * slant, 0)),
                              role=EYE, subd=0))
        return out


# ---------------------------------------------------------------------------- the 8 bodies

def body_hood():
    h = Hooded([(0.03, 0.22), (0.0, 0.36), (0.10, 0.355), (0.22, 0.34), (0.36, 0.32), (0.50, 0.31),
                (0.60, 0.315), (0.67, 0.30), (0.72, 0.25), (0.77, 0.235), (0.80, 0.24), (0.83, 0.245),
                (0.86, 0.247), (0.89, 0.242), (0.92, 0.232), (0.95, 0.215), (1.00, 0.16), (1.04, 0.08)],
               recess_z=0.855, segs=24)
    return [h.mesh()] + h.eyes()


def body_tall():
    h = Hooded([(0.03, 0.18), (0.0, 0.30), (0.15, 0.29), (0.35, 0.26), (0.55, 0.23), (0.75, 0.205),
                (0.90, 0.195), (0.99, 0.175), (1.05, 0.11), (1.10, 0.065), (1.15, 0.065), (1.21, 0.16),
                (1.28, 0.205), (1.31, 0.208), (1.34, 0.205), (1.37, 0.198), (1.40, 0.19), (1.46, 0.14),
                (1.51, 0.07)],
               recess_z=1.32, recess_h=0.065, shoulder=0.18, shoulder_z=0.97, fold_top=0.9,
               folds=0.12, lean=0.16, lean_from=0.5, tip_back=0.07, segs=22)
    return [h.mesh()] + h.eyes(a=0.47, r=(0.03, 0.02, 0.042))


def body_crowned():
    h = Hooded([(0.03, 0.22), (0.0, 0.37), (0.10, 0.36), (0.22, 0.345), (0.36, 0.33), (0.50, 0.32),
                (0.60, 0.325), (0.67, 0.305), (0.72, 0.25), (0.77, 0.235), (0.80, 0.24), (0.83, 0.245),
                (0.86, 0.244), (0.89, 0.235), (0.92, 0.222), (0.95, 0.205), (0.99, 0.15), (1.02, 0.07)],
               recess_z=0.845, chest=0.17, chest_z=0.53, lean=-0.04, tip_back=0.0, tip_side=0.0,
               brim=0.15, segs=22)
    parts = [h.mesh()] + h.eyes(r=(0.03, 0.02, 0.03))
    c = h.center(0.985)
    band = lathe([(0.965, 0.168), (1.03, 0.158), (1.03, 0.142), (0.965, 0.152)], 26,
                 lambda i, z, r, th: (c.x + r * math.cos(th), c.y + r * math.sin(th), z), closed=True)
    parts.append(finish(band, role=ACCENT, subd=0))
    for k in range(5):
        th = FRONT + TAU * k / 5
        base = Vector((c.x + 0.152 * math.cos(th), c.y + 0.152 * math.sin(th), 1.025))
        out = Vector((math.cos(th), math.sin(th), 0)) * 0.018
        spike = lathe([(0.0, 0.026), (0.045, 0.014), (0.08, 0.004)], 8,
                      lambda i, z, r, th2, b=base, o=out: (b.x + o.x * z / 0.08 + r * math.cos(th2),
                                                          b.y + o.y * z / 0.08 + r * math.sin(th2),
                                                          b.z + z * (1.15 if k == 0 else 1.0)),
                      top=base + out + Vector((0, 0, 0.095 if k == 0 else 0.085)))
        parts.append(finish(spike, role=ACCENT, subd=0))
    parts.append(finish(ellipsoid(Vector((c.x, c.y - 0.166, 0.998)), (0.018, 0.01, 0.02)), role=EYE, subd=0))
    return parts


def body_horned():
    h = Hooded([(0.03, 0.22), (0.0, 0.37), (0.10, 0.36), (0.22, 0.345), (0.36, 0.325), (0.50, 0.315),
                (0.60, 0.33), (0.67, 0.31), (0.72, 0.255), (0.77, 0.24), (0.80, 0.245), (0.83, 0.25),
                (0.86, 0.249), (0.89, 0.245), (0.92, 0.232), (0.95, 0.215), (1.00, 0.15), (1.03, 0.07)],
               recess_z=0.84, recess_h=0.068, brim=0.34, lean=0.17, lean_from=0.2, tip_back=0.05,
               shoulder=0.16, segs=22)
    parts = [h.mesh()] + h.eyes(a=0.44, r=(0.04, 0.02, 0.022), slant=0.38)
    for side in (1, -1):
        c = h.center(0.93)
        pts, radii = [], []
        for i in range(12):
            t = i / 11
            pts.append((c.x + side * (0.13 + 0.17 * math.sin(t * math.pi * 0.62)),
                        c.y + 0.07 * t - 0.16 * t * t,
                        0.93 + 0.30 * t - 0.02 * t ** 3))
            radii.append(0.052 * (1 - t) ** 0.9 + 0.003)
        parts.append(finish(sweep(pts, radii, sides=10, cap_start=False), role=ACCENT, subd=0))
    return parts


def body_blob():
    rings = [(0.005, 0.40), (0.04, 0.46), (0.10, 0.47), (0.18, 0.46), (0.28, 0.43), (0.38, 0.38),
             (0.48, 0.31), (0.57, 0.23), (0.65, 0.15), (0.72, 0.085), (0.78, 0.04)]

    def point(i, z, r, th):
        rf = 1 + 0.045 * math.sin(3 * th + 5 * z) + 0.03 * math.sin(5 * th - 7 * z + 1)
        if z < 0.06:  # the puddle melts out into lobes
            rf *= 1 + 0.18 * max(0.0, math.sin(5 * th + 0.4)) ** 2
        rf *= 1 + 0.06 * max(0.0, math.sin(6 * th + 1.1)) ** 4 * clamp((0.45 - z) / 0.4)  # drips
        droop = 0.12 * clamp((z - 0.4) / 0.42) ** 2.5
        return (droop + r * rf * math.cos(th), r * rf * math.sin(th) * 0.94, z)

    bm = lathe(rings, 28, point, top=(0.135, 0, 0.81), bottom=(0, 0, 0.0))
    core = finish(ellipsoid(Vector((0.02, 0.03, 0.24)), (0.085, 0.08, 0.09), u=14, v=10), role=EYE, subd=0)
    return [finish(bm), core]


def body_squat():
    rings = [(0.03, 0.30), (0.0, 0.50), (0.06, 0.535), (0.14, 0.525), (0.24, 0.48), (0.34, 0.40),
             (0.42, 0.29), (0.48, 0.16), (0.51, 0.05)]

    def point(i, z, r, th):
        d = front_angle(th)
        rf = 1 + 0.05 * math.sin(6 * th + 0.3) * clamp((0.1 - z) / 0.1)
        rf += 0.06 * gauss(d / 0.9) * gauss((z - 0.15) / 0.1)  # belly
        rf += 0.02 * math.sin(2 * th + 3 * z)  # lopsided
        return (r * rf * math.cos(th), r * rf * math.sin(th) * 0.9, z)

    parts = [finish(lathe(rings, 32, point, top=(0.01, 0, 0.52), bottom=(0, 0, 0.04)))]

    def surf(z, d, out=0.0):
        th = FRONT + d
        r = interp(rings[1:], z)
        p = Vector(point(0, z, r, th))
        n = Vector((math.cos(th), math.sin(th) * 0.9, 0.35)).normalized()
        return p + n * out

    for side in (1, -1):  # half-lidded, smug
        e = surf(0.335, side * 0.24, 0.004)
        parts.append(finish(ellipsoid(e, (0.05, 0.02, 0.022), rot=(0.3, 0, side * 0.24 + side * 0.12)), role=EYE, subd=0))
        lid = ellipsoid(Vector((0, 0, 0)), (0.057, 0.03, 0.03), u=14, v=8, keep_above=-0.05)
        bmesh.ops.transform(lid, matrix=Matrix.Translation(e + Vector((0, -0.004, 0.006)))
                            @ Euler((0.3, 0, side * 0.36)).to_matrix().to_4x4(), verts=lid.verts[:])
        parts.append(finish(lid, role=BODY, subd=0))
    pts, radii = [], []
    for i in range(12):  # the smirk curls up on one side
        d = -0.32 + 0.72 * i / 11
        z = 0.205 + 0.25 * d * d * (1 + 1.6 * max(d, 0.0))
        pts.append(surf(z, d, 0.003))
        radii.append(0.011 * (0.4 + 0.6 * math.sin(math.pi * i / 11)))
    parts.append(finish(sweep(pts, radii, sides=6), role=VOID, subd=0))
    return parts


def body_spindly():
    def hunch(z):
        return -0.30 * clamp((z - 0.42) / 0.6) ** 2

    h = Hooded([(0.05, 0.12), (0.0, 0.20), (0.08, 0.17), (0.20, 0.12), (0.32, 0.085), (0.42, 0.08),
                (0.52, 0.10), (0.60, 0.12), (0.66, 0.125), (0.71, 0.09), (0.74, 0.05), (0.77, 0.05),
                (0.81, 0.10), (0.85, 0.117), (0.885, 0.122), (0.92, 0.117), (0.96, 0.095), (0.99, 0.065),
                (1.01, 0.03)],
               recess_z=0.885, recess_h=0.05, recess_depth=0.55, recess_w=0.8, folds=0.10, fold_top=0.4,
               hem_wave=0.0, hem_tatter=0.3, shoulder=0.85, shoulder_z=0.66, sy=0.8, brim=0.3,
               lean=0.30, lean_from=0.42, tip_back=0.03, tip_side=-0.03, segs=20)
    parts = [h.mesh()] + h.eyes(a=0.5, r=(0.024, 0.016, 0.026), scale=(1.25, 0.8))
    for side, droop in ((1, 0.0), (-1, 0.06)):  # the left arm hangs lower, one finger is broken
        c = h.center(0.65)
        sh = Vector((c.x + side * 0.2, c.y + 0.01, 0.645))
        el = Vector((c.x + side * 0.33, c.y - 0.02, 0.45 - droop))
        wr = Vector((c.x + side * 0.25, c.y - 0.2, 0.25 - droop))
        pts, radii = [], []
        for i in range(10):
            t = i / 9
            pts.append(sh * (1 - t) ** 2 + el * 2 * (1 - t) * t + wr * t * t)
            radii.append(0.017 + 0.014 * (1 - t) + 0.008 * gauss((t - 0.5) / 0.1))
        parts.append(finish(sweep(pts, radii, sides=8), subd=0))
        f = (wr - Vector(pts[-2])).normalized()
        s = Vector((1, 0, 0)) - f * f.x
        s.normalize()
        u = f.cross(s)
        for k in (-1, 0, 1):
            d = (f + s * 0.4 * k).normalized()
            p = wr + d * 0.01
            fp, fr = [p.copy()], [0.011]
            broken = side == -1 and k == 1
            for step in range(1, 7):
                curl = 0.2 + (0.5 if broken and step == 3 else 0.0)
                d = (d - u * curl).normalized()
                p = p + d * (0.17 / 6)
                fp.append(p.copy())
                fr.append(0.011 - 0.0013 * step)
            parts.append(finish(sweep(fp, fr, sides=5), subd=0))
    return parts


def body_skull():
    cc = Vector((0, 0, 0.74))
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=18, v_segments=12, radius=1.0)
    for v in bm.verts:
        x, y, z = v.co
        X, Y, Z = x * 0.27, y * 0.31, z * 0.26
        if z < 0:
            X *= 1 - 0.22 * (-z)
            if y > 0:
                Y *= 1 - 0.35 * (-z)
        X *= 1 + 0.10 * gauss((z + 0.25) / 0.2) * gauss((y + 0.6) / 0.4)  # cheekbones
        X *= 1 - 0.07 * gauss((z - 0.05) / 0.25) * gauss((y + 0.45) / 0.3)  # temples
        if y < 0:
            Y -= 0.025 * gauss((z - 0.2) / 0.1) * gauss(x / 0.6)  # brow ridge
        if z > 0:
            Z *= 0.95
        X += 0.008 * z  # a hair of asymmetry
        v.co = cc + Vector((X, Y, Z))
    cranium = finish(bm, subd=1)
    sockets = [(cc + Vector((0.105, -0.29, 0.0)), (0.075, 0.09, 0.068), (0, -0.2, 0)),
               (cc + Vector((-0.103, -0.29, 0.005)), (0.072, 0.09, 0.07), (0, 0.2, 0)),
               (cc + Vector((0, -0.305, -0.105)), (0.028, 0.07, 0.048), (0, 0, 0))]
    cut = bmesh.new()
    for c, r, rot in sockets:
        m = Matrix.Translation(c) @ Euler(rot).to_matrix().to_4x4() @ Matrix.Diagonal((*r, 1))
        bmesh.ops.create_uvsphere(cut, u_segments=16, v_segments=10, radius=1.0, matrix=m)
    cranium = boolean_cut(cranium, cut)

    inv = [(c, Vector(r), Euler(rot).to_matrix().inverted()) for c, r, rot in sockets]

    def in_socket(p):
        for c, r, m in inv:
            l = m @ (p - c)
            if (l.x / r.x) ** 2 + (l.y / r.y) ** 2 + (l.z / r.z) ** 2 < 1.06:
                return True
        return False

    cranium.polygons.foreach_set('material_index', [VOID if in_socket(p.center) else BODY for p in cranium.polygons])
    for p in cranium.polygons:
        p.use_smooth = True
    parts = [cranium]
    for c, r, rot in sockets[:2]:  # glowing pits deep in the sockets
        parts.append(finish(ellipsoid(c + Vector((0, 0.035, -0.005)), (0.028, 0.02, 0.028), u=10, v=6), role=EYE, subd=0))
    for i in range(5):  # upper teeth
        phi = -0.48 + 0.96 * i / 4
        parts.append(finish(box(cc + Vector((0.15 * math.sin(phi), -0.04 - 0.15 * math.cos(phi), -0.205)),
                                (0.019, 0.013, 0.026), (0, 0, phi)), subd=1))
    jaw_rot = Matrix.Translation(cc + Vector((0, 0.04, -0.2))) @ Euler((-0.12, 0.05, 0)).to_matrix().to_4x4() \
        @ Matrix.Translation(-(cc + Vector((0, 0.04, -0.2))))
    pts, radii = [], []
    for i in range(12):
        phi = -1.45 + 2.9 * i / 11
        pts.append(jaw_rot @ (cc + Vector((0.155 * math.sin(phi), -0.03 - 0.17 * math.cos(phi),
                                           -0.29 + 0.08 * (abs(phi) / 1.45) ** 2))))
        radii.append(0.03)
    parts.append(finish(sweep(pts, radii, sides=6, flat=(1.0, 1.4)), subd=1))
    for i in range(4):  # lower teeth, one missing
        phi = -0.40 + 0.8 * i / 3
        parts.append(finish(box(jaw_rot @ (cc + Vector((0.14 * math.sin(phi), -0.035 - 0.15 * math.cos(phi), -0.25))),
                                (0.017, 0.012, 0.022), (0, 0, phi)), subd=1))

    def wisp(i, z, r, th):
        t = (0.55 - z) / 0.55
        rf = 1 + 0.15 * math.sin(5 * th + 6 * z) * clamp(t)
        return (0.09 * t * t + r * rf * math.cos(th), 0.04 * t + r * rf * math.sin(th), z)

    shroud = lathe([(0.06, 0.04), (0.16, 0.10), (0.28, 0.15), (0.40, 0.17), (0.50, 0.14)], 14, wisp,
                   top=(0, 0, 0.6), bottom=(0.12, 0.05, 0.0))
    parts.append(finish(shroud))
    return parts


class Torn(Hooded):
    """The crawler's torso: a hood cut through the waist, the rim torn into uneven teeth."""

    def point(self, i, z, r, th):
        x, y, z2 = super().point(i, z, r, th)
        k = clamp((0.09 - z) / 0.09)
        if k > 0:
            rag = (0.7 * max(0.0, math.sin(7 * th + 1.0)) ** 3 + 0.5 * max(0.0, math.sin(4 * th + 2.2)) ** 4
                   + 0.3 * max(0.0, math.sin(11 * th + 0.4)) ** 6)
            z2 -= 0.075 * rag * k
            x, y = x * (1 + 0.07 * k * rag), y * (1 + 0.07 * k * rag)
        return x, y, z2


def _bend(phi0, phi1, zt, origin):
    """Map a straight lathe frame (axis +Z, front -Y) onto a spine that starts lying at phi0 from
    vertical and arches up to phi1 by local height zt. y > 0 (the back) rotates toward +Z."""
    def phi(z):
        t = clamp(z / zt)
        return phi0 + (phi1 - phi0) * t * t * (3 - 2 * t)

    step, table = 0.002, [Vector((0, 0, 0))]
    for k in range(int(0.6 / step)):
        a = phi((k + 0.5) * step)
        table.append(table[-1] + Vector((0, -math.sin(a), math.cos(a))) * step)

    def spine(z):
        if z <= 0:
            return table[0] + Vector((0, -math.sin(phi0), math.cos(phi0))) * z
        f = min(z / step, len(table) - 1.001)
        k = int(f)
        return table[k].lerp(table[k + 1], f - k)

    def xf(p):
        a = phi(p.z)
        return origin + spine(p.z) + Vector((p.x, p.y * math.cos(a), p.y * math.sin(a)))
    return xf


def _rigid(phi, origin):
    def xf(p):
        return origin + Vector((p.x, p.y * math.cos(phi) - p.z * math.sin(phi), p.y * math.sin(phi) + p.z * math.cos(phi)))
    return xf


def _apply(me, xf):
    for v in me.vertices:
        v.co = xf(v.co)
    me.update()
    return me


def _ik(sh, wr, l1, l2, pole):
    d = wr - sh
    dist = min(d.length, l1 + l2 - 1e-3)
    n = d.normalized()
    a = (l1 * l1 - l2 * l2 + dist * dist) / (2 * dist)
    h = math.sqrt(max(l1 * l1 - a * a, 0.0))
    side = (pole - n * pole.dot(n)).normalized()
    return sh + n * a + side * h, sh + n * dist


CRAWL_POSES = {  # wrist targets (x, y, z) for the right hand; the left mirrors with a small offset
    'drag': (Vector((0.40, -0.50, 0.05)), Vector((-0.38, -0.47, 0.05)), 0.40),   # planted beside the face
    'reach': (Vector((0.31, -0.84, 0.10)), Vector((-0.27, -0.78, 0.13)), 0.22),  # flung out ahead
}


def body_crawler(pose='drag'):
    """Half a ghost, cut through the waist, dragging itself on two long arms. Lies at ~12 degrees,
    the spine arches up to the shoulders, the cowl tips back so the eyes look up at the giant.
    The flourish: the spine itself trails out of the torn waist, five vertebrae on the floor."""
    torso = Torn([(0.05, 0.13), (0.0, 0.205), (0.07, 0.21), (0.14, 0.215), (0.21, 0.212), (0.26, 0.19),
                  (0.30, 0.14), (0.33, 0.06)],
                 recess_z=2.0, recess_depth=0.0, brim=0.0, folds=0.16, fold_top=0.14, hem_wave=0.0,
                 shoulder=0.36, shoulder_z=0.215, sy=0.68, tip_back=0.0, tip_side=0.0, segs=14)
    head = Hooded([(0.0, 0.13), (0.04, 0.17), (0.08, 0.188), (0.115, 0.194), (0.15, 0.192),
                   (0.185, 0.18), (0.22, 0.16), (0.255, 0.12), (0.28, 0.06)],
                  recess_z=0.125, recess_h=0.062, recess_w=0.78, folds=0.0, hem_wave=0.0, shoulder=0.0,
                  brim=0.26, tip_back=0.09, tip_side=0.03, segs=16)

    t_me = torso.mesh()
    t_me.polygons.foreach_set('material_index', [VOID if p.center.z < 0.09 and p.normal.z < -0.5 else BODY
                                                 for p in t_me.polygons])
    xf0 = _bend(math.radians(84), math.radians(60), 0.30, Vector((0, 0, 0)))
    lift = -min(xf0(v.co).z for v in t_me.vertices)
    t_xf = _bend(math.radians(84), math.radians(60), 0.30, Vector((0, 0, lift)))
    _apply(t_me, t_xf)
    neck = t_xf(Vector((0, 0.03, 0.25)))
    h_xf = _rigid(math.radians(-14), neck)  # the cowl tips back: the face looks 14 degrees up
    parts = [t_me, _apply(head.mesh(), h_xf)]
    for side in (1, -1):  # eye pits, low-poly: they sit deep in the cowl
        e = head.surface(head.recess_z, FRONT + side * 0.46) + Vector((0, -0.018, 0))
        parts.append(_apply(finish(ellipsoid(e, (0.027, 0.018, 0.031), u=8, v=6), role=EYE, subd=0), h_xf))

    def tube(pts, radii, sides, role=BODY, flat=(1.0, 1.0)):
        for p in pts:
            p.z = max(p.z, 0.004)
        parts.append(finish(sweep(pts, radii, sides=sides, flat=flat), role=role, subd=0))

    down = Vector((0, 0, -1))
    right, left, curl = CRAWL_POSES[pose]
    for side, wr in ((1, right), (-1, left)):
        sh = t_xf(Vector((side * 0.25, 0.03, 0.215)))
        el, wr = _ik(sh, wr, 0.31, 0.37, Vector((side * 0.8, 0.25, 1.0)))
        pts = [sh.lerp(el, t / 4) for t in range(5)] + [el.lerp(wr, t / 5) for t in range(1, 6)]
        radii = [0.05, 0.043, 0.037, 0.034, 0.034, 0.03, 0.028, 0.026, 0.024, 0.022]
        tube(pts, radii, 7)
        fwd = Vector((wr.x - el.x, wr.y - el.y, 0)).normalized()
        lat = fwd.cross(Vector((0, 0, 1)))
        parts.append(finish(ellipsoid(wr + fwd * 0.02 + Vector((0, 0, -0.012)), (0.042, 0.05, 0.018),
                                      rot=(0, 0, math.atan2(fwd.x, -fwd.y)), u=8, v=5), subd=0))
        for k in (-1, 0, 1):  # three long claws, raked into the floor
            p = wr + fwd * 0.04 + lat * 0.022 * k
            d = (fwd + lat * 0.28 * k + down * 0.15).normalized()
            fp, fr = [p.copy()], [0.011]
            for step in range(1, 6):
                d = (d + down * curl * (1.3 if side < 0 and k == 1 else 1.0)).normalized()
                p = p + d * (0.12 / 5)
                fp.append(p.copy())
                fr.append(0.011 - 0.0017 * step)
            tube(fp, fr, 4)

    for k, th in enumerate((FRONT + 0.5, FRONT - 1.1, FRONT + 1.9, -FRONT - 0.6)):  # torn strips
        p0 = t_xf(Vector(torso.point(0, 0.0, 0.205, th)) * 0.97)
        n = 6
        pts = [Vector((p0.x + 0.03 * math.sin(2.3 * i + k), p0.y + (0.05 + 0.012 * k) * i,
                       p0.z * (1 - i / (n - 1)) ** 2)) for i in range(n)]
        tube(pts, [0.024 * (1 - i / n) + 0.004 for i in range(n)], 4, flat=(1.0, 0.4))

    base = t_xf(Vector((0, 0.02, 0.03)))  # the flourish: the spine drags out of the torn waist
    for i in range(5):
        s = 1 - 0.1 * i
        c = Vector((0.022 * math.sin(1.4 * i), base.y + 0.062 * i, max(0.024 * s, base.z - 0.075 * i)))
        parts.append(finish(ellipsoid(c, (0.03 * s, 0.024 * s, 0.022 * s), u=6, v=4), role=ACCENT, subd=0))
        parts.append(finish(ellipsoid(c + Vector((0, 0.004, 0.012 * s)), (0.052 * s, 0.011, 0.01), u=4, v=3),
                            role=ACCENT, subd=0))

    lo = min(v.co.y for me in parts for v in me.vertices)
    hi = max(v.co.y for me in parts for v in me.vertices)
    for me in parts:  # origin at the middle of the footprint, nothing under the floor
        for v in me.vertices:
            v.co.y -= (lo + hi) / 2
            v.co.z = max(v.co.z, 0.003)
    CRAWL_HAND_Y[pose] = (right.y + left.y) / 2 - (lo + hi) / 2
    return parts


CRAWL_HAND_Y = {}  # filled by body_crawler: the planted hands' y in the exported mesh frame

BUILDERS = dict(hood=body_hood, blob=body_blob, skull=body_skull, tall=body_tall, squat=body_squat,
                spindly=body_spindly, crowned=body_crowned, horned=body_horned, crawler=body_crawler)


# ---------------------------------------------------------------------------- materials

def srgb_to_linear(c):
    return tuple(((x + 0.055) / 1.055) ** 2.4 if x > 0.04045 else x / 12.92 for x in c)


def principled(name, base, emission=(0, 0, 0), strength=0.0, alpha=1.0, rough=0.5, metallic=0.0, coat=0.0):
    mat = bpy.data.materials.new(name)
    try:
        mat.use_nodes = True
    except (AttributeError, TypeError):
        pass
    nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf is None:
        nt.nodes.clear()
        bsdf = nt.nodes.new('ShaderNodeBsdfPrincipled')
        out = nt.nodes.new('ShaderNodeOutputMaterial')
        nt.links.new(bsdf.outputs['BSDF'], out.inputs['Surface'])
    for key, val in (('Base Color', (*base, 1)), ('Emission Color', (*emission, 1)),
                     ('Emission Strength', strength), ('Alpha', alpha), ('Roughness', rough),
                     ('Metallic', metallic), ('Coat Weight', coat)):
        if key in bsdf.inputs:
            bsdf.inputs[key].default_value = val
    mat.diffuse_color = (*base, alpha)
    if alpha < 1.0:
        for attr, val in (('surface_render_method', 'DITHERED'), ('blend_method', 'HASHED')):
            try:
                setattr(mat, attr, val)
                break
            except (AttributeError, TypeError):
                continue
        try:
            mat.use_transparent_shadow = True
        except AttributeError:
            pass
    return mat


def ghost_colors(hue, emissive):
    import colorsys
    base = srgb_to_linear(colorsys.hsv_to_rgb(hue / 360.0, 0.55, 0.85))
    glow = srgb_to_linear(colorsys.hsv_to_rgb(hue / 360.0, 0.7, 1.0))
    eye = srgb_to_linear(colorsys.hsv_to_rgb(hue / 360.0, 0.25, 1.0))
    return base, glow, eye


def template_materials(body):
    base, glow, eye = ghost_colors(200, 0.5)
    accent = (principled(f'{body}_Accent', srgb_to_linear((0.95, 0.72, 0.25)), rough=0.25, metallic=1.0)
              if body == 'crowned' else
              principled(f'{body}_Accent', srgb_to_linear((0.86, 0.8, 0.66)), rough=0.6, coat=0.2)  # bone
              if body == 'crawler' else
              principled(f'{body}_Accent', srgb_to_linear((0.16, 0.12, 0.11)), rough=0.35, coat=0.6))
    return [principled(f'{body}_Body', base, glow, 0.8, alpha=0.8, rough=0.45, coat=0.3),
            principled(f'{body}_Eye', eye, eye, 8.0, rough=0.2),
            principled(f'{body}_Void', (0.004, 0.003, 0.005), rough=1.0),
            accent]


def build_all():
    """Build the 9 template meshes. Returns {body: mesh}."""
    out = {}
    for body in BODIES:
        out[body] = merge(f'ghost_{body}', BUILDERS[body](), template_materials(body))
    return out


# ---------------------------------------------------------------------------- the studio

def studio(scene, coords, az_deg=25.0, el_deg=55.0, lens=85.0, res=(3000, 3000), samples=64):
    """Dark studio: floor, near-black world, two soft area lights plus a rim, camera fit to coords."""
    for engine in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT'):
        try:
            scene.render.engine = engine
            break
        except TypeError:
            continue
    scene.render.resolution_x, scene.render.resolution_y = res
    scene.render.resolution_percentage = 100
    try:
        scene.eevee.taa_render_samples = samples
    except AttributeError:
        pass
    try:
        scene.view_settings.look = 'AgX - Medium High Contrast'
    except TypeError:
        pass

    lo = Vector((min(c[0] for c in coords), min(c[1] for c in coords), min(c[2] for c in coords)))
    hi = Vector((max(c[0] for c in coords), max(c[1] for c in coords), max(c[2] for c in coords)))
    mid = (lo + hi) / 2
    R = max((hi - lo).length / 2, 1.0)

    world = bpy.data.worlds.new('Studio')
    scene.world = world
    world.color = (0.004, 0.004, 0.006)
    try:
        world.use_nodes = True
    except (AttributeError, TypeError):
        pass
    if world.node_tree:
        bg = next((n for n in world.node_tree.nodes if n.type == 'BACKGROUND'), None)
        if bg:
            bg.inputs['Color'].default_value = (0.004, 0.004, 0.006, 1)

    floor_me = bpy.data.meshes.new('Floor')
    s = R * 20
    floor_me.from_pydata([(-s, -s, 0), (s, -s, 0), (s, s, 0), (-s, s, 0)], [], [(0, 1, 2, 3)])
    floor_me.materials.append(principled('Floor', (0.035, 0.033, 0.04), rough=0.65))
    floor = bpy.data.objects.new('Floor', floor_me)
    scene.collection.objects.link(floor)

    def light(name, offset, size, energy, color=(1, 1, 1)):
        ld = bpy.data.lights.new(name, 'AREA')
        ld.shape = 'DISK'
        ld.size = size * R
        ld.energy = energy * R * R
        ld.color = color
        ob = bpy.data.objects.new(name, ld)
        ob.location = mid + Vector(offset) * R
        ob.rotation_euler = (mid - ob.location).to_track_quat('-Z', 'Y').to_euler()
        scene.collection.objects.link(ob)

    light('Key', (0.9, -1.1, 1.3), 0.7, 18.0, (1.0, 0.95, 0.9))
    light('Fill', (-1.3, -0.7, 0.5), 0.9, 10.0, (0.8, 0.85, 1.0))
    light('Rim', (-0.3, 1.4, 0.7), 0.5, 40.0, (0.75, 0.9, 1.0))

    cam_d = bpy.data.cameras.new('Camera')
    cam_d.lens = lens
    cam_d.clip_end = R * 50
    cam_d.dof.use_dof = False
    cam = bpy.data.objects.new('Camera', cam_d)
    scene.collection.objects.link(cam)
    scene.camera = cam
    az, el = math.radians(az_deg), math.radians(el_deg)
    view = -Vector((-math.sin(az) * math.cos(el), -math.cos(az) * math.cos(el), math.sin(el)))
    cam.rotation_euler = view.to_track_quat('-Z', 'Y').to_euler()
    dg = bpy.context.evaluated_depsgraph_get()
    flat = [v for c in coords for v in c]
    loc, _ = cam.camera_fit_coords(dg, flat)
    cam.location = loc - view * (loc - mid).length * 0.05  # a 5% margin
    return cam
