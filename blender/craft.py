# The craft bar (brief 20, design/creature-craft-study.md): The Flayed Man (#73) rebuilt with the
# lessons from the reference study, as the pattern the parts library grows toward.
#   1. Detail goes where the eye goes. The face and hands get the dense rings (concentric loops round
#      the eyes and mouth, three phalanges per finger); the thighs and back get few. The mesh is built
#      to the Quest budget and never decimated afterwards.
#   2. Form comes from anatomy. Separate muscles lie over a dark core, so every gap between two of
#      them reads as a shadow line, the way the reference's painted cavities do.
#   3. Colour lives in the mesh. A vertex colour layer holds every tone (muscle belly to tendon, pale
#      cartilage, exposed bone) and a ray-cast occlusion pass darkens it in the creases. It survives
#      the glTF export to Quest; the render shader only adds fibre bump and a wet coat on top.
#   4. Cut edges carry colour. Every edge of the skin coat and every hole in its face is raw red
#      through the thickness, like the reference's flesh-red stump rings.
#   tools/blender.sh blender/craft.py   # tools/out/craft-test.png, CRAFT-TEST.png, before/after, glb
import json
import math
import os
import random
import shutil
import struct
import sys
import time
import traceback
from collections import Counter

import bmesh
import bpy
from mathutils import Matrix, Vector, bvhtree
from mathutils import noise as mnoise

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_creatures as bc  # noqa: E402
import ghost_bodies as gb  # noqa: E402
import render_drowned as rd  # noqa: E402

TAU = 2 * math.pi
BUDGET = 19000  # the export ceiling in build_creatures (EXPORT_TRIS); the brief's hard cap is 20,000
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))


def lin(h):
    h = h.lstrip('#')
    return gb.srgb_to_linear(tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)))


def mix(a, b, t):
    t = max(0.0, min(1.0, t))
    return tuple(x + (y - x) * t for x, y in zip(a, b))


def mul(a, k):
    return tuple(x * k for x in a)


def smooth(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


def gauss(x):
    return math.exp(-x * x)


def perp(v, axis, fallback=None):
    r = v - axis * v.dot(axis)
    if r.length < 1e-5:
        return perp(fallback or X, axis, Y)
    return r.normalized()


def bez(a, m, b, n):
    return [a * (1 - t) ** 2 + m * (2 * t * (1 - t)) + b * t * t for t in (k / (n - 1) for k in range(n))]


# palette: the record's colours plus the tones an écorché needs (all linear)
REC = next(r for r in bc.load_bestiary() if r['id'] == 73)
PAL = REC['palette']
MUSCLE = lin(PAL['body'])            # raw muscle crimson
MUSCLE_HI = lin('#d24a42')           # the lit crown of a muscle belly
MUSCLE_LO = lin('#5a0a10')           # its flanks, where it dives under its neighbour
CORE = lin('#24040a')                # what shows in the gaps between muscles
TENDON = lin('#efe4cf')              # tendons white
FASCIA = lin('#d6cdd3')              # the pearly sheet over the skull and the belly
CART = lin('#e2b2aa')                # nose, ear and throat cartilage
BONE = lin(PAL['bone'])
SKIN = lin(PAL['accent'])            # the skin coat, pale tan
SKIN_LO = lin('#9a7055')
RAW = lin('#8e1c22')                 # the underside and cut edges of the skin
FAT = lin('#e6c25c')
EYE_W = lin('#e9e2d2')
VEIN = lin('#a8222a')
TEETH = lin('#e2d0a0')
GUM = lin('#b8424c')
HAIR = lin('#3a2416')
GOO = lin(PAL['fluid'])
BLOOD = lin('#3a0205')
IRIS = (0.55, 0.98, 1.0)             # the lidless stare: a cold glow against the red


# ---------------------------------------------------------------------------- the sculpt buffer

class Sculpt:
    """One bmesh for the whole creature, with a vertex colour layer (Col), a UV layer laid along
    each part (u round it in cm, v along it in cm: fibre textures follow every muscle) and a region
    tag per vertex for the density accounting."""

    def __init__(self, seed=73):
        self.bm = bmesh.new()
        self.col = self.bm.verts.layers.float_color.new('Col')
        self.reg = self.bm.verts.layers.int.new('region')
        self.uv = self.bm.loops.layers.uv.new('UVMap')
        self.mats, self.regions = [], []
        self.rng = random.Random(seed)
        self.lights = []

    def mat(self, name):
        if name not in self.mats:
            self.mats.append(name)
        return self.mats.index(name)

    def region(self, name):
        if name not in self.regions:
            self.regions.append(name)
        return self.regions.index(name)

    def surface(self, rings, cols, mat, region, closed_u=True, closed_v=False, cap0=None, cap1=None,
                ucm=None, vcm=None, recalc=True):
        """Quads between consecutive rings of points. cols[i][j] is each vertex's colour. cap0/cap1
        are (point, colour) fans that close the first and last ring."""
        bm, L, R = self.bm, self.col, self.reg
        ri, mi = self.region(region), self.mat(mat)
        vs = []
        for ring, cr in zip(rings, cols):
            row = []
            for p, c in zip(ring, cr):
                v = bm.verts.new(p)
                v[L] = (*c, 1.0)
                v[R] = ri
                row.append(v)
            vs.append(row)
        n, m = len(vs), len(vs[0])
        ucm = ucm or [1.0] * n
        vcm = vcm or [float(i) for i in range(n)]
        faces = []

        def face(quad, uvs):
            try:
                f = bm.faces.new(quad)
            except ValueError:
                return
            for loop, uv in zip(f.loops, uvs):
                loop[self.uv].uv = uv
            faces.append(f)

        for i in range(n - 1 + (1 if closed_v else 0)):
            i2 = (i + 1) % n
            v0, v1 = vcm[i], vcm[i2] if i2 else vcm[-1] + (vcm[-1] - vcm[-2])
            for j in range(m if closed_u else m - 1):
                k = (j + 1) % m
                face((vs[i][j], vs[i][k], vs[i2][k], vs[i2][j]),
                     ((j / m * ucm[i], v0), ((j + 1) / m * ucm[i], v0), ((j + 1) / m * ucm[i2], v1), (j / m * ucm[i2], v1)))
        for cap, row, sgn in ((cap0, vs[0], -1), (cap1, vs[-1], 1)):
            if cap is None:
                continue
            p = bm.verts.new(cap[0])
            p[L] = (*cap[1], 1.0)
            p[R] = ri
            for j in range(m):
                k = (j + 1) % m
                face((row[j], row[k], p) if sgn > 0 else (row[k], row[j], p), ((0, 0), (1, 0), (0.5, 1)))
        for f in faces:
            f.material_index = mi
            f.smooth = True
        if recalc:
            bmesh.ops.recalc_face_normals(bm, faces=faces)
        return vs, faces

    def sweep(self, pts, wd, mat, col, region, out=None, sides=8, back=1.0, caps=(True, True)):
        """A tube along pts with an elliptical section: w across, d along `out` (the direction away
        from the body); back < 1 flattens the side that lies on the body. col(t, a, nrm) -> rgb."""
        n = len(pts)
        tans = [(pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized() for i in range(n)]
        rings, cols, ucm, vcm, run = [], [], [], [], 0.0
        prev_n = None
        for i, p in enumerate(pts):
            T = tans[i]
            o = out[i] if isinstance(out, list) else out
            if o is None:  # parallel transport
                if prev_n is None:
                    o = perp(Z if abs(T.z) < 0.9 else X, T)
                else:
                    o = tans[i - 1].rotation_difference(T) @ prev_n
            N = perp(o, T)
            prev_n = N
            B = T.cross(N)
            w, d = wd[i]
            ring, cr = [], []
            for j in range(sides):
                a = TAU * j / sides
                ca, sa = math.cos(a), math.sin(a)
                dd = d * (back if ca < 0 else 1.0)
                ring.append(p + N * (ca * dd) + B * (sa * w))
                nrm = (N * (ca / max(dd, 1e-5)) + B * (sa / max(w, 1e-5))).normalized()
                cr.append(col(i / (n - 1), a, nrm) if callable(col) else col)
            if i:
                run += (p - pts[i - 1]).length * 100
            rings.append(ring)
            cols.append(cr)
            ucm.append(math.pi * (w + d * (1 + back) / 2) * 100)
            vcm.append(run)
        c0 = cols[0][0] if not callable(col) else col(0.0, 0.0, -tans[0])
        c1 = cols[-1][0] if not callable(col) else col(1.0, 0.0, tans[-1])
        cap0 = (pts[0] - tans[0] * min(wd[0]) * 0.6, c0) if caps[0] else None
        cap1 = (pts[-1] + tans[-1] * min(wd[-1]) * 0.6, c1) if caps[1] else None
        return self.surface(rings, cols, mat, region, cap0=cap0, cap1=cap1, ucm=ucm, vcm=vcm)

    def ellipsoid(self, c, radii, mat, col, region, rot=None, u=12, v=8):
        """col(local unit direction) -> rgb, or a colour."""
        R = rot or Matrix.Identity(3)
        rings, cols = [], []
        for i in range(1, v):
            ph = math.pi * i / v
            ring, cr = [], []
            for j in range(u):
                th = TAU * j / u
                d = Vector((math.sin(ph) * math.cos(th), math.sin(ph) * math.sin(th), -math.cos(ph)))
                ring.append(c + R @ Vector((d.x * radii[0], d.y * radii[1], d.z * radii[2])))
                cr.append(col(d) if callable(col) else col)
            rings.append(ring)
            cols.append(cr)
        bot, top = Vector((0, 0, -1)), Vector((0, 0, 1))
        return self.surface(rings, cols, mat, region,
                            cap0=(c + R @ Vector((0, 0, -radii[2])), col(bot) if callable(col) else col),
                            cap1=(c + R @ Vector((0, 0, radii[2])), col(top) if callable(col) else col))

    def torus(self, c, ax, ay, rx, ry, tw, td, mat, col, region, segs=20, sides=6):
        """A ring in the plane (ax, ay) round c, its section tw wide (in plane) and td deep (along
        ax x ay). col(ring angle, section angle) -> rgb. These are literal edge loops: the
        orbicularis muscles round the eyes and mouth."""
        nz = ax.cross(ay).normalized()
        rings, cols = [], []
        for i in range(segs):
            a = TAU * i / segs
            radial = (ax * math.cos(a) * rx + ay * math.sin(a) * ry)
            rd_ = radial.normalized()
            base = c + radial
            ring, cr = [], []
            for j in range(sides):
                b = TAU * j / sides
                ring.append(base + rd_ * (math.cos(b) * tw) + nz * (math.sin(b) * td))
                cr.append(col(a, b))
            rings.append(ring)
            cols.append(cr)
        return self.surface(rings, cols, mat, region, closed_v=True, ucm=[(tw + td) * 300] * segs,
                            vcm=[i * 0.6 for i in range(segs)])

    # -- the écorché vocabulary
    def muscle(self, a, b, w, d, out, region, mid=None, bow=0.0, belly=0.5, tendons=(0.1, 0.2), rings=7,
               sides=6, back=0.35, tone=1.0, tendon_col=TENDON, taper=0.3):
        """A fusiform muscle from origin a to insertion b: fleshy belly, white tendon at each end
        (the tendons fraction of its length), lit crown and dark flanks, fibres along its length."""
        w, d = w * 1.35, d * 1.15  # fuller than anatomy: neighbours overlap, the core shows only as grooves
        if mid is None:
            mid = a.lerp(b, 0.5) + (out * bow if bow else Vector())
        pts = bez(a, mid, b, rings)
        t0, t1 = tendons
        # put the peak at `belly`
        k = math.log(0.5) / math.log(max(0.05, min(0.95, belly)))
        jit = 0.88 + 0.24 * self.rng.random()
        hi, lo = mul(MUSCLE_HI, tone * jit), mul(MUSCLE_LO, tone * jit)

        def prof(t):
            u = (t - t0) / max(1e-3, 1 - t0 - t1)
            if u <= 0 or u >= 1:
                return taper
            return taper + (1 - taper) * math.sin(math.pi * u ** k) ** 0.75

        def tw(t):
            u = (t - t0) / max(1e-3, 1 - t0 - t1)
            edge = min(u, 1 - u)
            return 1 - smooth(edge / 0.07 + 0.5)

        wd = [(w * prof(k_ / (rings - 1)), d * prof(k_ / (rings - 1))) for k_ in range(rings)]
        outs = [out] * rings

        def col(t, ang, nrm):
            crown = max(0.0, math.cos(ang))
            m = mix(lo, hi, 0.25 + 0.75 * crown ** 1.5)
            return mix(m, tendon_col, tw(t))
        return self.sweep(pts, wd, 'flesh', col, region, out=outs, sides=sides, back=back)

    def bone(self, pts, r, region, mat='bone', col=BONE, sides=6, flat=1.0, out=None):
        n = len(pts)
        rr = r if isinstance(r, list) else [r] * n
        return self.sweep(pts, [(x, x * flat) for x in rr], mat, lambda t, a, nr: mix(mul(col, 0.8), col, 0.5 + 0.5 * math.cos(a)),
                          region, out=out, sides=sides)

    def strand(self, pts, r0, r1, mat, col, region, sides=5, bulb=0.0):
        """Tapered hanging strand (hair, drool, a drip); bulb > 0 swells the end into a drop."""
        n = len(pts)
        rr = []
        for i in range(n):
            t = i / (n - 1)
            r = r0 + (r1 - r0) * t
            if bulb:
                r += bulb * gauss((t - 0.9) / 0.08)
            rr.append(r)
        return self.sweep(pts, [(x, x) for x in rr], mat, col, region, out=None, sides=sides)

    def slab(self, P, normals, thick, col_out, col_in, keep, mat, region, rim=RAW, rim_w=2):
        """A two-sided sheet over a grid of points: the outer layer at P, the inner one `thick` behind
        it along the normals, both coloured per vertex, with quads stitched round every boundary
        (the outline and every hole) so each cut edge has real thickness. keep(i, j) -> False
        punches a hole at that quad. Vertices within rim_w rings of a cut take the rim colour."""
        bm, L, Rg = self.bm, self.col, self.reg
        ri, mi = self.region(region), self.mat(mat)
        ni, nj = len(P), len(P[0])
        quads = {(i, j) for i in range(ni - 1) for j in range(nj - 1) if keep(i, j)}
        # distance (in rings) from a cut, for the raw rim
        edge_v = set()
        for i in range(ni):
            for j in range(nj):
                around = [(i - a, j - b) for a in (0, 1) for b in (0, 1)]
                if any(q not in quads for q in around):
                    edge_v.add((i, j))
        dist = {}
        for i in range(ni):
            for j in range(nj):
                dist[(i, j)] = min((abs(i - a) + abs(j - b) for a, b in edge_v), default=99) if edge_v else 99
        lay = {}
        for side, off, colf in ((0, 0.0, col_out), (1, -thick, col_in)):
            for i in range(ni):
                for j in range(nj):
                    v = bm.verts.new(P[i][j] + normals[i][j] * off)
                    c = colf(i, j)
                    dd = dist[(i, j)]
                    if dd < rim_w:
                        c = mix(c, rim, 1 - dd / rim_w * 0.6)
                    v[L] = (*c, 1.0)
                    v[Rg] = ri
                    lay[(side, i, j)] = v
        faces = []

        def face(vv, uv):
            try:
                f = bm.faces.new(vv)
            except ValueError:
                return
            for loop, u in zip(f.loops, uv):
                loop[self.uv].uv = u
            f.material_index = mi
            f.smooth = True
            faces.append(f)
        for (i, j) in quads:
            uv = ((j, i), (j + 1, i), (j + 1, i + 1), (j, i + 1))
            o = [lay[(0, i, j)], lay[(0, i, j + 1)], lay[(0, i + 1, j + 1)], lay[(0, i + 1, j)]]
            face(o, uv)
            inn = [lay[(1, i + 1, j)], lay[(1, i + 1, j + 1)], lay[(1, i, j + 1)], lay[(1, i, j)]]
            face(inn, uv[::-1])
        # stitch every boundary edge (an edge of exactly one kept quad)
        edges = Counter()
        owner = {}
        for (i, j) in quads:
            for e in (((i, j), (i, j + 1)), ((i, j + 1), (i + 1, j + 1)), ((i + 1, j + 1), (i + 1, j)), ((i + 1, j), (i, j))):
                key = frozenset(e)
                edges[key] += 1
                owner[key] = e
        for key, cnt in edges.items():
            if cnt != 1:
                continue
            a, b = owner[key]
            face([lay[(0,) + b], lay[(0,) + a], lay[(1,) + a], lay[(1,) + b]], ((0, 0), (1, 0), (1, 0.3), (0, 0.3)))
        bmesh.ops.recalc_face_normals(bm, faces=faces)
        return faces


# ---------------------------------------------------------------------------- the anatomy

class Flayed:
    """The Flayed Man at height 1.0 (the pipeline's unit; the record's size scales him), front -Y,
    his left +X. A gentleman's stroll: weight on the right leg, the left foot forward, the left
    forearm held out level with his own skin folded over it, the right arm hanging and dripping."""

    def __init__(self, s):
        self.s = s
        self.hc = Vector((0, -0.004, 0.93))
        self.ha, self.hb, self.hh = 0.054, 0.064, 0.07
        self.arm = {
            'l': dict(S=Vector((0.12, 0.005, 0.80)), E=Vector((0.152, 0.03, 0.65)), W=Vector((0.142, -0.118, 0.628)),
                      palm=Vector((-0.6, 0.0, 0.8)), curl=(0.35, 0.55, 0.45), up_thumb=True),
            'r': dict(S=Vector((-0.12, 0.005, 0.80)), E=Vector((-0.148, 0.022, 0.648)), W=Vector((-0.158, -0.012, 0.505)),
                      palm=Vector((1.0, 0.0, 0.0)), curl=(0.25, 0.5, 0.4), up_thumb=False),
        }
        self.leg = {
            'l': dict(H=Vector((0.075, 0.0, 0.49)), K=Vector((0.071, -0.03, 0.27)), A=Vector((0.068, -0.04, 0.052))),
            'r': dict(H=Vector((-0.075, 0.0, 0.49)), K=Vector((-0.072, 0.012, 0.27)), A=Vector((-0.076, 0.034, 0.052))),
        }

    # -- torso
    TZ = [(0.465, 0.062, 0.05), (0.49, 0.088, 0.062), (0.53, 0.093, 0.062), (0.57, 0.08, 0.053), (0.62, 0.085, 0.057),
          (0.67, 0.097, 0.065), (0.72, 0.103, 0.068), (0.76, 0.104, 0.064), (0.79, 0.096, 0.058), (0.815, 0.074, 0.048),
          (0.84, 0.04, 0.034)]

    def prof(self, z):
        T = self.TZ
        if z <= T[0][0]:
            return T[0][1], T[0][2]
        for a, b in zip(T, T[1:]):
            if z <= b[0]:
                u = smooth((z - a[0]) / (b[0] - a[0]))
                return a[1] + (b[1] - a[1]) * u, a[2] + (b[2] - a[2]) * u
        return T[-1][1], T[-1][2]

    def T(self, z, d, off=0.0):
        """Point on the torso core at height z, angle d from the front (+ toward his left), pushed
        out by off along the normal. Returns (point, normal)."""
        rx, ry = self.prof(z)
        ry *= 1.06 if math.cos(d) < 0 else 1.0
        p = Vector((rx * math.sin(d), -ry * math.cos(d), z))
        n = Vector((math.sin(d) / rx, -math.cos(d) / ry, 0)).normalized()
        return p + n * off, n

    def torso(self):
        s = self.s
        zs = [0.465 + (0.84 - 0.465) * k / 10 for k in range(11)]
        segs = 18
        rings, cols = [], []
        for z in zs:
            ring, cr = [], []
            for j in range(segs):
                d = TAU * j / segs
                p, _n = self.T(z, d)
                ring.append(p)
                front = math.cos(d)
                sheath = smooth((front - 0.75) / 0.15) * smooth((z - 0.52) / 0.03) * smooth((0.715 - z) / 0.03)
                cr.append(mix(CORE, FASCIA, sheath * 0.85))  # the rectus sheath shows between the blocks
            rings.append(ring)
            cols.append(cr)
        s.surface(rings, cols, 'flesh', 'torso', cap0=(Vector((0, 0, 0.455)), CORE), cap1=(Vector((0, 0.005, 0.845)), CORE))
        for sg in (1, -1):
            self.torso_side(sg)
        # sternum and linea alba: bone and tendon down the midline
        s.bone([self.T(z, 0.0, 0.004)[0] for z in (0.795, 0.76, 0.725, 0.69)], [0.007, 0.009, 0.008, 0.005], 'torso',
               flat=0.45, out=-Y)
        s.sweep([self.T(z, 0.0, 0.006)[0] for z in (0.69, 0.62, 0.56, 0.5)], [(0.0045, 0.002)] * 4, 'flesh', TENDON, 'torso',
                out=-Y, sides=5)
        for k in range(3):  # spinous processes down the back
            z = 0.8 - k * 0.07
            p, n = self.T(z, math.pi, 0.003)
            s.ellipsoid(p, (0.006, 0.006, 0.009), 'bone', BONE, 'torso', u=6, v=4)

    def torso_side(self, sg):
        s, T = self.s, self.T
        L = self.arm['l' if sg > 0 else 'r']
        S = L['S']
        # pectoralis major: a fan of four strands from sternum and clavicle to the humerus
        ins = S + Vector((-sg * 0.012, -0.03, -0.035))
        for z, d, w in ((0.783, 0.42, 0.022), (0.735, 0.1, 0.026), (0.684, 0.26, 0.024)):
            a, n = T(z, sg * d, 0.002)
            s.muscle(a, ins, w, 0.013, n, 'torso', bow=0.004, belly=0.4, tendons=(0.0, 0.18), rings=7, sides=6, back=0.3)
        # deltoid: three heads wrapping the shoulder joint into the arm
        U = (L['E'] - S).normalized()
        dt = S + U * 0.07 + perp(sg * X, U) * 0.016
        for o, out in ((S + Vector((-sg * 0.026, -0.032, 0.01)), Vector((sg * 0.3, -1, 0.4))),
                       (S + Vector((sg * 0.006, 0.0, 0.03)), Vector((sg, 0, 0.5))),
                       (S + Vector((-sg * 0.022, 0.034, 0.012)), Vector((sg * 0.3, 1, 0.4)))):
            out = out.normalized()
            s.muscle(o, dt, 0.019, 0.014, out, 'torso', mid=S + out * 0.04 + U * 0.02, belly=0.4, tendons=(0.03, 0.15),
                     rings=7, sides=7, back=0.4)
        # clavicle: the S-curved bone above the pectoral
        cl = [Vector((sg * 0.012, -0.058, 0.805)), Vector((sg * 0.05, -0.062, 0.81)), Vector((sg * 0.085, -0.045, 0.818)),
              S + Vector((-sg * 0.01, -0.012, 0.022))]
        s.bone(cl, [0.0055, 0.006, 0.0055, 0.006], 'torso')
        # trapezius: neck to shoulder (the gentleman's slope), back to the scapula
        s.muscle(Vector((sg * 0.016, 0.025, 0.875)), S + Vector((-sg * 0.01, 0.008, 0.025)), 0.022, 0.01, Vector((sg * 0.5, 0.4, 1)).normalized(),
                 'torso', mid=Vector((sg * 0.06, 0.03, 0.85)), tendons=(0.15, 0.15), rings=6, sides=6)
        s.muscle(Vector((0, 0.07, 0.75)), S + Vector((-sg * 0.02, 0.03, 0.015)), 0.03, 0.008, Y, 'torso', tendons=(0.2, 0.1), rings=6, sides=6)
        # latissimus: lower back round to the armpit
        a, n = T(0.585, sg * 2.6, 0.002)
        s.muscle(a, S + Vector((-sg * 0.018, 0.015, -0.06)), 0.04, 0.01, n, 'torso', mid=T(0.68, sg * 2.0, 0.012)[0],
                 tendons=(0.12, 0.15), rings=6, sides=6)
        # serratus anterior: four fingers on the ribs under the arm
        for k, z in enumerate((0.708, 0.678, 0.648)):
            a, n = T(z, sg * 0.98, 0.001)
            b, _ = T(0.715 + 0.006 * k, sg * 1.42, 0.004)
            s.muscle(a, b, 0.009, 0.006, n, 'torso', tendons=(0.05, 0.25), rings=5, sides=6, tone=0.92)
        # external oblique: ribs to the iliac crest and into the belly sheath
        a, n = T(0.67, sg * 1.05, 0.002)
        s.muscle(a, T(0.53, sg * 0.82, 0.006)[0], 0.026, 0.01, n, 'torso', mid=T(0.6, sg * 1.05, 0.012)[0],
                 tendons=(0.05, 0.12), rings=6, sides=6)
        s.muscle(T(0.645, sg * 1.25, 0.002)[0], T(0.575, sg * 0.5, 0.004)[0], 0.02, 0.009, n, 'torso', tendons=(0.05, 0.3),
                 rings=6, sides=6, tone=0.95)
        s.bone([T(0.54, sg * a_, 0.008)[0] for a_ in (0.75, 1.0, 1.25)], 0.005, 'torso')  # the iliac crest
        # rectus abdominis: four blocks a side, white inscriptions between them
        for zc, hz in ((0.69, 0.017), (0.652, 0.017), (0.613, 0.018), (0.56, 0.03)):
            a, n = T(zc + hz, sg * 0.27, 0.004)
            b, _ = T(zc - hz, sg * 0.25, 0.004)
            s.muscle(a, b, 0.02, 0.01, n, 'torso', bow=0.004, tendons=(0.0, 0.0), rings=5, sides=6, back=0.4, taper=0.55)
        # glutes
        s.muscle(Vector((sg * 0.02, 0.066, 0.545)), Vector((sg * 0.095, 0.02, 0.45)), 0.045, 0.025, Vector((sg * 0.3, 1, -0.1)).normalized(),
                 'torso', bow=0.01, tendons=(0.05, 0.15), sides=7)
        s.muscle(T(0.535, sg * 1.35, 0.0)[0], Vector((sg * 0.098, 0.005, 0.475)), 0.03, 0.014, Vector((sg, 0.2, 0)).normalized(),
                 'torso', tendons=(0.05, 0.2), sides=6)

    # -- neck and head
    def head_point(self, d):
        """The deformed skull for a unit direction d (front -Y)."""
        x, y, z = d
        a, b, h = self.ha, self.hb, self.hh
        Xx, Yy, Zz = x * a, y * b, z * h
        if z < 0:
            Xx *= 1 - 0.3 * (-z) ** 1.3
            if y < 0:
                Yy *= 1 - 0.1 * (-z)
        if y > 0:
            Yy *= 1.08
        else:
            Yy *= 0.9
            Yy -= 0.006 * gauss((z - 0.33) / 0.1) * gauss(x / 0.55)        # brow ridge
            for sg in (1, -1):
                Yy += 0.011 * gauss((x - sg * 0.37) / 0.16) * gauss((z - 0.12) / 0.13)  # sockets
        Xx *= 1 + 0.07 * gauss((z + 0.02) / 0.15) * gauss((y + 0.55) / 0.35)           # cheekbones
        return self.hc + Vector((Xx, Yy, Zz))

    def hn(self, d):
        return Vector((d.x / self.ha, d.y / self.hb, d.z / self.hh)).normalized()

    def HP(self, x, z, off=0.0, y=None):
        """Point on the face for face coordinates x (+ his left), z (+ up), both in -1..1."""
        if y is None:
            y = -math.sqrt(max(0.02, 1 - x * x - z * z))
        d = Vector((x, y, z)).normalized()
        n = self.hn(d)
        return self.head_point(d) + n * off, n

    def neck_head(self):
        s = self.s
        s.sweep([Vector((0, 0.008, 0.82)), Vector((0, 0.004, 0.855)), Vector((0, 0.0, 0.89))], [(0.03, 0.028)] * 3, 'flesh',
                CORE, 'head', sides=10, caps=(False, False))
        for sg in (1, -1):  # sternocleidomastoid: mastoid to sternum, the rope either side of the throat
            s.muscle(Vector((sg * 0.042, 0.014, 0.9)), Vector((sg * 0.01, -0.05, 0.808)), 0.008, 0.0075,
                     Vector((sg * 0.6, -0.8, 0)).normalized(), 'head', bow=0.008, tendons=(0.12, 0.25), rings=8, sides=6)
        for k in range(3):  # trachea rings and the thyroid cartilage
            z = 0.822 + k * 0.012
            s.torus(Vector((0, -0.024, z)), X, Y, 0.0105, 0.0095, 0.0024, 0.003, 'flesh',
                    lambda a, b: mix(mul(CART, 0.75), CART, 0.5 + 0.5 * math.cos(b)), 'head', segs=10, sides=4)
        s.ellipsoid(Vector((0, -0.033, 0.868)), (0.011, 0.007, 0.01), 'flesh', CART, 'head', u=8, v=6)
        self.skull()
        self.face()

    def skull(self):
        """The head core, lathed round the face axis: its rings are concentric round the nose, so
        the loops crowd the face (rings spaced by phi^1.5) and thin out over the back."""
        s = self.s
        N, segs = 15, 24
        rings, cols = [], []
        for k in range(1, N):
            ph = math.pi * (k / N) ** 1.35
            ring, cr = [], []
            for j in range(segs):
                th = TAU * j / segs
                d = Vector((math.sin(ph) * math.cos(th), -math.cos(ph), math.sin(ph) * math.sin(th)))
                ring.append(self.head_point(d))
                galea = smooth((d.z - 0.3) / 0.3) * smooth((d.y + 0.55) / 0.3)  # the pearly cap over the skull
                face_red = mix(mul(MUSCLE_LO, 0.8), MUSCLE, 0.4)
                cr.append(mix(face_red if d.y < 0 else CORE, FASCIA, galea))
            rings.append(ring)
            cols.append(cr)
        s.surface(rings, cols, 'flesh', 'head', cap0=(self.head_point(Vector((0, -1, 0))), MUSCLE_LO),
                  cap1=(self.head_point(Vector((0, 1, 0))), FASCIA))

    def face(self):
        s, HP = self.s, self.HP
        for sg in (1, -1):
            # the lidless eye: full white ball, bloodshot where the lids were, glowing iris
            ec, en = HP(sg * 0.37, 0.12, -0.004)
            fwd = Vector((sg * 0.12, -1, -0.04)).normalized()
            R = fwd.to_track_quat('Z', 'Y').to_matrix()
            r = 0.0118

            def eye_col(d, fwd_local=Vector((0, 0, 1))):
                ang = math.degrees(math.acos(max(-1, min(1, d.z))))
                vein = 0.5 + 0.5 * math.sin(9 * math.atan2(d.y, d.x) + 3 * d.z)
                red = smooth((ang - 45) / 30) * 0.7 + smooth((ang - 30) / 40) * (vein ** 6) * 0.9
                return mix(EYE_W, VEIN, red)
            s.ellipsoid(ec, (r, r, r), 'eye', eye_col, 'head', rot=R, u=14, v=9)
            s.ellipsoid(ec + fwd * (r * 0.9), (r * 0.5, r * 0.5, r * 0.16), 'iris', IRIS, 'head', rot=R, u=12, v=4)
            s.ellipsoid(ec + fwd * (r * 1.02), (r * 0.2, r * 0.2, r * 0.08), 'pupil', (0.01, 0.01, 0.01), 'head', rot=R, u=8, v=4)
            s.lights.append((ec + fwd * 0.012, IRIS, 0.05))
            # orbicularis oculi: the ring muscle round the socket, fibres following the ring
            ax, ay = perp(X, en), perp(Z, en)
            s.torus(ec + en * 0.0045, ax, ay, 0.0175, 0.0152, 0.0052, 0.0034, 'flesh',
                    lambda a, b: mix(MUSCLE_LO, MUSCLE_HI, 0.35 + 0.5 * max(0, math.sin(b))) if math.cos(b) > -0.3 else mul(RAW, 0.5),
                    'head', segs=22, sides=6)
            # frontalis up into the pale galea
            s.muscle(HP(sg * 0.3, 0.34, 0.002)[0], HP(sg * 0.24, 0.8, 0.0)[0], 0.02, 0.005, HP(sg * 0.27, 0.55)[1], 'head',
                     mid=HP(sg * 0.28, 0.58, 0.004)[0], tendons=(0.0, 0.35), rings=7, sides=6, tendon_col=FASCIA)
            # temporalis fan on the side of the head into the jaw
            ins = self.head_point(Vector((sg * 0.88, -0.42, -0.12)).normalized())
            for k in range(2):
                o = self.head_point(Vector((sg * 0.82, -0.2 + 0.45 * k, 0.55)).normalized())
                n = self.hn(Vector((sg * 0.9, -0.05 + 0.3 * k, 0.3)).normalized())
                s.muscle(o, ins, 0.02, 0.006, n, 'head', bow=0.006, tendons=(0.12, 0.2), rings=7, sides=6, tendon_col=FASCIA)
            # zygomatic arch: bare bone from cheekbone to ear
            arch = [self.head_point(Vector((sg * x_, y_, -0.06)).normalized()) + self.hn(Vector((sg, -0.3, 0)).normalized()) * 0.003
                    for x_, y_ in ((0.68, -0.72), (0.85, -0.45), (0.95, -0.12))]
            s.bone(arch, [0.0042, 0.0038, 0.0035], 'head')
            # masseter: arch to the angle of the jaw, its top tendon pearly
            s.muscle(self.head_point(Vector((sg * 0.84, -0.48, -0.12)).normalized()),
                     self.head_point(Vector((sg * 0.72, -0.3, -0.8)).normalized()), 0.015, 0.009,
                     Vector((sg, -0.4, 0)).normalized(), 'head', tendons=(0.22, 0.08), rings=7, sides=6)
            # zygomaticus major and levator labii: cheek to the mouth corner and upper lip
            s.muscle(HP(sg * 0.62, -0.08, 0.002)[0], HP(sg * 0.3, -0.45, 0.004)[0], 0.0065, 0.0045, HP(sg * 0.48, -0.25)[1], 'head',
                     tendons=(0.08, 0.1), rings=6, sides=6)
            s.muscle(HP(sg * 0.26, -0.02, 0.003)[0], HP(sg * 0.12, -0.36, 0.005)[0], 0.006, 0.004, HP(sg * 0.2, -0.2)[1], 'head',
                     tendons=(0.08, 0.1), rings=6, sides=6)
            # the ear: cartilage only, a helix round a concha
            ec_ = self.head_point(Vector((sg, 0.08, 0.05)).normalized()) + X * sg * 0.004
            ey, ez = Vector((0, 1, 0.1)).normalized(), Z
            helix = [ec_ + ey * (math.cos(t) * 0.011) + ez * (math.sin(t) * 0.018) + X * sg * (0.004 * math.sin(t * 0.5 + 0.8))
                     for t in [(-0.45 + 1.7 * k / 8) * math.pi for k in range(9)]]
            s.sweep(helix, [(0.0034, 0.0022)] * 9, 'flesh', lambda t, a, n: mix(mul(CART, 0.7), CART, 0.5 + 0.5 * math.cos(a)),
                    'head', out=X * sg, sides=5)
            s.ellipsoid(ec_ - X * sg * 0.002, (0.003, 0.008, 0.011), 'flesh', mul(CART, 0.6), 'head', u=8, v=5)
        # nose: the cartilage left standing, open nostrils
        s.sweep([HP(0, 0.2, 0.002)[0], HP(0, 0.02, 0.009)[0], HP(0, -0.13, 0.017)[0]], [(0.006, 0.005), (0.007, 0.006), (0.0075, 0.006)],
                'flesh', lambda t, a, n: mix(mul(CART, 0.75), CART, 0.5 + 0.5 * math.cos(a)), 'head', out=-Y, sides=6)
        for sg in (1, -1):
            s.ellipsoid(HP(sg * 0.1, -0.2, 0.008)[0], (0.0065, 0.006, 0.005), 'flesh', CART, 'head', u=8, v=5)
            s.ellipsoid(HP(sg * 0.055, -0.24, 0.009)[0] + Vector((0, -0.003, -0.002)), (0.0032, 0.003, 0.0026), 'flesh',
                        mul(CORE, 0.3), 'head', u=6, v=4)
        # mouth: lipless, the orbicularis oris ring round bared teeth and gums
        mc, mn = HP(0, -0.46, 0.003)
        ax, ay = perp(X, mn), perp(Z, mn)
        s.torus(mc, ax, ay, 0.0215, 0.0125, 0.0055, 0.004, 'flesh',
                lambda a, b: mix(MUSCLE_LO, MUSCLE_HI, 0.3 + 0.6 * max(0, math.sin(b))) if math.cos(b) > -0.2 else GUM,
                'head', segs=20, sides=6)
        s.ellipsoid(mc + mn * -0.008, (0.017, 0.008, 0.009), 'flesh', mul(CORE, 0.25), 'head', u=10, v=6)
        for row, dz in ((0, 0.0034), (1, -0.0036)):
            s.sweep([mc + ax * (math.sin(p) * 0.0175) - mn * (0.006 * (1 - math.cos(p))) + ay * (dz * 1.9) for p in
                     (-0.85, -0.42, 0.0, 0.42, 0.85)], [(0.0022, 0.002)] * 5, 'flesh', GUM, 'head', out=mn, sides=5)
            for k in range(8):
                p = -0.78 + 1.56 * k / 7
                pos = mc + ax * (math.sin(p) * 0.0168) - mn * (0.0055 * (1 - math.cos(p)) + 0.001) + ay * dz
                w = 0.0026 if abs(k - 3.5) < 1.2 else 0.0022
                s.ellipsoid(pos, (w, 0.0022, 0.0034), 'bone', TEETH, 'head', u=5, v=3)
        s.ellipsoid(HP(0, -0.8, 0.0)[0], (0.013, 0.007, 0.009), 'flesh', MUSCLE, 'head', u=8, v=6)  # mentalis
        jaw = [self.head_point(Vector((x_, y_, -0.82)).normalized()) + Vector((0, 0, -0.002)) for x_, y_ in
               ((-0.72, -0.25), (-0.45, -0.75), (0.0, -0.95), (0.45, -0.75), (0.72, -0.25))]
        s.bone(jaw, [0.0035, 0.0042, 0.0048, 0.0042, 0.0035], 'head')  # the mandible's lower edge, bare

    # -- arms and hands
    def arms(self):
        for side, sg in (('l', 1), ('r', -1)):
            self.one_arm(side, sg)

    def one_arm(self, side, sg):
        s, A = self.s, self.arm[side]
        S, E, W = A['S'], A['E'], A['W']
        U = (E - S).normalized()
        F = (W - E).normalized()
        front_u = perp(-Y, U)
        lat_u = perp(sg * X, U)
        palm = perp(A['palm'], F)
        thumb = F.cross(palm).normalized()
        if (A['up_thumb'] and thumb.z < 0) or (not A['up_thumb'] and thumb.y > 0):
            thumb = -thumb
        dors = -palm
        lat_f = perp(sg * X, F)
        s.sweep([S, S.lerp(E, 0.5), E], [(0.021, 0.021), (0.02, 0.02), (0.018, 0.018)], 'flesh', CORE, 'arms', sides=8)
        s.sweep([E, E.lerp(W, 0.5), W], [(0.017, 0.017), (0.015, 0.013), (0.012, 0.009)], 'flesh', CORE, 'arms', sides=8, out=palm)
        # upper arm
        s.muscle(S + U * 0.035 + front_u * 0.014, E + F * 0.025 + palm * 0.006, 0.017, 0.017, front_u, 'arms',
                 mid=S.lerp(E, 0.5) + front_u * 0.024, belly=0.55, tendons=(0.05, 0.22), sides=8)          # biceps
        s.muscle(S + U * 0.03 - front_u * 0.018, E - front_u * 0.013 + U * 0.004, 0.02, 0.016, -front_u, 'arms',
                 mid=S.lerp(E, 0.45) - front_u * 0.026, belly=0.4, tendons=(0.05, 0.32), sides=8)          # triceps long
        s.muscle(S + U * 0.04 + lat_u * 0.015 - front_u * 0.008, E - front_u * 0.012, 0.013, 0.012, (lat_u - front_u).normalized(),
                 'arms', mid=S.lerp(E, 0.5) + lat_u * 0.02 - front_u * 0.014, tendons=(0.05, 0.3), sides=6)  # triceps lateral
        s.muscle(S.lerp(E, 0.45) + lat_u * 0.016, E + F * 0.02 + front_u * 0.004, 0.011, 0.009, lat_u, 'arms',
                 tendons=(0.05, 0.15), sides=6)                                                            # brachialis
        s.ellipsoid(E - front_u * 0.017, (0.0085, 0.0085, 0.0085), 'bone', BONE, 'arms', u=8, v=6)        # olecranon
        for k in (1, -1):
            s.ellipsoid(E + lat_u * (0.017 * k), (0.005,) * 3, 'bone', BONE, 'arms', u=6, v=4)          # epicondyles
        # forearm: the muscles run into long tendons at the wrist
        el, em = E + lat_u * 0.015, E - lat_u * 0.015
        for o, i, out, w, d in (
                (S.lerp(E, 0.72) + lat_u * 0.017, W + thumb * 0.01, thumb, 0.013, 0.013),                  # brachioradialis
                (el, W + dors * 0.008 + thumb * 0.005, (dors + thumb).normalized(), 0.011, 0.011),        # ext. carpi radialis
                (el + dors * 0.009 - thumb * 0.004, W + dors * 0.009 - thumb * 0.003, dors, 0.014, 0.011), # extensors
                (em + palm * 0.01, W + palm * 0.009, palm, 0.015, 0.012),                                  # flexors
                (em - thumb * 0.01, W - thumb * 0.009 + palm * 0.003, (palm - thumb).normalized(), 0.01, 0.01)):
            s.muscle(o, i, w, d, out, 'arms', bow=0.006, belly=0.35, tendons=(0.03, 0.36), rings=7, sides=6, taper=0.22)
        return self.hand(W, F, palm, thumb, A['curl'], sg)

    def hand(self, W, F, palm, thumb, curl, sg):
        """Dense where it is looked at: four fingers of three phalanges with knuckles, a thumb, and
        the extensor tendons standing white over the back of the hand."""
        s = self.s
        dors = -palm
        pc = W + F * 0.026
        s.sweep([W + F * 0.004, pc, W + F * 0.05], [(0.016, 0.007), (0.021, 0.0085), (0.02, 0.0075)], 'flesh',
                lambda t, a, n: mix(MUSCLE_LO, MUSCLE, 0.5 + 0.5 * n.dot(palm)), 'hands', out=palm, sides=8)
        s.ellipsoid(W + F * 0.018 + thumb * 0.012 + palm * 0.006, (0.009, 0.006, 0.013), 'flesh', MUSCLE, 'hands',
                    rot=Matrix((thumb, palm, F)).transposed(), u=8, v=6)  # thenar pad
        tips = []
        for i, (off, scale) in enumerate(((1.5, 0.95), (0.5, 1.0), (-0.5, 0.95), (-1.5, 0.8))):
            K = W + F * 0.052 + thumb * (off * 0.0098)
            s.sweep([W + F * 0.006 + thumb * (off * 0.004) + dors * 0.006, W + F * 0.03 + thumb * (off * 0.007) + dors * 0.008,
                     K + dors * 0.007], [(0.0019, 0.0014)] * 3, 'flesh', TENDON, 'hands', out=dors, sides=4)  # extensor tendon
            s.ellipsoid(K + dors * 0.004, (0.0045, 0.004, 0.004), 'bone', BONE, 'hands', u=6, v=4)  # knuckle
            pts, d, p = [K], F.copy(), K
            spread = Matrix.Rotation(0.06 * off, 3, palm)
            d = spread @ d
            bend = 1 if (Matrix.Rotation(0.3, 3, thumb) @ F).dot(palm) > 0 else -1  # toward the palm
            for L, c in zip((0.024, 0.016, 0.012), curl):
                d = (Matrix.Rotation(bend * c * (1 + 0.1 * i), 3, thumb) @ d).normalized()
                q = p + d * L * scale
                pts += [p.lerp(q, 0.5), q]
                p = q
            radii = [0.0058, 0.0056, 0.0053, 0.005, 0.0047, 0.0043, 0.0036]
            s.sweep(pts, [(r * scale, r * scale * 0.92) for r in radii], 'flesh',
                    lambda t, a, n: mix(mix(MUSCLE_LO, MUSCLE_HI, 0.4 + 0.4 * max(0, n.dot(dors))), TENDON,
                                        smooth((n.dot(dors) - 0.55) / 0.3) * 0.85), 'hands', out=dors, sides=6)
            tips.append(p)
        tb = W + F * 0.012 + thumb * 0.018 + palm * 0.004
        d, p, pts = (F * 0.6 + thumb * 0.6 + palm * 0.3).normalized(), tb, [tb]
        for L in (0.02, 0.017, 0.013):
            d = (d + palm * 0.25).normalized()
            q = p + d * L
            pts += [p.lerp(q, 0.5), q]
            p = q
        s.sweep(pts, [(r, r * 0.9) for r in (0.0075, 0.007, 0.0066, 0.006, 0.0055, 0.0048, 0.004)], 'flesh',
                lambda t, a, n: mix(MUSCLE_LO, MUSCLE_HI, 0.4 + 0.4 * max(0, n.dot(dors))), 'hands', out=dors, sides=6)
        tips.append(p)
        return tips

    # -- legs and feet
    def legs(self):
        for side, sg in (('l', 1), ('r', -1)):
            self.one_leg(side, sg)

    def one_leg(self, side, sg):
        s, G = self.s, self.leg[side]
        H, K, A = G['H'], G['K'], G['A']
        U = (K - H).normalized()
        D = (A - K).normalized()
        fr, lat = perp(-Y, U), perp(sg * X, U)
        med = -lat
        frd, latd = perp(-Y, D), perp(sg * X, D)
        s.sweep([H + Z * 0.01, H.lerp(K, 0.5), K], [(0.04, 0.04), (0.034, 0.034), (0.025, 0.025)], 'flesh', CORE, 'legs', sides=8)
        s.sweep([K, K.lerp(A, 0.5), A], [(0.024, 0.024), (0.019, 0.02), (0.012, 0.012)], 'flesh', CORE, 'legs', sides=8)
        pat = K + fr * 0.028 + Z * 0.004
        s.muscle(H + fr * 0.03 + Z * 0.025, pat + Z * 0.012, 0.022, 0.02, fr, 'legs', bow=0.008, belly=0.45, tendons=(0.06, 0.16),
                 sides=8)                                                                             # rectus femoris
        s.muscle(H + lat * 0.036 - Z * 0.015, pat + lat * 0.016 + Z * 0.02, 0.028, 0.02, (lat + fr * 0.5).normalized(), 'legs',
                 bow=0.01, belly=0.5, tendons=(0.08, 0.15), sides=8)                                   # vastus lateralis
        s.muscle(H.lerp(K, 0.45) + med * 0.022 + fr * 0.012, pat + med * 0.016 + Z * 0.006, 0.022, 0.02, (med + fr).normalized(),
                 'legs', belly=0.72, tendons=(0.05, 0.12), sides=8)                                    # vastus medialis
        s.muscle(H + lat * 0.034 + fr * 0.03 + Z * 0.03, K + med * 0.03 - Z * 0.035, 0.009, 0.005, fr, 'legs',
                 mid=H.lerp(K, 0.5) + med * 0.02 + fr * 0.036, tendons=(0.03, 0.12), rings=9, sides=6)  # sartorius
        s.muscle(Vector((sg * 0.022, -0.012, 0.475)), H.lerp(K, 0.72) + med * 0.022, 0.026, 0.018, (med + fr * 0.3).normalized(),
                 'legs', tendons=(0.08, 0.15), sides=6)                                                # adductors
        s.muscle(H - fr * 0.03 - Z * 0.02, K - fr * 0.022 - Z * 0.02, 0.03, 0.017, -fr, 'legs', bow=0.008, tendons=(0.1, 0.25),
                 sides=6)                                                                              # hamstrings
        s.sweep([H + lat * 0.046 + Z * 0.02, H.lerp(K, 0.5) + lat * 0.04, K + lat * 0.028], [(0.011, 0.0035)] * 3, 'flesh',
                lambda t, a, n: mix(mul(MUSCLE_LO, 1.2), FASCIA, 0.45 + 0.25 * math.cos(a)), 'legs', out=lat, sides=5)  # IT band
        s.ellipsoid(pat, (0.012, 0.007, 0.015), 'bone', BONE, 'legs', u=8, v=6)                        # patella
        tub = K + frd * 0.022 - D * 0.045
        s.sweep([pat - Z * 0.012, tub], [(0.0075, 0.004)] * 2, 'flesh', TENDON, 'legs', out=frd, sides=5)  # patellar ligament
        # the tibia's crest, bare down the front of the shin
        s.bone([K.lerp(A, t_) + frd * (0.021 - 0.008 * t_) - latd * 0.006 for t_ in (0.2, 0.45, 0.7, 0.9)],
               [0.0042, 0.0046, 0.004, 0.0036], 'legs', flat=0.6, out=frd)
        s.muscle(K + frd * 0.018 + latd * 0.015 - D * 0.04, A + frd * 0.014 - latd * 0.002, 0.014, 0.013, (frd + latd).normalized(),
                 'legs', belly=0.35, tendons=(0.03, 0.45), sides=6)                                    # tibialis anterior
        heel = Vector((A.x, A.y + 0.024, 0.02))
        for k in (1, -1):                                                                              # gastrocnemius
            s.muscle(K - frd * 0.02 + latd * (0.014 * k) + Z * 0.02, heel + Z * 0.012, 0.02, 0.021, (-frd + latd * 0.4 * k).normalized(),
                     'legs', bow=0.012, belly=0.28, tendons=(0.04, 0.42), sides=8)
        for k in (1, -1):
            s.ellipsoid(A + latd * (0.016 * k), (0.006,) * 3, 'bone', BONE, 'legs', u=6, v=4)        # malleoli
        # foot: a wedge to the ball, extensor tendons over the top, five toes
        ball = Vector((A.x + sg * 0.003, A.y - 0.07, 0.011))
        s.sweep([heel - Z * 0.006, Vector((A.x, A.y - 0.015, 0.024)), ball], [(0.017, 0.014), (0.022, 0.016), (0.025, 0.009)], 'flesh',
                lambda t, a, n: mix(MUSCLE_LO, MUSCLE, 0.4 + 0.5 * max(0, n.z)), 'feet', out=Z, sides=8)
        for k in range(5):
            o = k - 2
            toe0 = ball + Vector((-sg * o * 0.0085, 0.004, 0.0))
            L = (0.026, 0.022, 0.02, 0.018, 0.015)[k]
            r = (0.0062, 0.0048, 0.0044, 0.0041, 0.0038)[k]
            s.sweep([A + Vector((-sg * o * 0.003, -0.014, -0.012)), toe0 + Z * 0.008], [(0.0014, 0.0011)] * 2, 'flesh', TENDON, 'feet',
                    out=Z, sides=4)
            s.sweep([toe0, toe0 + Vector((0, -L * 0.5, -0.002)), toe0 + Vector((0, -L, -0.005))], [(r, r * 0.8), (r * 0.9, r * 0.7), (r * 0.75, r * 0.6)],
                    'flesh', lambda t, a, n: mix(MUSCLE_LO, MUSCLE, 0.5 + 0.4 * max(0, n.z)), 'feet', out=Z, sides=6)

    # -- his skin, carried like a coat
    def coat(self):
        """The skin folded over the level left forearm: the back and chest over the top, the empty
        face hanging upside down on the outside on a stretched neck, a limp arm-skin with its glove
        of a hand on the inside. Two-sided, the underside raw and fat-blotched, every edge red."""
        s, A = self.s, self.arm['l']
        E, W = A['E'], A['W']
        F = (W - E).normalized()
        U = perp(Z, F)
        Sx = F.cross(U).normalized()
        if Sx.x < 0:
            Sx = -Sx
        R = 0.031
        nu, nv = 20, 11
        wrap = 0.3
        rng = random.Random(7373)
        ph = [rng.uniform(0, TAU) for _ in range(6)]

        def drop_len(side, v):
            if side > 0:  # outside: shoulders, then the neck lobe narrows to the head
                return 0.13 * (1 + 0.1 * math.sin(6.3 * v + ph[0])) + 0.07 * gauss((v - 0.5) / 0.16)
            return 0.085 * (1 + 0.15 * math.sin(7 * v + ph[1]))

        P, Nn = [], []
        for i in range(nu):
            u = -1 + 2 * i / (nu - 1)
            row = []
            for j in range(nv):
                v = j / (nv - 1)
                t = 0.24 + 0.68 * v
                ax = E.lerp(W, t)
                if abs(u) <= wrap:
                    th = (u / wrap) * (math.pi / 2)
                    p = ax + (U * math.cos(th) + Sx * math.sin(th)) * R
                    p += U * (0.004 * math.sin(9 * v + ph[2]))
                else:
                    sd = 1 if u > 0 else -1
                    fr = (abs(u) - wrap) / (1 - wrap)
                    L = drop_len(sd, v)
                    dz = fr * L
                    p = ax + Sx * (sd * R) - Z * dz
                    p += Sx * sd * (0.006 * fr + 0.012 * fr ** 2 * (0.6 if sd > 0 else 1.0))
                    p += F * (0.007 * math.sin(v * TAU * 1.6 + fr * 2.5 + ph[3]) * fr)
                    p += Sx * sd * (0.005 * math.sin(v * TAU * 2.2 + ph[4]) * fr)
                    if sd > 0:  # the neck lobe gathers in toward the middle as it falls
                        p += F * ((0.5 - v) * 0.06 * fr ** 1.5 * gauss((v - 0.5) / 0.3))
                row.append(p)
            P.append(row)
        for i in range(nu):
            Nn.append([])
            for j in range(nv):
                du = P[min(i + 1, nu - 1)][j] - P[max(i - 1, 0)][j]
                dv = P[i][min(j + 1, nv - 1)] - P[i][max(j - 1, 0)]
                n = dv.cross(du).normalized()
                c = E.lerp(W, 0.24 + 0.68 * j / (nv - 1))
                if n.dot(P[i][j] - c) < 0:
                    n = -n
                Nn[i].append(n)

        def outside(i, j):
            v = j / (nv - 1)
            pore = 0.5 + 0.5 * mnoise.noise(P[i][j] * 70.0)  # blotchy, never banded
            c = mix(mul(SKIN_LO, 0.8), mul(SKIN, 0.85), 0.35 + 0.5 * pore)
            u = -1 + 2 * i / (nu - 1)
            if abs(u) > wrap:  # bruised where it hangs, as blood pools in the folds
                c = mix(c, mul(VEIN, 0.6), 0.25 * smooth((abs(u) - wrap) / 0.5) * (0.5 + 0.5 * math.sin(v * 9 + i)))
            return c

        def inside(i, j):
            blot = 0.5 + 0.5 * math.sin(i * 0.9 + ph[0]) * math.sin(j * 1.3 + ph[1])
            return mix(RAW, FAT, smooth((blot - 0.55) / 0.25) * 0.8)

        s.slab(P, Nn, 0.0028, outside, inside, lambda i, j: True, 'skin', 'coat', rim=RAW, rim_w=2)
        # bottom of the neck lobe: where the face hangs from
        jc = (nv - 1) // 2
        neck_end = P[-1][jc]
        self.face_skin(neck_end, F, Sx)
        # the limp arm-skin and its glove on the inside
        top = P[0][nv - 2]
        self.glove(top, F, Sx)
        self.coat_drips(P, Nn, nu, nv)

    def face_skin(self, top, F, Sx):
        """His own face, emptied and upside down: chin at the top, scalp at the bottom with the hair
        hanging out of it, the eye and mouth holes stretched long by their weight."""
        s = self.s
        ni, nj = 17, 13
        Hd = (F - Sx * F.dot(Sx)).normalized()
        N = (Sx * 0.85 - F * 0.35).normalized()  # turned a little toward the walk
        Hd = perp(Hd, N)
        P, Nn = [], []
        Hh, Wd = 0.13, 0.05
        for i in range(ni):
            q = i / (ni - 1)
            width = 0.55 + 0.45 * math.sin(math.pi * min(1.0, 0.25 + q * 0.95)) ** 0.7
            if q > 0.8:
                width *= math.cos((q - 0.8) / 0.2 * math.pi / 2.4)
            row, nr = [], []
            for j in range(nj):
                x = -1 + 2 * j / (nj - 1)
                bulge = 0.006 * (1 - x * x) + 0.0025 * math.sin(q * 38 + x * 4)
                nose = 0.007 * gauss(x / 0.18) * gauss((q - 0.33) / 0.05)
                p = top - Z * (0.008 + q * Hh) + Hd * (x * Wd * width) + N * (bulge + nose)
                p += Hd * (0.004 * math.sin(q * 6))  # it swings a little
                row.append(p)
                nr.append(N)
            P.append(row)
            Nn.append(nr)

        holes = [((0.0, 0.17), (0.42, 0.035)), ((0.36, 0.45), (0.2, 0.06)), ((-0.36, 0.45), (0.2, 0.06))]

        def keep(i, j):
            q, x = (i + 0.5) / (ni - 1), -1 + 2 * (j + 0.5) / (nj - 1)
            for (hx, hq), (rx, rq) in holes:
                if ((x - hx) / rx) ** 2 + ((q - hq) / rq) ** 2 < 1:
                    return False
            return True

        def outside(i, j):
            q = i / (ni - 1)
            c = mix(mul(SKIN_LO, 0.8), mul(SKIN, 0.85), 0.4 + 0.5 * (0.5 + 0.5 * mnoise.noise(P[i][j] * 90.0)))
            lip = gauss((q - 0.17) / 0.06) * gauss((-1 + 2 * j / (nj - 1)) / 0.55)
            c = mix(c, lin('#a05a5a'), lip * 0.7)
            return mix(c, mul(SKIN_LO, 0.7), smooth((q - 0.7) / 0.15) * 0.6)   # the scalp, darker

        def inside(i, j):
            return mix(RAW, FAT, 0.3 + 0.3 * math.sin(i + j))
        s.slab(P, Nn, 0.0026, outside, inside, keep, 'skin', 'coat', rim=mul(RAW, 0.8), rim_w=2)
        # hair out of the scalp, hanging straight down, matted
        rng = random.Random(737)
        for k in range(11):
            j = 1 + int((nj - 3) * k / 10)
            i = ni - 1 - (2 if abs(j - nj // 2) > 3 else 0)
            root = P[i][j] + N * 0.001
            L = rng.uniform(0.04, 0.085)
            sway = Hd * rng.uniform(-0.01, 0.01)
            pts = [root - Z * (L * t_) + sway * t_ ** 2 + N * (0.004 * t_) for t_ in (0, 0.33, 0.66, 1.0)]
            s.strand(pts, 0.0024, 0.0006, 'hair', HAIR, 'coat', sides=4)
        # serum drooling from the mouth hole and the eyes
        for (hx, hq), L in (((0.0, 0.21), 0.05), ((0.3, 0.5), 0.03), ((-0.38, 0.5), 0.042)):
            i = int(hq * (ni - 1))
            j = int((hx + 1) / 2 * (nj - 1))
            root = P[i][j] + N * 0.001
            pts = [root - Z * (L * t_) + N * (0.002 * t_) for t_ in (0, 0.3, 0.6, 0.85, 1.0)]
            s.strand(pts, 0.0026, 0.0012, 'goo', GOO, 'fluid', sides=4, bulb=0.0025)

    def glove(self, top, F, Sx):
        s = self.s
        down = [top + Vector((0, 0, -0.03 * k)) + Sx * (-0.004 * k) + F * (0.003 * k * k) for k in range(5)]
        s.sweep(down, [(0.014, 0.0035), (0.013, 0.003), (0.012, 0.003), (0.011, 0.003), (0.012, 0.003)], 'skin',
                lambda t, a, n: mix(SKIN_LO, SKIN, 0.6 + 0.3 * math.cos(a)), 'coat', out=Sx, sides=6)
        end = down[-1]
        for k in range(4):
            o = (k - 1.5) * 0.0055
            pts = [end + F * o, end + F * (o * 1.2) - Z * 0.016, end + F * (o * 1.4) - Z * 0.03 + Sx * 0.002]
            s.sweep(pts, [(0.0035, 0.0012), (0.003, 0.001), (0.0022, 0.001)], 'skin', SKIN, 'coat', out=Sx, sides=5)

    def coat_drips(self, P, Nn, nu, nv):
        """Blood and serum gathering at the low points of the hanging skin."""
        s = self.s
        rng = random.Random(7307)
        for i, j in ((nu - 1, 2), (nu - 1, nv - 3), (0, 4), (0, 8), (nu - 1, 9)):
            root = P[i][j] - Nn[i][j] * 0.0015
            L = rng.uniform(0.018, 0.045)
            pts = [root - Z * (L * t_) for t_ in (0, 0.4, 0.75, 1.0)]
            s.strand(pts, 0.0028, 0.0011, 'blood', BLOOD, 'fluid', sides=4, bulb=0.0026)

    # -- blood: rivulets that follow the body, drips off the right hand, the puddle
    def bleed(self, tips):
        s = self.s
        bm = s.bm
        bm.normal_update()
        bvh = bvhtree.BVHTree.FromBMesh(bm)
        for x0, z0, z1, wob in ((0.045, 0.745, 0.6, 0.006), (-0.035, 0.795, 0.66, 0.004), (-0.085, 0.46, 0.33, 0.005),
                                (0.02, 0.66, 0.55, 0.003)):
            pts = []
            for k in range(9):
                t = k / 8
                x = x0 + wob * math.sin(t * 7 + x0 * 50)
                z = z0 + (z1 - z0) * t
                hit = bvh.ray_cast(Vector((x, -0.5, z)), Y, 1.0)
                if hit[0] is None:
                    continue
                pts.append(hit[0] + hit[1] * 0.0012)
            if len(pts) < 4:
                continue
            n = len(pts)
            wd = [(0.0026 * (1 - 0.4 * k / n) + 0.0016 * gauss((k / (n - 1) - 1) / 0.1), 0.0009) for k in range(n)]
            s.sweep(pts, wd, 'blood', BLOOD, 'fluid', out=-Y, sides=4)
        rng = random.Random(7337)
        for k, tip in enumerate(tips['r'][:4]):  # off the hanging fingertips
            L = rng.uniform(0.02, 0.05)
            pts = [tip + Vector((0, 0, -L * t_)) for t_ in (0, 0.35, 0.7, 1.0)]
            s.strand(pts, 0.0026, 0.001, 'blood', BLOOD, 'fluid', sides=4, bulb=0.0024)
            if k % 2 == 0:  # a drop already falling
                s.ellipsoid(tip + Vector((0, 0, -L - 0.03 - 0.02 * k)), (0.0026, 0.0026, 0.0036), 'blood', BLOOD, 'fluid', u=8, v=6)
        # the puddle he stands in, fed from the right hand
        c = Vector((-0.11, -0.005, 0.0))
        ring, rings, cols = [], [], []
        for rr in (0.25, 0.55, 0.8, 1.0):
            ring = []
            for j in range(20):
                a = TAU * j / 20
                r = 0.075 * rr * (1 + 0.22 * math.sin(3 * a + 1) + 0.12 * math.sin(7 * a))
                ring.append(c + Vector((math.cos(a) * r, math.sin(a) * r * 0.8, 0.0022 * (1 - rr ** 3) + 0.0004)))
            rings.append(ring)
            cols.append([BLOOD] * 20)
        _vs, faces = s.surface(rings, cols, 'blood', 'fluid', cap0=(c + Vector((0, 0, 0.0024)), BLOOD))
        for f in faces:
            f.normal_update()
            if f.normal.z < 0:
                f.normal_flip()

    def build(self):
        self.torso()
        self.neck_head()
        tips = {side: self.one_arm(side, sg) for side, sg in (('l', 1), ('r', -1))}
        self.legs()
        self.coat()
        self.bleed(tips)


# ---------------------------------------------------------------------------- colour passes

def occlusion(s, rays=14, dist=0.03):
    """Ray-cast ambient occlusion into the vertex colours: what the reference paints into its
    albedo as cavity, measured here from the real geometry, so the grooves between muscles, the
    eye sockets, the gaps between fingers and the mouth all darken on Quest without a texture."""
    bm = s.bm
    bm.normal_update()
    bvh = bvhtree.BVHTree.FromBMesh(bm)
    dirs = []
    g = math.pi * (3 - math.sqrt(5))
    for k in range(rays):  # cosine-weighted Fibonacci hemisphere
        r = math.sqrt((k + 0.5) / rays)
        a = g * k
        dirs.append(Vector((r * math.cos(a), r * math.sin(a), math.sqrt(max(0.0, 1 - r * r)))))
    L = s.col
    bm.verts.index_update()
    skip = {s.mats.index(m) for m in ('iris', 'pupil') if m in s.mats}
    vskip = set()
    for f in bm.faces:
        if f.material_index in skip:
            vskip.update(v.index for v in f.verts)
    t0 = time.time()
    for v in bm.verts:
        if v.index in vskip or v.normal.length < 0.5:
            continue
        n = v.normal
        Rm = n.to_track_quat('Z', 'Y').to_matrix()
        o = v.co + n * 0.0008
        occ = 0.0
        for d in dirs:
            hit = bvh.ray_cast(o, Rm @ d, dist)
            if hit[0] is not None:
                occ += 1 - hit[3] / dist
        ao = 1 - occ / rays
        k = 0.22 + 0.78 * ao ** 1.4
        c = v[L]
        v[L] = (c[0] * k, c[1] * k, c[2] * k, c[3])
    print(f'OCCLUSION verts={len(bm.verts)} rays={rays} seconds={time.time() - t0:.1f}')


# ---------------------------------------------------------------------------- materials

def vcol(nt):
    n = nt.nodes.new('ShaderNodeVertexColor')
    n.layer_name = 'Col'
    return n.outputs['Color']


def render_material(name):
    """Render shaders: the vertex colour carries the tone; these add fibre, wet coat and glow."""
    def bsdf_of(m):
        return next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    if name == 'flesh':
        m = gb.principled('CT_flesh', (1, 1, 1), rough=0.32, coat=0.75)
        nt, b = m.node_tree, bsdf_of(m)
        b.inputs['Coat Roughness'].default_value = 0.08
        bc._set(b, 'Subsurface Weight', 0.12)
        bc._set(b, 'Subsurface Radius', (1.0, 0.25, 0.15))
        bc._set(b, 'Subsurface Scale', 0.006)
        uv = nt.nodes.new('ShaderNodeUVMap')
        uv.uv_map = 'UVMap'
        wave = nt.nodes.new('ShaderNodeTexWave')
        wave.wave_type = 'BANDS'
        wave.bands_direction = 'X'
        wave.inputs['Scale'].default_value = 1.6
        wave.inputs['Distortion'].default_value = 2.5
        wave.inputs['Detail'].default_value = 2.0
        nt.links.new(uv.outputs['UV'], wave.inputs['Vector'])
        fib = nt.nodes.new('ShaderNodeMapRange')
        fib.inputs['To Min'].default_value = 0.72
        nt.links.new(wave.outputs['Fac'], fib.inputs['Value'])
        mm = nt.nodes.new('ShaderNodeMix')
        mm.data_type = 'RGBA'
        mm.blend_type = 'MULTIPLY'
        mm.inputs[0].default_value = 1.0
        ins = [s_ for s_ in mm.inputs if s_.type == 'RGBA']
        nt.links.new(vcol(nt), ins[0])
        nt.links.new(fib.outputs['Result'], ins[1])
        nt.links.new(next(o for o in mm.outputs if o.type == 'RGBA'), b.inputs['Base Color'])
        bump = nt.nodes.new('ShaderNodeBump')
        bump.inputs['Strength'].default_value = 0.35
        bump.inputs['Distance'].default_value = 0.0015
        nt.links.new(wave.outputs['Fac'], bump.inputs['Height'])
        nt.links.new(bump.outputs['Normal'], b.inputs['Normal'])
        return m
    if name == 'skin':
        m = gb.principled('CT_skin', (1, 1, 1), rough=0.55, coat=0.15)
        nt, b = m.node_tree, bsdf_of(m)
        bc._set(b, 'Subsurface Weight', 0.2)
        bc._set(b, 'Subsurface Radius', (1.0, 0.35, 0.2))
        bc._set(b, 'Subsurface Scale', 0.004)
        nt.links.new(vcol(nt), b.inputs['Base Color'])
        nz = nt.nodes.new('ShaderNodeTexNoise')
        nz.inputs['Scale'].default_value = 900.0
        bump = nt.nodes.new('ShaderNodeBump')
        bump.inputs['Strength'].default_value = 0.25
        nt.links.new(nz.outputs['Fac'], bump.inputs['Height'])
        nt.links.new(bump.outputs['Normal'], b.inputs['Normal'])
        return m
    if name in ('bone', 'eye'):
        m = gb.principled('CT_' + name, (1, 1, 1), rough=0.38 if name == 'bone' else 0.06, coat=0.35 if name == 'bone' else 1.0)
        m.node_tree.links.new(vcol(m.node_tree), bsdf_of(m).inputs['Base Color'])
        return m
    if name == 'iris':
        return gb.principled('CT_iris', IRIS, emission=IRIS, strength=28.0, rough=0.1)
    if name == 'pupil':
        return gb.principled('CT_pupil', (0.004, 0.004, 0.004), rough=0.05, coat=1.0)
    if name == 'blood':
        return gb.principled('CT_blood', BLOOD, rough=0.12, coat=0.6)
    if name == 'goo':
        m = gb.principled('CT_goo', GOO, emission=mul(GOO, 0.4), strength=0.6, alpha=0.7, rough=0.02, coat=1.0)
        return m
    if name == 'hair':
        return gb.principled('CT_hair', HAIR, rough=0.45, coat=0.4)
    raise KeyError(name)


def export_material(name):
    """Quest/glTF: base colour straight from the vertex colours (COLOR_0), PBR factors only."""
    rough = dict(flesh=0.3, skin=0.6, bone=0.4, eye=0.1, iris=0.2, pupil=0.1, blood=0.05, goo=0.05, hair=0.5)[name]
    if name in ('iris', 'pupil', 'blood', 'goo', 'hair'):
        rgb = dict(iris=IRIS, pupil=(0.004,) * 3, blood=BLOOD, goo=GOO, hair=HAIR)[name]
        return gb.principled('EX_' + name, rgb, emission=IRIS if name == 'iris' else (0, 0, 0),
                             strength=1.0 if name == 'iris' else 0.0, rough=rough)
    m = gb.principled('EX_' + name, (1, 1, 1), rough=rough)
    b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    m.node_tree.links.new(vcol(m.node_tree), b.inputs['Base Color'])
    return m


# ---------------------------------------------------------------------------- build, export, render

def build():
    s = Sculpt()
    f = Flayed(s)
    f.build()
    occlusion(s)
    me = bpy.data.meshes.new('Craft_073_FlayedMan')
    lo = min(v.co.z for v in s.bm.verts)
    bmesh.ops.translate(s.bm, verts=s.bm.verts[:], vec=(0, 0, -lo))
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
    for name in s.mats:
        me.materials.append(render_material(name))
    lights = [(p + Vector((0, 0, -lo)), rgb, w) for p, rgb, w in s.lights]
    return me, s, {s.regions[k]: n for k, n in regions.items()}, lights


def region_tris(me, s):
    me.calc_loop_triangles()
    reg = me.attributes['region'].data
    out = Counter()
    for t in me.loop_triangles:
        out[s.regions[reg[t.vertices[0]].value]] += 1
    return out


def export_glb(ob, s, path):
    keep = list(ob.data.materials)
    ob.data.materials.clear()
    for name in s.mats:
        ob.data.materials.append(export_material(name))
    for o in bpy.context.scene.objects:
        o.select_set(o is ob)
    bpy.context.view_layer.objects.active = ob
    kw = dict(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=True,
              export_materials='EXPORT')
    for extra in (dict(export_vertex_color='MATERIAL', export_attributes=False), dict(export_vertex_color='MATERIAL'),
                  dict(export_colors=True), {}):
        try:
            bpy.ops.export_scene.gltf(**kw, **extra)
            break
        except TypeError:
            continue
    ob.data.materials.clear()
    for m in keep:
        ob.data.materials.append(m)
    b = open(path, 'rb').read()
    n = struct.unpack('<I', b[12:16])[0]
    j = json.loads(b[20:20 + n])
    prims = j['meshes'][0]['primitives']
    tris = sum(j['accessors'][p['indices']]['count'] // 3 for p in prims)
    colour = all('COLOR_0' in p['attributes'] for p in prims if j['materials'][p['material']]['name'] in
                 ('EX_flesh', 'EX_skin', 'EX_bone', 'EX_eye'))
    return tris, colour, len(b)


def frame(scene, coords, az, el, lens):
    cd = bpy.data.cameras.new('Cam')
    cd.lens = lens
    cd.clip_end = 100
    cam = bpy.data.objects.new('Cam', cd)
    scene.collection.objects.link(cam)
    scene.camera = cam
    a, e = math.radians(az), math.radians(el)
    view = Vector((-math.sin(a) * math.cos(e), math.cos(a) * math.cos(e), -math.sin(e)))
    cam.rotation_euler = view.to_track_quat('-Z', 'Y').to_euler()
    bpy.context.view_layer.update()
    loc, _ = cam.camera_fit_coords(bpy.context.evaluated_depsgraph_get(), coords)
    cam.location = loc - view * 0.02
    return cam


def bbox_coords(obs, pad=0.05):
    pts = [o.matrix_world @ Vector(c) for o in obs for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    out = []
    for x in (lo.x - pad, hi.x + pad):
        for y in (lo.y - pad, hi.y + pad):
            for z in (lo.z - 0.02, hi.z + pad):
                out += [x, y, z]
    return out, lo, hi


def link(scene, me, name, loc, size, lights=()):
    ob = bpy.data.objects.new(name, me)
    scene.collection.objects.link(ob)
    ob.location = loc
    ob.scale = (size,) * 3
    bpy.context.view_layer.update()
    for k, (p, rgb, w) in enumerate(lights):
        ld = bpy.data.lights.new(f'{name}_L{k}', 'POINT')
        ld.color = rgb
        ld.energy = w * size ** 2
        ld.shadow_soft_size = 0.004
        lo = bpy.data.objects.new(ld.name, ld)
        lo.location = ob.matrix_world @ p
        scene.collection.objects.link(lo)
    return ob


def key_light(scene, target, size):
    for name, off, energy, colour in (('CraftKey', Vector((-0.9, -1.3, 1.5)), 55, (1.0, 0.95, 0.9)),
                                      ('CraftKick', Vector((1.4, 0.5, 1.0)), 40, (0.75, 0.95, 1.0))):
        ld = bpy.data.lights.new(name, 'AREA')
        ld.shape = 'DISK'
        ld.size = 0.6 * size
        ld.energy = energy * size ** 2
        ld.color = colour
        ob = bpy.data.objects.new(name, ld)
        ob.location = target + off * size
        ob.rotation_euler = (target - ob.location).to_track_quat('-Z', 'Y').to_euler()
        scene.collection.objects.link(ob)


def render(scene, path, res, samples):
    rd.setup_render(scene, res, samples)
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    quick = '--quick' in argv
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    out_dir = os.path.join(gb.REPO, 'tools', 'out')
    size = REC['size']
    t0 = time.time()
    me, s, regions, lights = build()
    tris = gb.triangles(me)
    rt = region_tris(me, s)
    print(f'CRAFT #073 tris={tris} verts={len(me.vertices)} mats={s.mats} seconds={time.time() - t0:.1f}')
    print('CRAFT regions verts ' + ' '.join(f'{k}={v}' for k, v in sorted(regions.items())))
    print('CRAFT regions tris ' + ' '.join(f'{k}={v} ({100 * v / tris:.0f}%)' for k, v in sorted(rt.items())))
    assert tris <= BUDGET, f'over the Quest budget: {tris} > {BUDGET}'
    new = link(scene, me, 'FlayedMan_craft', (0, 0, 0), size, lights)
    glb = os.path.join(out_dir, 'craft-test.glb')
    gtris, colour, nbytes = export_glb(new, s, glb)
    print(f'EXPORT glb tris={gtris} COLOR_0={colour} bytes={nbytes} -> {glb}')

    # the stage: the Anatomised sheet's light, plus a soft key so the reds read
    floor_glow, wall_glow, rim, moon = (0.45, 0.85, 0.9), (0.3, 0.6, 0.65), (0.75, 0.95, 1.0), (0.85, 0.92, 0.95)
    coords, lo, hi = bbox_coords([new])
    width = hi.x - lo.x + 0.4
    rd.stage(scene, width, floor_glow=floor_glow, wall_glow=wall_glow, rim=rim, moon=moon)
    for ob in scene.objects:
        if ob.name.startswith('Rim'):
            ob.location.z = hi.z * 1.6
            ob.data.energy *= 0.35
    key_light(scene, Vector((0, 0, hi.z * 0.55)), hi.z)
    res = (1150, 1500) if not quick else (575, 750)
    rd.setup_render(scene, res, 64)
    frame(scene, coords, 28, 6, 85)
    path = os.path.join(out_dir, 'craft-test.png')
    render(scene, path, res, 64 if not quick else 12)
    if quick:  # a close look at the face and the coat, for checking only
        frame(scene, [new.location.x - 0.12, -0.3, hi.z * 0.62, new.location.x + 0.3, 0.1, hi.z + 0.02], 28, 4, 85)
        render(scene, os.path.join(out_dir, 'craft-close.png'), (700, 700), 16)
    print(f'RENDER -> {path} bytes={os.path.getsize(path)}')
    if not quick:
        shutil.copyfile(path, os.path.join(gb.REPO, 'CRAFT-TEST.png'))
        print('COPIED -> CRAFT-TEST.png')

    # before / after: the current pipeline's #73 beside the new one, same light, same camera
    old = bc.build_creature(REC, bc.load_map())
    old_tris = gb.triangles(old.mesh)
    print(f'BEFORE #073 render tris={old_tris} parts={len(old.applied)} skipped={old.skipped}')
    new.location.x = 0.36 * size
    ob_old = bc.place(old, scene, location=(-0.36 * size, 0, 0))
    for o in scene.objects:
        if o.type == 'LIGHT' and o.name.startswith('FlayedMan_craft_L'):
            o.location.x += 0.36 * size
    scene.camera = None
    coords, lo, hi = bbox_coords([new, ob_old])
    res2 = (1800, 1300) if not quick else (900, 650)
    rd.setup_render(scene, res2, 48)
    frame(scene, coords, 0, 6, 70)
    path2 = os.path.join(out_dir, 'craft-before-after.png')
    render(scene, path2, res2, 48 if not quick else 12)
    print(f'RENDER -> {path2}')
    print(f'SUMMARY before_render_tris={old_tris} after_tris={tris} after_glb_tris={gtris} glb_vertex_colour={colour}')


if __name__ == '__main__':
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
