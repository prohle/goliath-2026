# Craft v2 (brief 21, design/creature-craft-study.md section 8): three bestiary creatures rebuilt
# with the lessons of the CC0 Ultimate Animated Character Pack study, on top of the brief-20 Sculpt
# buffer in craft.py. Nothing from the reference is reused; only the principles:
#   1. Loops where the eye goes. The head is lathed round the face axis, so its rings crowd the face;
#      every eye gets a lid ring, a heavy-lid hood and a bag; the hands get three phalanges per finger.
#      Limbs get few rings with a landmark (knee cap, elbow point, ankle) instead of many even rings.
#   2. Value structure, not flat colour. Every tone lives in the vertex colour layer (COLOR_0 on Quest):
#      a mid tone per material, a cavity pass that darkens concave vertices toward half value and lifts
#      convex ones (the reference's painted cavity tone), then ray-cast occlusion in the creases.
#   3. Gore is a cross-section, not red paint. Every cut is concentric loops with relief: a rolled skin
#      lip, a dark sub-dermal ring, a fat ring, recessed muscle and a bone standing proud with marrow -
#      the zombie's flesh-ring-round-a-bone-core idea, done in geometry. Blood runs along the surface
#      (BVH-projected rivulets) and ends in a drop; water drips and puddles the same way.
#   4. A few chunky secondary shapes carry the silhouette (crown, plume plates, beard plates, cuffs).
#   tools/blender.sh blender/craft_v2.py -- --id 1 [--quick] [--no-before]
import math
import os
import random
import shutil
import sys
import time
import traceback
from collections import Counter
from contextlib import contextmanager

import bmesh
import bpy
from mathutils import Matrix, Vector, bvhtree, kdtree
from mathutils import noise as mnoise

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_creatures as bc  # noqa: E402
import craft  # noqa: E402
import ghost_bodies as gb  # noqa: E402
import render_drowned as rd  # noqa: E402
from craft import TAU, X, Y, Z, Sculpt, gauss, lin, mix, mul, perp, smooth  # noqa: E402

BUDGET = 19500  # brief 21: under 20k triangles each, exported without decimation


def clamp(c):
    return tuple(max(0.0, min(1.0, x)) for x in c)


def n3(p, k=1.0):
    return mnoise.noise(Vector(p) * k)


# ---------------------------------------------------------------------------- the kit

@contextmanager
def placed(s, M):
    """Build in a local frame, then move everything built inside the block by the 4x4 matrix M."""
    s.bm.verts.ensure_lookup_table()
    n0 = len(s.bm.verts)
    yield
    s.bm.verts.ensure_lookup_table()
    vs = [s.bm.verts[i] for i in range(n0, len(s.bm.verts))]
    bmesh.ops.transform(s.bm, matrix=M, verts=vs)


def orient(s, faces, direction):
    """Open sheets (stump discs, puddles) get their normals pointed the way they face."""
    if not faces:
        return
    acc = sum((f.normal for f in faces), Vector())
    if acc.dot(direction) < 0:
        bmesh.ops.reverse_faces(s.bm, faces=faces)


def chain(joints, per=5, smooth_passes=2):
    pts = []
    for i in range(len(joints) - 1):
        for k in range(per):
            pts.append(joints[i].lerp(joints[i + 1], k / per))
    pts.append(joints[-1].copy())
    for _ in range(smooth_passes):
        pts = [pts[0]] + [(pts[i - 1] + pts[i] * 2 + pts[i + 1]) / 4 for i in range(1, len(pts) - 1)] + [pts[-1]]
    return pts


def tube(s, pts, rad, mat, col, region, out=None, sides=10, caps=(True, True), hem0=None, hem1=None):
    """A tube whose radius depends on position and angle: rad(t, a) -> r or (w, d), a = 0 along
    `out`. hem0/hem1(a) push the end rings along the tube (ragged hems, slanted cuts)."""
    n = len(pts)
    tans = [(pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized() for i in range(n)]
    N = perp(out if out is not None else (Z if abs(tans[0].z) < 0.9 else X), tans[0])
    rings, cols, rmin = [], [], []
    for i, p in enumerate(pts):
        T = tans[i]
        if i:
            N = perp(tans[i - 1].rotation_difference(T) @ N, T)
        B = T.cross(N)
        t = i / (n - 1)
        ring, cr, rm = [], [], 9.0
        for j in range(sides):
            a = TAU * j / sides
            r = rad(t, a)
            w, d = r if isinstance(r, tuple) else (r, r)
            rm = min(rm, w, d)
            q = p + N * (math.cos(a) * d) + B * (math.sin(a) * w)
            if i == 0 and hem0:
                q = q + T * hem0(a)
            if i == n - 1 and hem1:
                q = q + T * hem1(a)
            ring.append(q)
            cr.append(clamp(col(t, a, q, N * math.cos(a) + B * math.sin(a)) if callable(col) else col))
        rings.append(ring)
        cols.append(cr)
        rmin.append(rm)
    cap0 = (pts[0] - tans[0] * rmin[0] * 0.5, cols[0][0]) if caps[0] else None
    cap1 = (pts[-1] + tans[-1] * rmin[-1] * 0.5, cols[-1][0]) if caps[1] else None
    return s.surface(rings, cols, mat, region, cap0=cap0, cap1=cap1)


def loop_tube(s, loop, r, mat, col, region, sides=5, up=Z):
    """A closed tube round a loop of points (rims, belts, lips of a wound). col(i/n, a) -> rgb."""
    n = len(loop)
    c = sum(loop, Vector()) / n
    rings, cols = [], []
    for i, p in enumerate(loop):
        T = (loop[(i + 1) % n] - loop[i - 1]).normalized()
        out = perp(p - c, T)
        B = T.cross(out)
        rr = r(i / n) if callable(r) else r
        ring, cr = [], []
        for j in range(sides):
            a = TAU * j / sides
            ring.append(p + out * (math.cos(a) * rr) + B * (math.sin(a) * rr))
            cr.append(clamp(col(i / n, a) if callable(col) else col))
        rings.append(ring)
        cols.append(cr)
    return s.surface(rings, cols, mat, region, closed_v=True)


def lathe_ring(c, ax, ay, rx, ry, n, jag=None):
    return [c + ax * (math.cos(TAU * k / n) * rx * (jag(k) if jag else 1)) + ay * (math.sin(TAU * k / n) * ry * (jag(k) if jag else 1))
            for k in range(n)]


def frame_of(axis):
    ax = axis.normalized()
    u = perp(X if abs(ax.x) < 0.9 else Y, ax)
    return ax, u, ax.cross(u)


# ---------------------------------------------------------------------------- the gore vocabulary

class Gore:
    def __init__(self, s, pal, seed):
        self.s, self.p = s, pal
        self.rng = random.Random(seed)

    def stump(self, c, axis, r, region, skin, bone_r=0.32, bone_out=0.55, rag=0.18, segs=16, marrow=True,
              bone_len=0.6, drips=2, cord=False):
        """A cut limb or neck: concentric loops from the skin lip in to the bone, each its own value and
        its own height - skin rolled up over the edge, fat proud, muscle sunk, bone standing out."""
        s, P = self.s, self.p
        ax, u, v = frame_of(axis)
        jag0 = [1 + rag * (self.rng.random() - 0.5) * 2 for _ in range(segs)]
        jag = [(jag0[k - 1] + 2 * jag0[k] + jag0[(k + 1) % segs]) / 4 for k in range(segs)]
        layers = ((1.04, -0.10, mul(skin, 0.55)), (1.0, 0.04, mul(skin, 0.9)), (0.93, 0.07, P['raw_lo']),
                  (0.86, 0.04, P['fat']), (0.78, 0.0, mix(P['fat'], P['raw'], 0.5)), (0.7, -0.02, P['raw_hi']),
                  (0.56, -0.07, P['raw']), (0.44, -0.1, P['raw_lo']), (bone_r * 1.1, -0.08, mul(P['raw_lo'], 0.6)))
        rings, cols = [], []
        for f, h, col in layers:
            ring, cr = [], []
            for k in range(segs):
                a = TAU * k / segs
                jj = jag[k] ** (1.0 if f > 0.6 else 0.3)
                ring.append(c + (u * math.cos(a) + v * math.sin(a)) * (r * f * jj) + ax * (h * r))
                cr.append(clamp(mul(col, 0.9 + 0.2 * self.rng.random())))
            rings.append(ring)
            cols.append(cr)
        _vs, faces = s.surface(rings, cols, 'flesh', region, recalc=False)
        orient(s, faces, ax)
        # the bone: a shaft standing proud of the cut, its end a pale ring round dark marrow
        b0, b1 = c - ax * (r * bone_len), c + ax * (r * bone_out)
        jb = [1 + 0.12 * math.sin(3 * k + self.rng.random()) for k in range(8)]
        tube(s, [b0, b0.lerp(b1, 0.6), b1], lambda t, a: r * bone_r * (1 + 0.15 * t) * jb[int(a / TAU * 8) % 8], 'bone',
             lambda t, a, q, n: mix(mul(P['bone'], 0.7), P['bone'], 0.5 + 0.5 * t), region, sides=8, caps=(True, False),
             hem1=lambda a: r * 0.12 * math.sin(2 * a + 1.3))
        if marrow:
            mr = [b1 + ax * (r * 0.07 * math.sin(2 * TAU * k / 8 + 1.3)) + (u * math.cos(TAU * k / 8) + v * math.sin(TAU * k / 8)) * (r * bone_r * 1.12)
                  for k in range(8)]
            inner = [b1 - ax * (r * 0.06) + (q - b1) * 0.55 for q in mr]
            _vs, f2 = s.surface([mr, inner], [[P['bone']] * 8, [P['marrow']] * 8], 'bone', region,
                                cap1=(b1 - ax * (r * 0.12), mul(P['marrow'], 0.4)), recalc=False)
            orient(s, f2, ax)
        if cord:  # the spinal cord: a pale pink core in the bone
            s.ellipsoid(b1 + ax * (r * 0.02), (r * 0.09, r * 0.09, r * 0.05), 'flesh', P['cord'], region, u=8, v=4)
        for k in range(drips):  # blood leaving the lip, falling, ending in a drop
            a = self.rng.uniform(0, TAU)
            lip = c + (u * math.cos(a) + v * math.sin(a)) * (r * 1.02)
            L = r * self.rng.uniform(0.6, 1.6)
            s.strand([lip, lip - Z * (L * 0.5) + (lip - c) * 0.05, lip - Z * L], r * 0.07, r * 0.035, 'blood', P['blood'],
                     region, sides=5, bulb=r * 0.06)
        return faces

    def split(self, c, n, along, L, W, region, skin, globs=5):
        """Skin split along a swollen limb: puffy lips round a lens, a dark gap, fat bulging out."""
        s, P = self.s, self.p
        n = n.normalized()
        along = perp(along, n)
        side = n.cross(along)
        m = 18
        loop = []
        for k in range(m):
            t = TAU * k / m
            loop.append(c + along * (L / 2 * math.cos(t)) + side * (W / 2 * math.sin(t) * abs(math.sin(t)) ** 0.25) + n * (W * 0.05))
        loop_tube(s, loop, lambda q: W * (0.16 + 0.06 * math.sin(q * TAU * 3)), 'flesh',
                  lambda q, a: mix(mul(skin, 1.05), P['raw_lo'], smooth((-math.cos(a) + 0.2) / 0.6)), region, sides=6)
        R = Matrix((along, side, n)).transposed()
        s.ellipsoid(c - n * (W * 0.12), (L * 0.46, W * 0.42, W * 0.25), 'flesh', mul(P['raw_lo'], 0.5), region, rot=R, u=12, v=6)
        for k in range(globs):
            t = -0.38 + 0.76 * k / max(1, globs - 1) + self.rng.uniform(-0.04, 0.04)
            g = c + along * (L * t) + n * (W * (0.1 + 0.12 * self.rng.random()))
            rr = W * (0.26 + 0.1 * self.rng.random()) * (1 - 0.5 * abs(t) / 0.5)
            s.ellipsoid(g, (rr * 1.3, rr, rr * 0.9), 'fat', lambda d: mix(mul(P['fat'], 0.75), P['fat_hi'], 0.4 + 0.6 * max(0, d.z)),
                        region, rot=R, u=8, v=5)

    def rivulet(self, bvh, start, length, w, region, col, mat='blood', steps=9, drop=True, wander=0.25):
        """Liquid that runs down the surface it starts on (BVH-projected), thinning, ending in a drop."""
        s = self.s
        pts, outs = [], []
        p = start.copy()
        step = length / (steps - 1)
        sway = self.rng.uniform(-1, 1)
        for k in range(steps):
            hit = bvh.find_nearest(p)
            if hit[0] is None:
                break
            loc, nrm = hit[0], hit[1]
            pts.append(loc + nrm * (w * 0.35))
            outs.append(nrm)
            sway = 0.7 * sway + 0.3 * self.rng.uniform(-1, 1)
            p = loc + nrm * 0.0005 - Z * step + perp(X, nrm) * (step * wander * sway)
        if len(pts) < 3:
            return
        n = len(pts)
        wd = [(w * (1 - 0.45 * k / (n - 1)) * ((1 + 0.6 * gauss((k - n + 1.3) / 0.9)) if drop else 1.0), w * 0.4) for k in range(n)]
        s.sweep(pts, wd, mat, col, region, out=outs, sides=5, back=0.2)

    def drip(self, p, L, r, region, col, mat='blood'):
        self.s.strand([p, p - Z * (L * 0.5), p - Z * L], r, r * 0.45, mat, col, region, sides=5, bulb=r * 0.9)

    def puddle(self, c, r, region, col, mat='blood', segs=20):
        s = self.s
        jag = [1 + 0.3 * math.sin(3 * k * TAU / segs + 0.7) + 0.15 * self.rng.random() for k in range(segs)]
        rings, cols = [], []
        for f, h in ((1.0, 0.0006), (0.6, 0.0016)):
            rings.append([c + Vector((math.cos(TAU * k / segs) * r * f * jag[k], math.sin(TAU * k / segs) * r * f * jag[k] * 0.8, h))
                          for k in range(segs)])
            cols.append([col] * segs)
        _vs, faces = s.surface(rings, cols, mat, 'fluid', cap1=(c + Vector((0, 0, 0.0022)), col), recalc=False)
        orient(s, faces, Z)


# ---------------------------------------------------------------------------- the head

class Head:
    """A head in its own frame (centre at the origin, face -Y, his left +X), lathed round the face
    axis: ring k sits at polar angle pi * (k/N)^1.35 from the nose, so the loops crowd the eyes, nose
    and mouth and thin out over the back of the skull - the edge flow the reference spends its
    head vertices on. Shape keys: brow, socket, cheek, jaw (taper), jowl, chin, crown."""

    def __init__(self, s, a, b, h, **shape):
        self.s, self.a, self.b, self.h = s, a, b, h
        self.sh = dict(brow=0.1, socket=0.17, cheek=0.07, jaw=0.3, jowl=0.0, chin=0.0, crown=0.0)
        self.sh.update(shape)

    def point(self, d):
        x, y, z = d
        a, b, h, sh = self.a, self.b, self.h, self.sh
        Xx, Yy, Zz = x * a, y * b, z * h
        if z < 0:
            Xx *= 1 - sh['jaw'] * (-z) ** 1.3
            if y < 0:
                Yy *= 1 - 0.1 * (-z)
        if y > 0:
            Yy *= 1.08
        else:
            Yy *= 0.9
            Yy -= sh['brow'] * b * gauss((z - 0.33) / 0.1) * gauss(x / 0.6)
            for sg in (1, -1):
                Yy += sh['socket'] * b * gauss((x - sg * 0.37) / 0.16) * gauss((z - 0.12) / 0.13)
            Yy -= sh['chin'] * b * gauss((z + 0.85) / 0.15) * gauss(x / 0.35)
        Xx *= 1 + sh['cheek'] * gauss((z + 0.02) / 0.15) * gauss((y + 0.55) / 0.35)
        if sh['jowl']:
            Xx *= 1 + sh['jowl'] * gauss((z + 0.5) / 0.3) * gauss((y + 0.35) / 0.5)
            Yy *= 1 + 0.4 * sh['jowl'] * gauss((z + 0.6) / 0.25) * (1 if y < 0 else 0)
        if sh['crown'] and z > 0:
            Zz *= 1 + sh['crown'] * z
        return Vector((Xx, Yy, Zz))

    def normal(self, d):
        return Vector((d.x / self.a, d.y / self.b, d.z / self.h)).normalized()

    def HP(self, x, z, off=0.0):
        y = -math.sqrt(max(0.02, 1 - x * x - z * z))
        d = Vector((x, y, z)).normalized()
        n = self.normal(d)
        return self.point(d) + n * off, n

    def skull(self, tint, N=18, segs=28, region='head'):
        rings, cols = [], []
        for k in range(1, N):
            ph = math.pi * (k / N) ** 1.35
            ring, cr = [], []
            for j in range(segs):
                th = TAU * j / segs
                d = Vector((math.sin(ph) * math.cos(th), -math.cos(ph), math.sin(ph) * math.sin(th)))
                ring.append(self.point(d))
                cr.append(clamp(tint(d)))
            rings.append(ring)
            cols.append(cr)
        f, bk = Vector((0, -1, 0)), Vector((0, 1, 0))
        return self.s.surface(rings, cols, 'skin', region, cap0=(self.point(f), clamp(tint(f))), cap1=(self.point(bk), clamp(tint(bk))))

    def eye(self, sg, white, iris, look=None, r=None, lid=1.0, hood=0.5, bag=None, lash=None, milky=0.0, blood=0.3,
            socket_only=False, skin=(1, 1, 1)):
        """Eyeball, iris and pupil, then the loops round it: a lid ring (its inner edge the dark lash
        line), a hood over the top of the ball (hood 0..1 = how far down it comes) and a bag below."""
        s = self.s
        r = r or 0.24 * self.a
        ec, en = self.HP(sg * 0.37, 0.12, -r * 0.22)
        ax, ay = perp(X, en), perp(Z, en)
        lash = lash or mul(skin, 0.35)
        if not socket_only:
            fwd = (look or Vector((sg * 0.1, -1, -0.05))).normalized()
            R = fwd.to_track_quat('Z', 'Y').to_matrix()

            def eye_col(d):
                ang = math.degrees(math.acos(max(-1, min(1, d.z))))
                vein = 0.5 + 0.5 * math.sin(9 * math.atan2(d.y, d.x) + 3 * d.z)
                red = smooth((ang - 50) / 30) * blood + smooth((ang - 35) / 40) * vein ** 6 * blood
                return mix(white, (0.35, 0.03, 0.03), red)
            s.ellipsoid(ec, (r, r, r), 'eye', eye_col, 'head', rot=R, u=14, v=9)
            ic = mix(iris, white, milky)
            s.ellipsoid(ec + fwd * (r * 0.9), (r * 0.52, r * 0.52, r * 0.16), 'iris', ic, 'head', rot=R, u=12, v=4)
            s.ellipsoid(ec + fwd * (r * 1.02), (r * 0.22, r * 0.22, r * 0.08), 'iris', mix((0.01, 0.01, 0.012), white, milky * 0.8),
                        'head', rot=R, u=8, v=4)
        s.torus(ec + en * (r * 0.3), ax, ay, r * 1.12, r * 0.86 * lid, r * 0.3, r * 0.28, 'skin',
                lambda a, b: lash if math.cos(b) < -0.35 else mul(skin, 0.9 + 0.1 * math.sin(b)), 'head', segs=20, sides=6)
        Rl = Matrix((ax, ay, en)).transposed()
        if hood > 0:
            s.ellipsoid(ec + ay * (r * (1.05 - 0.6 * hood)) + en * (r * 0.32), (r * 1.22, r * 0.62, r * 0.78), 'skin', skin, 'head',
                        rot=Rl, u=12, v=6)
        if bag is not None:
            s.ellipsoid(ec - ay * (r * 1.02) + en * (r * 0.12), (r * 1.15, r * 0.5, r * 0.5), 'skin', bag, 'head', rot=Rl, u=10, v=5)
        return ec, en, r

    def nose(self, skin, w=1.0, l=1.0, bend=0.0, nostril=(0.02, 0.01, 0.01)):
        s, HP = self.s, self.HP
        a = self.a
        tip = HP(bend * 0.08, -0.14, a * 0.26 * l)[0]
        s.sweep([HP(0, 0.22, a * 0.02)[0], HP(bend * 0.05, 0.04, a * 0.12 * l)[0], tip], [(a * 0.08 * w, a * 0.07), (a * 0.1 * w, a * 0.09),
                (a * 0.12 * w, a * 0.1)], 'skin', skin, 'head', out=-Y, sides=7)
        for sg in (1, -1):
            s.ellipsoid(HP(sg * 0.13 * w + bend * 0.05, -0.2, a * 0.14 * l)[0], (a * 0.09 * w, a * 0.08, a * 0.07), 'skin', skin, 'head', u=8, v=5)
            s.ellipsoid(HP(sg * 0.07 * w + bend * 0.06, -0.25, a * 0.17 * l)[0] + Vector((0, 0, -a * 0.03)),
                        (a * 0.045, a * 0.04, a * 0.03), 'skin', nostril, 'head', u=6, v=4)
        return tip

    def mouth(self, lip, w=0.32, open_=0.1, inside=(0.02, 0.004, 0.006), teeth=None, z=-0.47, sag=0.0):
        s = self.s
        mc, mn = self.HP(0, z, 0.0)
        ax, ay = perp(X, mn), perp(Z, mn)
        a, h = self.a, self.h
        s.torus(mc - ay * (sag * h), ax, ay, w * a, (0.09 + open_) * h, 0.07 * a, 0.06 * a, 'skin',
                lambda q, b: mul(lip, 0.45) if math.cos(b) < -0.3 else mul(lip, 0.85 + 0.25 * max(0, math.sin(b))), 'head', segs=20, sides=6)
        R = Matrix((ax, ay, mn)).transposed()
        s.ellipsoid(mc - mn * (0.1 * a) - ay * (sag * h), (w * a * 0.92, (0.07 + open_) * h, 0.12 * a), 'flesh', inside, 'head', rot=R, u=12, v=6)
        if teeth:
            col, n_, gaps = teeth
            for k in range(n_):
                if k in gaps:
                    continue
                p = -0.7 + 1.4 * k / max(1, n_ - 1)
                pos = mc + ax * (math.sin(p) * w * a * 0.78) - mn * (0.03 * a + 0.05 * a * (1 - math.cos(p))) + ay * ((0.04 + open_ * 0.45) * h)
                s.ellipsoid(pos, (0.045 * a, 0.03 * a, 0.06 * a), 'bone', mul(col, 0.85 + 0.3 * random.Random(k).random()), 'head', u=5, v=3)
        return mc, mn

    def ears(self, skin, k=1.0):
        s = self.s
        for sg in (1, -1):
            c = self.point(Vector((sg, 0.1, 0.02)).normalized()) + X * (sg * self.a * 0.06)
            ey, ez = Vector((0, 1, 0.15)).normalized(), Z
            helix = [c + ey * (math.cos(t) * self.a * 0.2 * k) + ez * (math.sin(t) * self.h * 0.3 * k) + X * (sg * self.a * 0.08 * math.sin(t * 0.5 + 0.8))
                     for t in [(-0.45 + 1.7 * q / 8) * math.pi for q in range(9)]]
            s.sweep(helix, [(self.a * 0.06 * k, self.a * 0.04 * k)] * 9, 'skin', skin, 'head', out=X * sg, sides=5)
            s.ellipsoid(c - X * (sg * self.a * 0.03), (self.a * 0.05, self.a * 0.15 * k, self.h * 0.2 * k), 'skin', mul(skin, 0.7), 'head', u=8, v=5)


# ---------------------------------------------------------------------------- hands and feet

def hand(s, W, F, palm, thumb, curl, k=1.0, fat=1.0, tint=(1, 1, 1), nail=(0.8, 0.75, 0.6), tip=None, missing=(),
         stump=None, mat='skin', thumb_dir=(0.6, 0.6, 0.3)):
    """Palm, knuckles, four fingers of three phalanges and a thumb (the brief-20 hand, now skinned):
    the densest part of the body after the face, as in the reference (Fist bones hold 23 % of its
    vertices). missing = finger indices (0 = index); stump(c, axis, r) caps the cut."""
    dors = -palm
    s.sweep([W + F * (0.004 * k), W + F * (0.026 * k), W + F * (0.05 * k)],
            [(0.016 * k, 0.0075 * k * fat), (0.021 * k, 0.009 * k * fat), (0.02 * k, 0.008 * k * fat)], mat, tint, 'hands', out=palm, sides=10)
    s.ellipsoid(W + F * (0.018 * k) + thumb * (0.012 * k) + palm * (0.006 * k), (0.009 * k * fat, 0.006 * k * fat, 0.013 * k), mat, tint,
                'hands', rot=Matrix((thumb, palm, F)).transposed(), u=8, v=6)
    tips = []
    for i, (off, scale) in enumerate(((1.5, 0.95), (0.5, 1.0), (-0.5, 0.95), (-1.5, 0.8))):
        K = W + F * (0.052 * k) + thumb * (off * 0.0098 * k)
        s.ellipsoid(K + dors * (0.004 * k), (0.0048 * k * fat, 0.0045 * k, 0.0042 * k), mat, tint, 'hands', u=6, v=4)
        d = Matrix.Rotation(0.06 * off, 3, palm) @ F
        bend = 1 if (Matrix.Rotation(0.3, 3, thumb) @ F).dot(palm) > 0 else -1
        if i in missing:
            q = K + d * (0.008 * k * scale)
            s.sweep([K, q], [(0.0058 * k * fat * scale,) * 2] * 2, mat, tint, 'hands', out=dors, sides=8, caps=(True, False))
            if stump:
                stump(q, d, 0.0058 * k * fat * scale)
            tips.append(q)
            continue
        pts, p = [K], K
        for L, c in zip((0.024, 0.016, 0.012), curl):
            d = (Matrix.Rotation(bend * c * (1 + 0.1 * i), 3, thumb) @ d).normalized()
            q = p + d * (L * scale * k)
            pts += [p.lerp(q, 0.5), q]
            p = q
        radii = [0.0058, 0.0056, 0.0053, 0.005, 0.0047, 0.0043, 0.0036]
        tc = tip or tint
        s.sweep(pts, [(r * scale * k * fat, r * scale * k * fat * 0.92) for r in radii], mat,
                lambda t, a, n: mix(tint, tc, smooth((t - 0.6) / 0.3)), 'hands', out=dors, sides=7)
        r = 0.0036 * scale * k * fat
        side = d.cross(dors).normalized()
        s.ellipsoid(p + dors * (r * 0.55) - d * (r * 0.6), (r * 0.8, r * 1.1, r * 0.3), 'bone', nail, 'hands',
                    rot=Matrix((side, d, perp(dors, d))).transposed(), u=6, v=3)
        tips.append(p)
    tb = W + F * (0.012 * k) + thumb * (0.018 * k) + palm * (0.004 * k)
    d, p, pts = (F * thumb_dir[0] + thumb * thumb_dir[1] + palm * thumb_dir[2]).normalized(), tb, [tb]
    for L in (0.02, 0.017, 0.013):
        d = (d + palm * 0.25).normalized()
        q = p + d * (L * k)
        pts += [p.lerp(q, 0.5), q]
        p = q
    s.sweep(pts, [(r * k * fat, r * k * fat * 0.9) for r in (0.0075, 0.007, 0.0066, 0.006, 0.0055, 0.0048, 0.004)], mat,
            lambda t, a, n: mix(tint, tip or tint, smooth((t - 0.6) / 0.3)), 'hands', out=-palm, sides=7)
    tips.append(p)
    return tips


def bare_foot(s, A, sg, k=1.0, fat=1.0, tint=(1, 1, 1), nail=(0.7, 0.65, 0.5), fwd=None):
    fwd = (fwd or -Y).normalized()
    side = Z.cross(fwd).normalized()
    heel = A - fwd * (0.022 * k) + Z * (0.02 * k - A.z)
    ball = A + fwd * (0.07 * k) + side * (sg * -0.003 * k) + Z * (0.012 * k - A.z)
    s.sweep([heel, A + fwd * (0.015 * k) + Z * (0.026 * k - A.z), ball], [(0.018 * k * fat, 0.016 * k * fat), (0.023 * k * fat, 0.017 * k * fat),
            (0.026 * k * fat, 0.01 * k * fat)], 'skin', tint, 'feet', out=Z, sides=9)
    s.ellipsoid(A + side * (sg * 0.017 * k), (0.007 * k,) * 3, 'skin', tint, 'feet', u=6, v=4)  # ankle bone landmark
    for q in range(5):
        o = q - 2
        t0 = ball + side * (sg * o * -0.0088 * k) + fwd * (0.004 * k)
        L = (0.026, 0.021, 0.019, 0.017, 0.014)[q] * k
        r = (0.0066, 0.005, 0.0046, 0.0043, 0.004)[q] * k * fat
        s.sweep([t0, t0 + fwd * (L * 0.5) - Z * 0.002, t0 + fwd * L - Z * (0.005 * k)], [(r, r * 0.8), (r * 0.9, r * 0.75), (r * 0.75, r * 0.6)],
                'skin', tint, 'feet', out=Z, sides=6)
        s.ellipsoid(t0 + fwd * (L * 0.92) + Z * (r * 0.35), (r * 0.65, r * 0.7, r * 0.22), 'bone', nail, 'feet', u=5, v=3)


# ---------------------------------------------------------------------------- colour passes

def verts_of(s, mats):
    idx = {s.mats.index(m) for m in mats if m in s.mats}
    out = set()
    for f in s.bm.faces:
        if f.material_index in idx:
            out.update(f.verts)
    return out


def tone(s, mats, fn):
    """Recolour every vertex of the named materials: fn(co, normal, rgb) -> rgb. The skin pass: parts
    are built with a tint (1 = the skin itself, < 1 for lips, bags, landmarks) and the creature's skin
    function supplies the colour and its mottling in world space."""
    s.bm.normal_update()
    L = s.col
    for v in verts_of(s, mats):
        c = v[L]
        v[L] = (*clamp(fn(v.co, v.normal, (c[0], c[1], c[2]))), 1.0)


def stain(s, points, radius, col, mats, strength=0.9):
    """Soak a colour into the surface round each point (blood round an arrow, grime round a cut)."""
    if not points:
        return
    kd = kdtree.KDTree(len(points))
    for i, p in enumerate(points):
        kd.insert(p, i)
    kd.balance()
    L = s.col
    for v in verts_of(s, mats):
        _co, _i, d = kd.find(v.co)
        if d is None or d > radius:
            continue
        k = strength * (1 - smooth(d / radius)) * (0.75 + 0.25 * n3(v.co, 900))
        c = v[L]
        v[L] = (*clamp(mix((c[0], c[1], c[2]), col, k)), 1.0)


def cavity(s, skip=('iris', 'water', 'blood'), dark=0.5, lift=0.22):
    """The reference's painted cavity, measured from the mesh: a vertex whose neighbours stand in
    front of it (concave) darkens toward half value, one whose neighbours fall away (a ridge, a
    knuckle, a bone landmark) lifts. Smoothed once so it reads as a tone, not facet noise."""
    bm = s.bm
    bm.normal_update()
    skipv = verts_of(s, skip)
    k = {}
    for v in bm.verts:
        if not v.link_edges or v in skipv:
            continue
        acc = 0.0
        for e in v.link_edges:
            d = e.other_vert(v).co - v.co
            L = d.length
            if L > 1e-7:
                acc += d.dot(v.normal) / L
        k[v] = acc / len(v.link_edges)
    L = s.col
    for v, kv in k.items():
        nb = [k.get(e.other_vert(v), kv) for e in v.link_edges]
        kk = 0.5 * kv + 0.5 * sum(nb) / len(nb)
        f = 1 - dark * smooth(kk / 0.12) if kk > 0 else 1 + lift * smooth(-kk / 0.12)
        c = v[L]
        v[L] = (*clamp((c[0] * f, c[1] * f, c[2] * f)), 1.0)


# ---------------------------------------------------------------------------- materials

MATS = dict(
    skin=dict(rough=0.55, coat=0.1, sss=0.15, bump=(700, 0.2)),
    flesh=dict(rough=0.22, coat=0.85, sss=0.1, bump=(400, 0.15)),
    fat=dict(rough=0.2, coat=0.9, sss=0.35),
    bone=dict(rough=0.45, coat=0.2, bump=(500, 0.15)),
    eye=dict(rough=0.3, coat=0.6),
    iris=dict(rough=0.3, coat=0.6),
    cloth=dict(rough=0.92, bump=(1500, 0.3)),
    leather=dict(rough=0.55, coat=0.15, bump=(900, 0.15)),
    metal=dict(rough=0.34, metal=0.7, bump=(1200, 0.05)),
    gold=dict(rough=0.3, metal=0.85),
    wood=dict(rough=0.8, bump=(600, 0.25)),
    blood=dict(rough=0.06, coat=1.0),
    water=dict(rough=0.02, coat=1.0, alpha=0.45),
    hair=dict(rough=0.5, coat=0.3, bump=(300, 0.2)),
    shell=dict(rough=0.3, coat=0.6, bump=(800, 0.2)),
)


def material(name, over, export):
    o = dict(MATS[name])
    o.update(over.get(name, {}))
    m = gb.principled(('EX_' if export else 'V2_') + name, (1, 1, 1), rough=o.get('rough', 0.5), metallic=o.get('metal', 0.0),
                      coat=0.0 if export else o.get('coat', 0.0), alpha=o.get('alpha', 1.0))
    nt = m.node_tree
    b = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    nt.links.new(craft.vcol(nt), b.inputs['Base Color'])
    if export:
        return m
    if o.get('sss'):
        bc._set(b, 'Subsurface Weight', o['sss'])
        bc._set(b, 'Subsurface Radius', (1.0, 0.3, 0.2))
        bc._set(b, 'Subsurface Scale', 0.004)
    if o.get('bump'):
        nz = nt.nodes.new('ShaderNodeTexNoise')
        nz.inputs['Scale'].default_value = o['bump'][0]
        bump = nt.nodes.new('ShaderNodeBump')
        bump.inputs['Strength'].default_value = o['bump'][1]
        bump.inputs['Distance'].default_value = 0.001
        nt.links.new(nz.outputs['Fac'], bump.inputs['Height'])
        nt.links.new(bump.outputs['Normal'], b.inputs['Normal'])
    return m


# ---------------------------------------------------------------------------- the body

class Body:
    """Shared torso lathe and limb tubes in the pipeline's unit (height 1, front -Y, his left +X)."""
    TZ = ()   # (z, rx, ry front, ry back, centre y)
    MAT = {}

    def __init__(self, s, rec):
        self.s, self.rec = s, rec
        self.rng = random.Random(rec['id'] * 7919)
        self.g = Gore(s, self.PAL, rec['id'])
        self.focus = (Vector((0, 0, 0.9)), 0.1)

    def prof(self, z):
        T = self.TZ
        if z <= T[0][0]:
            return T[0][1:]
        for a, b in zip(T, T[1:]):
            if z <= b[0]:
                u = smooth((z - a[0]) / (b[0] - a[0]))
                return tuple(x + (y - x) * u for x, y in zip(a[1:], b[1:]))
        return T[-1][1:]

    def T(self, z, d, off=0.0):
        rx, ryf, ryb, cy = self.prof(z)
        ry = ryf if math.cos(d) >= 0 else ryb
        p = Vector((rx * math.sin(d), cy - ry * math.cos(d), z))
        n = Vector((math.sin(d) / rx, -math.cos(d) / ry, 0)).normalized()
        return p + n * off, n

    def lathe(self, z0, z1, nz, segs, mat, col, region, off=0.0, caps=(True, True), arc=None, hem=None):
        rings, cols = [], []
        for i in range(nz):
            z = z0 + (z1 - z0) * i / (nz - 1)
            ring, cr = [], []
            for j in range(segs):
                d = TAU * j / segs if arc is None else arc[0] + (arc[1] - arc[0]) * j / (segs - 1)
                zz = z + (hem(d) if hem and i == 0 else 0.0)
                o = off(zz, d) if callable(off) else off
                p, n = self.T(zz, d, o)
                ring.append(p)
                cr.append(clamp(col(z, d, p, n) if callable(col) else col))
            rings.append(ring)
            cols.append(cr)
        closed = arc is None
        c0 = (Vector((0, self.prof(z0)[3], z0 - 0.012)), cols[0][0]) if caps[0] and closed else None
        c1 = (Vector((0, self.prof(z1)[3], z1 + 0.006)), cols[-1][0]) if caps[1] and closed else None
        return self.s.surface(rings, cols, mat, region, closed_u=closed, cap0=c0, cap1=c1)

    def limb(self, joints, radii, mat, col, region, out, sides=12, per=5, bulge=None, caps=(True, True), hem1=None):
        pts = chain(joints, per)
        n = len(joints) - 1

        def rad(t, a):
            x = t * n
            i = min(int(x), n - 1)
            r = radii[i] + (radii[i + 1] - radii[i]) * smooth(x - i)
            return r * (bulge(t, a) if bulge else 1.0)
        return tube(self.s, pts, rad, mat, col, region, out=out, sides=sides, caps=caps, hem1=hem1)

    def passes(self):
        pass

    def build(self):
        raise NotImplementedError


# ---------------------------------------------------------------------------- 001 Bloated Bram

class Bram(Body):
    """A deckhand swollen to twice his size by the sea: the belly is the silhouette, the face is a
    small sunk mask in neck fat, the forearms split with fat bulging white-yellow, a crab in the left
    socket, the tongue swollen to the chin, seawater running off him into a puddle."""
    TZ = ((0.35, 0.13, 0.11, 0.11, 0.0), (0.41, 0.19, 0.19, 0.155, 0.0), (0.49, 0.235, 0.25, 0.165, 0.0),
          (0.57, 0.245, 0.275, 0.17, 0.0), (0.65, 0.228, 0.225, 0.165, 0.0), (0.72, 0.205, 0.165, 0.15, 0.0),
          (0.775, 0.175, 0.125, 0.125, 0.0), (0.82, 0.125, 0.1, 0.1, 0.0), (0.865, 0.085, 0.08, 0.08, -0.004))
    PAL = dict(raw=lin('#9a3036'), raw_hi=lin('#c85a5a'), raw_lo=lin('#4a1018'), fat=lin('#e2cf7c'), fat_hi=lin('#f6efc8'),
               bone=lin('#e8e2c4'), marrow=lin('#5a2a1a'), blood=lin('#5a0a10'), cord=lin('#e0b0b0'))
    MAT = dict(skin=dict(rough=0.28, coat=0.6, sss=0.25), eye=dict(rough=0.55, coat=0.2), iris=dict(rough=0.6, coat=0.1))
    SKIN = lin('#9fb59a')
    PALE = lin('#d6dfca')
    BRUISE = lin('#6c6688')
    CREASE = lin('#465a46')
    VEIN = lin('#34465a')
    WATER = lin('#6f9282')
    NAVY = lin('#1c2430')
    STRIPE = lin('#c8c4b0')

    def skin_col(self, co, n, tint):
        c = self.SKIN
        belly = gauss((co.z - 0.56) / 0.09) * smooth((-n.y - 0.2) / 0.5)
        c = mix(c, self.PALE, 0.65 * belly)                                           # stretched pale crown
        c = mix(c, self.BRUISE, 0.55 * smooth((n3(co, 11) - 0.05) / 0.3))             # bruising
        vein = 1 - smooth(abs(n3(co + Vector((3.1, 0, 0)), 26)) / 0.05)               # drowned marbling
        c = mix(c, self.VEIN, 0.55 * vein * smooth((co.z - 0.42) / 0.06) * smooth((0.82 - co.z) / 0.06))
        c = mix(c, self.CREASE, 0.35 * smooth((-n.z - 0.2) / 0.6))                    # undersides go green-dark
        c = mix(c, self.CREASE, 0.3 * smooth((0.3 - co.z) / 0.25))                    # lower legs pool dark
        slip = (co - Vector((0.158, -0.05, 0.75))).length                             # skin slipping off the shoulder
        c = mix(c, self.PAL['raw_hi'], 0.85 * (1 - smooth((slip - 0.022) / 0.01)))
        c = mix(c, self.PALE, 0.8 * gauss((slip - 0.027) / 0.004))
        return tuple(x * y for x, y in zip(c, tint))

    def build(self):
        s, g, P = self.s, self.g, self.PAL
        one = (1.0, 1.0, 1.0)
        self.lathe(0.35, 0.87, 22, 28, 'skin', one, 'torso')
        s.ellipsoid(self.T(0.545, 0.0, -0.004)[0], (0.012, 0.01, 0.014), 'skin', (0.3, 0.3, 0.3), 'torso', u=8, v=5)  # navel
        # the rope belt sunk under the belly, trousers below it
        belt = [self.T(0.455, TAU * k / 36, 0.012)[0] for k in range(36)]
        loop_tube(s, belt, 0.0075, 'cloth', lambda q, a: mix(lin('#5a4a2c'), lin('#a8925e'), 0.5 + 0.5 * math.sin(q * TAU * 30 + a * 2)),
                  'cloth', sides=6)
        self.lathe(0.345, 0.47, 6, 28, 'cloth', lambda z, d, p, n: mix(self.NAVY, lin('#34404e'), 0.4 + 0.4 * n3(p, 40)), 'cloth',
                   off=0.009, caps=(True, False))
        # the shirt burst open over the belly: Breton stripes on the back and sides only, torn hem
        self.lathe(0.63, 0.81, 9, 26, 'cloth', lambda z, d, p, n: self.STRIPE if math.sin(z * TAU / 0.028) > 0 else self.NAVY,
                   'cloth', off=lambda z, d: 0.01 + 0.004 * math.sin(5 * d), arc=(1.0, TAU - 1.0),
                   hem=lambda d: 0.03 * (0.5 + 0.5 * math.sin(4.3 * d + 1)) + 0.012 * math.sin(11 * d))
        self.head()
        for sg in (1, -1):
            self.arm(sg)
            self.leg(sg)
        g.puddle(Vector((0.0, -0.03, 0.0)), 0.2, 'fluid', self.WATER, mat='water')

    def head(self):
        s, P = self.s, self.PAL
        H = Head(s, 0.074, 0.08, 0.082, jowl=0.32, cheek=0.12, jaw=0.0, brow=0.08, socket=0.22, chin=0.05)
        c = Vector((0.0, -0.03, 0.9))
        self.focus = (c, 0.12)
        Mh = Matrix.Translation(c) @ Matrix.Rotation(-0.07, 4, 'Y') @ Matrix.Rotation(0.12, 4, 'X')
        with placed(s, Mh):
            H.skull(lambda d: mix((1, 1, 1), (0.7, 0.62, 0.7), gauss((d.x - 0.37) / 0.25) * gauss((d.z - 0.1) / 0.3) * (1 if d.y < 0 else 0)))
            s.ellipsoid(Vector((0, -0.45 * H.b, -0.92 * H.h)), (0.72 * H.a, 0.55 * H.b, 0.3 * H.h), 'skin', one3(), 'head', u=12, v=6)  # double chin
            # his right eye: swollen milky, heavy-lidded, the lids puffed
            H.eye(-1, lin('#d4d2b8'), lin('#7c8e96'), milky=0.6, lid=1.1, hood=0.5, bag=(0.72, 0.66, 0.8), blood=0.5, r=0.25 * H.a)
            # his left: a socket with a crab living in it
            ec, en, r = H.eye(1, None, None, socket_only=True, lid=1.25, hood=0.25, bag=(0.66, 0.55, 0.7), lash=P['raw_lo'], r=0.26 * H.a)
            s.ellipsoid(ec, (r * 1.05, r * 1.05, r * 0.7), 'flesh', mul(P['raw_lo'], 0.5), 'head',
                        rot=en.to_track_quat('Z', 'Y').to_matrix(), u=10, v=6)
            with placed(s, Matrix.Translation(ec + en * (r * 0.55)) @ en.to_track_quat('Z', 'Y').to_matrix().to_4x4() @ Matrix.Rotation(0.5, 4, 'Z')):
                self.crab(r * 1.0)
            H.nose(one3(), w=1.35, l=0.85, nostril=(0.15, 0.15, 0.18))
            mc, mn = H.mouth((0.62, 0.58, 0.82), w=0.34, open_=0.14, sag=0.04)
            tongue = [mc - mn * (0.06 * H.a), mc + mn * (0.06 * H.a) - Z * (0.16 * H.h), H.HP(0.04, -0.82, 0.16 * H.a)[0],
                      H.HP(0.06, -1.02, 0.12 * H.a)[0]]
            col_t = lin('#7a5872')
            tube(s, chain(tongue, 3), lambda t, a: (0.13 * H.a * (1 + 0.25 * math.sin(math.pi * t)), 0.07 * H.a), 'flesh',
                 lambda t, a, q, nn: mul(col_t, 0.55 + 0.45 * (1 - gauss(math.atan2(math.sin(a), math.cos(a)) / 0.35))), 'head',
                 out=-Y, sides=9)
            self.g.drip(tongue[-1] - Z * (0.06 * H.a), 0.09, 0.004, 'fluid', self.WATER, mat='water')
            H.ears(one3(), k=0.85)
            for k in range(7):  # wet hair plastered across the scalp
                x0 = -0.5 + k / 6
                ds = [Vector((x0 + 0.1 * j, -0.3 + 0.35 * j, 0.95 - 0.12 * j * j)).normalized() for j in range(5)]
                s.sweep([H.point(d) + H.normal(d) * 0.0015 for d in ds], [(0.0045, 0.0013)] * 5, 'hair', lin('#1a2016'), 'head',
                        out=[H.normal(d) for d in ds], sides=4, back=0.3)

    def crab(self, w):
        s = self.s
        rust, dark = lin('#b0432c'), lin('#4a1408')
        s.ellipsoid(Vector((0, 0, w * 0.25)), (w, w * 0.78, w * 0.4), 'shell',
                    lambda d: mix(dark, rust, 0.35 + 0.65 * max(0, d.z)) if n3(d, 6) < 0.35 else mul(dark, 0.8), 'head', u=14, v=7)
        for sg in (1, -1):
            s.sweep([Vector((sg * w * 0.3, -w * 0.6, w * 0.45)), Vector((sg * w * 0.35, -w * 0.8, w * 0.8))], [(w * 0.07, w * 0.07)] * 2,
                    'shell', rust, 'head', sides=5)
            s.ellipsoid(Vector((sg * w * 0.35, -w * 0.82, w * 0.85)), (w * 0.1,) * 3, 'iris', (0.01, 0.01, 0.01), 'head', u=6, v=4)
            arm = [Vector((sg * w * 0.7, -w * 0.5, w * 0.2)), Vector((sg * w * 1.25, -w * 1.0, w * 0.6)), Vector((sg * w * 1.05, -w * 1.55, w * 0.5))]
            s.sweep(arm, [(w * 0.16, w * 0.13)] * 3, 'shell', rust, 'head', sides=6)
            s.ellipsoid(arm[-1] + Vector((0, -w * 0.25, 0)), (w * 0.28, w * 0.42, w * 0.2), 'shell', lambda d: mix(dark, rust, 0.4 + 0.6 * max(0, d.z)),
                        'head', u=8, v=5)
            for k in range(3):
                y0 = w * (0.3 - 0.35 * k)
                s.sweep([Vector((sg * w * 0.85, y0, w * 0.15)), Vector((sg * w * 1.3, y0 * 1.2, w * 0.45)), Vector((sg * w * 1.6, y0 * 1.35, -w * 0.15))],
                        [(w * 0.08, w * 0.07), (w * 0.07, w * 0.06), (w * 0.03, w * 0.03)], 'shell', rust, 'head', sides=5)

    def arm(self, sg):
        s, g = self.s, self.g
        S, E, W = Vector((sg * 0.2, 0.0, 0.765)), Vector((sg * 0.29, 0.03, 0.605)), Vector((sg * 0.305, -0.025, 0.465))
        F = (W - E).normalized()
        s.ellipsoid(S, (0.074, 0.07, 0.068), 'skin', one3(), 'arms', u=14, v=8)  # the shoulder, closing the arm into the torso
        self.limb([S, E, W], [0.066, 0.052, 0.04], 'skin', one3(), 'arms', out=perp(-Y, F), sides=14,
                  bulge=lambda t, a: 1 + 0.13 * gauss((t - 0.72) / 0.15))
        s.ellipsoid(E + perp(Y, F) * 0.046, (0.012, 0.012, 0.012), 'skin', one3(), 'arms', u=8, v=5)  # elbow point
        lat = perp(sg * X, F)
        for t, L in ((0.42, 0.075), (0.75, 0.05)):
            c = E.lerp(W, t)
            r = 0.052 + (0.04 - 0.052) * smooth(t)
            r *= 1 + 0.13 * gauss((0.5 + t * 0.5 - 0.72) / 0.15)
            g.split(c + lat * (r * 0.97), lat, F, L, 0.024 if L > 0.06 else 0.016, 'gore', self.SKIN, globs=5 if L > 0.06 else 3)
        palm = perp(-sg * X, F)
        thumb = F.cross(palm).normalized()
        if thumb.y > 0:
            thumb = -thumb
        tips = hand(s, W + F * 0.012, F, palm, thumb, (0.35, 0.5, 0.4), k=1.25, fat=1.4, tint=one3(), nail=lin('#c8c8b0'),
                    tip=(1.25, 1.2, 1.15))
        for tp in tips[1:4]:
            g.drip(tp, 0.05 + 0.03 * self.rng.random(), 0.003, 'fluid', self.WATER, mat='water')

    def leg(self, sg):
        s = self.s
        H, K, A = Vector((sg * 0.1, 0.0, 0.41)), Vector((sg * 0.115, -0.015, 0.215)), Vector((sg * 0.115, 0.005, 0.05))
        D = (A - K).normalized()
        self.limb([H, K, A], [0.088, 0.064, 0.043], 'skin', one3(), 'legs', out=-Y, sides=14,
                  bulge=lambda t, a: 1 + 0.14 * gauss((t - 0.66) / 0.13) * max(0.0, -math.cos(a)))
        s.ellipsoid(K + perp(-Y, D) * 0.055, (0.022, 0.014, 0.024), 'skin', one3(), 'legs', u=8, v=6)  # knee
        # trousers to below the knee, torn
        pts = chain([H + Z * 0.04, K, K.lerp(A, 0.3)], 4)
        tube(s, pts, lambda t, a: (0.094 if t < 0.5 else 0.072) * (1.05 + 0.04 * math.sin(5 * a + t * 9)) * (1 - 0.08 * t), 'cloth',
             lambda t, a, q, n: mix(self.NAVY, lin('#465264'), 0.35 * smooth((-n.y - 0.3) / 0.5) * gauss((t - 0.55) / 0.2)), 'cloth',
             out=-Y, sides=16, caps=(False, False), hem1=lambda a: 0.018 * math.sin(3 * a + sg) + 0.01 * math.sin(8 * a))
        bare_foot(s, A, sg, k=1.3, fat=1.35, tint=one3(), nail=lin('#b8b8a0'))


def one3():
    return (1.0, 1.0, 1.0)


# ---------------------------------------------------------------------------- 033 Headless Hendrick

class Hendrick(Body):
    """A cuirassier beheaded by a cannonball: the neck is a cross-section (skin, fat, muscle, the
    trachea, the vertebra and cord) with both carotids spurting; blood sheets down the breastplate.
    His plumed head rides under his left arm, the eyes rolled two ways, the jaw slack."""
    TZ = ((0.44, 0.105, 0.075, 0.08, 0.0), (0.5, 0.1, 0.07, 0.075, 0.0), (0.58, 0.105, 0.072, 0.07, 0.0),
          (0.66, 0.12, 0.082, 0.072, 0.0), (0.73, 0.132, 0.085, 0.078, 0.0), (0.78, 0.128, 0.075, 0.072, 0.0),
          (0.815, 0.095, 0.06, 0.06, 0.0), (0.84, 0.045, 0.045, 0.045, 0.0))
    PAL = dict(raw=lin('#b01020'), raw_hi=lin('#e0303a'), raw_lo=lin('#4a0208'), fat=lin('#e8d08a'), fat_hi=lin('#f8f0d0'),
               bone=lin('#ddd4bc'), marrow=lin('#6a1a12'), blood=lin('#a00616'), cord=lin('#e8c0c0'))
    MAT = dict(skin=dict(rough=0.6, coat=0.05, sss=0.12), eye=dict(rough=0.15, coat=0.9))
    SKIN = lin('#cfc6bc')
    LIVID = lin('#8a7090')
    BUFF = lin('#b8955e')
    BUFF_LO = lin('#6a5230')
    STEEL = lin('#8a8a90')
    BRASS = lin('#b08a3a')
    BOOT = lin('#1a1614')
    BREECH = lin('#cdbf98')
    PLUME = lin('#e8e0a0')
    ARTERIAL = lin('#c00818')

    def skin_col(self, co, n, tint):
        c = mix(self.SKIN, self.LIVID, 0.35 * smooth((n3(co, 14) + 0.1) / 0.4))
        return tuple(x * y for x, y in zip(c, tint))

    def build(self):
        s, g = self.s, self.g
        self.lathe(0.44, 0.84, 16, 24, 'cloth', self.BUFF, 'torso')
        # coat skirts, split at the front
        self.lathe(0.3, 0.47, 7, 26, 'cloth', lambda z, d, p, n: mix(self.BUFF_LO, self.BUFF, 0.4 + 0.6 * smooth((z - 0.3) / 0.12)), 'cloth',
                   off=lambda z, d: 0.006 + max(0.0, 0.46 - z) * 0.55 + 0.005 * math.sin(6 * d), arc=(0.24, TAU - 0.24),
                   hem=lambda d: 0.006 * math.sin(5 * d))
        # the breastplate: a peascod ridge down the front, a flared lower edge, brass-edged rims
        cu = lambda z, d: 0.011 + 0.011 * max(0.0, math.cos(d)) ** 6 * smooth((z - 0.58) / 0.1) + 0.012 * smooth((0.6 - z) / 0.025)  # noqa: E731
        self.lathe(0.575, 0.815, 14, 30, 'metal', lambda z, d, p, n: mix(mul(self.STEEL, 0.55), self.STEEL, 0.6 + 0.4 * n3(p, 30)), 'torso',
                   off=cu, caps=(False, False))
        for z in (0.577, 0.813):
            loop = [self.T(z, TAU * k / 40, cu(z, TAU * k / 40) + 0.002)[0] for k in range(40)]
            loop_tube(s, loop, 0.0042, 'gold', self.BRASS, 'torso', sides=5)
            for k in range(10):
                d = TAU * k / 10 + 0.3
                s.ellipsoid(self.T(z + (0.012 if z < 0.7 else -0.012), d, cu(z, d) + 0.002)[0], (0.0035,) * 3, 'gold', self.BRASS, 'torso', u=6, v=4)
        for sg in (1, -1):  # shoulder straps
            pts = [self.T(0.79, sg * 0.55, 0.014)[0], Vector((sg * 0.1, -0.02, 0.832)), Vector((sg * 0.1, 0.03, 0.83)),
                   self.T(0.79, sg * 2.6, 0.014)[0]]
            s.sweep(chain(pts, 2), [(0.009, 0.0025)] * len(chain(pts, 2)), 'leather', self.BOOT, 'torso', out=Z, sides=4)
        belt = [self.T(0.568, TAU * k / 32, 0.01)[0] for k in range(32)]
        loop_tube(s, belt, 0.006, 'leather', self.BOOT, 'torso', sides=5)
        self.neck()
        self.arm_hanging()
        self.arm_carrying()
        for sg in (1, -1):
            self.leg(sg)
        # blood down the breastplate from the collar
        s.bm.normal_update()
        bvh = bvhtree.BVHTree.FromBMesh(s.bm)
        for d, L in ((-0.55, 0.16), (-0.25, 0.22), (0.05, 0.12), (0.3, 0.2), (0.6, 0.14), (0.15, 0.27)):
            g.rivulet(bvh, self.T(0.805, d, 0.03)[0] + Z * 0.004, L, 0.0055, 'gore', self.PAL['blood'], wander=0.15)
        g.puddle(Vector((0.21, -0.1, 0.0)), 0.05, 'fluid', self.PAL['blood'])

    def neck(self):
        s, g, P = self.s, self.g, self.PAL
        c = Vector((0.0, -0.006, 0.862))
        axis = Vector((0, -0.3, 1)).normalized()
        tube(s, [Vector((0, 0.0, 0.8)), Vector((0, -0.003, 0.83)), c - axis * 0.004], lambda t, a: 0.039, 'skin', one3(), 'gore',
             sides=14, caps=(False, False))
        loop_tube(s, lathe_ring(Vector((0, -0.002, 0.83)), X, Y, 0.045, 0.044, 24), 0.007, 'cloth', lin('#141414'), 'torso', sides=6)
        g.stump(c, axis, 0.04, 'gore', self.SKIN, bone_r=0.27, bone_out=0.5, rag=0.12, segs=18, cord=True, drips=0)
        ax, u, v = frame_of(axis)
        front = perp(-Y, ax)
        side = ax.cross(front).normalized()
        # trachea: a pale ring of cartilage with a black hole, in front of the vertebra
        tc = c + front * 0.02 + ax * 0.002
        s.torus(tc, side, front, 0.0075, 0.0065, 0.0022, 0.002, 'bone', lambda a, b: lin('#e0cfc8'), 'gore', segs=12, sides=4)
        s.ellipsoid(tc - ax * 0.002, (0.006, 0.005, 0.003), 'flesh', (0.01, 0.0, 0.0), 'gore', u=8, v=4)
        for sg in (1, -1):  # the carotids, and what comes out of them
            o = c + side * (sg * 0.024) + front * 0.012
            s.sweep([o - ax * 0.004, o + ax * 0.007], [(0.0042, 0.0042)] * 2, 'flesh', P['raw_hi'], 'gore', sides=8)
            up = 0.11 if sg > 0 else 0.05
            arc = craft.bez(o + ax * 0.008, o + ax * up + front * 0.03 + side * (sg * 0.02), o + ax * (up * 0.35) + front * 0.11 + side * (sg * 0.06), 9)
            rr = [0.0052 * (1 - 0.55 * k / 8) for k in range(9)]
            s.sweep(arc, [(r, r) for r in rr], 'blood', self.ARTERIAL, 'gore', sides=6)
            for k in range(4):  # the spray breaking into drops
                p = arc[-1] + front * (0.012 * (k + 1)) - ax * (0.01 * k * k) + side * (sg * 0.004 * k)
                s.ellipsoid(p, (0.003 * (1 - 0.15 * k),) * 3, 'blood', self.ARTERIAL, 'gore', u=6, v=4)

    def gloved(self, W, F, palm, thumb, curl):
        tube(self.s, [W - F * 0.065, W - F * 0.03, W + F * 0.004], lambda t, a: 0.03 + 0.016 * smooth((t - 0.2) / 0.8) if t < 0.99 else 0.044,
             'leather', lambda t, a, q, n: mix(mul(self.BUFF, 0.6), self.BUFF, 0.5 + 0.5 * t), 'arms', out=palm, sides=14, caps=(False, False))
        return hand(self.s, W, F, palm, thumb, curl, k=1.05, fat=1.15, tint=mul(self.BUFF, 0.85), nail=mul(self.BUFF, 0.7), mat='leather')

    def sleeve(self, S, E, W):
        F = (W - E).normalized()
        self.limb([S, E, W - F * 0.03], [0.037, 0.031, 0.027], 'cloth',
                  lambda t, a, q, n: mul(self.BUFF, 0.8 + 0.2 * math.sin(7 * a + t * 20)), 'arms', out=perp(-Y, F), sides=12,
                  bulge=lambda t, a: 1 + 0.06 * math.sin(6 * a + t * 14))

    def arm_hanging(self):
        S, E, W = Vector((-0.135, 0.0, 0.795)), Vector((-0.162, 0.022, 0.635)), Vector((-0.158, -0.012, 0.485))
        self.sleeve(S, E, W)
        F = (W - E).normalized()
        palm = perp(X, F)
        thumb = F.cross(palm).normalized()
        if thumb.y > 0:
            thumb = -thumb
        self.gloved(W, F, palm, thumb, (0.9, 1.0, 0.8))

    def arm_carrying(self):
        s = self.s
        S, E, W = Vector((0.135, 0.0, 0.795)), Vector((0.19, 0.05, 0.648)), Vector((0.212, -0.085, 0.612))
        self.sleeve(S, E, W)
        F = (W - E).normalized()
        palm = perp(Z, F)
        thumb = F.cross(palm).normalized()
        if thumb.x < 0:
            thumb = -thumb
        self.gloved(W, F, palm, thumb, (0.55, 0.6, 0.45))
        self.carried_head(Vector((0.225, -0.05, 0.704)))

    def carried_head(self, c):
        s, g, P = self.s, self.g, self.PAL
        H = Head(s, 0.05, 0.056, 0.062, brow=0.12, socket=0.22, cheek=0.08, jaw=0.32, chin=0.06)
        self.focus = (c + Vector((0, 0, 0.01)), 0.1)
        Mh = Matrix.Translation(c) @ Matrix.Rotation(0.4, 4, 'Z') @ Matrix.Rotation(0.22, 4, 'Y') @ Matrix.Rotation(-0.08, 4, 'X')
        with placed(s, Mh):
            H.skull(lambda d: mix((1, 1, 1), (0.78, 0.68, 0.86), smooth((-d.z - 0.3) / 0.5)))  # lividity pools low
            white, iris = lin('#e4dccc'), lin('#5a7890')
            H.eye(1, white, iris, look=Vector((0.45, -0.45, 0.8)), hood=0.3, bag=(0.72, 0.62, 0.8), blood=0.55, r=0.25 * H.a)
            H.eye(-1, white, iris, look=Vector((-0.85, -0.5, -0.05)), hood=0.3, bag=(0.72, 0.62, 0.8), blood=0.55, r=0.25 * H.a)
            H.nose(one3(), w=0.95, l=1.15, nostril=(0.2, 0.15, 0.18))
            H.mouth((0.62, 0.6, 0.85), w=0.3, open_=0.17, teeth=(lin('#d8cca8'), 8, {2}), sag=0.06)
            H.ears(one3())
            for sg in (1, -1):  # the moustache: two chunky waxed plates
                ms = [H.HP(sg * 0.04, -0.3, 0.17 * H.a)[0], H.HP(sg * 0.25, -0.36, 0.12 * H.a)[0], H.HP(sg * 0.5, -0.4, 0.08 * H.a)[0],
                      H.HP(sg * 0.66, -0.32, 0.12 * H.a)[0] + Z * (0.03 * H.h)]
                ms = chain(ms, 2)
                n = len(ms)
                s.sweep(ms, [(0.11 * H.a * (1 - 0.7 * k / (n - 1)), 0.045 * H.a) for k in range(n)], 'hair',
                        lambda t, a, nn: mix(lin('#3a2a1a'), lin('#7a6040'), t), 'head', out=-Y, sides=6)
            self.helmet(H)
            # his own neck under the jaw, cut: the other half of the cross-section
            nc0, nc1 = Vector((0, 0.12 * H.b, -0.75 * H.h)), Vector((0, 0.2 * H.b, -1.2 * H.h))
            tube(s, [nc0, nc1], lambda t, a: 0.034, 'skin', (0.85, 0.75, 0.9), 'gore', sides=14, caps=(False, False))
            g.stump(nc1, Vector((0, 0.2, -1)), 0.036, 'gore', mul(self.SKIN, 0.9), bone_r=0.27, bone_out=0.35, rag=0.14, segs=16, cord=True, drips=2)

    def helmet(self, H):
        s, a = self.s, H.a
        nr, segs = 7, 28
        rings, cols = [], []

        def dirn(th, ph):
            return Vector((math.sin(th) * math.cos(ph), math.sin(th) * math.sin(ph), math.cos(th)))
        for i in range(1, nr + 1):
            ring, cr = [], []
            for j in range(segs):
                ph = TAU * j / segs
                th = (0.4 * math.pi + 0.22 * math.pi * (0.5 + 0.5 * math.sin(ph))) * i / nr
                d = dirn(th, ph)
                ring.append(H.point(d) + H.normal(d) * (0.12 * a))
                cr.append(mix(mul(self.STEEL, 0.6), self.STEEL, 0.5 + 0.5 * d.z))
            rings.append(ring)
            cols.append(cr)
        top = Vector((0, 0, 1))
        s.surface(rings, cols, 'metal', 'head', cap0=(H.point(top) + top * (0.12 * a), self.STEEL))
        loop_tube(s, [q + (q - Vector((0, 0, q.z))).normalized() * 0.002 for q in rings[-1]], 0.0035, 'gold', self.BRASS, 'head', sides=5)
        crest = [H.point(d) + H.normal(d) * (0.14 * a) for d in (dirn(0.35 * math.pi, -math.pi / 2), dirn(0.15 * math.pi, -math.pi / 2), top,
                                                                  dirn(0.2 * math.pi, math.pi / 2), dirn(0.42 * math.pi, math.pi / 2))]
        crest = chain(crest, 2)
        s.sweep(crest, [(0.035 * a, 0.2 * a * math.sin(math.pi * (0.15 + 0.7 * k / (len(crest) - 1)))) for k in range(len(crest))], 'gold',
                self.BRASS, 'head', out=Z, sides=6)
        for k in range(9):  # the plume: chunky plates of horsehair falling back off the crest
            r0 = crest[1 + k % (len(crest) - 3)] + Z * (0.12 * a)
            side = (k - 4) * 0.045 * a
            pl = craft.bez(r0 + X * side, r0 + Y * (0.9 * a) + Z * (0.55 * a) + X * (side * 2), r0 + Y * (1.9 * a) - Z * (0.9 * a) + X * (side * 3.2), 6)
            s.sweep(pl, [(0.12 * a * (1 - 0.6 * q / 5), 0.04 * a) for q in range(6)], 'hair',
                    lambda t, aa, nn: mix(mul(self.PLUME, 0.55), self.PLUME, 0.3 + 0.7 * t), 'head', out=Z, sides=5)
        for sg in (1, -1):  # chin strap
            st = [H.point(Vector((sg, 0.0, 0.25)).normalized()) + X * (sg * 0.1 * a), H.point(Vector((sg * 0.9, -0.1, -0.5)).normalized()) + X * (sg * 0.06 * a),
                  H.point(Vector((sg * 0.3, -0.5, -0.95)).normalized()) - Z * (0.05 * a)]
            s.sweep(st, [(0.06 * a, 0.02 * a)] * 3, 'leather', self.BOOT, 'head', out=X * sg, sides=4)

    def leg(self, sg):
        s = self.s
        if sg > 0:  # the parade step: left foot forward
            H, K, A = Vector((0.07, 0.0, 0.47)), Vector((0.076, -0.055, 0.275)), Vector((0.076, -0.07, 0.055))
        else:
            H, K, A = Vector((-0.07, 0.0, 0.47)), Vector((-0.072, -0.005, 0.27)), Vector((-0.072, 0.01, 0.055))
        D = (A - K).normalized()
        self.limb([H + Z * 0.02, K], [0.052, 0.037], 'cloth', self.BREECH, 'legs', out=-Y, sides=12, per=4,
                  bulge=lambda t, a: 1 + 0.05 * math.sin(5 * a + t * 9))
        # the jackboot: a stiff bucket top flaring over the knee, shaft to the ankle
        top = K - D * 0.07
        tube(s, chain([A, K.lerp(A, 0.5), K, top], 3),
             lambda t, a: 0.034 + 0.004 * gauss((t - 0.35) / 0.15) + 0.02 * smooth((t - 0.62) / 0.38) * (1.0 + 0.25 * max(0.0, -math.cos(a))),
             'leather', lambda t, a, q, n: mul(self.BOOT, 1.0 + 1.2 * max(0.0, n.dot(Vector((-0.4, -0.6, 0.6)).normalized())) ** 3), 'legs',
             out=-Y, sides=14, caps=(False, False), hem1=lambda a: 0.012 * max(0.0, -math.cos(a)))
        fwd = -Y
        heel = A + Y * 0.02 + Z * (0.022 - A.z)
        toe = A - Y * 0.085 + Z * (0.016 - A.z)
        s.sweep([heel, A - Y * 0.02 + Z * (0.03 - A.z), toe], [(0.026, 0.024), (0.03, 0.022), (0.022, 0.014)], 'leather', self.BOOT, 'feet',
                out=Z, sides=10)
        s.ellipsoid(heel - Z * 0.012, (0.02, 0.018, 0.01), 'leather', mul(self.BOOT, 0.6), 'feet', u=8, v=4)
        s.ellipsoid(A + Y * 0.03 + Z * (0.024 - A.z), (0.003, 0.012, 0.003), 'metal', self.STEEL, 'feet', u=6, v=3)  # spur


# ---------------------------------------------------------------------------- 100 The Last Giant

class Giant(Body):
    """The giant before you, killed by armies of ghosts like these: a stooped exhausted brute with a
    small heavy-browed head (the menacing proportion), a dented crown slipping off it, a back
    bristling with tiny arrows, tiny swords in his shins, siege ladders on his legs, and his right
    hand up in the flick he cannot make - the index finger a red stump."""
    TZ = ((0.44, 0.115, 0.085, 0.09, 0.0), (0.5, 0.13, 0.1, 0.095, -0.01), (0.56, 0.135, 0.105, 0.095, -0.025),
          (0.62, 0.15, 0.105, 0.1, -0.04), (0.68, 0.17, 0.105, 0.112, -0.06), (0.74, 0.19, 0.1, 0.125, -0.08),
          (0.79, 0.175, 0.085, 0.118, -0.1), (0.83, 0.12, 0.07, 0.1, -0.12), (0.86, 0.06, 0.05, 0.06, -0.15))
    PAL = dict(raw=lin('#a01018'), raw_hi=lin('#d0404a'), raw_lo=lin('#400206'), fat=lin('#e0c878'), fat_hi=lin('#f4e8c0'),
               bone=lin('#f0e4c8'), marrow=lin('#6a1a12'), blood=lin('#5a0308'), cord=lin('#e8c0c0'))
    MAT = dict(eye=dict(rough=0.5, coat=0.3))
    SKIN = lin('#a07858')
    SUN = lin('#a8563e')
    SCAR = lin('#d2b496')
    DIRT = lin('#4a3a28')
    SACK = lin('#5c4e3a')
    GOLD = lin('#e0c040')
    TARNISH = lin('#4a4a22')
    HAIR = lin('#6a6258')
    WOOD = lin('#7a5a38')
    STEEL = lin('#a0a0a8')

    def skin_col(self, co, n, tint):
        c = self.SKIN
        c = mix(c, self.SUN, 0.45 * smooth((n.z - 0.1) / 0.5) * smooth((co.z - 0.6) / 0.15))     # sunburnt where the sky hits
        c = mix(c, mul(self.SKIN, 0.6), 0.4 * smooth((n3(co, 9) - 0.1) / 0.4))                   # weathered blotches
        scar = 1 - smooth(abs(n3(co + Vector((7, 1, 0)), 16)) / 0.025)
        c = mix(c, self.SCAR, 0.7 * scar * smooth((n3(co, 4) + 0.1) / 0.3))                      # old pale scars
        c = mix(c, self.DIRT, 0.75 * smooth((0.26 - co.z) / 0.22))                               # dirt from the field
        return tuple(x * y for x, y in zip(c, tint))

    def tunic_off(self, z, d):
        return 0.008 + max(0.0, 0.44 - z) * 0.6 + 0.004 * math.sin(7 * d + z * 20)

    def build(self):
        s, g, P = self.s, self.g, self.PAL
        self.lathe(0.4, 0.865, 16, 24, 'skin', one3(), 'torso')
        self.lathe(0.32, 0.8, 16, 30, 'cloth', lambda z, d, p, n: mix(mul(self.SACK, 0.7), self.SACK, 0.5 + 0.5 * n3(p, 25)), 'cloth',
                   off=self.tunic_off, caps=(False, False), hem=lambda d: 0.03 * (0.5 + 0.5 * math.sin(3.7 * d + 0.4)) + 0.012 * math.sin(9 * d))
        belt = [self.T(0.53, TAU * k / 36, self.tunic_off(0.53, TAU * k / 36) + 0.006)[0] for k in range(36)]
        loop_tube(s, belt, 0.0085, 'leather', lin('#3a2618'), 'cloth', sides=5)
        s.ellipsoid(self.T(0.53, 0.0, 0.03)[0], (0.02, 0.006, 0.016), 'metal', mul(self.STEEL, 0.6), 'cloth', u=8, v=4)
        tube(s, [Vector((0, -0.12, 0.82)), Vector((0, -0.17, 0.865)), Vector((0, -0.2, 0.885))], lambda t, a: 0.045 - 0.004 * t, 'skin', one3(),
             'torso', sides=14, caps=(False, False))
        self.head()
        self.arm_hanging()
        self.arm_flicking()
        for sg in (1, -1):
            self.leg(sg)
        self.siege()

    def head(self):
        s = self.s
        H = Head(s, 0.05, 0.058, 0.062, brow=0.24, socket=0.24, cheek=0.13, jaw=-0.12, chin=0.12)
        c = Vector((0.0, -0.228, 0.905))
        self.focus = (c, 0.1)
        Mh = Matrix.Translation(c) @ Matrix.Rotation(0.06, 4, 'Y') @ Matrix.Rotation(0.3, 4, 'X')
        with placed(s, Mh):
            H.skull(lambda d: one3())
            for sg in (1, -1):
                H.eye(sg, lin('#cfc09a'), lin('#4a3a2a'), look=Vector((sg * 0.05, -1, -0.25)), milky=0.25, hood=0.62, bag=(0.62, 0.52, 0.52),
                      blood=0.65, r=0.23 * H.a)
            H.nose(one3(), w=1.25, l=1.25, bend=0.45, nostril=(0.12, 0.08, 0.08))
            H.mouth((0.72, 0.52, 0.5), w=0.34, open_=0.06, teeth=(lin('#c8b888'), 8, {1, 5}), sag=0.03)
            H.ears(one3(), k=1.15)
            for k in range(11):  # the beard: chunky plates off the jaw line (the reference's hair lesson)
                x = -0.75 + 1.5 * k / 10 + self.rng.uniform(-0.04, 0.04)
                root = H.point(Vector((x, -0.55 + 0.25 * abs(x), -0.78 + 0.25 * abs(x))).normalized())
                L = H.h * (0.7 + 0.5 * (1 - abs(x)) + 0.15 * self.rng.random())
                pl = craft.bez(root, root - Z * (L * 0.5) - Y * (0.1 * H.a) + X * (x * 0.08 * H.a), root - Z * L + Y * (0.05 * H.a) + X * (x * 0.15 * H.a), 5)
                s.sweep(pl, [(0.2 * H.a * (1 - 0.6 * q / 4), 0.075 * H.a) for q in range(5)], 'hair',
                        lambda t, a, nn: mix(mul(self.HAIR, 0.5), mix(self.HAIR, lin('#a8a090'), 0.4), t), 'head', out=-Y, sides=5)
            for k in range(13):  # hair down the back and sides of the skull
                ph = math.pi * (-0.15 + 1.3 * k / 12)
                d = Vector((math.cos(ph) * 0.8, 0.35 + 0.45 * math.sin(ph), 0.45)).normalized()
                root = H.point(d) + H.normal(d) * 0.002
                out = H.normal(d)
                L = H.h * (1.0 + 0.4 * self.rng.random())
                pl = craft.bez(root, root + out * (0.12 * H.a) - Z * (L * 0.4), root + out * (0.05 * H.a) + Y * (0.2 * H.a) - Z * L, 5)
                s.sweep(pl, [(0.14 * H.a * (1 - 0.6 * q / 4), 0.05 * H.a) for q in range(5)], 'hair',
                        lambda t, a, nn: mix(mul(self.HAIR, 0.45), self.HAIR, t), 'head', out=out, sides=5)
            with placed(s, Matrix.Translation(Vector((0.0, 0.004, 0.52 * H.h))) @ Matrix.Rotation(0.32, 4, 'Y') @ Matrix.Rotation(-0.14, 4, 'X')):
                self.crown(H.a * 1.0, H.b * 1.02, H.h * 0.42)

    def crown(self, rx, ry, hc):
        s = self.s
        segs = 40

        def rr(k):
            th = TAU * k / segs
            return 1 - 0.14 * gauss((th - 0.9) / 0.35)  # the dent

        def zt(k):
            th = TAU * k / segs
            return hc * (1 + 0.9 * max(0.0, math.cos(5 * th + math.pi / 2)) ** 6) * (1 - 0.35 * gauss((th - 0.9) / 0.35))
        t = 0.012 * rx / 0.05
        rings = []
        for z_of, grow in ((lambda k: 0.0, t), (lambda k: zt(k) * 0.5, t), (lambda k: zt(k), 0.0), (lambda k: zt(k), -t * 0.6),
                           (lambda k: 0.0, -t * 0.6)):
            rings.append([Vector((math.cos(TAU * k / segs) * (rx + grow) * rr(k), math.sin(TAU * k / segs) * (ry + grow) * rr(k), z_of(k)))
                          for k in range(segs)])
        cols = [[mix(self.TARNISH, self.GOLD, 0.35 + 0.65 * (0.5 + 0.5 * n3(p, 120))) for p in ring] for ring in rings]
        cols[3] = [mul(c, 0.5) for c in cols[3]]
        cols[4] = [mul(c, 0.4) for c in cols[4]]
        s.surface(rings, cols, 'gold', 'head', closed_v=True)
        for k in range(5):  # a ball on each point, a dark garnet on the band below it
            kk = int(round((k / 5 - 0.05) * segs)) % segs  # where cos(5 th + pi/2) peaks
            th = TAU * kk / segs
            top = Vector((math.cos(th) * rx * rr(kk), math.sin(th) * ry * rr(kk), zt(kk)))
            s.ellipsoid(top + Z * (0.006 * rx / 0.05), (0.006 * rx / 0.05,) * 3, 'gold', self.GOLD, 'head', u=6, v=4)
            gm = Vector((math.cos(th) * (rx + t) * rr(kk), math.sin(th) * (ry + t) * rr(kk), hc * 0.4))
            s.ellipsoid(gm, (0.006, 0.006, 0.007), 'iris', lin('#5a0a14'), 'head', u=6, v=4)

    def arm(self, S, E, W):
        F = (W - E).normalized()
        U = (E - S).normalized()
        self.s.ellipsoid(S + Z * 0.005, (0.066, 0.064, 0.06), 'skin', one3(), 'arms', u=14, v=8)  # deltoid
        self.limb([S, E, W], [0.058, 0.043, 0.035], 'skin', one3(), 'arms', out=perp(-Y, U), sides=14,
                  bulge=lambda t, a: 1 + 0.12 * gauss((t - 0.25) / 0.12) * max(0.0, math.cos(a)) + 0.16 * gauss((t - 0.66) / 0.13))
        self.s.ellipsoid(E + perp(Y, F) * 0.04, (0.012, 0.012, 0.012), 'skin', one3(), 'arms', u=8, v=5)
        return F

    def arm_hanging(self):
        S, E, W = Vector((0.195, -0.1, 0.775)), Vector((0.235, -0.13, 0.56)), Vector((0.225, -0.17, 0.375))
        F = self.arm(S, E, W)
        palm = perp(-X, F)
        thumb = F.cross(palm).normalized()
        if thumb.y > 0:
            thumb = -thumb
        hand(self.s, W + F * 0.01, F, palm, thumb, (0.3, 0.45, 0.35), k=1.6, fat=1.15, tint=one3(), nail=lin('#b8a878'))
        self.arms_back = [(S, E, W)]

    def arm_flicking(self):
        s, g = self.s, self.g
        S, E, W = Vector((-0.195, -0.1, 0.775)), Vector((-0.255, -0.185, 0.6)), Vector((-0.205, -0.33, 0.67))
        F = self.arm(S, E, W)
        palm = perp(-Z, F)
        thumb = F.cross(palm).normalized()
        if thumb.x < 0:
            thumb = -thumb
        hand(s, W + F * 0.01, F, palm, thumb, (1.1, 1.25, 0.9), k=1.6, fat=1.15, tint=one3(), nail=lin('#b8a878'), missing=(0,),
             stump=lambda c, ax, r: g.stump(c, ax, r * 1.05, 'hands', self.SKIN, bone_r=0.38, bone_out=0.45, rag=0.1, segs=12, drips=1),
             thumb_dir=(0.75, 0.25, 0.6))
        self.arms_back.append((S, E, W))

    def leg(self, sg):
        s = self.s
        H, K, A = Vector((sg * 0.085, 0.0, 0.47)), Vector((sg * 0.095, -0.045, 0.26)), Vector((sg * 0.095, -0.01, 0.055))
        D = (A - K).normalized()
        self.limb([H, K, A], [0.074, 0.05, 0.034], 'skin', one3(), 'legs', out=-Y, sides=14,
                  bulge=lambda t, a: 1 + 0.16 * gauss((t - 0.66) / 0.12) * max(0.0, -math.cos(a)) + 0.06 * gauss((t - 0.2) / 0.15))
        s.ellipsoid(K + perp(-Y, D) * 0.045, (0.02, 0.012, 0.022), 'skin', one3(), 'legs', u=8, v=6)  # knee cap
        bare_foot(s, A, sg, k=1.6, fat=1.1, tint=one3(), nail=lin('#8a7a58'))
        setattr(self, 'leg_' + ('l' if sg > 0 else 'r'), (H, K, A))

    def ladder(self, base, top, w, rungs):
        s = self.s
        d = (top - base).normalized()
        side = d.cross(Z).normalized()
        for sg in (1, -1):
            s.sweep([base + side * (sg * w / 2), top + side * (sg * w / 2) + d * 0.012], [(0.0028, 0.0022)] * 2, 'wood',
                    lambda t, a, n: mix(mul(self.WOOD, 0.5), self.WOOD, 0.6 + 0.4 * math.cos(a)), 'props', sides=4)
        L = (top - base).length
        for k in range(rungs):
            p = base + d * (L * (k + 0.6) / rungs)
            s.sweep([p - side * (w / 2), p + side * (w / 2)], [(0.0016, 0.0016)] * 2, 'wood', mul(self.WOOD, 0.85), 'props', sides=4,
                    caps=(False, False))

    def siege(self):
        s, g, P = self.s, self.g, self.PAL
        rng = self.rng
        entries = []
        # arrows: shot up from the floor by armies the size of ghosts, so the shafts trail down-and-out
        for k in range(150):
            z = 0.5 + 0.3 * rng.random() ** 0.8
            d = math.pi + rng.gauss(0, 0.55)
            p, n = self.T(z, d, self.tunic_off(z, d))
            entries.append((p, n, 'cloth'))
        for S, E, W in self.arms_back:
            for k in range(14):
                t = rng.uniform(0.1, 0.9)
                c = S.lerp(E, t * 2) if t < 0.5 else E.lerp(W, t * 2 - 1)
                ax = ((E - S) if t < 0.5 else (W - E)).normalized()
                back = Matrix.Rotation(rng.uniform(-1.0, 1.0), 3, ax) @ perp(Y, ax)
                r = 0.058 + (0.035 - 0.058) * t
                entries.append((c + back * (r * 0.97), back, 'skin'))
        for H, K, A in (self.leg_l, self.leg_r):
            ax = (K - H).normalized()
            for k in range(10):
                t = rng.uniform(0.2, 0.9)
                back = Matrix.Rotation(rng.uniform(-0.9, 0.9), 3, ax) @ perp(Y, ax)
                entries.append((H.lerp(K, t) + back * ((0.074 - 0.024 * t) * 0.97), back, 'skin'))
        fl = lin('#d8d0c0')
        for p, n, _m in entries:
            dv = (n - Z * 0.6 + Vector((rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), rng.uniform(-0.2, 0.2)))).normalized()
            L = rng.uniform(0.022, 0.036)
            e = p + dv * L
            s.sweep([p - dv * 0.003, e], [(0.0011, 0.0011)] * 2, 'wood', mul(self.WOOD, 1.2), 'props', sides=3)
            sd = perp(Z, dv)
            up = dv.cross(sd)
            for ax in (sd, up):  # two crossed fletches
                a0, a1 = e - dv * 0.008, e
                s.surface([[a0 - ax * 0.0006, a0 + ax * 0.0032], [a1 - ax * 0.0006, a1 + ax * 0.0026]], [[fl, fl], [fl, fl]], 'cloth', 'props',
                          closed_u=False)
        stain(s, [p for p, _n, _m in entries], 0.011, P['blood'], ('skin', 'cloth'), strength=0.85)
        # tiny swords run into the shins, hilts out, each in a raw puffed wound
        cuts = []
        for H, K, A in (self.leg_l, self.leg_r):
            D = (A - K).normalized()
            for k in range(4):
                t = 0.2 + 0.16 * k + rng.uniform(-0.04, 0.04)
                fr = Matrix.Rotation(rng.uniform(-0.7, 0.7), 3, D) @ perp(-Y, D)
                r = (0.05 + (0.034 - 0.05) * t) * (1 + 0.16 * gauss((0.5 + t * 0.5 - 0.66) / 0.12) * max(0.0, -fr.dot(-Y)))
                p = K.lerp(A, t) + fr * (r * 0.98)
                dv = (fr - Z * 0.35 + D * 0.0).normalized()
                self.sword(p, dv)
                s.torus(p + fr * 0.0006, perp(D, fr), D, 0.0055, 0.0045, 0.0018, 0.0014, 'flesh',
                        lambda a, b: P['raw_hi'] if math.sin(b) > 0 else P['raw_lo'], 'gore', segs=10, sides=4)
                cuts.append(p)
        stain(s, cuts, 0.02, P['blood'], ('skin',), strength=0.8)
        # the ladders the armies climbed
        self.ladder(Vector((0.21, -0.2, 0.0)), Vector((0.138, -0.072, 0.33)), 0.03, 11)
        self.ladder(Vector((-0.21, 0.17, 0.0)), Vector((-0.124, 0.012, 0.17)), 0.026, 6)
        # blood runs from the worst of them
        s.bm.normal_update()
        bvh = bvhtree.BVHTree.FromBMesh(s.bm)
        for p in cuts[::2]:
            g.rivulet(bvh, p - Z * 0.004, 0.07, 0.0035, 'gore', P['blood'], steps=8)
        for p, _n, _m in entries[:150:25]:
            g.rivulet(bvh, p - Z * 0.003, 0.06, 0.003, 'gore', P['blood'], steps=7)

    def sword(self, p, dv):
        s = self.s
        sd = perp(Z, dv)
        s.sweep([p - dv * 0.01, p + dv * 0.012], [(0.0026, 0.0006), (0.002, 0.0006)], 'metal', self.STEEL, 'props', out=sd.cross(dv), sides=4)
        g0 = p + dv * 0.012
        s.sweep([g0 - sd * 0.0065, g0 + sd * 0.0065], [(0.0012, 0.0012)] * 2, 'metal', mul(self.STEEL, 0.5), 'props', sides=4)
        s.sweep([g0, g0 + dv * 0.008], [(0.0013, 0.0013)] * 2, 'leather', lin('#3a2618'), 'props', sides=4, caps=(False, False))
        s.ellipsoid(g0 + dv * 0.0095, (0.0022,) * 3, 'metal', mul(self.STEEL, 0.7), 'props', u=6, v=4)


# ---------------------------------------------------------------------------- pipeline

BUILDERS = {1: Bram, 33: Hendrick, 100: Giant}


def finish(s, name):
    lo = min(v.co.z for v in s.bm.verts)
    bmesh.ops.translate(s.bm, verts=s.bm.verts[:], vec=(0, 0, -lo))
    me = bpy.data.meshes.new(name)
    s.bm.to_mesh(me)
    regions = Counter(v[s.reg] for v in s.bm.verts)
    s.bm.free()
    ca = me.color_attributes.get('Col')
    if ca is not None:
        me.color_attributes.active_color = ca
        try:
            me.color_attributes.render_color_index = list(me.color_attributes).index(ca)
        except (AttributeError, ValueError):
            pass
    return me, {s.regions[k]: n for k, n in regions.items()}, lo


def export_glb(ob, s, over, path):
    keep = list(ob.data.materials)
    ob.data.materials.clear()
    for name in s.mats:
        ob.data.materials.append(material(name, over, True))
    for o in bpy.context.scene.objects:
        o.select_set(o is ob)
    bpy.context.view_layer.objects.active = ob
    kw = dict(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=True, export_materials='EXPORT')
    for extra in (dict(export_vertex_color='MATERIAL', export_attributes=False), dict(export_vertex_color='MATERIAL'), dict(export_colors=True), {}):
        try:
            bpy.ops.export_scene.gltf(**kw, **extra)
            break
        except TypeError:
            continue
    ob.data.materials.clear()
    for m in keep:
        ob.data.materials.append(m)
    import json
    import struct
    b = open(path, 'rb').read()
    n = struct.unpack('<I', b[12:16])[0]
    j = json.loads(b[20:20 + n])
    prims = [p for m in j['meshes'] for p in m['primitives']]
    tris = sum(j['accessors'][p['indices']]['count'] // 3 for p in prims)
    colour = all('COLOR_0' in p['attributes'] for p in prims)
    return tris, colour, len(b)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    cid = int(argv[argv.index('--id') + 1]) if '--id' in argv else 100
    quick, before = '--quick' in argv, '--no-before' not in argv and '--quick' not in argv
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    out_dir = os.path.join(gb.REPO, 'tools', 'out')
    rec = next(r for r in bc.load_bestiary() if r['id'] == cid)
    size = rec['size']
    t0 = time.time()
    s = Sculpt(seed=cid)
    b = BUILDERS[cid](s, rec)
    b.build()
    tone(s, ('skin',), b.skin_col)
    cavity(s)
    craft.occlusion(s, rays=12, dist=0.03)
    lum = sorted(0.2126 * v[s.col][0] + 0.7152 * v[s.col][1] + 0.0722 * v[s.col][2] for v in verts_of(s, ('skin',)))
    if lum:
        print('CRAFTV2 skin luminance p5={:.3f} p50={:.3f} p95={:.3f}'.format(*(lum[int(q * (len(lum) - 1))] for q in (0.05, 0.5, 0.95))))
    me, regions, lo = finish(s, f'CraftV2_{cid:03d}')
    tris = gb.triangles(me)
    rt = craft.region_tris(me, s)
    print(f'CRAFTV2 #{cid:03d} {rec["name"]} tris={tris} verts={len(me.vertices)} mats={s.mats} seconds={time.time() - t0:.1f}')
    print('CRAFTV2 regions verts ' + ' '.join(f'{k}={v}' for k, v in sorted(regions.items())))
    print('CRAFTV2 regions tris ' + ' '.join(f'{k}={v} ({100 * v / tris:.0f}%)' for k, v in sorted(rt.items())))
    assert tris <= BUDGET, f'over the Quest budget: {tris} > {BUDGET}'
    for name in s.mats:
        me.materials.append(material(name, b.MAT, False))
    ob = craft.link(scene, me, f'{cid:03d}_v2', (0, 0, 0), size, s.lights)
    glb = os.path.join(out_dir, f'craft-v2-{cid:03d}.glb')
    gtris, colour, nbytes = export_glb(ob, s, b.MAT, glb)
    print(f'EXPORT glb tris={gtris} COLOR_0={colour} bytes={nbytes} -> {glb}')

    coords, blo, bhi = craft.bbox_coords([ob])
    rd.stage(scene, bhi.x - blo.x + 0.4, floor_glow=(0.45, 0.85, 0.9), wall_glow=(0.3, 0.6, 0.65), rim=(0.75, 0.95, 1.0), moon=(0.85, 0.92, 0.95))
    for o in scene.objects:
        if o.name.startswith('Rim'):
            o.location.z = bhi.z * 1.6
            o.data.energy *= 0.35
    craft.key_light(scene, Vector((0, 0, bhi.z * 0.55)), bhi.z)
    res = (1150, 1500) if not quick else (575, 750)
    craft.frame(scene, coords, 28, 6, 85)
    path = os.path.join(out_dir, f'craft-v2-{cid:03d}.png')
    craft.render(scene, path, res, 64 if not quick else 12)
    print(f'RENDER -> {path}')
    fc, fr = b.focus
    fw = Vector((fc.x, fc.y, fc.z - lo)) * size
    R = fr * size
    craft.frame(scene, [fw.x - R, fw.y - R, fw.z - R, fw.x + R, fw.y + R, fw.z + R], 22, 4, 85)
    craft.render(scene, os.path.join(out_dir, f'craft-v2-{cid:03d}-face.png'), (800, 800), 48 if not quick else 12)
    if before:
        old = bc.build_creature(rec, bc.load_map())
        old_tris = gb.triangles(old.mesh)
        w = (bhi.x - blo.x) * 0.62 + 0.05 * size
        ob.location.x = w
        for o in scene.objects:
            if o.type == 'LIGHT' and o.name.startswith(f'{cid:03d}_v2_L'):
                o.location.x += w
        ob_old = bc.place(old, scene, location=(-w, 0, 0))
        scene.camera = None
        coords2, _lo2, _hi2 = craft.bbox_coords([ob, ob_old])
        craft.frame(scene, coords2, 0, 6, 70)
        craft.render(scene, os.path.join(out_dir, f'craft-v2-{cid:03d}-before-after.png'), (1800, 1300), 48)
        print(f'BEFORE #{cid:03d} render_tris={old_tris}')
    print(f'SUMMARY id={cid} after_tris={tris} glb_tris={gtris} glb_vertex_colour={colour}')


if __name__ == '__main__':
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
