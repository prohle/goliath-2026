# GOLIATH parts library, stage 2 (task 3.7): every part ids 11-100 use, plus the variants of the
# stage-1 parts (blender/parts.py) that the other nine themes ask for. Same contract as parts.py:
# part(c, **params) adds geometry and materials to the creature c. Three phases:
#   shape - before the base is meshed (proportions, flags the base reads)
#   build - on the meshed base, in map order
#   post  - after every build part (and the twin copy): poses, cuts and moves of finished geometry
# A stage-1 part with new variants is wrapped with @extends: the original runs for the variant it
# was built for, the code here for the rest. No assets: primitives, sweeps, lathes, booleans.
import math

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector, bvhtree, noise

import ghost_bodies as gb
import parts as P
from parts import (CLOTH_TAGS, FRONT, TAU, UNBUILT, Z, blob, blob_into, flatten, frame, lump, part, ring,
                   solidify, tube, where)

SKIN_TAGS = {'torso', 'neck', 'head', 'l_arm', 'r_arm', 'l_leg', 'r_leg', 'l_hand', 'r_hand', 'l_foot', 'r_foot'}
WEAR_TAGS = set(CLOTH_TAGS) | {'hood', 'veil', 'gown', 'shroud', 'l_sleeve', 'r_sleeve', 'l_trouser', 'r_trouser',
                               'shawl', 'robe2', 'coat2', 'bandage', 'loincloth', 'vest'}
X = Vector((1, 0, 0))
Y = Vector((0, 1, 0))


# ---------------------------------------------------------------------------- registration

def extends(name, phases=None):
    """Wrap a stage-1 part: fn(c, orig, **kw) decides whether the original handles kw."""
    orig = P.PARTS[name]

    def deco(fn):
        def wrapped(c, **kw):
            return fn(c, orig, **kw)
        wrapped.__name__ = name
        wrapped.__doc__ = (orig.__doc__ or '') + '\n    Stage 2: ' + (fn.__doc__ or '')
        wrapped.family = orig.family
        wrapped.phases = tuple(phases or orig.phases)
        P.PARTS[name] = wrapped
        return wrapped
    return deco


def base(orig, c, kw):
    """Run the original part in this phase if it has one."""
    if c.phase in orig.phases:
        return orig(c, **kw)
    return None


def late(c, fn):
    """Queue fn(c) to run after every post part (geometry that must see the final pose)."""
    c.sites.setdefault('_late', []).append(fn)


def run_late(c):
    for fn in c.sites.pop('_late', []):
        fn(c)


# ---------------------------------------------------------------------------- small geometry

def cyl(a, b, r, sides=8, r2=None):
    return tube([a, b], [r, r if r2 is None else r2], sides=sides)


def cone(a, b, r, sides=8):
    return tube([a, b], [r, r * 0.04], sides=sides, cap_end=False)


def box(center, half, rot=None):
    bm = bmesh.new()
    R = Matrix.Identity(3) if rot is None else (rot if isinstance(rot, Matrix) else Euler(rot).to_matrix())
    bmesh.ops.create_cube(bm, size=2.0, matrix=Matrix.Translation(center) @ R.to_4x4() @ Matrix.Diagonal((*half, 1)))
    return bm


def torus(center, n, R, r, segs=20, sides=6, squash=1.0):
    M = frame(n)
    pts = [center + M @ Vector((R * math.cos(t), 0, R * math.sin(t) * squash)) for t in [TAU * k / segs for k in range(segs + 1)]]
    return tube(pts, [r] * len(pts), sides=sides, cap_start=False, cap_end=False)


def sheet(rows, solid=0.004, mat=0, subd=1):
    """A quad sheet from a grid of points (rows of equal length), solidified into cloth."""
    bm = bmesh.new()
    grid = [[bm.verts.new(p) for p in row] for row in rows]
    for i in range(len(grid) - 1):
        for j in range(len(grid[i]) - 1):
            bm.faces.new((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = gb.finish(bm, role=mat, subd=subd)
    return solidify(me, solid) if solid else me


def lace(rows, holes, rng, solid=0.003, mat=0):
    """A sheet with a fraction of its faces removed: lace, rot, rags."""
    bm = bmesh.new()
    grid = [[bm.verts.new(p) for p in row] for row in rows]
    for i in range(len(grid) - 1):
        for j in range(len(grid[i]) - 1):
            if rng.random() >= holes:
                bm.faces.new((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]))
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context='VERTS')
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = gb.finish(bm, role=mat, subd=0)
    return solidify(me, solid) if solid else me


def text_mesh(c, text, pos, n, size, mat, depth=0.002, tag='sign'):
    """Raised letters standing on a surface point, reading toward n."""
    cu = bpy.data.curves.new('_txt', 'FONT')
    cu.body = str(text)
    cu.size = size
    cu.extrude = depth
    cu.align_x, cu.align_y = 'CENTER', 'CENTER'
    ob = bpy.data.objects.new('_txt', cu)
    bpy.context.scene.collection.objects.link(ob)
    me = gb._evaluated(ob)
    bpy.data.objects.remove(ob)
    bpy.data.curves.remove(cu)
    n = n.normalized()
    up = Z - n * Z.dot(n)
    up = up.normalized() if up.length > 1e-3 else Y
    right = up.cross(n)
    R = Matrix((right, up, n)).transposed()
    me.transform(Matrix.Translation(pos + n * depth) @ R.to_4x4())
    me.polygons.foreach_set('material_index', [mat] * len(me.polygons))
    c.add_mesh(me, tag)


def hand_mesh(c, wrist, fwd, up, k, mat, tag='hand', curl=0.25, fingers=4):
    """A loose human hand: palm, four fingers and a thumb, from the wrist along fwd."""
    fwd = fwd.normalized()
    up = (up - fwd * up.dot(fwd)).normalized()
    side = fwd.cross(up)
    pc = wrist + fwd * 0.028 * k
    c.add(blob(pc, (0.021 * k, 0.03 * k, 0.01 * k), rot=Matrix((side, fwd, up)).transposed()), mat, tag, subd=1)
    tips = []
    for i in range(fingers):
        off = (i - (fingers - 1) / 2)
        b0 = pc + fwd * 0.026 * k + side * off * 0.0105 * k
        pts, d = [b0], fwd.copy()
        for _ in range(4):
            d = (d - up * curl).normalized()
            pts.append(pts[-1] + d * 0.012 * k)
        c.add(tube(pts, [0.0058 * k, 0.0054 * k, 0.005 * k, 0.0045 * k, 0.0038 * k], sides=6), mat, tag)
        tips.append(pts[-1])
    th = [pc - side * 0.019 * k, pc - side * 0.032 * k + fwd * 0.018 * k, pc - side * 0.038 * k + fwd * 0.036 * k]
    c.add(tube(th, [0.0065 * k, 0.0058 * k, 0.0045 * k], sides=6), mat, tag)
    return tips


def grip(c, s):
    """(palm centre, finger direction, palm normal) of hand s; a held prop goes through the fist."""
    pc, n = c.anchors.get(f'{s}_hand', c.anchor('chest'))
    tip = c.anchors.get(f'{s}_fingertips', (pc + Vector((0, -0.04, -0.02)), Vector((0, -1, 0))))
    f = (tip[0] - pc)
    f = f.normalized() if f.length > 1e-4 else Vector((0, 0, -1))
    return pc + f * 0.012, f, n


def side_of(at, default='r'):
    if at and at[:2] in ('l_', 'r_'):
        return at[0]
    return default


# ---------------------------------------------------------------------------- where things go

def _knuckles(c):
    out = []
    for s in 'lr':
        if f'{s}_hand' in c.anchors:
            h, n = c.anchors[f'{s}_hand']
            t = c.anchors.get(f'{s}_fingertips', (h, n))[0]
            out.append((h.lerp(t, 0.42), n))
    return out


def _limb_pts(c, limb, t, ang):
    if limb not in c.limbs:
        return []
    p, n, _ = c.on_limb(limb, t, ang)
    return [(p, n)]


def _temples(c):
    out = []
    for s, sg in (('l', 1), ('r', -1)):
        if f'{s}_eye' in c.anchors:
            e, _ = c.anchors[f'{s}_eye']
            hc, (a, b, h) = c.sites['head'] if 'head' in c.sites else (e, (0.06, 0.06, 0.07))
            p = Vector((sg * a * 0.92, e.y + b * 0.45, e.z + h * 0.12))
            out.append((p, Vector((sg, -0.3, 0.1)).normalized()))
    return out


ALIAS = {
    'palms': lambda c: [c.anchors[f'{s}_hand'] for s in 'lr' if f'{s}_hand' in c.anchors],
    'hands': lambda c: [c.anchors[f'{s}_hand'] for s in 'lr' if f'{s}_hand' in c.anchors],
    'knuckles': _knuckles,
    'fingers': lambda c: [c.anchors[f'{s}_fingertips'] for s in 'lr' if f'{s}_fingertips' in c.anchors],
    'ankles': lambda c: [c.anchors[f'{s}_ankle'] for s in 'lr' if f'{s}_ankle' in c.anchors],
    'calves': lambda c: _limb_pts(c, 'l_leg', 0.62, math.pi) + _limb_pts(c, 'r_leg', 0.62, math.pi),
    'armpits': lambda c: [c.anchors[f'{s}_armpit'] for s in 'lr' if f'{s}_armpit' in c.anchors],
    'temples': _temples,
    'brow': lambda c: [c.anchor('forehead')],
    'joints': lambda c: sum((c.group(g) and [(p, n) for _x, p, n in c.group(g)] for g in ('elbows', 'knees', 'wrists')), []) + _knuckles(c),
    'toes': lambda c: [(p + Vector((0, -0.03, 0)), n) for _x, p, n in c.group('feet')],
    'lips': lambda c: [c.anchor('mouth')],
    'ribs': lambda c: [c.anchor('chest_l'), c.anchor('chest_r')],
    'torso': lambda c: [c.anchor('chest')],
    'spine': lambda c: [c.anchor('back')],
    'l_hip': lambda c: [(c.anchor('l_side')[0] + Vector((0, 0, -0.1 * c.p['height'])), c.anchor('l_side')[1])],
    'face_l': lambda c: [c.anchor('l_cheek')],
    'scalp_l': lambda c: [(c.anchor('scalp')[0] + Vector((0.035, 0, -0.02)), Vector((0.6, 0, 0.8)))],
    'side_r': lambda c: [c.anchor('r_side')],
    'l_sole': lambda c: [(c.anchor('l_foot')[0] + Vector((0, 0.02, -0.018)), Vector((0, 0, -1)))],
    'collar': lambda c: [(c.anchor('neck')[0] + Vector((0, 0, -0.03)), Vector((0, -1, 0)))],
    'r_fingers': lambda c: [c.anchors['r_fingertips']] if 'r_fingertips' in c.anchors else [],
    'l_fingers': lambda c: [c.anchors['l_fingertips']] if 'l_fingertips' in c.anchors else [],
    'core': lambda c: [c.sites['core']] if 'core' in c.sites else [c.anchor('chest')],
}


def spots(c, at, n=None):
    """Resolve any at= name to [(pos, normal)]: a site a previous part left, an alias, an anchor
    or an anchor group; 'body' samples n points over the skin."""
    if at is None:
        at = 'chest'
    if at == 'body':
        return surf(c, n or 12)
    if at in c.sites and at not in ('head',):
        s = c.sites[at]
        if isinstance(s, list):
            return [(x[0], x[1]) for x in s]
        if isinstance(s, tuple) and len(s) >= 2 and isinstance(s[1], Vector):
            return [(s[0], s[1])]
    if at in ALIAS:
        out = ALIAS[at](c)
        if out:
            return out
    g = c.group(at)
    if g:
        return [(p, nn) for _x, p, nn in g]
    if at in c.anchors:
        return [c.anchors[at]]
    return [c.anchor('chest')]


def surf(c, n, tags=None, pred=None, outer=False):
    """n points spread over the meshes with these tags (default skin), area-weighted, each with
    its face normal. outer: also cloth, and only faces looking away from the body axis."""
    tags = tags or (SKIN_TAGS | WEAR_TAGS if outer else SKIN_TAGS)
    pool = []
    for tag, me in c.meshes:
        if tag not in tags:
            continue
        for p in me.polygons:
            q = p.center
            if pred and not pred(q):
                continue
            if outer and p.normal.z < 0.6 and p.normal.x * q.x + p.normal.y * q.y < 0:
                continue
            pool.append((p.area, q.copy(), p.normal.copy()))
    if not pool:
        return [c.anchor('chest')] * n
    total = sum(a for a, _q, _n in pool)
    out = []
    for _ in range(int(n)):
        r = c.rng.uniform(0, total)
        acc = 0.0
        for a, q, nn in pool:
            acc += a
            if acc >= r:
                out.append((q, nn))
                break
        else:
            out.append(pool[-1][1:])
    return out


def bvh(c, tags=None):
    """A BVH over the current meshes (skin by default) for projecting points onto the body."""
    tags = tags or SKIN_TAGS
    verts, polys = [], []
    for tag, me in c.meshes:
        if tag not in tags:
            continue
        o = len(verts)
        verts += [v.co.copy() for v in me.vertices]
        polys += [tuple(i + o for i in p.vertices) for p in me.polygons]
    if not polys:
        return None
    return bvhtree.BVHTree.FromPolygons(verts, polys)


def project(tree, pts, off=0.0, reach=0.2):
    """Snap points to the nearest body surface, lifted by off along its normal."""
    out = []
    for p in pts:
        hit = tree.find_nearest(p, reach) if tree else (None,)
        if hit[0] is None:
            out.append((p, Vector((0, -1, 0))))
        else:
            out.append((hit[0] + hit[1] * off, hit[1]))
    return out


def path_on(c, tree, start, tan, length, steps=10, off=0.0, wobble=0.0):
    """A path that walks across the body surface from start along tan."""
    pts = []
    p = start.copy()
    for i in range(steps + 1):
        q, n = project(tree, [p], off)[0]
        pts.append((q, n))
        t = (tan - n * tan.dot(n))
        t = t.normalized() if t.length > 1e-5 else tan
        if wobble:
            t = (t + n.cross(t) * c.rng.uniform(-wobble, wobble)).normalized()
        p = q + t * (length / steps)
    return pts


def paint(c, pred, mat, tags=None, skin_only=True):
    """Give every face whose centre passes pred the material mat (bruise, char, stain)."""
    tags = tags or SKIN_TAGS
    count = 0
    for tag, me in c.meshes:
        if tag not in tags:
            continue
        vals = []
        for p in me.polygons:
            ok = (not skin_only or p.material_index in c.skin_slots or tag in WEAR_TAGS) and pred(p.center)
            vals.append(mat if ok else p.material_index)
            count += ok
        me.polygons.foreach_set('material_index', vals)
    return count


def near(points, r):
    pts = [Vector(p) for p in points]
    return lambda q: any((q - p).length < r for p in pts)


def blotchy(freq, thresh, seed=0.0):
    s = Vector((seed, seed * 1.7, seed * 0.3))
    return lambda q: noise.noise(q * freq + s) > thresh


def warp(c, xf, pred=None, tags=None, exclude=()):
    """Move finished geometry: xf is a Matrix or a function of a point; pred limits it to some
    points, tags/exclude to some meshes. Anchors and lights follow."""
    M = xf if isinstance(xf, Matrix) else None
    fn = (lambda q: M @ q) if M is not None else xf
    for tag, me in c.meshes:
        if (tags and tag not in tags) or tag in exclude:
            continue
        if M is not None and pred is None:
            me.transform(M)
            continue
        co = [0.0] * (len(me.vertices) * 3)
        me.vertices.foreach_get('co', co)
        for i in range(len(me.vertices)):
            q = Vector(co[3 * i:3 * i + 3])
            if pred is None or pred(q):
                co[3 * i:3 * i + 3] = fn(q)
        me.vertices.foreach_set('co', co)
        me.update()
    for k, (p, n) in list(c.anchors.items()):
        if pred is None or pred(p):
            q = fn(p)
            n2 = fn(p + n * 0.01) - q
            c.anchors[k] = (q, n2.normalized() if n2.length > 1e-6 else n)
    c.lights = [(fn(p) if pred is None or pred(p) else p, rgb, w) for p, rgb, w in c.lights]
    for k, s in list(c.sites.items()):
        if isinstance(s, tuple) and len(s) >= 2 and isinstance(s[0], Vector) and isinstance(s[1], Vector):
            if pred is None or pred(s[0]):
                c.sites[k] = (fn(s[0]), s[1]) + tuple(s[2:])


def smooth(t):
    t = gb.clamp(t)
    return t * t * (3 - 2 * t)


def bend(c, pivot, axis, angle, lo, hi, coord=2, tags=None, exclude=(), sign=1):
    """Rotate everything past lo (along axis coord, times sign) about pivot, ramping from 0 at lo
    to the full angle at hi, so the body bends instead of snapping."""
    cache = {}

    def fn(q):
        t = round(smooth((sign * q[coord] - lo) / max(hi - lo, 1e-4)) * 48)
        if t not in cache:
            cache[t] = Matrix.Rotation(angle * t / 48, 3, axis)
        return pivot + cache[t] @ (q - pivot)
    warp(c, fn, pred=lambda q: sign * q[coord] > lo, tags=tags, exclude=exclude)


def inflate(c, centre, r, k, tags=None, axis=None):
    """Swell (k > 1) or shrink geometry around centre with a gaussian falloff of radius r."""
    def fn(q):
        d = q - centre
        w = math.exp(-(d.length / r) ** 2)
        if axis is not None:
            return q + axis * (k - 1) * r * w
        return centre + d * (1 + (k - 1) * w)
    warp(c, fn, pred=lambda q: (q - centre).length < r * 2.2, tags=tags)


def head_region(c, margin=1.25):
    hc, (a, b, h) = c.sites['head']
    neck_top = hc.z - h * 0.85

    def pred(q):
        return q.z > neck_top and ((q.x / (a * 2.6)) ** 2 + ((q.y - hc.y) / (b * 2.6)) ** 2) < margin
    return hc, neck_top, pred


# ---------------------------------------------------------------------------- dead bodies

def corpse(c, root, up, fwd, s, skin, cloth, limp=0.4, arms='hang', tag='corpse'):
    """A small dead body from root (its feet) along up: lumpy torso in cloth, lolling head with
    empty sockets, hanging limbs. Returns {'head', 'neck', 'chest', 'hips'} points."""
    up, fwd = up.normalized(), fwd.normalized()
    side = fwd.cross(up).normalized()
    rng = c.rng

    def at(x, y, z):
        return root + side * x * s + fwd * y * s + up * z * s
    hips, chest, neck = at(0, 0, 0.48), at(0, 0, 0.66), at(0, 0.0, 0.8)
    head = at(limp * 0.05, -0.03, 0.88)
    R = Matrix((side, fwd, up)).transposed()
    c.add(lump(rng, at(0, 0, 0.6), (0.1 * s, 0.065 * s, 0.17 * s), rot=R, amp=0.18), cloth, tag, subd=1)
    c.add(lump(rng, at(0, 0, 0.47), (0.085 * s, 0.06 * s, 0.07 * s), rot=R, amp=0.2), cloth, tag, subd=1)
    c.add(tube([neck, head - up * 0.04 * s], [0.03 * s, 0.028 * s], sides=8), skin, tag)
    c.add(lump(rng, head, (0.06 * s, 0.068 * s, 0.075 * s), rot=R, amp=0.12), skin, tag, subd=1)
    for sg in (1, -1):
        e = head + side * sg * 0.022 * s - fwd * 0.058 * s + up * 0.01 * s
        c.add(blob(e, (0.013 * s, 0.008 * s, 0.011 * s)), c.mat('void'), tag)
    c.add(blob(head - fwd * 0.06 * s - up * 0.035 * s, (0.016 * s, 0.006 * s, 0.006 * s)), c.mat('void'), tag)
    for sg in (1, -1):
        sh = at(sg * 0.1, 0, 0.75)
        if arms == 'hang':
            el, wr = at(sg * 0.13, -0.02, 0.57), at(sg * 0.12, -0.05, 0.4)
        else:
            el, wr = at(sg * 0.22, -0.04, 0.68), at(sg * 0.3, -0.1, 0.62)
        c.add(tube([sh, el, wr], [0.03 * s, 0.026 * s, 0.02 * s], sides=8), skin, tag, subd=1)
        hand_mesh(c, wr, (wr - el), -fwd, s * 0.9, skin, tag, curl=0.4)
        hp = at(sg * 0.05, 0, 0.45)
        kn, an = at(sg * 0.06, -0.02, 0.24), at(sg * 0.055, 0.01 + rng.uniform(-0.02, 0.02), 0.03)
        c.add(tube([hp, kn, an], [0.045 * s, 0.034 * s, 0.024 * s], sides=8), skin, tag, subd=1)
        c.add(blob(an - up * 0.012 * s - fwd * 0.03 * s, (0.024 * s, 0.05 * s, 0.02 * s), rot=R), skin, tag)
    return dict(head=head, neck=neck, chest=chest, hips=hips)


def flame(c, base_pos, h, r, tag='fire', light=True):
    """Fire: twisted tongues of emissive orange to yellow, plus a warm light."""
    outer = c.mat('#ff6a10', 'wet', emit=gb.srgb_to_linear((1.0, 0.42, 0.06)), strength=28.0)
    inner = c.mat('#ffd060', 'wet', emit=gb.srgb_to_linear((1.0, 0.85, 0.4)), strength=45.0)
    for k in range(7):
        a = TAU * k / 7 + c.rng.uniform(-0.3, 0.3)
        o = Vector((math.cos(a), math.sin(a), 0)) * r * c.rng.uniform(0.2, 0.7)
        L = h * c.rng.uniform(0.5, 1.0)
        pts = [base_pos + o + Vector((0.012 * math.sin(3 * u + k), 0.012 * math.cos(4 * u + k), L * u)) * (1 - 0.4 * u)
               for u in (0, 0.25, 0.5, 0.75, 1.0)]
        c.add(tube(pts, [r * 0.55, r * 0.5, r * 0.36, r * 0.2, r * 0.02], sides=7, cap_end=False), outer if k % 2 else inner, tag)
    if light:
        c.lights.append((base_pos + Vector((0, -0.02, h * 0.4)), gb.srgb_to_linear((1.0, 0.5, 0.15)), 6.0 + 40 * h))


def wisp(c, start, h, colour, tag='smoke', n=7, spread=0.04, alpha=0.28):
    """Smoke or spores: translucent puffs rising and widening."""
    m = c.mat(colour, 'glass', alpha=alpha, rough=0.9, coat=0.0)
    for k in range(n):
        u = k / max(n - 1, 1)
        q = start + Vector((spread * math.sin(u * 5 + k), spread * 0.5 * math.cos(u * 4), h * u))
        r = 0.01 + 0.03 * u
        c.add(lump(c.rng, q, (r, r, r * 0.8), amp=0.4, u=10, v=8), m, tag)


# ============================================================================ deform

@extends('bloat', phases=('shape',))
def _bloat(c, orig, factor=1.5, at='body'):
    """at=legs: only the legs swell (waterlogged below the waist)."""
    if at != 'legs':
        return orig(c, factor=factor, at=at)
    c.p['leg_girth'] = 1 + 0.75 * (factor - 1)
    c.p['foot_k'] = 1 + 0.4 * (factor - 1)


@extends('bind_limbs')
def _bind_limbs(c, orig, at='legs', kind='rope'):
    """at=torso: rope coils lashing the body to whatever is on its back (the stake)."""
    if at == 'legs':
        return base(orig, c, dict(at=at, kind=kind))
    if c.phase != 'build':
        return
    rope = c.mat('#8a7a5a', 'cloth')
    for z in (0.58, 0.7):
        zz = z * c.p['height']
        pts = [c.outer(zz + 0.006 * math.sin(3 * k), TAU * k / 24, 0.008)[0] for k in range(25)]
        for turn in range(2):
            c.add(tube([p + Vector((0, 0, 0.008 * turn)) for p in pts], [0.006] * 25, sides=6, cap_start=False, cap_end=False), rope, 'rope')


@part('deform', phases=('shape', 'build'))
def stretch(c, at='body', length=0.3, kind=None, factor=1.0):
    """Lengthens a part before it is meshed: the neck (hanged), the whole body (starved giant),
    one arm or both arms; kind=shrink shrinks the limbs to nubs.
    Serves: neck_stretched_one_foot, one_arm_longer_than_other, body_stretched_eight_feet_tall,
    arms_reaching_below_knees, limbs_shrunk_to_nubs."""
    if c.phase == 'shape':
        if kind == 'shrink':
            c.p['nubs'] = factor
        elif at == 'neck':
            c.p['neck_len'] = length * 0.55
        elif at == 'body':
            c.p['height'] *= 1 + length * 0.2
            c.p['girth'] *= 0.82
            c.p['limb'] *= 0.85
        elif at == 'arms':
            c.p['armlen_l'] = c.p['armlen_r'] = 1 + length
        elif at in ('l_arm', 'r_arm'):
            c.p[f'armlen_{at[0]}'] = 1 + length
        return
    if kind == 'shrink':  # stubby limb nubs along the grub's sides
        skin = c.mat('skin')
        for k in range(6):
            sg = 1 if k % 2 else -1
            z = 0.18 + 0.12 * (k // 2)
            p, n = c.outer(z, sg * 1.2, -0.004)
            tip = p + n * 0.05 * factor * 2 - Z * 0.02
            c.add(tube([p, p + n * 0.025, tip], [0.022, 0.018, 0.012], sides=8), skin, 'nub', subd=1)
            for j in range(3):
                c.add(blob(tip + Vector((0.006 * (j - 1), -0.006, -0.004)), (0.0045,) * 3, u=8, v=6), skin, 'nub')
    elif at == 'neck':  # the stretched neck shows its rope-torn skin and the bulge of the knot
        pts, radii = c.limbs['neck']
        raw = c.mat('raw', hex='#5a1a22')
        for k in range(5):
            p, n, _ = c.on_limb('neck', 0.15 + 0.17 * k, c.rng.uniform(-2, 2), off=-0.001)
            c.add(lump(c.rng, p, (0.006, 0.003, 0.014), rot=frame(n), amp=0.3), raw, 'wound')


@part('deform', phases=('shape', 'post'))
def emaciate(c, factor=0.5, kind=None, at=None):
    """Starvation: the whole body thinned before meshing; kind=withered shrinks one finished limb
    toward its bone.
    Serves: paper_thin_skin_over_bones, one_flesh_arm_remaining."""
    if c.phase == 'shape':
        if at is None:
            c.p['girth'] *= factor ** 0.45
            c.p['limb'] *= factor ** 0.4
            c.p['skin_style'].add('wrinkle')
        return
    if at and at in ('l_arm', 'r_arm') and f'{at[0]}_arm' in c.limbs:
        pts, _r = c.limbs[f'{at[0]}_arm']

        def fn(q):
            i = min(range(len(pts)), key=lambda j: (pts[j] - q).length_squared)
            return pts[i] + (q - pts[i]) * factor
        warp(c, fn, tags={f'{at[0]}_arm', f'{at[0]}_sleeve'})


@part('deform', phases=('post',))
def squash(c, at='head', factor=0.6):
    """Crushes finished geometry: the skull flattened by peat, one side of the body crushed flat.
    Serves: skull_flattened_by_peat, one_side_crushed_flat."""
    if at == 'head':
        hc, neck_top, pred = head_region(c)
        warp(c, lambda q: Vector((hc.x + (q.x - hc.x) * (1 + (1 - factor) * 0.5), q.y, hc.z + (q.z - hc.z) * factor)), pred=pred)
    else:
        sgn = -1 if at.endswith('_r') else 1
        seed = c.id * 1.3

        def fn(q):
            if q.x * sgn <= 0:
                return q
            x = q.x * factor + 0.006 * noise.noise(q * 30 + Vector((seed, 0, 0)))
            return Vector((x, q.y * (1 + 0.15 * (1 - factor)), q.z))
        warp(c, fn)
        c.anchors['side_r' if sgn < 0 else 'side_l'] = (Vector((sgn * 0.03, -0.02, 0.62 * c.p['height'])), Vector((sgn, -0.3, 0)).normalized())


@part('deform', phases=('post',))
def swell(c, at='face', factor=1.3):
    """Local swelling of finished geometry with a soft falloff: face, neck glands, feet, cheeks,
    every joint, the fingers, the toes.
    Serves: purple_swollen_face, neck_glands_swollen, bare_feet_swollen_black, crust_crammed_in_cheeks,
    knobbed_swollen_joints, ring_sunk_into_swollen_finger, swollen_purple_toes_bursting_boots."""
    if at == 'face':
        hc, (a, b, h) = c.sites['head']
        inflate(c, hc + Vector((0, -b * 0.4, -h * 0.2)), b * 0.9, factor)
    elif at == 'neck':
        for k in (0.35, 0.7):
            for sg in (1, -1):
                p, n, _ = c.on_limb('neck', k, sg * 1.3)
                inflate(c, p, 0.02, factor)
    elif at == 'cheeks':
        for p, n in spots(c, 'cheeks'):
            inflate(c, p - n * 0.01, 0.022, factor)
    elif at in ('feet', 'toes'):
        for p, n in spots(c, 'feet'):
            inflate(c, p + Vector((0, -0.02 if at == 'toes' else 0.01, -0.005)), 0.04, factor)
    elif at == 'joints':
        for p, n in spots(c, 'joints'):
            inflate(c, p - n * 0.008, 0.025, factor)
    else:  # fingers
        s = side_of(at)
        for pts, radii, nf in c.fingers.get(s, []):
            for q in pts[1:4]:
                inflate(c, q, 0.008, factor)


@part('deform', phases=('post',))
def cave_in(c, at='chest', depth=0.05):
    """Sinks finished flesh inward: a caved chest, hollow cheeks, a belly sucked back to the spine.
    Serves: sunken_chest_cavity, sunken_cheeks, cheeks_hollowed_to_teeth, belly_hollowed_to_spine."""
    r = {'cheeks': 0.02, 'chest': 0.07, 'belly': 0.075}.get(at, 0.05)
    for p, n in spots(c, at):
        inflate(c, p + n * 0.01, r, 0.0, axis=-n * (depth / r))
        if at == 'belly':  # the empty hollow shows its shadowed bottom
            c.add(blob(p - n * depth * 0.9, (r * 0.8, 0.01, r * 0.9), rot=frame(n)), c.mat('#3a2018', 'flesh'), 'torso')


@part('deform', phases=('shape', 'post'))
def pose(c, arms=None, body=None, feet=None, hover=None, legs=None, limbs=None):
    """The posture the bestiary's gait implies: arm poses before meshing; a body bent onto all
    fours or back into a bridge after; toes pointed; hovering; hopping; limbs dangling.
    Serves: toes_pointed_never_touching, hands_spinning_hair_into_rope, single_leg_hopping,
    upper_half_walking_on_hands, limbs_swinging_independently, arms_crossed_on_chest,
    fists_curled_boxer_pose, gnawing_his_own_hand, empty_bowl_held_out, crawling_on_all_fours,
    walks_bent_backward_in_bridge, no_legs_below_knees, rotted_hand_raised_in_blessing."""
    p = c.p
    if c.phase == 'shape':
        one_sided = {'blessing': 'r', 'hand_to_mouth': 'l'}
        if arms in one_sided:
            p[f'arms_{one_sided[arms]}'] = arms
        elif arms == 'walk_on_hands':
            p['arms'] = 'hang'
        elif arms:
            p['arms'] = arms
        if body == 'all_fours':
            p['arms'] = 'forward'
        if body == 'bridge':
            p['arms'] = 'raised'
        if feet == 'pointed':
            p['pointed'] = 1
        if hover:
            p['lift'] = hover
        if legs == 'hop':
            p['lift'] = 0.05
        if limbs == 'dangle':
            p['arms_l'], p['arms_r'] = 'lurch', 'wide'
        return
    H = p['height']
    if body == 'all_fours':  # pitch the body forward over the hips; the head looks up again
        hz = 0.47 * H
        bend(c, Vector((0, 0, hz)), 'X', math.radians(-72), hz, hz + 0.12 * H)
        neck, face = c.anchor('neck')[0], c.anchor('face')[0]
        ax = (face - neck).normalized()
        R = Matrix.Rotation(math.radians(60), 3, 'X')
        warp(c, lambda q: neck + R @ (q - neck), pred=lambda q: (q - neck).dot(ax) > 0.02 and (q - face).length < 0.2)
    elif body == 'bridge':  # bent backward until the hands reach the floor behind
        hz = 0.5 * H
        bend(c, Vector((0, 0, hz)), 'X', math.radians(150), hz, hz + 0.3 * H)
    elif limbs == 'dangle':
        for s, sg in (('l', 1), ('r', -1)):
            sh = c.anchor(f'{s}_shoulder')[0]
            bend(c, sh, 'Y', math.radians(sg * 14), -sh.z, -sh.z + 0.05, sign=-1,
                 tags={f'{s}_arm', f'{s}_hand', f'{s}_sleeve'})
    elif legs == 'hop':  # the right leg tucked up behind
        knee = c.anchor('r_knee')[0]
        bend(c, knee, 'X', math.radians(80), -knee.z, -knee.z + 0.03, sign=-1, tags={'r_leg', 'r_foot', 'r_trouser'})


@part('deform', phases=('post',))
def head_tilt(c, angle=80, drop=0.0, toward=None, at=None):
    """The neck broken: the head (and everything on it) rolled onto the shoulder, dropped, knocked
    against the twin's head, or turned upside down.
    Serves: neck_broken_head_on_shoulder, heads_knocking_together, neck_broken_head_sideways,
    head_upside_down_between_feet."""
    hc, neck_top, pred = head_region(c)
    piv = Vector((hc.x, hc.y, neck_top))
    if toward == 'twin':
        R = Matrix.Rotation(math.radians(angle), 3, 'X')
        warp(c, lambda q: piv + R @ (q - piv), pred=lambda q: pred(q) and q.y < 0.085)
        piv2 = Vector((-hc.x, 0.17 - hc.y, neck_top))
        R2 = Matrix.Rotation(math.radians(-angle), 3, 'X')
        warp(c, lambda q: piv2 + R2 @ (q - piv2), pred=lambda q: q.z > neck_top and q.y >= 0.085 and abs(q.y - piv2.y) < 0.2)
        return
    if at == 'feet':  # the bridge already hung the head low: spin it so the face looks forward
        R = Matrix.Rotation(math.pi, 3, 'Z')
        cen = c.sites['head'][0]
        warp(c, lambda q: cen + R @ (q - cen), pred=lambda q: (q - cen).length < 0.12)
        return
    R = Matrix.Rotation(math.radians(-angle), 3, 'Y')
    d = Vector((0, 0, -drop))
    warp(c, lambda q: piv + R @ (q - piv) + d, pred=pred)
    raw = c.mat('raw', hex='#4a1420')
    for k in range(4):  # the torn, bruised side of the broken neck
        c.add(lump(c.rng, piv + Vector((0.02, -0.01 + 0.01 * k, 0.005 * k)), (0.012, 0.01, 0.008), amp=0.4), raw, 'wound')


@part('deform', phases=('post',))
def twist(c, at='spine', kind='fold_side', angle=40):
    """The spine folded sideways: everything above the waist rolled over to one side.
    Serves: spine_folded_sideways."""
    hz = 0.55 * c.p['height']
    bend(c, Vector((0, 0, hz)), 'Y', math.radians(angle), hz, hz + 0.12 * c.p['height'])


@part('deform', phases=('post',))
def limb_break(c, at='knees', angle=-60, count=1, kind=None):
    """Limbs bent the wrong way: the shins swung forward from the knees like a bird's, or one arm
    folded like paper at several points.
    Serves: legs_broken_backward_at_knees, arm_bent_like_folded_paper."""
    if at == 'knees':
        for s in 'lr':
            if f'{s}_knee' not in c.anchors:
                continue
            k = c.anchor(f'{s}_knee')[0]
            bend(c, k, 'X', math.radians(angle), -k.z, -k.z + 0.03, sign=-1,
                 tags={f'{s}_leg', f'{s}_foot', f'{s}_trouser', 'crust', 'wound', 'bone', 'fluid'})
        return
    s = side_of(at)
    tags = {f'{s}_arm', f'{s}_hand', f'{s}_sleeve'}
    done = []
    for j, t in enumerate((0.35, 0.6, 0.82)[:int(count)]):
        piv, tan, _r = c.limb_frame(f'{s}_arm', t)
        for R0, p0, t0 in done:  # follow the folds already made
            if (piv - p0).dot(t0) > 0:
                piv, tan = p0 + R0 @ (piv - p0), R0 @ tan
        ax = tan.cross(Vector((0, -1, 0))).normalized()
        R = Matrix.Rotation(math.radians(70 * (-1) ** j), 3, ax)
        done.append((R, piv, tan))
        warp(c, lambda q, R=R, piv=piv: piv + R @ (q - piv), pred=lambda q, piv=piv, tan=tan: (q - piv).dot(tan) > 0, tags=tags)
        c.add(lump(c.rng, piv, (0.014, 0.012, 0.014), amp=0.35), c.mat('#4a2a3a', 'flesh'), f'{s}_arm')


@part('deform', phases=('shape', 'build'))
def segment_rings(c, count=8):
    """The grub's body in swollen segments, each seam a dark sunk ring.
    Serves: bloated_white_segmented_body."""
    if c.phase == 'shape':
        c.p['segments'] = int(count)
        return
    seam = c.mat('accent', 'wet')
    lo, hi = 0.06, 0.8
    for k in range(int(count)):
        z = lo + (hi - lo) * (k + 0.5) / count
        pts = [c.outer(z, TAU * j / 28, -0.002)[0] for j in range(29)]
        c.add(tube(pts, [0.005] * 29, sides=6, cap_start=False, cap_end=False), seam, 'seam')


@part('deform')
def skin_fold(c, at='neck', count=3):
    """Empty skin hanging in folds: the starved wattle under the jaw, flaps at the waist.
    Serves: neck_wattle_hanging_empty, folded_skin_flaps_at_waist."""
    skin = c.mat('skin')
    if at == 'neck':
        chin = c.anchor('chin')[0]
        for k in range(int(count)):
            z = chin.z - 0.012 - 0.014 * k
            pts = [chin + Vector((0.03 * math.sin(a), -0.004 + 0.01 * k - 0.012 * math.cos(a), z - chin.z - 0.01 * math.cos(a)))
                   for a in [-1.3 + 2.6 * j / 8 for j in range(9)]]
            c.add(flatten(tube(pts, [0.006 + 0.004 * math.sin(math.pi * j / 8) for j in range(9)], sides=8), pts, lambda j: Z, 0.4),
                  skin, 'fold', subd=1)
    else:
        z = 0.56 * c.p['height']
        for k in range(int(count)):
            d0 = -1.4 + 2.8 * k / max(count - 1, 1)
            pts = [c.outer(z - 0.012 * j, d0 + 0.5 * (j / 6 - 0.5), 0.004 + 0.012 * math.sin(math.pi * j / 6))[0] for j in range(7)]
            c.add(tube(pts, [0.008, 0.011, 0.013, 0.014, 0.013, 0.011, 0.008], sides=8), skin, 'fold', subd=1)


@part('deform', phases=('post',))
def slip(c, target='mask', drop=0.04):
    """A worn thing slipped down: the mask hangs crooked and low, the real face shows above it.
    Serves: mask_slipping_showing_real_face."""
    cen = c.sites.get(target, (c.anchor('face')[0], None))[0]
    R = Matrix.Rotation(math.radians(14), 3, 'Y')
    warp(c, lambda q: cen + R @ (q - cen) - Z * drop, tags={target})


@part('deform', phases=('post',))
def melt(c, at='face', drop=0.05):
    """Flesh run like wax: the face sliding down off the skull, a hand melted into what it holds,
    the whole body slumped into a spreading heap.
    Serves: melted_wax_face_sliding, arm_melted_into_hammer, body_of_congealed_gravy."""
    if at == 'face':
        hc, (a, b, h) = c.sites['head']

        def fn(q):
            w = smooth((hc.y - q.y) / b) * math.exp(-((q.z - hc.z) / (h * 1.2)) ** 2)
            return q - Z * drop * w + Vector((0, -0.006 * w, 0))
        warp(c, fn, pred=lambda q: q.y < hc.y and abs(q.z - hc.z) < h * 2)
        m = c.mat('skin')
        for k in range(6):
            p = hc + Vector((c.rng.uniform(-a, a) * 0.7, -b * 0.85, -h * 0.9 - drop))
            c.add(tube([p, p - Z * c.rng.uniform(0.02, 0.05)], [0.006, 0.004], sides=6), m, 'drip')
            c.add(blob(p - Z * 0.05, (0.006, 0.006, 0.009)), m, 'drip')
    elif at == 'body':
        H = max(v.co.z for _t, me in c.meshes for v in me.vertices)

        def fn(q):
            u = gb.clamp(q.z / H)
            k = 1 + 0.45 * (1 - u) ** 2
            return Vector((q.x * k, q.y * k, q.z * (0.86 + 0.14 * u)))
        warp(c, fn)
    else:  # a hand
        s = side_of(at)
        hand = c.anchor(f'{s}_hand')[0]
        inflate(c, hand, 0.035, 1.0, axis=-Z * 0.4)
        m = c.mat('skin')
        for k in range(4):
            p = hand + Vector((c.rng.uniform(-0.02, 0.02), c.rng.uniform(-0.02, 0.02), -0.02))
            c.add(tube([p, p - Z * 0.04, p - Z * 0.06 + Vector((0, -0.005, 0))], [0.009, 0.007, 0.005], sides=6), m, 'drip')


@part('deform', phases=('build',))
def fuse(c, at='back', **kw):
    """Grown together: a rind of swollen flesh and raw seam where the body meets what is fused to
    it (corpses, a headstone, cage bars, a burned-on apron or smock).
    Serves: back_rotted_together_with_corpses, leather_apron_burned_into_chest,
    potters_smock_fused_on, cage_bars_fused_into_flesh, headstone_fused_into_back."""
    other = kw.get('with')
    pts = spots(c, other) if other in c.sites else spots(c, at)
    if other == 'cage':
        pts = c.sites.get('cage_contacts', pts)
    skin, raw = c.mat('skin'), c.mat('raw', hex='#5a1414')
    per = max(3, 24 // max(len(pts), 1))
    for p, n in pts:
        M = frame(n)
        for k in range(per):
            a = TAU * k / per
            q = p + M @ Vector((0.035 * math.cos(a), -0.004, 0.035 * math.sin(a)))
            c.add(lump(c.rng, q, (0.014, 0.009, 0.012), rot=M, amp=0.4), skin if k % 3 else raw, 'fuse')


@part('deform', phases=('shape',))
def mound_shape(c, height=1.2, spread=1.4):
    """The body is a heaped grave mound (the mound base reads these proportions).
    Serves: body_is_a_grave_mound."""
    c.p['special'] = 'mound'
    c.p['mound_h'], c.p['mound_spread'] = height, spread


@part('deform', phases=('shape',))
def bark_trunk(c, height=2.0, girth=0.5):
    """The body is a dead oak trunk (the tree base reads these proportions).
    Serves: dead_oak_trunk_body."""
    c.p['special'] = 'tree'
    c.p['trunk_h'], c.p['trunk_g'] = height * 0.5, girth


@part('deform')
def ice_slab(c, at='waist', kind='ring'):
    """A collar of pond ice frozen round the waist, jagged at its broken edge.
    Serves: ice_ring_frozen_round_waist."""
    ice = c.mat('#c8e0f0', 'glass', alpha=0.55, rough=0.08)
    z = c.anchor('waist')[0].z
    for k in range(18):
        a = TAU * k / 18
        p, n = c.outer(z, a, 0.05)
        r = c.rng.uniform(0.05, 0.08)
        c.add(box(p + n * 0.03, (r, 0.035, c.rng.uniform(0.02, 0.035)), rot=frame(n) @ Euler((c.rng.uniform(-0.2, 0.2), 0, 0)).to_matrix()),
              ice, 'ice')


@part('deform', phases=('shape', 'build'))
def clay_hands(c, hollow=1):
    """Hands fired to hollow clay: glazed shells, crazed, open and dark at the wrist.
    Serves: hollow_fired_clay_hands."""
    if c.phase == 'shape':
        return
    c.drop(('l_hand', 'r_hand'))
    clay = c.mat('accent', 'metal', metal=0.0, rough=0.12, coat=1.0)
    for s in 'lr':
        if f'{s}_wrist' not in c.anchors:
            continue
        wr, f = c.anchors[f'{s}_wrist']
        hand_mesh(c, wr, f, Vector((0, 0, 1)) if abs(f.z) < 0.8 else Vector((0, -1, 0)), 1.15, clay, f'{s}_hand', curl=0.15)
        c.add(blob(wr + f * 0.004, (0.016, 0.004, 0.016), rot=frame(f)), c.mat('void'), 'void')
        for k in range(5):
            q = wr + f * c.rng.uniform(0.02, 0.06) + Vector((c.rng.uniform(-0.015, 0.015), c.rng.uniform(-0.01, 0.01), 0))
            c.add(tube([q, q + Vector((0.01, 0.004, -0.008))], [0.0012, 0.0008], sides=4), c.mat('#3a2010', 'matte'), 'crack')


@part('deform', phases=('shape', 'build'))
def finger_stubs(c, kind='candle', length=0.3):
    """Fingers burned down like candles: short stubs of flesh, wax pooled on each, a black wick.
    Serves: fingers_burned_to_candle_stubs."""
    if c.phase == 'shape':
        c.p['finger_flesh'] = min(c.p['finger_flesh'], max(length, 0.25))
        return
    wax = c.mat('fluid', 'wet')
    wick = c.mat('#0a0806', 'matte')
    for s in 'lr':
        for pts, radii, nf in c.fingers.get(s, []):
            e, d = pts[nf], (pts[nf] - pts[nf - 1]).normalized()
            c.add(blob(e, (radii[nf] * 1.35, radii[nf] * 1.35, radii[nf] * 0.9), rot=frame(d)), wax, 'wax')
            c.add(tube([e, e + d * 0.008 + Z * 0.004], [0.0011, 0.0008], sides=4), wick, 'wick')
            c.add(blob(e + d * 0.006 - Z * 0.012, (0.003, 0.003, 0.006)), wax, 'wax')


@part('deform')
def bulge_stuffing(c, at='chest', kind='bread'):
    """Clothes stuffed with hoarded things: lumpy bulges under the cloth and the stuffing poking out
    at the collar and hem (mouldy bread, wads of newspaper).
    Serves: shirt_stuffed_with_mouldy_bread, newspaper_stuffed_in_coat."""
    cloth = c.mat('cloth')
    stuff = c.mat('#8a6030', 'matte') if kind == 'bread' else c.mat('#c8c0a8', 'matte')
    H = c.p['height']
    for k in range(9):
        z, d = c.rng.uniform(0.55, 0.75) * H, c.rng.uniform(-1.3, 1.3)
        p, n = c.outer(z, d, 0.004)
        c.add(lump(c.rng, p, (0.03, 0.018, 0.03), rot=frame(n), amp=0.3), cloth, 'bulge', subd=1)
    for k in range(10):
        z = (0.8 if k % 2 else 0.5) * H
        p, n = c.outer(z, c.rng.uniform(-1.0, 1.0), 0.012)
        if kind == 'bread':
            c.add(lump(c.rng, p, (0.02, 0.016, 0.014), amp=0.35), stuff, 'stuff')
        else:
            c.add(box(p, (0.022, 0.003, 0.016), rot=(c.rng.uniform(-1, 1), c.rng.uniform(-1, 1), 0)), stuff, 'stuff')
