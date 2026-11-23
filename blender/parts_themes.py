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
        @P.coloured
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
            c.p['height'] *= 1 + length * 0.1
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
        bend(c, Vector((0, 0, hz)), 'X', math.radians(72), hz, hz + 0.12 * H)
        neck, face = c.anchor('neck')[0], c.anchor('face')[0]
        ax = (face - neck).normalized()
        R = Matrix.Rotation(math.radians(-60), 3, 'X')
        warp(c, lambda q: neck + R @ (q - neck), pred=lambda q: (q - neck).dot(ax) > 0.02 and (q - face).length < 0.2)
    elif body == 'bridge':  # bent backward until the hands reach the floor behind
        hz = 0.5 * H
        bend(c, Vector((0, 0, hz)), 'X', math.radians(-150), hz, hz + 0.3 * H)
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


# ============================================================================ wounds

def slit(c, path, width, raw, skin, fluid=None, tag='wound'):
    """A wound along a surface path [(p, n)]: a dark core, raw lips either side, optional wet."""
    n_ = len(path)
    core = [p - n * 0.002 for p, n in path]
    w = [width * (0.3 + 0.7 * math.sin(math.pi * (i + 0.5) / n_)) for i in range(n_)]
    c.add(tube(core, [x * 0.7 for x in w], sides=6), c.mat('void'), tag)
    for sg in (1, -1):
        lip = []
        for i, (p, n) in enumerate(path):
            t = (path[min(i + 1, n_ - 1)][0] - path[max(i - 1, 0)][0])
            t = t.normalized() if t.length > 1e-6 else X
            lip.append(p + n.cross(t).normalized() * sg * w[i] + n * 0.0015)
        c.add(tube(lip, [x * 0.45 for x in w], sides=6), raw, tag)
    if fluid is not None:
        mid = path[n_ // 2]
        c.add(tube([mid[0] + mid[1] * 0.003, mid[0] + mid[1] * 0.006 - Z * 0.035], [width * 0.4, width * 0.25], sides=6), fluid, 'fluid')
        c.add(blob(mid[0] + mid[1] * 0.006 - Z * 0.038, (width * 0.35,) * 3), fluid, 'fluid')
    c.sites.setdefault('gashes', []).append(path[n_ // 2])


@part('wound')
def gash(c, at='belly', length=0.2, fluid=None, kind=None, count=1, shape=None, open=0):
    """Cuts in the flesh: one long gash, an X, a run of whip lashes, old wounds reopened, a limb
    opened lengthwise (wide, with the meat showing), a throat split open.
    Leaves sites 'gashes'.
    Serves: belly_split_under_leather_apron, back_whipped_to_ribbons, cross_cut_torso_x_scar,
    forearm_opened_lengthwise, old_wounds_reopened, throat_split_from_screaming."""
    tree = bvh(c)
    raw, skin = c.mat('raw', hex='#8a1418'), c.mat('skin')
    wet = c.mat('fluid', 'wet') if fluid or open or kind == 'lashes' else None
    if kind == 'lashes':
        H = c.p['height']
        for k in range(int(count)):
            z = (0.52 + 0.27 * k / max(count - 1, 1)) * H
            start, _n = c.outer(z + 0.04, math.pi + 0.7, 0.0)
            tan = Vector((-1, 0, -0.45 + 0.1 * (k % 3))).normalized()
            slit(c, path_on(c, tree, start, tan, 0.2, steps=10), 0.006, raw, skin, wet if k % 3 == 0 else None)
        return
    if at in ('l_forearm', 'r_forearm') and f'{at[0]}_fore' in c.limbs:
        limb = f'{at[0]}_fore'
        path = [c.on_limb(limb, 0.1 + 0.8 * i / 10, 0.0, off=0.0)[:2] for i in range(11)]
        w = 0.016 if open else 0.006
        slit(c, path, w, raw, skin, wet)
        meat = c.mat('raw', hex='#a01a1e')
        for p, n in path[1:-1]:  # the opened meat between the lips
            c.add(lump(c.rng, p - n * 0.004, (0.007, 0.004, 0.009), rot=frame(n), amp=0.3), meat, 'wound')
        c.sites['forearm_open'] = (path[1][0], path[-2][0])
        return
    if at == 'throat':
        path = [c.on_limb('neck', 0.45, a, off=0.0)[:2] for a in [-1.3 + 2.6 * i / 10 for i in range(11)]]
        slit(c, path, 0.009 if open else 0.005, raw, skin, wet)
        return
    if at == 'body':
        for p, n in surf(c, count, pred=lambda q: q.z > 0.3 * c.p['height']):
            tan = n.cross(Z).normalized() if abs(n.z) < 0.9 else X
            slit(c, path_on(c, tree, p, tan, 0.07, steps=6), 0.005, raw, skin, wet)
        return
    p, n = spots(c, at)[0]
    if shape == 'x':
        for sgn in (1, -1):
            tan = Vector((sgn, 0, 1)).normalized()
            start = p - tan * length * 0.5
            slit(c, path_on(c, tree, start, tan, length, steps=12), 0.007, raw, skin, wet)
        return
    start = p + Vector((length * 0.5, 0, 0.01))
    slit(c, path_on(c, tree, start, Vector((-1, 0, -0.08)).normalized(), length, steps=12), 0.008, raw, skin, wet)


@part('wound')
def groove(c, at='neck', kind='rope_burn', colour=None, deep=0):
    """A groove worn into flesh by a rope or strap: sunk dark-red channel with raw weeping lips;
    spiral runs it round the whole body.
    Serves: rope_burn_groove_around_neck, shared_rope_burn_weeping, spiral_rope_burns_whole_body,
    wrists_rope_cut_to_bone, sledge_harness_cut_into_chest."""
    m = c.mat(colour or '#7a1a1a', 'raw')
    lips = c.mat('#5a2020', 'flesh')
    loops = []
    if at == 'neck':
        loops.append([c.on_limb('neck', 0.5 + 0.08 * math.sin(a), a, off=-0.002)[0] for a in [TAU * k / 24 for k in range(25)]])
    elif at == 'wrists':
        for s in 'lr':
            if f'{s}_fore' in c.limbs:
                loops.append([c.on_limb(f'{s}_fore', 0.9, a, off=-0.002)[0] for a in [TAU * k / 18 for k in range(19)]])
    elif at == 'body':
        H = c.p['height']
        loops.append([c.outer((0.47 + 0.34 * u) * H, u * TAU * 4, -0.001)[0] for u in [k / 120 for k in range(121)]])
        for s in 'lr':
            for limb in (f'{s}_arm', f'{s}_leg'):
                if limb in c.limbs:
                    loops.append([c.on_limb(limb, 0.05 + 0.9 * u, u * TAU * 3, off=-0.001)[0] for u in [k / 48 for k in range(49)]])
    else:  # a strap across the chest
        H = c.p['height']
        loops.append([c.outer((0.7 - 0.1 * u) * H, -1.6 + 3.2 * u, -0.001)[0] for u in [k / 24 for k in range(25)]])
    r = 0.0045 if not deep else 0.006
    for pts in loops:
        c.add(tube(pts, [r] * len(pts), sides=6), m, 'groove')
        for dz in (r * 1.6, -r * 1.6):
            c.add(tube([q + Vector((0, 0, dz)) for q in pts], [r * 0.6] * len(pts), sides=5), lips, 'groove')
    c.sites['groove'] = (loops[0][len(loops[0]) // 3], Vector((0, -1, 0)))


@part('wound')
def bite_marks(c, at='calves', count=4, deep=0):
    """Bites: crescents of tooth pits in a ring of bruise, the deep ones torn out to the meat.
    Serves: ankles_gnawed_to_bone, rat_bite_holes_in_calves, fingers_gnawed_to_knuckle,
    chunks_bitten_from_own_arm."""
    pts = spots(c, at)
    if at in ('l_arm', 'r_arm') and f'{at[0]}_arm' in c.limbs:
        pts = [c.on_limb(f'{at[0]}_arm', 0.3 + 0.55 * k / max(count - 1, 1), c.rng.uniform(-1, 1))[:2] for k in range(int(count))]
    elif len(pts) < count:
        pts = [(p + Vector((c.rng.uniform(-0.02, 0.02), c.rng.uniform(-0.01, 0.01), c.rng.uniform(-0.04, 0.04))), n)
               for k in range(int(count)) for p, n in [pts[k % len(pts)]]]
    void, raw, bruise = c.mat('void'), c.mat('raw', hex='#7a1010'), c.mat('#3a1a28', 'flesh')
    for p, n in pts:
        M = frame(n)
        c.add(blob(p - n * 0.002, (0.02, 0.002, 0.016), rot=M), bruise, 'wound')
        for k in range(8):
            a = math.pi * (0.1 + 0.8 * k / 7)
            q = p + M @ Vector((0.014 * math.cos(a), 0.0, 0.011 * math.sin(a) - 0.004))
            c.add(blob(q, (0.0024, 0.003, 0.0028), rot=M, u=6, v=4), void, 'wound')
        if deep:
            c.add(blob(p - n * 0.006, (0.014, 0.008, 0.012), rot=M), void, 'wound')
            for k in range(7):
                a = TAU * k / 7
                c.add(lump(c.rng, p + M @ Vector((0.016 * math.cos(a), 0.001, 0.013 * math.sin(a))), (0.005, 0.004, 0.005), amp=0.4), raw, 'wound')


@part('wound')
def blisters(c, kind=None, at='body', count=12, size=0.02, burst=0, translucent=0, sag=0):
    """Swellings on the skin: plague buboes (purple-black lumps), pox pustules (small, yellow
    headed), burn blisters (taut translucent domes of fluid, the big ones sagging); burst ones are
    split craters weeping.
    Serves: buboes_on_neck, apple_sized_armpit_buboes, one_burst_bubo_oozing,
    face_carpeted_with_pustules, burst_pustules_crusting, skin_bubbling_with_blisters,
    body_covered_in_fluid_blisters, blisters_wobbling_as_he_moves, weeping_burn_blisters_on_arm."""
    if kind == 'bubo':
        size = size or 0.03
        skin = c.mat('#4a1a3a', 'flesh')
        head = c.mat('#2a0a14', 'flesh')
    elif kind == 'pustule':
        size = 0.004
        skin, head = c.mat('#a02a30', 'flesh'), c.mat('fluid', 'wet')
    else:
        skin = c.mat('fluid', 'glass', alpha=0.55, rough=0.05, coat=1.0) if translucent or True else None
        head = skin
    if at == 'face':
        hc, (a, b, h) = c.sites['head']
        pts = surf(c, count, tags={'head'}, pred=lambda q: q.y < hc.y - b * 0.3)
    elif at in ('l_arm', 'r_arm'):
        pts = [c.on_limb(f'{at[0]}_arm', c.rng.uniform(0.2, 0.95), c.rng.uniform(-2.5, 2.5))[:2] for _ in range(int(count))]
    elif at == 'body':
        pts = surf(c, count)
    else:
        base_pts = spots(c, at)
        pts = [base_pts[k % len(base_pts)] for k in range(int(max(count, len(base_pts))))]
        if len(base_pts) < count:
            pts = [(p + Vector((c.rng.uniform(-0.015, 0.015), 0, c.rng.uniform(-0.015, 0.015))), n) for p, n in pts]
    void, wet = c.mat('void'), c.mat('fluid', 'wet')
    for i, (p, n) in enumerate(pts):
        M = frame(n)
        r = size * c.rng.uniform(0.6, 1.2)
        if burst and (kind != 'pustule' or i % 3 == 0):
            for k in range(8):
                a = TAU * k / 8
                c.add(lump(c.rng, p + M @ Vector((r * 0.8 * math.cos(a), r * 0.2, r * 0.8 * math.sin(a))), (r * 0.35,) * 3, amp=0.4, u=8, v=6),
                      skin, 'blister')
            c.add(blob(p + n * r * 0.1, (r * 0.6, r * 0.2, r * 0.6), rot=M), wet, 'blister')
            continue
        dome = blob(p - n * r * 0.15, (r, r * (0.8 if kind == 'bubo' else 0.6), r), rot=M, u=12, v=8)
        if sag:
            for v in dome.verts:
                v.co.z -= max(0.0, (p.z - v.co.z)) * 0.6 + r * 0.25 * max(0.0, (p - v.co).dot(n) * -1 / r)
        c.add(dome, skin, 'blister', subd=1)
        if kind == 'pustule':
            c.add(blob(p + n * r * 0.45, (r * 0.45,) * 3, u=8, v=6), head, 'blister')
        elif kind == 'bubo':
            c.add(blob(p + n * r * 0.55, (r * 0.3, r * 0.15, r * 0.3), rot=M), head, 'blister')
        del void
        void = None
    c.sites.setdefault('blisters', []).extend(pts)


@part('wound', phases=('shape', 'build'))
def burn(c, at='body', kind='char', colour=None):
    """Burned flesh. char: black crust plates over cracked red; chemical: quicklime-white crust
    flaking; singe: black frizzle and blistered pink; scald: wet shiny pink, peeling; scorch:
    black starburst marks.
    Serves: quicklime_burned_white_skin, charred_black_crust_skin, feet_charred_to_bone,
    scalded_bald_head, half_face_burned_to_skull, scorched_hair_one_side,
    burn_marks_at_contact_points, singed_eyebrows."""
    if c.phase == 'shape':
        if at == 'body' and kind == 'char':
            c.cond = 'charred'
        if at == 'scalp' and kind == 'scald':
            c.p['bald'] = 1
        return
    hexc = colour or {'char': '#120c0a', 'chemical': '#ecebe2', 'singe': '#2a1a14', 'scald': '#d86a6a',
                      'scorch': '#0a0806'}[kind]
    cond = 'charred' if kind in ('char', 'scorch', 'singe') else 'tight'
    m = c.mat(hexc, 'flesh', cond=cond)
    if at == 'body':
        paint(c, lambda q: True, m)
        pts = surf(c, 60)
    else:
        pts = spots(c, at)
        r = {'feet': 0.06, 'face_l': 0.05, 'scalp': 0.07, 'scalp_l': 0.05, 'temples': 0.02, 'brow': 0.025}.get(at, 0.04)
        paint(c, near([p for p, _n in pts], r), m)
        pts = [(p + Vector((c.rng.uniform(-r, r), c.rng.uniform(-r, r) * 0.5, c.rng.uniform(-r, r))) * 1.0, n)
               for p, n in pts for _ in range(10)]
        tree = bvh(c)
        pts = project(tree, [p for p, _n in pts])
    if kind in ('char', 'chemical'):
        flake = c.mat(hexc, 'matte', rough=0.95)
        for p, n in pts:
            M = frame(n)
            s = c.rng.uniform(0.006, 0.014)
            c.add(lump(c.rng, p + n * 0.001, (s, 0.0025, s * 0.8), rot=M @ Euler((0, c.rng.uniform(0, 3), 0)).to_matrix(), amp=0.45, u=8, v=6),
                  flake, 'crust')
    elif kind == 'scorch':
        for p, n in pts[:6]:
            M = frame(n)
            for k in range(6):
                a = TAU * k / 6
                c.add(tube([p, p + M @ Vector((0.012 * math.cos(a), 0.0005, 0.012 * math.sin(a)))], [0.002, 0.0006], sides=4), m, 'burn')
    elif kind in ('singe', 'scald'):
        for p, n in pts[:12]:
            c.add(blob(p, (0.003,) * 3, u=6, v=4), c.mat('#0a0806', 'matte') if kind == 'singe' else c.mat('fluid', 'wet'), 'burn')


@part('wound')
def cross_section(c, at='torso', kind='organs'):
    """The flat cut face of a body halved down the middle: skin rim, yellow fat, red meat, the
    spine in section, organs (lungs, heart, liver, coiled gut); for the head, bone rim and brain.
    Serves: open_cross_section_organs, half_skull_brain_visible."""
    raw, fat, bone = c.mat('raw', hex='#9a1a1e'), c.mat('fat'), c.mat('bone')
    if at == 'head':
        hc, (a, b, h) = c.sites['head']
        o = Vector((0.0005, hc.y, hc.z))
        M = frame(Vector((-1, 0, 0)))
        c.add(blob(o, (b * 0.98, 0.003, h * 0.98), rot=M, u=24, v=8), bone, 'section')
        brain = lump(c.rng, o + Vector((-0.004, 0, h * 0.18)), (b * 0.8, 0.006, h * 0.62), rot=M, amp=0.15, u=20, v=10)
        c.add(brain, c.mat('#c87a8a', 'raw'), 'section')
        for k in range(9):  # the folds of the cortex in section
            a0 = math.pi * k / 8
            q = o + Vector((-0.007, b * 0.62 * math.cos(a0), h * 0.18 + h * 0.5 * math.sin(a0)))
            c.add(tube([q, q + Vector((0, -0.006 * math.cos(a0), -0.008 * math.sin(a0)))], [0.0018, 0.0012], sides=4), c.mat('#8a3a4a', 'raw'), 'section')
        return
    H = c.p['height']
    for k in range(22):
        z = (0.44 + 0.38 * k / 21) * H
        _p, _n = c.outer(z, math.pi / 2, 0)
        front, back = c.outer(z, 0.0, 0)[0], c.outer(z, math.pi, 0)[0]
        mid = Vector((0.0005, (front.y + back.y) / 2, z))
        ry = (back.y - front.y) / 2
        c.add(blob(mid, (0.0015, ry * 0.98, 0.012 * H), u=10, v=6), raw if k % 5 else fat, 'section')
    for k in range(9):
        z = (0.45 + 0.04 * k) * H
        c.add(blob(Vector((0.002, c.outer(z, math.pi)[0].y - 0.03, z)), (0.004, 0.014, 0.012)), bone, 'section')
    organs = [((0.69, 0.022), (0.03, 0.04), '#c88a90'), ((0.66, -0.02), (0.022, 0.024), '#6a0a14'),
              ((0.58, 0.0), (0.04, 0.03), '#5a1a14'), ((0.52, -0.01), (0.035, 0.04), '#c87a6a')]
    for (zz, yy), (ry, rz), col in organs:
        c.add(lump(c.rng, Vector((0.004, c.outer(zz * H, 0)[0].y * 0.5 + yy, zz * H)), (0.006, ry, rz), amp=0.15), c.mat(col, 'raw'), 'section')
    c.sites['section'] = (Vector((0.004, -0.02, 0.6 * H)), X)


@part('wound', phases=('shape', 'build'))
def flay(c, at='chest', pinned=0):
    """Skin taken off: the chest skin opened and pinned back in two flaps over raw striated
    muscle; at=body, all of it gone and every muscle bare.
    Serves: chest_skin_flayed_and_pinned_back, entirely_skinless_red_muscle."""
    muscle = c.mat('#9a1a1a', 'raw')
    if c.phase == 'shape':
        return
    H = c.p['height']
    if at == 'body':
        paint(c, lambda q: True, muscle)
        for k in range(46):  # muscle bundles and white tendon over the torso and limbs
            z, d = c.rng.uniform(0.45, 0.8) * H, c.rng.uniform(-math.pi, math.pi)
            pts = [c.outer(z + 0.012 * j, d + 0.06 * j, -0.001)[0] for j in range(5)]
            c.add(tube(pts, [0.004, 0.007, 0.008, 0.007, 0.004], sides=6), muscle, 'muscle')
        tendon = c.mat('#e8dcc8', 'wet')
        for s in 'lr':
            for limb in (f'{s}_arm', f'{s}_leg'):
                if limb in c.limbs:
                    for j in range(3):
                        pts = [c.on_limb(limb, 0.1 + 0.85 * u, j * 2.1, off=0.001)[0] for u in [i / 10 for i in range(11)]]
                        c.add(tube(pts, [0.0025] * 11, sides=5), tendon if j == 0 else muscle, 'muscle')
        return
    z0, z1 = 0.58 * H, 0.76 * H
    paint(c, lambda q: z0 < q.z < z1 and q.y < 0 and abs(math.atan2(q.x, -q.y)) < 0.9, muscle)
    for k in range(10):
        z = z0 + (z1 - z0) * k / 9
        pts = [c.outer(z, d, 0.0005)[0] for d in (-0.8, -0.4, 0.0, 0.4, 0.8)]
        c.add(tube(pts, [0.0035] * 5, sides=5), c.mat('#6a0a10', 'raw'), 'muscle')
    skin = c.mat('skin')
    flaps = []
    for sg in (1, -1):
        rows = []
        for i in range(6):
            z = z0 + (z1 - z0) * i / 5
            row = []
            for j in range(4):
                d = sg * (0.9 + 0.22 * j)
                p, n = c.outer(z, d, 0.004 + 0.012 * j)
                row.append(p)
            rows.append(row)
        c.add_mesh(sheet(rows, 0.003, skin), 'flap')
        flaps.append(c.outer((z0 + z1) / 2, sg * 1.3, 0.016))
    c.sites['chest_flaps'] = flaps


@part('wound')
def necrosis(c, kind=None, at='fingertips', colour='#0a0a0a', drop=0):
    """Dead flesh: black and shrivelled (frostbite), or green-black rot sloughing; drop=n: that
    many fingers already fallen to the floor.
    Serves: rotting_face_through_crack, black_necrotic_fingertips, black_frostbitten_nose,
    black_fingers_dropping_off, rotted_hand_raised_in_blessing."""
    col = colour if kind != 'rot' or colour != '#0a0a0a' else '#3a4a22'
    if kind == 'rot' and colour == '#0a0a0a':
        col = '#3a4a22'
    m = c.mat(col, 'flesh', cond='charred' if kind != 'rot' else 'decay')
    pts = spots(c, at)
    r = {'face': 0.05, 'nose': 0.016, 'r_hand': 0.05}.get(at, 0.022)
    paint(c, near([p for p, _n in pts], r), m)
    goo = c.mat('#4a5a1a', 'wet')
    for p, n in pts:
        for k in range(5 if kind == 'rot' else 2):
            q = p + Vector((c.rng.uniform(-r, r), -0.004, c.rng.uniform(-r, r))) * 0.6
            c.add(lump(c.rng, q, (r * 0.25, r * 0.15, r * 0.3), amp=0.45), goo if kind == 'rot' else m, 'necrosis')
    for k in range(int(drop)):  # fallen black fingers on the floor
        f = c.anchor('l_foot')[0] + Vector((0.05 + 0.03 * k, -0.08, 0))
        pts2 = [Vector((f.x, f.y - 0.01 * j, 0.006)) for j in range(4)]
        c.add(tube(pts2, [0.006, 0.0058, 0.005, 0.004], sides=6), m, 'necrosis')
        c.add(blob(pts2[0], (0.005,) * 3), c.mat('bone'), 'necrosis')


@part('wound')
def wound_crater(c, at='face_l', depth=0.03, kind=None, count=1, burned=0):
    """A crater eaten into the flesh: dark sunk pit, a ragged raw rim; sores are smaller and many.
    Serves: half_face_eaten_away, sores_on_seat_of_stumps, exit_burn_in_sole."""
    pts = spots(c, at)
    pts = [pts[k % len(pts)] for k in range(max(int(count), len(pts)))]
    r = 0.035 if at == 'face_l' else 0.016
    rim = c.mat('#2a1008', 'matte') if burned else c.mat('raw', hex='#7a1418')
    for i, (p, n) in enumerate(pts):
        if i >= len(spots(c, at)):
            p = p + Vector((c.rng.uniform(-0.03, 0.03), c.rng.uniform(-0.02, 0.02), c.rng.uniform(-0.01, 0.01)))
        M = frame(n)
        c.add(blob(p - n * depth * 0.4, (r * 0.8, depth * 0.5, r * 0.8), rot=M), c.mat('void'), 'wound')
        for k in range(10):
            a = TAU * k / 10
            c.add(lump(c.rng, p + M @ Vector((r * math.cos(a), 0.0, r * math.sin(a))), (r * 0.3, r * 0.22, r * 0.3), amp=0.45, u=8, v=6), rim, 'wound')


@extends('wound_hole')
def _wound_hole(c, orig, at='belly', radius=0.05, ragged=0, count=1, clean=0, kind=None):
    """Holes anywhere else (cheeks, scalp, chest, the whole body): no boolean, a sunk dark well
    with a rim (clean for trepanning, ragged for bites and moth damage). Leaves '<at>_holes'."""
    if at == 'belly' and count == 1 and kind is None:
        return orig(c, at=at, radius=radius, ragged=ragged, count=count, clean=clean)
    if kind == 'bullet_holes':
        radius = 0.008
    if at == 'body':
        pts = surf(c, count, outer=True)
    elif at == 'scalp':
        hc, (a, b, h) = c.sites['head']
        pts = []
        for k in range(int(count)):
            th, e = FRONT + (k - (count - 1) / 2) * 0.55, 0.95
            q = hc + Vector((a * math.cos(e) * math.cos(th), b * math.cos(e) * math.sin(th), h * math.sin(e)))
            pts.append((q, (q - hc).normalized()))
    elif at == 'chest' and count > 1:
        pts = [c.outer(c.anchor('chest')[0].z + c.rng.uniform(-0.06, 0.04), c.rng.uniform(-0.9, 0.9), 0.0) for _ in range(int(count))]
    else:
        pts = spots(c, at)
    rim = c.mat('bone') if clean else c.mat('raw', hex='#6a1216')
    for p, n in pts:
        M = frame(n)
        c.add(blob(p - n * radius * 0.25, (radius, radius * 0.5, radius), rot=M, u=14, v=8), c.mat('void'), 'wound')
        k_n = 10 if clean else 8
        for k in range(k_n):
            a = TAU * k / k_n + (0 if clean else c.rng.uniform(-0.3, 0.3))
            q = p + M @ Vector((radius * 1.05 * math.cos(a), 0.0, radius * 1.05 * math.sin(a)))
            if clean:
                c.add(blob(q, (radius * 0.25,) * 3, u=6, v=4), rim, 'wound')
            else:
                c.add(lump(c.rng, q, (radius * 0.35, radius * 0.25, radius * 0.35), amp=0.45, u=8, v=6), rim, 'wound')
    c.sites[f'{at}_holes'] = pts


@extends('weeping_wound')
def _weeping_wound(c, orig, at='rib_gap', fluid='fluid'):
    """Any other spot: a raw lip and fluid welling and running from it."""
    if at == 'rib_gap' and where(c, at):
        return orig(c, at=at, fluid=fluid)
    m = P.fmat(c, fluid)
    pts = spots(c, at)
    if at in ('l_arm', 'r_arm'):
        pts = c.sites.get('blisters', pts)[:8]
    for p, n in pts[:10]:
        M = frame(n)
        for k in range(5):
            a = TAU * k / 5
            c.add(lump(c.rng, p + M @ Vector((0.01 * math.cos(a), 0.004, 0.006 * math.sin(a))), (0.005, 0.004, 0.006), rot=M, amp=0.3), m, 'fluid')
        L = c.rng.uniform(0.02, 0.05)
        c.add(tube([p + n * 0.005, p + n * 0.006 - Z * L], [0.003, 0.002], sides=6), m, 'fluid')
        c.add(blob(p + n * 0.006 - Z * (L + 0.003), (0.0035, 0.0035, 0.005)), m, 'fluid')


@extends('skin_split')
def _skin_split(c, orig, at='forearms', count=3, length=0.1):
    """Splits anywhere: over the elbows, down the back, across frost-cracked cheeks."""
    if at in ('forearms', 'l_forearm', 'r_forearm'):
        return orig(c, at=at, count=count, length=length)
    tree = bvh(c)
    raw, skin = c.mat('raw', hex='#8a2a1a'), c.mat('skin')
    if at == 'back':
        start = c.anchor('neck')[0] + Vector((0, 0.06, -0.05))
        slit(c, path_on(c, tree, start, Vector((0, 0.1, -1)).normalized(), length, steps=16), 0.009, raw, skin)
        return
    for p, n in spots(c, at):
        for k in range(int(count)):
            tan = n.cross(Z).normalized() if abs(n.z) < 0.9 else X
            tan = (tan + Z * (0.3 * k - 0.15)).normalized()
            slit(c, path_on(c, tree, p - tan * 0.012 + Z * 0.008 * k, tan, 0.026, steps=6), 0.003, raw, skin)


@extends('skin_peel')
def _skin_peel(c, orig, at='cheeks', sheets=4):
    """at=forearms: sheets of skin hanging off the forearms."""
    if at == 'cheeks':
        return orig(c, at=at, sheets=sheets)
    skin = c.mat('skin')
    raw = c.mat('raw', hex='#b04a4a')
    for s in 'lr':
        if f'{s}_fore' not in c.limbs:
            continue
        for k in range(int(sheets)):
            t, a = 0.15 + 0.7 * k / max(sheets - 1, 1), c.rng.uniform(-2.5, 2.5)
            p, n, tan = c.on_limb(f'{s}_fore', t, a)
            c.add(blob(p, (0.012, 0.002, 0.016), rot=frame(n, up=tan)), raw, 'raw')
            side = n.cross(tan).normalized()
            rows = [[p + side * (u - 0.5) * 0.022 + n * (0.002 + 0.012 * v * v) - Z * 0.03 * v - tan * 0.004 * v for u in (0, 0.5, 1)]
                    for v in (0, 0.33, 0.66, 1.0)]
            c.add_mesh(sheet(rows, 0.0012, skin), 'peel')


@extends('raw_patch')
def _raw_patch(c, orig, at='cheeks', colour='accent'):
    """Palms, knuckles, feet, knees: raw wet flesh where the skin has worn away."""
    if at == 'cheeks':
        return orig(c, at=at, colour=colour)
    raw = c.mat(colour, 'raw') if colour != 'accent' else c.mat('raw', hex='#b0303a')
    r = {'feet': 0.03, 'knees': 0.025, 'palms': 0.02, 'knuckles': 0.014}.get(at, 0.02)
    for p, n in spots(c, at):
        c.add(lump(c.rng, p + n * 0.002, (r, 0.005, r * 1.1), rot=frame(n), amp=0.3), raw, 'raw')
        for k in range(4):
            q = p + Vector((c.rng.uniform(-r, r), 0, c.rng.uniform(-r, r)))
            c.add(blob(q + n * 0.004, (0.0025,) * 3, u=6, v=4), c.mat('fluid', 'wet'), 'raw')


# ============================================================================ exposed bone

@part('exposed_bone')
def exposed_skull(c, region='cheek'):
    """Bone showing where the face has gone: cheekbone and orbit rim, the side teeth bared to the
    root, a ragged rim of flesh around it.
    Serves: cheek_flesh_sliding_off_bone, half_face_eaten_away, half_face_burned_to_skull."""
    hc, (a, b, h) = c.sites['head']
    bone, raw = c.mat('bone'), c.mat('raw', hex='#6a1418')
    sg = 1 if region in ('cheek', 'face_l') else -1
    o = hc + Vector((sg * a * 0.55, -b * 0.82, -h * 0.05))
    c.add(lump(c.rng, o, (a * 0.35, b * 0.16, h * 0.32), amp=0.12), bone, 'bone', subd=1)
    orbit = [hc + Vector((sg * 0.024 + 0.017 * math.cos(t), -b * 0.86, h * 0.13 + 0.015 * math.sin(t))) for t in [TAU * k / 14 for k in range(15)]]
    c.add(tube(orbit, [0.0035] * 15, sides=6, cap_start=False, cap_end=False), bone, 'bone')
    for k in range(5):
        phi = sg * (0.3 + 0.16 * k)
        c.add(box(hc + Vector((0.036 * math.sin(phi), -b * 0.8 * math.cos(phi), -h * 0.42)), (0.0038, 0.003, 0.009), (0.0, 0, phi)), bone, 'teeth')
    for k in range(14):
        a0 = TAU * k / 14
        q = o + Vector((a * 0.4 * math.cos(a0), -0.004, h * 0.38 * math.sin(a0)))
        c.add(lump(c.rng, q, (0.007, 0.005, 0.007), amp=0.45), raw, 'wound')


@part('exposed_bone')
def exposed_spine(c, at='back', length=None):
    """The spine bare: a chain of vertebrae (bodies, spines, side wings) along the back, or seen
    from the front through a belly hollowed to it.
    Serves: spine_exposed_through_lashes, spine_visible_from_front, spine_exposed_entire_length."""
    bone = c.mat('bone')
    H = c.p['height']
    z0, z1 = (0.45, 0.84) if length == 'full' else (0.5, 0.75)
    n = 16 if length == 'full' else 10
    d = math.pi if at == 'back' else 0.0
    off = 0.006 if at == 'back' else -0.045
    for k in range(n):
        z = (z0 + (z1 - z0) * k / (n - 1)) * H
        p, nn = c.outer(z, d, off)
        c.add(blob(p, (0.014, 0.011, 0.009)), bone, 'spine', subd=1)
        if at == 'back':
            c.add(cone(p, p + nn * 0.016 - Z * 0.008, 0.005), bone, 'spine')
        for sg in (1, -1):
            c.add(cyl(p, p + Vector((sg * 0.018, 0, 0.002)), 0.0035, sides=6), bone, 'spine')
    if at == 'back':
        raw = c.mat('raw', hex='#7a1014')
        for k in range(20):
            z = (z0 + (z1 - z0) * k / 19) * H
            for sg in (1, -1):
                p, nn = c.outer(z, d + sg * 0.22, 0.0)
                c.add(lump(c.rng, p, (0.007, 0.005, 0.01), amp=0.4), raw, 'wound')
    c.sites['spine'] = (c.outer(0.62 * H, d, off)[0], c.outer(0.62 * H, d)[1])


@part('exposed_bone')
def exposed_teeth(c, at='mouth', length=1.0, material=None, count=None, set_in=None, tilt=None):
    """Teeth bared: a full row in the mouth (long where the gums have gone, some gold, set in wax,
    loose and leaning), or the side teeth showing through holes in the cheeks.
    Serves: cheeks_pecked_open_teeth_showing, lips_burned_away_teeth_bared, real_teeth_set_in_wax,
    cheeks_hollowed_to_teeth, gums_receded_teeth_long, loose_teeth_wobbling, gold_teeth_in_skull."""
    hc, (a, b, h) = c.sites['head']
    bone = c.mat('bone')
    gold = c.mat('accent', 'metal') if material == 'gold' else None
    gum = c.mat('#e8c890', 'wet') if set_in == 'wax' else c.mat('#8a2a30', 'wet')
    if at == 'cheeks':
        for sg in (1, -1):
            for k in range(5):
                phi = sg * (0.55 + 0.13 * k)
                q = hc + Vector((0.04 * math.sin(phi), -b * 0.78 * math.cos(phi), -h * 0.35))
                c.add(box(q, (0.0036, 0.003, 0.008 * length)), bone, 'teeth')
        return
    m, n = c.anchor('mouth')
    for row, dz in ((0, 0.005), (1, -0.006)):
        for i in range(10):
            phi = -0.8 + 1.6 * i / 9
            q = Vector((m.x + 0.026 * math.sin(phi), m.y + 0.006 - 0.008 * (1 - math.cos(phi)) + 0.003, m.z + dz))
            rx = (0.15 * math.sin(i * 2.3)) if tilt else 0.0
            hh = 0.0045 * length
            mat = gold if gold and i in (2, 4, 6, 7) else bone
            c.add(box(q + Vector((0, 0, (hh - 0.0045) * (1 if row == 0 else -1))), (0.0028, 0.0024, hh), (rx, rx * 0.5, phi)), mat, 'teeth')
    c.add(tube([Vector((m.x + 0.027 * math.sin(p), m.y + 0.008, m.z + 0.0105 * length)) for p in (-0.85, -0.4, 0, 0.4, 0.85)],
               [0.003] * 5, sides=6), gum, 'teeth')
    c.add(blob(m + Vector((0, 0.008, 0)), (0.024, 0.006, 0.012)), c.mat('void'), 'mouth')


@part('exposed_bone')
def animal_part(c, kind='dog_ribcage', at=None):
    """A beast's bones on a human body: a dog's deep keeled ribcage, a moose skull for a head
    (palmate antlers on it), a monkey's skeleton crouched on a shoulder.
    Serves: dog_ribcage_in_place_of_his_own, moose_skull_head_on_human_body,
    antlers_wrapped_in_bandage, monkey_skeleton_on_shoulder."""
    bone = c.mat('bone')
    if kind == 'dog_ribcage':
        chest = c.anchor('chest')[0]
        for k in range(9):
            z = chest.z + 0.04 - 0.02 * k
            for sg in (1, -1):
                arc = [Vector((sg * 0.07 * math.sin(u * math.pi * 0.9) * (1 - 0.02 * k), chest.y + 0.05 - 0.1 * u, z - 0.03 * u * u))
                       for u in [j / 6 for j in range(7)]]
                c.add(tube(arc, [0.004] * 7, sides=6), bone, 'bone')
        c.add(tube([Vector((0, chest.y - 0.05, chest.z + 0.04 - 0.03 * k)) for k in range(7)], [0.006] * 7, sides=6), bone, 'bone')
        return
    hc, (a, b, h) = c.sites['head']
    if kind == 'moose_skull':
        c.drop(('head', 'eyes', 'mouth', 'teeth'))
        sk = lump(c.rng, hc + Vector((0, -0.02, 0)), (a * 0.9, b * 1.0, h * 0.85), amp=0.08)
        c.add(sk, bone, 'skull', subd=1)
        snout = [hc + Vector((0, -b * 0.6, -0.01)), hc + Vector((0, -b * 1.6, -0.04)), hc + Vector((0, -b * 2.4, -0.07))]
        c.add(tube(snout, [a * 0.6, a * 0.5, a * 0.36], sides=12), bone, 'skull', subd=1)
        c.add(blob(snout[-1] + Vector((0, -0.01, 0.01)), (a * 0.25, 0.01, a * 0.2)), c.mat('void'), 'skull')
        for sg in (1, -1):
            e = hc + Vector((sg * a * 0.62, -b * 0.55, h * 0.18))
            c.add(blob(e, (0.024, 0.014, 0.02)), c.mat('void'), 'eyes')
            c.add(blob(e + Vector((sg * 0.004, -0.01, 0)), (0.0075,) * 3, u=10, v=8), c.mat('eye_pin'), 'eyes')
        for i in range(8):
            phi = -0.5 + i / 7
            c.add(box(snout[-1] + Vector((a * 0.3 * math.sin(phi), b * 0.6 * i / 7, -a * 0.35)), (0.004, 0.006, 0.008)), bone, 'teeth')
        c.sites['moose'] = (hc + Vector((0, 0, h)), Z)
    elif kind == 'antlers':
        top = hc + Vector((0, 0.01, h * 0.75))
        tines = []
        for sg in (1, -1):
            beam = [top + Vector((sg * a * 0.6, 0, 0)), top + Vector((sg * 0.12, 0.02, 0.05)), top + Vector((sg * 0.22, 0.03, 0.1))]
            c.add(tube(beam, [0.014, 0.011, 0.009], sides=8), bone, 'antler', subd=1)
            palm = lump(c.rng, beam[-1] + Vector((sg * 0.08, 0.02, 0.05)), (0.1, 0.012, 0.06), rot=(0.2, sg * 0.3, sg * 0.4), amp=0.12)
            c.add(palm, bone, 'antler', subd=1)
            for k in range(6):
                q = beam[-1] + Vector((sg * (0.02 + 0.03 * k), 0.02, 0.07 + 0.01 * (k % 2)))
                c.add(cone(q, q + Vector((sg * 0.02, 0.0, 0.07)), 0.007), bone, 'antler')
                tines.append((q, Z))
        c.sites['antlers'] = tines[::3]
    else:  # monkey skeleton on a shoulder
        sh = c.anchor(at or 'l_shoulder')[0] + Vector((0.01, 0.01, 0.02))
        c.add(lump(c.rng, sh + Vector((0, 0, 0.1)), (0.032, 0.03, 0.034), amp=0.1), bone, 'monkey', subd=1)
        for sg in (1, -1):
            c.add(blob(sh + Vector((sg * 0.012, -0.026, 0.104)), (0.008, 0.005, 0.008)), c.mat('void'), 'monkey')
        spine = [sh + Vector((0, 0.02, 0.07 - 0.015 * k)) for k in range(6)]
        c.add(tube(spine, [0.004] * 6, sides=6), bone, 'monkey')
        for k in range(4):
            for sg in (1, -1):
                q = spine[1 + k]
                c.add(tube([q, q + Vector((sg * 0.02, -0.01, -0.005)), q + Vector((sg * 0.022, -0.025, -0.01))], [0.002] * 3, sides=4), bone, 'monkey')
        for sg in (1, -1):
            hand = sh + Vector((sg * 0.03, -0.02, -0.01))
            c.add(tube([spine[1], hand + Vector((0, 0, 0.03)), hand], [0.003, 0.0025, 0.002], sides=5), bone, 'monkey')
            c.add(tube([spine[-1], spine[-1] + Vector((sg * 0.03, -0.03, 0.02)), sh + Vector((sg * 0.04, -0.04, -0.005))], [0.003, 0.0025, 0.002], sides=5), bone, 'monkey')
        c.add(tube([spine[-1], spine[-1] + Vector((0, 0.06, -0.04)), spine[-1] + Vector((0.02, 0.09, -0.1))], [0.0025, 0.002, 0.0012], sides=4), bone, 'monkey')


@part('exposed_bone', phases=('build',))
def bone_mismatch(c, jitter=0.3):
    """A skeleton strung together from many dead: every long bone a different colour and size,
    big knobbed joints that do not match, one oversized thighbone.
    Serves: skeleton_of_mismatched_bones."""
    cols = ['#d8c890', '#b89a60', '#e8e0c8', '#a08050', '#c8b080', '#9a8a6a']
    tags = ['l_arm', 'r_arm', 'l_leg', 'r_leg', 'torso', 'head']
    for i, tag in enumerate(tags):
        m = c.mat(cols[i % len(cols)], 'bone')
        for t, me in c.meshes:
            if t == tag:
                me.polygons.foreach_set('material_index', [m] * len(me.polygons))
    for k, (p, n) in enumerate(spots(c, 'joints')):
        r = 0.012 * (1 + jitter * c.rng.uniform(-1, 1.5))
        c.add(lump(c.rng, p - n * 0.006, (r, r, r * 1.1), amp=0.2), c.mat(cols[(k + 2) % len(cols)], 'bone'), 'bone', subd=1)
    if 'l_leg' in c.limbs:
        pts, radii = c.limbs['l_leg']
        c.add(tube(pts[:5], [r * 1.25 for r in radii[:5]], sides=10), c.mat(cols[3], 'bone'), 'bone', subd=1)


@extends('bone_segment')
def _bone_segment(c, orig, at='l_knee'):
    """At ankles, feet, knees, knuckles, wrists: bone showing through a ring of raw flesh."""
    if at in ('l_knee', 'r_knee'):
        return orig(c, at=at)
    bone, raw = c.mat('bone'), c.mat('raw', hex='#6a1a1a')
    r = {'knuckles': 0.006, 'wrists': 0.009, 'ankles': 0.012, 'feet': 0.014}.get(at, 0.012)
    for p, n in spots(c, at):
        M = frame(n)
        if at == 'knuckles':
            for k in range(4):
                c.add(blob(p + M @ Vector(((k - 1.5) * 0.011, 0.002, 0)), (r, r * 0.8, r)), bone, 'bone')
            continue
        if at == 'feet':
            for k in range(5):
                q = p + Vector(((k - 2) * 0.01, -0.02 + 0.004 * abs(k - 2), -0.004))
                c.add(tube([q + Vector((0, 0.04, 0.012)), q], [0.004, 0.003], sides=6), bone, 'bone')
            continue
        c.add(lump(c.rng, p + n * 0.003, (r * 1.3, r, r * 1.6), rot=M, amp=0.15), bone, 'bone', subd=1)
        for k in range(9):
            a = TAU * k / 9
            c.add(lump(c.rng, p + M @ Vector((r * 2 * math.cos(a), 0.002, r * 2.2 * math.sin(a))), (r * 0.6, r * 0.5, r * 0.6), rot=M, amp=0.4),
                  raw, 'wound')


@extends('finger_bones', phases=('shape', 'build'))
def _finger_bones(c, orig, at='hands', count=8, length=None):
    """fingertips: the last joints scraped bare on all ten; r_hand: one hand's fingers only."""
    if at == 'hands':
        return orig(c, at=at, count=count, length=length)
    if c.phase == 'shape':
        c.p['finger_flesh'] = min(c.p['finger_flesh'], 0.75 if at == 'fingertips' else 0.5)
        return
    bone = c.mat('bone')
    raw = c.mat('raw', hex='#9a1a1a')
    left = int(count)
    for s in ('r' if at == 'r_hand' else 'lr'):
        for pts, radii, nf in c.fingers.get(s, []):
            if left <= 0:
                return
            left -= 1
            bp = pts[nf:]
            c.add(tube(bp, [r * 0.55 for r in radii[nf:]], sides=6), bone, 'bone')
            c.add(blob(pts[nf], (radii[nf] * 1.05,) * 3, u=8, v=6), raw, 'wound')


@extends('exposed_ribs')
def _exposed_ribs(c, orig, count=3, at='chest', through='cloth', mode=None):
    """mode=relief: every rib a ridge under starved skin, front and sides, both halves."""
    if mode is None and at == 'chest':
        return orig(c, count=count, at=at, through=through, mode=mode)
    skin = c.mat('skin')
    for k in range(1, int(count) // 2 + 1):
        z = P._rib_z(c, k)
        for sg in (1, -1):
            arc = [c.outer(z - 0.014 * d * d, sg * d, -0.003)[0] for d in (0.12, 0.4, 0.7, 1.0, 1.3, 1.6)]
            c.add(tube(arc, [0.005, 0.0055, 0.0055, 0.0052, 0.0048, 0.004], sides=8), skin, 'torso', subd=1)


@extends('exposed_ribcage')
def _exposed_ribcage(c, orig, clean=0, open=0, flare=0):
    """open: the chest opened, sternum gone, ribs bent outward round a dark cavity (flare: wide
    like wings). Leaves site 'ribcage'."""
    if not open and not flare:
        return orig(c, clean=clean)
    bone = c.mat('bone')
    chest = c.anchor('chest')[0]
    top = chest.z + 0.05
    c.add(blob(chest + Vector((0, 0.035, -0.04)), (0.075, 0.05, 0.09)), c.mat('void'), 'wound')
    c.add(lump(c.rng, chest + Vector((0, 0.03, -0.04)), (0.07, 0.03, 0.085), amp=0.3), c.mat('raw', hex='#3a0a0c'), 'wound')
    fl = math.radians(flare or 25)
    for i in range(6):
        z = top - 0.024 * i
        for sg in (1, -1):
            arc = []
            for j, d in enumerate((1.4, 1.1, 0.8, 0.55, 0.35)):
                p, n = c.outer(z - 0.012 * d * d, sg * d, -0.004)
                if j >= 2:
                    p = p + n * 0.03 * (j - 1) * math.sin(fl) + Vector((sg * 0.02 * (j - 1) * math.sin(fl), 0, 0))
                arc.append(p)
            c.add(tube(arc, [0.0055, 0.0055, 0.005, 0.0045, 0.0035], sides=8), bone, 'bone', subd=1)
    c.sites['ribcage'] = (chest + Vector((0, -0.01, -0.03)), Vector((0, -1, 0)))


# ============================================================================ missing parts

@extends('amputate', phases=('shape',))
def _amputate(c, orig, at='r_elbow'):
    """at=hips (no legs) and at=knees (legs end at the knee)."""
    if at in ('l_elbow', 'r_elbow'):
        return orig(c, at=at)
    c.p['amputate'].add(at)


@extends('empty_socket', phases=('shape', 'build'))
def _empty_socket(c, orig, side='l', ragged=0):
    """ragged: pecked out, the lids torn, raw meat rimming the hole and a run of blood."""
    if not ragged:
        return orig(c, side=side, ragged=ragged)
    if c.phase == 'shape':
        c.p['no_eye'].add(side)
        return
    raw, wet = c.mat('raw', hex='#6a0e10'), c.mat('fluid', 'wet')
    for s in ('lr' if side == 'both' else side):
        e, n = c.anchor(f'{s}_eye')
        M = frame(n)
        c.add(blob(e + n * 0.001, (0.017, 0.006, 0.014), rot=M), c.mat('void'), 'head')
        for k in range(9):
            a = TAU * k / 9
            c.add(lump(c.rng, e + M @ Vector((0.017 * math.cos(a), 0.002, 0.014 * math.sin(a))), (0.004, 0.003, 0.004), amp=0.45), raw, 'wound')
        c.add(tube([e + Vector((0, -0.006, -0.012)), e + Vector((0, -0.008, -0.04)), e + Vector((0.002, -0.009, -0.06))],
                   [0.003, 0.0025, 0.0018], sides=6), wet, 'fluid')
    # the eyes are gone but the light is not: a dim ember deep in each hole
    for s in ('lr' if side == 'both' else side):
        e, n = c.anchor(f'{s}_eye')
        c.add(blob(e - n * 0.004, (0.004,) * 3, u=8, v=6), c.mat('eye_pin', eye_rgb=(1.0, 0.25, 0.15)), 'eyes')


@extends('missing_part', phases=('shape', 'build'))
def _missing_part(c, orig, at='lower_face', count=None):
    """nose: a rotted hole; jaw: the lower jaw gone; lips: burned away; fingers (n of them, or one
    hand's, or the right index): gone at the knuckle."""
    if at == 'lower_face':
        return orig(c, at=at, count=count)
    if c.phase == 'shape':
        if at == 'nose':
            c.p['no_nose'] = 1
        elif at == 'lips':
            c.p['no_lips'] = 1
        elif at == 'jaw':
            c.p['no_lower_face'] = 1
        elif at in ('fingers', 'r_fingers', 'l_fingers', 'r_index'):
            cut = c.p.setdefault('finger_cut', {})
            if at == 'r_index':
                cut['r'] = {0}
            elif at == 'fingers':
                n = int(count or 5)
                cut['l'] = set(range(min(n, 4)))
                cut['r'] = set(range(max(0, n - 4)))
            else:
                cut[at[0]] = set(range(int(count or 4)))
        return
    if at == 'nose':
        nose = c.anchor('nose')[0]
        c.add(blob(nose + Vector((0, 0.002, 0)), (0.01, 0.006, 0.012)), c.mat('void'), 'head')
        for k in range(8):
            a = TAU * k / 8
            c.add(lump(c.rng, nose + Vector((0.011 * math.cos(a), -0.003, 0.013 * math.sin(a))), (0.004, 0.003, 0.004), amp=0.4),
                  c.mat('raw', hex='#7a2020'), 'wound')
    elif at == 'jaw':
        hc, (a, b, h) = c.sites['head']
        cut = lump(c.rng, hc + Vector((0, -b * 0.6, -h * 0.95)), (a * 1.2, b * 0.8, h * 0.42), amp=0.12)
        c.cut(cut, ('head', 'neck'), wall=c.mat('raw', hex='#5a0c10'))
        raw = c.mat('raw', hex='#8a1418')
        for i in range(14):
            phi = -1.4 + 2.8 * i / 13
            q = hc + Vector((a * 0.9 * math.sin(phi), -b * 0.8 * math.cos(phi) + 0.006, -h * (0.55 + 0.05 * abs(phi))))
            c.add(lump(c.rng, q, (0.008, 0.007, 0.009), amp=0.45), raw, 'wound')
        bone = c.mat('bone')
        for i in range(8):
            phi = -0.75 + 1.5 * i / 7
            c.add(box(hc + Vector((0.034 * math.sin(phi), -b * 0.78 * math.cos(phi), -h * 0.42)), (0.0042, 0.003, 0.007), (0, 0, phi)), bone, 'teeth')
    elif at == 'lips':
        m = c.anchor('mouth')[0]
        c.add(blob(m, (0.024, 0.006, 0.014)), c.mat('void'), 'mouth')
        c.add(tube([m + Vector((0.026 * math.sin(p), -0.002, 0.012 * math.cos(p))) for p in [TAU * k / 16 for k in range(17)]],
                   [0.0032] * 17, sides=6, cap_start=False, cap_end=False), c.mat('raw', hex='#5a1010'), 'mouth')


@part('missing_part', phases=('post',))
def detach_head(c, carry='l_arm'):
    """The head off: lifted from the neck (everything on it comes too) and tucked under the arm,
    held against the hip in the crook of the elbow. Leaves site 'carried_head'.
    Serves: head_carried_under_arm."""
    hc, neck_top, pred = head_region(c)
    s = carry[0]
    hand = c.anchor(f'{s}_hand')[0]
    dest = hand + Vector((-0.03 if s == 'l' else 0.03, -0.06, 0.07))
    R = Matrix.Rotation(math.radians(-20), 3, 'Y')
    keep = {'stump', 'spurt', 'neck'}
    moved = []
    for tag, me in c.meshes:
        if tag in keep or not len(me.vertices):
            continue
        cen = sum((v.co for v in me.vertices), Vector()) / len(me.vertices)
        if pred(cen) and cen.z > neck_top + 0.005:
            moved.append(tag)
    tags = set(moved)

    def fn(q):
        return dest + R @ (q - hc)
    warp(c, fn, tags=tags)
    c.sites['carried_head'] = (dest, Vector((0, -1, 0)))
    c.sites['head'] = (dest, c.sites['head'][1])


@part('missing_part', phases=('shape', 'build'))
def eyes_none(c):
    """No eyes: smooth skin where they should be, two dim glows showing through it.
    Serves: no_visible_eyes."""
    if c.phase == 'shape':
        c.p['no_eye'].add('both')
        return
    for s in 'lr':
        e, n = c.anchor(f'{s}_eye')
        c.add(blob(e - n * 0.002, (0.009,) * 3, u=10, v=8), c.mat('eye_pin', eye_rgb=(1.0, 0.85, 0.5)), 'eyes')
        c.add(blob(e + n * 0.004, (0.02, 0.008, 0.016), rot=frame(n)), c.mat('skin_clear', alpha=0.55, glow=0.0), 'head')


@part('missing_part', phases=('shape', 'post'))
def halve(c, keep=None, cut=None):
    """A body cut in two. keep=l: everything right of the midline gone (the section part caps the
    cut). cut=waist: sawn through at the waist, the top half set down beside the legs on its
    hands. Leaves sites 'waist_upper', 'waist_lower'.
    Serves: split_vertically_left_half_only, sawn_in_half_at_waist."""
    if c.phase == 'shape':
        c.p['twin'] = 0
        return
    if keep:
        sgn = 1 if keep == 'l' else -1
        for entry in c.meshes:
            me = entry[1]
            bm = bmesh.new()
            bm.from_mesh(me)
            geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
            bmesh.ops.bisect_plane(bm, geom=geom, plane_co=(0, 0, 0), plane_no=(sgn, 0, 0), clear_inner=True)
            bm.to_mesh(me)
            bm.free()
        c.anchors = {k: v for k, v in c.anchors.items() if v[0].x * sgn >= -0.01}
        return
    zc = 0.55 * c.p['height']
    off = Vector((c.p.get('half_offset', 0.5) * 0.6, 0.05, 0))
    upper = []
    raw = c.mat('raw', hex='#9a1a1e')
    whole_up = {'l_arm', 'r_arm', 'l_hand', 'r_hand', 'l_sleeve', 'r_sleeve'}  # the arms go with the top half
    for entry in list(c.meshes):
        me = entry[1]
        if entry[0] in whole_up:
            upper.append(entry)
            c.meshes.remove(entry)
            continue
        top = me.copy()
        for target, clear_inner in ((me, False), (top, True)):
            bm = bmesh.new()
            bm.from_mesh(target)
            geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
            bmesh.ops.bisect_plane(bm, geom=geom, plane_co=(0, 0, zc), plane_no=(0, 0, 1), clear_inner=clear_inner, clear_outer=not clear_inner)
            bm.to_mesh(target)
            bm.free()
        if len(top.vertices):
            upper.append([entry[0] + '_up', top])
        else:
            bpy.data.meshes.remove(top)
    lo = min((v.co.z for _t, me in upper for v in me.vertices), default=zc)
    drop = Vector((0, 0, -lo)) + off
    for entry in upper:
        entry[1].transform(Matrix.Translation(drop))
    c.meshes += [e for e in upper]
    for z, extra in ((zc, Vector()), (zc + drop.z, off)):  # raw cut faces on both halves
        cen = Vector((extra.x, 0.0, z))
        c.add(blob(cen, (0.1 * c.p['girth'], 0.075 * c.p['girth'], 0.006), u=20, v=6), raw, 'section')
        c.add(blob(cen + Vector((0, 0.04, 0.004 if z == zc else -0.004)), (0.014, 0.012, 0.004)), c.mat('bone'), 'section')
    c.sites['waist_lower'] = (Vector((0, -0.02, zc + 0.004)), Z)
    c.sites['waist_upper'] = (Vector((off.x, -0.02, zc + drop.z - 0.004)), -Z)


@part('missing_part')
def stump(c, at='neck', ragged=0, count=1):
    """The end of what was cut: a raw disc with a bone in section and torn vessels (the neck, the
    hips, the wrist ends of a ball of hands, a finger).
    Serves: hip_stumps_ragged, neck_stump_spurting_rhythm, raw_wrist_ends_in_centre,
    neck_stump_corked_into_jar_base, index_finger_missing_stump."""
    raw, bone, vessel = c.mat('raw', hex='#9a1418'), c.mat('bone'), c.mat('#5a0a1a', 'wet')
    if at == 'neck':
        pts, radii = c.limbs['neck']
        top, n = pts[-1], (pts[-1] - pts[-2]).normalized()
        r = radii[-1]
        c.add(blob(top, (r * 1.05, r * 1.05, 0.006), rot=frame(n)), raw, 'stump')
        c.add(blob(top + n * 0.004 + Vector((0, 0.008, 0)), (0.008, 0.008, 0.006)), bone, 'stump')
        for k in range(3):
            q = top + Vector((0.012 * (k - 1), -0.01, 0.004))
            c.add(cyl(q, q + n * 0.008, 0.0035, sides=6), vessel, 'stump')
        c.sites['neck_stump'] = (top + n * 0.006, n)
        return
    if at == 'hips':
        for s in 'lr':
            if f'{s}_leg' in c.limbs:
                hip = c.limbs[f'{s}_leg'][0][0]
                cen = hip + Vector((0, 0, -0.02))
                c.add(lump(c.rng, cen, (0.05, 0.045, 0.02), amp=0.35 if ragged else 0.1), raw, 'stump')
                c.add(blob(cen + Vector((0, 0, -0.012)), (0.012, 0.012, 0.01)), bone, 'stump')
                if ragged:
                    for k in range(8):
                        a = TAU * k / 8
                        c.add(tube([cen + Vector((0.045 * math.cos(a), 0.04 * math.sin(a), 0)),
                                    cen + Vector((0.05 * math.cos(a), 0.045 * math.sin(a), -0.025))], [0.006, 0.002], sides=5), c.mat('skin'), 'stump')
        c.sites['hip_stumps'] = [(c.anchor('hips')[0] + Vector((sg * 0.05, 0.0, -0.06)), Vector((0, 0, -1))) for sg in (1, -1)]
        return
    if at == 'r_index':
        cutf = c.fingers.get('r_cut', [])
        for pts, radii in cutf:
            c.add(blob(pts[1], (radii[1] * 1.3, radii[1] * 1.3, radii[1] * 0.8)), raw, 'stump')
            c.add(blob(pts[1] + (pts[1] - pts[0]).normalized() * 0.002, (radii[1] * 0.5,) * 3), bone, 'stump')
        return
    cen = spots(c, at)[0][0]
    for k in range(int(count)):
        a = TAU * k / max(count, 1)
        q = cen + Vector((0.05 * math.cos(a), -0.06, 0.04 * math.sin(a)))
        c.add(blob(q, (0.02, 0.012, 0.018), rot=frame((q - cen).normalized())), raw, 'stump')
        c.add(blob(q + (q - cen).normalized() * 0.004, (0.006,) * 3), bone, 'stump')


@part('missing_part')
def swap_limb(c, at='r_foot', **kw):
    """Two left feet: both feet with the big toe on the same side, toes and all.
    Serves: two_left_feet."""
    skin = c.mat('skin')
    for s in 'lr':
        if f'{s}_foot' not in c.anchors:
            continue
        f = c.anchor(f'{s}_foot')[0]
        for k in range(5):
            x = f.x + (0.016 - 0.008 * k)  # big toe always toward +x: two left feet
            r = 0.0075 if k == 0 else 0.005
            c.add(blob(Vector((x, f.y - 0.028 + 0.004 * k, 0.008)), (r, r * 1.3, r)), skin, f'{s}_foot')


# ============================================================================ eyes and mouths

EYE_COL = {'bloodshot': (1.0, 0.18, 0.12), 'bulging': (1.0, 0.15, 0.12), 'rolled': (0.95, 0.95, 0.9),
           'sunken': (1.0, 0.8, 0.45), 'lidless': (1.0, 0.92, 0.75), 'glass': (0.35, 0.6, 1.0),
           'ice_crystal': (0.65, 0.9, 1.0), 'glass_lashes': (1.0, 0.95, 0.85), 'stalks': (1.0, 0.7, 0.2),
           'popped': (1.0, 0.85, 0.6), 'odd': (1.0, 0.85, 0.55)}


@extends('eye_variant', phases=('shape', 'build', 'post'))
def _eye_variant(c, orig, kind='milky', **kw):
    """bloodshot, bulging, stalks, burned milky, rolled, odd (one blue), glass (slipping down the
    cheeks), sunken, lidless, glass lashes, ice crystals, one popped out on its nerve."""
    if kind == 'milky' and not kw:
        return base(orig, c, dict(kind=kind))
    if c.phase == 'shape':
        if kind == 'milky':
            c.p['eye'] = 'milky'
        else:
            col = kw.get('colour')
            c.p['eye_rgb'] = gb.srgb_to_linear(tuple(int(col.lstrip('#')[i:i + 2], 16) / 255 for i in (0, 2, 4))) if col and kind != 'odd' else EYE_COL[kind]
            c.p['eye_rgb'] = tuple(x / max(c.p['eye_rgb']) for x in c.p['eye_rgb'])
        return
    eyes = [(s, c.anchors[f'{s}_eye']) for s in 'lr' if f'{s}_eye' in c.anchors]
    if c.phase == 'build':
        if kind == 'bloodshot' or kind == 'bulging':
            vein = c.mat('#a01010', 'raw')
            for s, (e, n) in eyes:
                M = frame(n)
                for k in range(6):
                    a = TAU * k / 6
                    c.add(tube([e + M @ Vector((0.004 * math.cos(a), -0.008, 0.004 * math.sin(a))),
                                e + M @ Vector((0.009 * math.cos(a), -0.006, 0.008 * math.sin(a)))], [0.0007, 0.0005], sides=4), vein, 'eyes')
        elif kind == 'stalks':
            skin = c.mat('skin')
            for s, (e, n) in eyes:
                tip = e + n * kw.get('length', 0.05) + Vector((0.01 if s == 'l' else -0.01, 0, 0.01))
                c.add(tube([e, e + n * 0.02, tip], [0.005, 0.004, 0.0045], sides=8), skin, 'stalk')
                c.add(blob(tip, (0.011,) * 3), c.mat('#e8e0d0', 'wet'), 'stalk')
                c.add(blob(tip + n * 0.008, (0.0065,) * 3, u=10, v=8), c.mat('eye_pin'), 'stalk')
        elif kind == 'glass_lashes':
            glass = c.mat('#e8f0f8', 'glass', alpha=0.5)
            for s, (e, n) in eyes:
                for k in range(9):
                    a = math.pi * (0.1 + 0.8 * k / 8)
                    q = e + Vector((0.012 * math.cos(a), -0.007, 0.006 + 0.004 * math.sin(a)))
                    c.add(cone(q, q + Vector((0.004 * math.cos(a), -0.008, 0.008)), 0.0012, sides=4), glass, 'lash')
        elif kind == 'ice_crystal':
            ice = c.mat('#d8f0ff', 'glass', alpha=0.6, emit=(0.4, 0.6, 0.8), strength=3.0)
            for s, (e, n) in eyes:
                for k in range(7):
                    d = (n + Vector((c.rng.uniform(-0.6, 0.6), 0, c.rng.uniform(-0.6, 0.6)))).normalized()
                    c.add(cone(e - n * 0.004, e + d * c.rng.uniform(0.014, 0.026), 0.004, sides=5), ice, 'crystal')
        elif kind == 'lidless':
            for s, (e, n) in eyes:
                c.add(blob(e - n * 0.001, (0.0115,) * 3), c.mat('#e8e0d0', 'wet'), 'eyes')
                c.add(tube([e + frame(n) @ Vector((0.012 * math.cos(t), -0.002, 0.01 * math.sin(t))) for t in [TAU * k / 14 for k in range(15)]],
                           [0.0022] * 15, sides=5), c.mat('raw', hex='#8a2020'), 'eyes')
        elif kind == 'odd':
            col = kw.get('colour', '#3a7ac0')
            rgb = gb.srgb_to_linear(tuple(int(col.lstrip('#')[i:i + 2], 16) / 255 for i in (0, 2, 4)))
            rgb = tuple(x / max(rgb) for x in rgb)
            s, (e, n) = eyes[0]
            c.add(blob(e - n * 0.004 + Vector((0, -0.002, 0)), (0.0068,) * 3, u=10, v=8), c.mat('eye_pin', eye_rgb=rgb), 'eyes_odd')
        elif kind == 'sunken':
            for s, (e, n) in eyes:
                c.add(blob(e + n * 0.002, (0.019, 0.006, 0.017), rot=frame(n)), c.mat('#2a2018', 'flesh'), 'head')
        return
    # post: move the finished eyes
    if kind in ('glass', 'popped', 'bulging', 'sunken', 'rolled'):
        for s, (e, n) in eyes:
            if kind == 'popped' and s != kw.get('side', 'r'):
                continue
            pred = lambda q, e=e: (q - e).length < 0.016  # noqa: E731
            if kind == 'glass':
                d = Vector((0, -0.006, -kw.get('drop', 0.04)))
                warp(c, lambda q, d=d: q + d, pred=pred, tags={'eyes'})
                c.add(tube([e, e + d * 0.5 + Vector((0, -0.004, 0)), e + d], [0.003, 0.0025, 0.002], sides=6), c.mat('fluid', 'wet'), 'fluid')
            elif kind == 'popped':
                d = Vector((0.0 if s == 'l' else -0.012, -0.03, -0.05))
                warp(c, lambda q, d=d: q + d, pred=pred, tags={'eyes'})
                c.add(tube([e, e + Vector((0, -0.02, -0.01)), e + d], [0.003, 0.0025, 0.0025], sides=6), c.mat('raw', hex='#a03040'), 'nerve')
                c.add(blob(e + d, (0.011,) * 3), c.mat('#e0d8c8', 'wet'), 'eyes')
            elif kind == 'bulging':
                warp(c, lambda q, e=e, n=n: e + (q - e) * 1.45 + n * 0.006, pred=pred, tags={'eyes'})
            elif kind == 'sunken':
                warp(c, lambda q, n=n: q - n * 0.006, pred=pred, tags={'eyes'})
            elif kind == 'rolled':
                warp(c, lambda q: q + Vector((0, 0, 0.004)), pred=pred, tags={'eyes'})


@part('eye_variant')
def coins(c, at='eyes', material='copper'):
    """Pennies laid on the eyes for the dead, slipped askew so the light behind still shows.
    Serves: pennies_on_eyes."""
    m = c.mat('accent', 'metal')
    for s, sg in (('l', 1), ('r', -1)):
        e, n = c.anchor(f'{s}_eye')
        M = frame(n) @ Euler((0.5, 0, sg * 0.3)).to_matrix()
        c.add(gb.lathe([(0, 0.0115), (0.0018, 0.0115)], 20, lambda i, z, r, th, M=M, e=e: tuple(
            e + Vector((sg * 0.004, -0.007, -0.009)) + M @ Vector((r * math.cos(th), z, r * math.sin(th)))),
            top=tuple(e + Vector((sg * 0.004, -0.0088, -0.009))), bottom=tuple(e + Vector((sg * 0.004, -0.007, -0.009)))), m, 'coin')


@part('eye_variant')
def eyelids_sealed(c, material='tar'):
    """Eyelids sealed shut with tar, a cracked slit where the light leaks out.
    Serves: tar_sealed_eyelids."""
    m = c.mat('#0a0806', 'wet')
    for s in 'lr':
        e, n = c.anchor(f'{s}_eye')
        M = frame(n)
        for dz in (0.0055, -0.0055):
            c.add(lump(c.rng, e + n * 0.003 + Vector((0, 0, dz)), (0.016, 0.005, 0.0055), rot=M, amp=0.2), m, 'tar')


@part('mouth_variant')
def mouth_object(c, kind='bell_clapper'):
    """Something in the mouth: an iron bell clapper on its rod, a rat's tail hanging out.
    Serves: bell_clapper_in_mouth, rat_tail_hanging_from_mouth."""
    m, n = c.anchor('mouth')
    c.add(blob(m, (0.018, 0.008, 0.011)), c.mat('void'), 'mouth')
    if kind == 'bell_clapper':
        iron = c.mat('#3a3a3a', 'metal')
        c.add(cyl(m + n * 0.004, m + n * 0.03 - Z * 0.02, 0.003), iron, 'clapper')
        c.add(blob(m + n * 0.034 - Z * 0.025, (0.011, 0.011, 0.013)), iron, 'clapper')
    else:
        tail = c.mat('#b89090', 'skin')
        pts = [m + n * 0.004, m + n * 0.012 - Z * 0.02, m + n * 0.016 - Z * 0.06, m + n * 0.01 - Z * 0.1 + X * 0.01, m + n * 0.018 - Z * 0.14]
        c.add(tube(pts, [0.0035, 0.003, 0.0024, 0.0016, 0.0008], sides=6), tail, 'tail')
        for sg in (1, -1):
            c.add(tube([m + n * 0.006 + X * sg * 0.006, m + n * 0.014 + X * sg * 0.012 - Z * 0.008], [0.002, 0.0012], sides=4), tail, 'tail')


@part('mouth_variant', phases=('shape', 'build'))
def mouth_variant(c, kind='gaping', drop=0.0):
    """The mouth's shape: gaping, frozen mid-scream, toothless with bleeding gums, agape (twitching
    open), or the jaw unhinged and hanging to the chest on stretched skin.
    Serves: lungs_coughed_halfway_out_mouth, mouth_frozen_mid_scream, toothless_bleeding_gums,
    jaw_twitching_open_shut, jaw_unhinged_to_chest."""
    if c.phase == 'shape':
        if kind in ('scream', 'unhinged', 'gaping'):
            c.p['no_lips'] = 1
        return
    m, n = c.anchor('mouth')
    hc, (a, b, h) = c.sites['head']
    size = {'gaping': (0.022, 0.024), 'scream': (0.02, 0.034), 'toothless': (0.02, 0.01), 'agape': (0.018, 0.016),
            'unhinged': (0.024, 0.03)}[kind]
    c.add(blob(m + n * -0.002 - Z * size[1] * 0.3, (size[0], 0.012, size[1])), c.mat('void'), 'mouth')
    lip = c.mat('#5a3a3a', 'skin')
    loop = [m - Z * size[1] * 0.3 + Vector((size[0] * 1.05 * math.sin(t), -0.002, size[1] * 1.05 * math.cos(t))) for t in [TAU * k / 18 for k in range(19)]]
    c.add(tube(loop, [0.0035] * 19, sides=6, cap_start=False, cap_end=False), lip, 'mouth')
    if kind == 'toothless':
        c.add(tube([m + Vector((0.02 * math.sin(t), 0.004, -0.004)) for t in (-1.2, -0.6, 0, 0.6, 1.2)], [0.004] * 5, sides=6),
              c.mat('#a02028', 'wet'), 'mouth')
    if kind == 'scream':
        bone = c.mat('bone')
        for i in range(8):
            phi = -0.7 + 1.4 * i / 7
            for dz in (size[1] * 0.6, -size[1] * 1.1):
                c.add(box(m + Vector((0.018 * math.sin(phi), 0.003, dz)), (0.0026, 0.0022, 0.004), (0, 0, phi)), bone, 'teeth')
    if kind == 'unhinged':  # the lower jaw dropped to the chest, the cheeks stretched after it
        dz = drop * 0.45
        jaw = c.anchor('chin')[0] - Z * dz
        bone, skin = c.mat('bone'), c.mat('skin')
        arc = [jaw + Vector((0.034 * math.sin(p), -0.01 + 0.03 * (1 - math.cos(p)), 0.005 * p * p)) for p in [-1.3 + 2.6 * k / 10 for k in range(11)]]
        c.add(tube(arc, [0.008] * 11, sides=8), skin, 'jaw', subd=1)
        for i in range(8):
            phi = -0.7 + 1.4 * i / 7
            c.add(box(jaw + Vector((0.03 * math.sin(phi), -0.008 + 0.02 * (1 - math.cos(phi)), 0.009)), (0.0028, 0.0024, 0.005), (0, 0, phi)), bone, 'teeth')
        c.add(blob(m - Z * dz * 0.5, (0.026, 0.014, dz * 0.55 + 0.02)), c.mat('void'), 'mouth')
        for sg in (1, -1):
            top = hc + Vector((sg * a * 0.75, -b * 0.6, -h * 0.4))
            for k in range(3):
                c.add(tube([top + Vector((0, -0.004 * k, 0)), (top + jaw) / 2 + Vector((sg * 0.01, -0.006, 0)), jaw + Vector((sg * 0.03, 0.004 * k, 0.01))],
                           [0.004, 0.0028, 0.004], sides=6), skin if k else c.mat('raw', hex='#8a2028'), 'jaw')
        c.anchors['chin'] = (jaw - Z * 0.01, Vector((0, -1, -0.3)).normalized())


@part('mouth_variant')
def prosthetic_nose(c, material='silver'):
    """A silver nose where the real one rotted off, tied on with a black ribbon round the head.
    Serves: silver_nose_on_ribbon."""
    nose, n = c.anchor('nose')
    hc, (a, b, h) = c.sites['head']
    m = c.mat('accent', 'metal', metal=1.0, rough=0.2)
    c.add(lump(c.rng, nose + n * 0.004, (0.01, 0.013, 0.018), rot=(0.25, 0, 0), amp=0.05), m, 'nose', subd=1)
    rib = c.mat('#0a0a0e', 'cloth')
    loop = [hc + Vector((a * 1.04 * math.cos(t), b * 1.04 * math.sin(t), -h * 0.05)) for t in [FRONT + TAU * k / 24 for k in range(25)]]
    c.add(tube(loop, [0.0025] * 25, sides=5, cap_start=False, cap_end=False), rib, 'ribbon')


@extends('tongue_out', phases=('build', 'post'))
def _tongue_out(c, orig, length=0.08, swell=1.0, colour='#7a3b4a', to=None, free=0):
    """free: hanging loose where the jaw is gone; to=floor: licking the floor (built after the
    pose so it reaches it)."""
    if not to and not free:
        return base(orig, c, dict(length=length, swell=swell, colour=colour))
    m, n = c.anchor('mouth')
    mat = c.mat(colour, 'wet')
    if free and c.phase == 'build':
        pts = [m - n * 0.004, m + n * 0.008 - Z * 0.02, m + n * 0.012 - Z * length * 0.6, m + n * 0.008 - Z * length]
        c.add(flatten(tube(pts, [0.009, 0.011, 0.01, 0.007], sides=12), pts, lambda i: n, 0.5), mat, 'tongue', subd=1)
    elif to == 'floor' and c.phase == 'post':
        def go(c):
            m, n = c.anchor('mouth')
            floor = Vector((m.x, m.y - 0.06, min(0.0, m.z - 0.3)))
            lo = min(v.co.z for _t, me in c.meshes for v in me.vertices)
            floor.z = lo + 0.003
            pts = [m, m + n * 0.02 - Z * 0.02, m.lerp(floor, 0.6) + n * 0.03, floor + Vector((0, -0.03, 0.004)), floor + Vector((0, -0.07, 0.0))]
            c.add(flatten(tube(pts, [0.009, 0.011, 0.012, 0.012, 0.009], sides=12), pts, lambda i: Z, 0.45), mat, 'tongue', subd=1)
        late(c, go)


# ============================================================================ garments

def wrap_band(c, z0, z1, d0, d1, off, mat, tag, rows=8, cols=10, solid=0.005, hem=0.0, flare=0.0):
    """A cloth panel following the outer surface between heights z0..z1 and angles d0..d1."""
    grid = []
    for i in range(rows + 1):
        z = z0 + (z1 - z0) * i / rows
        row = []
        for j in range(cols + 1):
            d = d0 + (d1 - d0) * j / cols
            k = flare * (1 - i / rows)
            p, n = c.outer(max(z, 0.44 * c.p['height']) if z < 0.44 * c.p['height'] else z, d, off + k)
            if z < 0.44 * c.p['height']:  # below the torso: hang straight down from its hem
                p = Vector((p.x * (1 + k), p.y * (1 + k), z))
            if i == 0 and hem:
                p.z += hem * math.sin(7 * d + 1.3)
            row.append(p)
        grid.append(row)
    me = sheet(grid, solid, mat)
    c.add_mesh(me, tag)
    return grid


@part('garment')
def bandage(c, at='head', kind=None):
    """Linen strips wound round and round: the head, the hands, the jaw tied shut with a knot on
    the crown, the whole body, the antlers.
    Serves: bandaged_head_and_hands, jaw_tied_with_cloth, antlers_wrapped_in_bandage,
    bandages_rotting_with_brown_seepage."""
    m = c.mat('#c8b890', 'cloth')
    if at in ('head', 'jaw'):
        hc, (a, b, h) = c.sites['head']
        if kind == 'tie':
            loop = [hc + Vector((a * 1.08 * math.sin(t), -b * 0.15 + b * 0.2 * math.cos(t), h * 1.12 * math.cos(t) - h * 0.1))
                    for t in [TAU * k / 28 for k in range(29)]]
            c.add(flatten(tube(loop, [0.008] * 29, sides=8, cap_start=False, cap_end=False), loop, lambda i: Y, 0.3), m, 'bandage', subd=1)
            top = hc + Vector((0, -b * 0.1, h * 1.05))
            for sg in (1, -1):
                c.add(lump(c.rng, top + Vector((sg * 0.014, 0, 0.01)), (0.014, 0.008, 0.008), amp=0.2), m, 'bandage')
            return
        for k in range(9):
            z = hc.z + h * (0.95 - 0.2 * k)
            if -0.05 < (z - hc.z) / h < 0.32:  # leave the eyes
                continue
            loop = [hc + Vector((a * 1.06 * math.cos(t) * math.sqrt(max(0.05, 1 - ((z - hc.z) / h) ** 2)),
                                 b * 1.06 * math.sin(t) * math.sqrt(max(0.05, 1 - ((z - hc.z) / h) ** 2)),
                                 z - hc.z + 0.006 * math.sin(t + k))) for t in [TAU * j / 24 for j in range(25)]]
            c.add(tube(loop, [0.007] * 25, sides=6, cap_start=False, cap_end=False), m, 'bandage')
        c.sites['bandage'] = (hc + Vector((0, -b, h * 0.6)), Vector((0, -1, 0)))
        return
    if at == 'antlers':
        for p, n in c.sites.get('antlers', []):
            for k in range(5):
                c.add(torus(p + Z * 0.012 * k, Z, 0.012, 0.004, segs=12, sides=5), m, 'bandage')
        return
    limbs = []
    if at == 'hands':
        limbs = [(f'{s}_fore', 0.6, 1.0) for s in 'lr' if f'{s}_fore' in c.limbs]
        for p, n in spots(c, 'hands'):
            c.add(lump(c.rng, p, (0.026, 0.016, 0.034), amp=0.15), m, 'bandage', subd=1)
    else:  # body
        limbs = [(f'{s}_{l}', 0.02, 0.98) for s in 'lr' for l in ('arm', 'leg') if f'{s}_{l}' in c.limbs]
        H = c.p['height']
        for k in range(26):
            z = (0.45 + 0.37 * k / 25) * H
            loop = [c.outer(z + 0.012 * math.sin(t * 2 + k), t, 0.004)[0] for t in [TAU * j / 28 for j in range(29)]]
            c.add(tube(loop, [0.0065] * 29, sides=5, cap_start=False, cap_end=False), m, 'bandage')
    for limb, t0, t1 in limbs:
        pts = [c.on_limb(limb, t0 + (t1 - t0) * u, u * TAU * 7, off=0.003)[0] for u in [k / 80 for k in range(81)]]
        c.add(tube(pts, [0.005] * 81, sides=5), m, 'bandage')
    c.sites['bandage'] = surf(c, 6, tags={'bandage'}) if any(t == 'bandage' for t, _m in c.meshes) else [c.anchor('chest')]


@part('garment', phases=('shape', 'build'))
def belt(c, cinch=1.0):
    """A leather belt at the waist, iron buckle in front; cinch: pulled to the last hole, the
    waist pinched and the long tongue hanging. Leaves site 'belt' (points round the front).
    Serves: dead_rats_on_belt, belt_cinched_to_last_hole, meat_cleaver_in_belt,
    firework_rockets_in_belt, beard_frozen_solid_to_belt, canopic_jars_hanging_from_belt."""
    if c.phase == 'shape':
        if cinch < 1:
            c.p['girth'] *= 0.96
        return
    leather, iron = c.mat('#2a1a10', 'matte'), c.mat('#4a4a46', 'metal')
    z = c.anchor('waist')[0].z - 0.01
    k = 0.004 if cinch >= 1 else -0.004
    loop = [c.outer(z, t, 0.012 + k)[0] for t in [TAU * j / 32 for j in range(33)]]
    c.add(flatten(tube(loop, [0.011] * 33, sides=8, cap_start=False, cap_end=False), loop, lambda i: Z, 0.35), leather, 'belt')
    front, n = c.outer(z, 0.0, 0.02 + k)
    c.add(torus(front, n, 0.016, 0.003, segs=16, sides=5, squash=0.8), iron, 'belt')
    if cinch < 1:
        c.add(tube([front + X * 0.02, front + X * 0.05 + n * 0.006, front + X * 0.06 - Z * 0.08], [0.01, 0.01, 0.009], sides=6), leather, 'belt')
    c.sites['belt'] = [c.outer(z, d, 0.02) for d in (-1.1, -0.6, 0.6, 1.1, 1.5, -1.5)]


@part('garment', phases=('shape', 'build'))
def boots(c, kind=None, swap=0, toes=0):
    """Footwear: plain boots, buckled shoes on the wrong feet, tall work boots, boots chewed to
    rags, skates, boots split open with the toes through, boots blown apart.
    Serves: shoes_on_wrong_feet, boots_full_of_grave_water, chewed_boot_leather_shoes,
    glowing_slag_in_boots, toes_through_split_boots, frozen_skates_on_feet, boots_blown_off_feet,
    swollen_purple_toes_bursting_boots."""
    if c.phase == 'shape':
        c.p['boots'] = 0
        return
    leather = c.mat('#2a1e16', 'matte') if kind != 'chewed' else c.mat('#4a3424', 'matte')
    iron = c.mat('#8a8a86', 'metal')
    tops = []
    for s, sg in (('l', 1), ('r', -1)):
        if f'{s}_foot' not in c.anchors or f'{s}_ankle' not in c.anchors:
            continue
        f, an = c.anchor(f'{s}_foot')[0], c.anchor(f'{s}_ankle')[0]
        rot = Euler((0, 0, sg * 0.5 if swap else 0)).to_matrix()
        if kind == 'blown_apart':
            for k in range(6):
                q = f + Vector((c.rng.uniform(-0.04, 0.04), c.rng.uniform(-0.05, 0.03), 0.008))
                c.add(lump(c.rng, q, (0.012, 0.01, 0.004), amp=0.5), leather, 'boot')
            c.add(tube([an + Vector((0, 0, 0.02)), an + Vector((0, 0, 0.07))], [0.03, 0.032], sides=10, cap_start=False, cap_end=False), leather, 'boot')
            continue
        shoe = blob(f + Vector((0, 0.01, 0.0)), (0.032, 0.065, 0.026), rot=rot, u=16, v=10)
        for v in shoe.verts:
            v.co.z = max(v.co.z, 0.002)
        c.add(shoe, leather, f'{s}_boot', subd=1)
        if kind in ('work', None, 'chewed', 'split', 'skates'):
            h = 0.11 if kind == 'work' else 0.07
            top = an + Vector((0, 0, h))
            c.add(tube([an - Vector((0, 0, 0.02)), top], [0.034, 0.036], sides=12, cap_start=False), leather, f'{s}_boot', subd=1)
            tops.append((top, Z))
        if kind == 'buckle_shoes':
            c.add(box(f + rot @ Vector((0, -0.03, 0.026)), (0.012, 0.003, 0.009)), c.mat('#c0b090', 'metal'), 'buckle')
        if kind == 'chewed':
            for k in range(8):
                q = f + Vector((c.rng.uniform(-0.03, 0.03), c.rng.uniform(-0.06, 0.04), c.rng.uniform(0.01, 0.03)))
                c.add(blob(q, (0.006, 0.006, 0.005)), c.mat('void'), 'boot')
        if kind == 'skates':
            c.add(box(f + Vector((0, 0.005, -0.004)), (0.003, 0.075, 0.008)), iron, 'skate')
            c.add(tube([f + Vector((0, -0.07, 0.0)), f + Vector((0, -0.09, 0.02))], [0.003, 0.002], sides=5), iron, 'skate')
        if kind == 'split' or toes:
            toe = c.mat('#5a2a6a', 'flesh')
            c.add(blob(f + Vector((0, -0.06, 0.01)), (0.02, 0.012, 0.012)), c.mat('void'), 'boot')
            for k in range(5):
                c.add(blob(f + Vector((0.012 - 0.006 * k, -0.07, 0.012)), (0.006, 0.009, 0.006)), toe, 'toes')
    c.sites['boots'] = tops or spots(c, 'feet')


@part('garment', phases=('shape', 'build'))
def cuirass(c, fit=None, rust=0):
    """A steel breastplate and backplate over the chest; loose: a dead man's, far too big, hanging
    off one shoulder, rusted orange. Leaves site 'collar'.
    Serves: bloodied_cuirass_collar, rusted_breastplate_too_big."""
    if c.phase == 'shape':
        return
    m = c.mat('#8a4a2a', 'metal', rough=0.7) if rust else c.mat('body', 'metal')
    H = c.p['height']
    off = 0.04 if fit == 'loose' else 0.016
    grid = wrap_band(c, 0.52 * H, 0.8 * H, -math.pi, math.pi, off, m, 'cuirass', rows=8, cols=24, solid=0.006)
    if fit == 'loose':
        warp(c, lambda q: q + Vector((0.0, 0, -0.03)) + X * 0.02 * (q.z - 0.5 * H), tags={'cuirass'})
    rim = [c.outer(0.8 * H, t, off + 0.004)[0] for t in [TAU * k / 24 for k in range(25)]]
    c.add(tube(rim, [0.006] * 25, sides=6, cap_start=False, cap_end=False), m, 'cuirass')
    for sg in (1, -1):
        p, n = c.outer(0.7 * H, sg * 1.45, off + 0.006)
        c.add(blob(p, (0.006, 0.004, 0.006), rot=frame(n)), c.mat('#c0a060', 'metal'), 'rivet')
    c.sites['collar'] = [(q, (q - Vector((0, 0, q.z))).normalized()) for q in rim[::3]]
    del grid


@part('garment')
def epaulette(c, side='r'):
    """A gold-fringed epaulette on one shoulder (the other torn away).
    Serves: one_epaulette_torn_off."""
    sh, n = c.anchor(f'{side}_shoulder')
    gold = c.mat('#c0a040', 'metal')
    c.add(blob(sh + Z * 0.006, (0.036, 0.03, 0.007)), gold, 'epaulette', subd=1)
    sg = 1 if side == 'l' else -1
    for k in range(12):
        a = -1.2 + 2.4 * k / 11
        q = sh + Vector((sg * 0.034 * math.cos(a), 0.03 * math.sin(a), 0.004))
        c.add(tube([q, q + Vector((sg * 0.004, 0, -0.028))], [0.0022, 0.0018], sides=4), gold, 'epaulette')


@part('garment', phases=('shape', 'build'))
def gown(c, kind='dress', wet=0, train=0.0, cut=None):
    """A long gown from the bust to the floor: a nightgown (wet: clinging and dripping), a faded
    silk dress with a train dragging behind (leaves site 'train').
    Serves: sodden_nightgown, half_dress_hanging, gown_train_shredded_by_rats,
    nightdress_burned_to_ribs."""
    if c.phase == 'shape':
        c.p['top'] = 'bodice'
        c.p['bottom'] = 'none'
        return
    m = c.mat('cloth')
    H = c.p['height']
    zt = 0.8 * H
    rows = []
    n_r = 16
    for i in range(n_r + 1):
        z = zt - (zt - 0.006) * i / n_r
        u = i / n_r
        row = []
        for j in range(33):
            d = TAU * j / 32
            if z > 0.47 * H:
                p, _n = c.outer(z, d, 0.008 if wet else 0.012)
            else:
                p0, _n = c.outer(0.47 * H, d, 0.012)
                k = 1 + (0.15 if wet else 0.55) * ((0.47 * H - z) / (0.47 * H)) ** 1.3
                p = Vector((p0.x * k, p0.y * k + 0.01 * math.sin(9 * d) * u, z))
            if train and i > n_r * 0.6 and abs(gb.front_angle(FRONT + d)) > 2.2:
                p.y += train * ((i - n_r * 0.6) / (n_r * 0.4)) ** 2
                p.z = max(p.z * 0.2, 0.006)
            row.append(p)
        rows.append(row)
    c.add_mesh(sheet(rows, 0.006, m), 'gown')
    if train:
        c.sites['train'] = (Vector((0, train * 0.8, 0.01)), Z)
    if wet:
        fl = c.mat('fluid', 'wet')
        for k in range(14):
            p = rows[-1][c.rng.randrange(32)]
            c.add(tube([p, p - Z * 0.004, p + Vector((0, -0.002, -0.0))], [0.003, 0.0025, 0.002], sides=5), fl, 'fluid')
            c.add(blob(Vector((p.x * 1.05, p.y * 1.05, 0.002)), (0.02, 0.016, 0.0025)), fl, 'fluid')


@part('garment')
def harness(c, at='shoulders', kind='rope'):
    """Straps over the body: a rope harness over both shoulders crossing the chest; a sledge
    harness cutting in; a bandolier from shoulder to hip (leaves site 'bandolier').
    Serves: rope_harness_over_shoulders, traps_hung_on_bandolier, sledge_harness_cut_into_chest."""
    m = c.mat('#b8a880', 'cloth') if kind == 'rope' else c.mat('#5a4030', 'matte')
    H = c.p['height']
    r = 0.006 if kind == 'rope' else 0.009
    if kind == 'bandolier':
        pts = [c.outer((0.8 - 0.32 * u) * H, 0.9 - 2.2 * u, 0.014)[0] for u in [k / 16 for k in range(17)]]
        back = [c.outer((0.48 + 0.32 * u) * H, math.pi - 1.3 + 2.2 * u, 0.014)[0] for u in [k / 16 for k in range(17)]]
        c.add(flatten(tube(pts + back, [r] * 34, sides=6), pts + back, lambda i: Vector((0, -1, 0)), 0.4), m, 'harness')
        c.sites['bandolier'] = [(pts[k], Vector((0, -1, 0))) for k in (4, 8, 12)]
        return
    for sg in (1, -1):
        loop = [c.outer((0.79 - 0.25 * u) * H, sg * (0.35 + 0.7 * u), 0.012)[0] for u in [k / 8 for k in range(9)]]
        loop += [c.outer((0.54 + 0.25 * u) * H, math.pi - sg * (0.9 - 0.6 * u), 0.012)[0] for u in [k / 8 for k in range(9)]]
        c.add(tube(loop, [r] * len(loop), sides=6), m, 'harness')
    if kind == 'sledge':  # the traces run back to the sledge
        for sg in (1, -1):
            p = c.outer(0.54 * H, math.pi - sg * 0.9, 0.012)[0]
            c.add(tube([p, p + Vector((sg * 0.05, 0.3, -0.25)), Vector((sg * 0.12, 0.62, 0.08))], [r, r, r], sides=6), m, 'harness')


HAT = {}


def hat(kind):
    def deco(fn):
        HAT[kind] = fn
        return fn
    return deco


@part('garment')
def headwear(c, kind='bonnet', at='head', dent=0, tilt=0, height=0.3):
    """Hats and helmets built round the skull: bonnet, crown (dented and askew), fur hat, hairnet,
    horned helmet, wreath of dead lilies, miner's hard hat, mitre, plumed helmet, stovepipe hat,
    top hat, cook's toque. Leaves sites 'hat' and 'helmet' (the crown of it).
    Serves: stained_bonnet, plumed_helmet_on_carried_head, candle_on_hard_hat, stovepipe_hat,
    fur_hat_frozen_stiff, horned_helm_iced, wreath_of_dead_lilies_on_head, top_hat_on_bare_skull,
    hairnet_over_gravy_head, towering_mitre_crawling_with_flies, crown_dented_and_askew,
    tall_toque_stained."""
    hc, (a, b, h) = c.sites['head']
    top = HAT[kind](c, hc, a, b, h, height)
    if tilt:
        R = Matrix.Rotation(math.radians(-tilt), 3, 'Y')
        piv = hc + Vector((0, 0, h * 0.7))
        warp(c, lambda q: piv + R @ (q - piv), tags={'hat'})
        top = piv + R @ (top - piv)
    c.sites['hat'] = (top, Z)
    c.sites['helmet'] = [(top + Vector((a * 1.0 * math.cos(t), b * math.sin(t), -0.05 - (top.z - hc.z - h))), Vector((math.cos(t), math.sin(t), 0)))
                         for t in [TAU * k / 8 for k in range(8)]]


def _crown_ring(hc, a, b, z, k=1.06):
    return [hc + Vector((a * k * math.cos(t), b * k * math.sin(t), z)) for t in [TAU * j / 28 for j in range(29)]]


def _cap(c, hc, a, b, h, z0, z1, k0, k1, mat, segs=28, tag='hat', closed=True):
    rings = [(z0 + (z1 - z0) * i / 6, k0 + (k1 - k0) * i / 6) for i in range(7)]
    bm = gb.lathe(rings, segs, lambda i, z, r, th: (a * r * math.cos(th), hc.y + b * r * math.sin(th), hc.z + z),
                  top=(0, hc.y, hc.z + z1) if closed else None)
    c.add_mesh(solidify(gb.finish(bm, role=mat, subd=1), 0.004), tag)


@hat('bonnet')
def _bonnet(c, hc, a, b, h, H):
    m = c.mat('#d8d0b8', 'cloth')
    bm = blob(hc + Vector((0, 0.012, h * 0.25)), (a * 1.18, b * 1.12, h * 0.9), u=24, v=14)
    kill = [f for f in bm.faces if f.calc_center_median().y < hc.y - b * 0.25 and f.calc_center_median().z < hc.z + h * 0.6]
    bmesh.ops.delete(bm, geom=kill, context='FACES')
    c.add_mesh(solidify(gb.finish(bm, role=m, subd=1), 0.004), 'hat')
    for sg in (1, -1):
        c.add(tube([hc + Vector((sg * a, -b * 0.2, -h * 0.2)), hc + Vector((sg * a * 0.5, -b * 0.6, -h * 1.0)), hc + Vector((0, -b * 0.7, -h * 1.1))],
                   [0.004] * 3, sides=5), m, 'hat')
    return hc + Vector((0, 0, h * 1.12))


@hat('crown')
def _crown(c, hc, a, b, h, H):
    gold = c.mat('accent', 'metal', rough=0.45)
    z = h * 0.78
    ring_ = _crown_ring(hc, a * 0.95, b * 0.95, z)
    c.add(tube(ring_, [0.008] * 29, sides=8, cap_start=False, cap_end=False), gold, 'hat')
    for k in range(8):
        t = TAU * k / 8
        base_ = hc + Vector((a * 0.98 * math.cos(t), b * 0.98 * math.sin(t), z))
        tip = base_ + Vector((0, 0, 0.05 - (0.02 if k in (2, 3) else 0))) + (Vector((0, 0, -0.015)) if k == 3 else Vector())
        c.add(cone(base_, tip, 0.012, sides=6), gold, 'hat')
        c.add(blob(tip, (0.005,) * 3), c.mat('#8a1010', 'wet'), 'hat')
    c.add(blob(hc + Vector((a * 0.6, -b * 0.6, z)), (0.012, 0.006, 0.008)), c.mat('void'), 'hat')  # the dent
    return hc + Vector((0, 0, z + 0.05))


@hat('fur_hat')
def _fur(c, hc, a, b, h, H):
    fur = c.mat('#4a3424', 'cloth')
    _cap(c, hc, a, b, h, h * 0.2, h * 1.25, 1.18, 0.95, fur)
    for k in range(40):
        t, z = c.rng.uniform(0, TAU), c.rng.uniform(h * 0.3, h * 1.2)
        q = hc + Vector((a * 1.15 * math.cos(t), b * 1.15 * math.sin(t), z))
        c.add(cone(q, q + Vector((math.cos(t) * 0.012, math.sin(t) * 0.012, -0.004)), 0.004, sides=4), fur, 'hat')
    for sg in (1, -1):
        c.add(lump(c.rng, hc + Vector((sg * a * 1.1, 0, -h * 0.2)), (0.02, 0.03, 0.05), amp=0.2), fur, 'hat')
    return hc + Vector((0, 0, h * 1.25))


@hat('hairnet')
def _hairnet(c, hc, a, b, h, H):
    m = c.mat('accent', 'matte')
    for k in range(9):
        t = TAU * k / 9
        pts = [hc + Vector((a * 1.06 * math.cos(t) * math.cos(e), b * 1.06 * math.sin(t) * math.cos(e) + 0.01, h * 1.06 * math.sin(e))) for e in [x * 0.15 for x in range(-1, 11)]]
        c.add(tube(pts, [0.0012] * len(pts), sides=4), m, 'hat')
    for e in (0.2, 0.55, 0.9):
        loop = [hc + Vector((a * 1.06 * math.cos(t) * math.cos(e), b * 1.06 * math.sin(t) * math.cos(e) + 0.01, h * 1.06 * math.sin(e))) for t in [TAU * j / 24 for j in range(25)]]
        c.add(tube(loop, [0.0012] * 25, sides=4, cap_start=False, cap_end=False), m, 'hat')
    return hc + Vector((0, 0, h * 1.06))


@hat('horned_helmet')
def _horned(c, hc, a, b, h, H):
    iron = c.mat('accent', 'metal')
    _cap(c, hc, a, b, h, h * 0.05, h * 1.15, 1.14, 0.3, iron)
    horn = c.mat('#d8ccb0', 'bone')
    for sg in (1, -1):
        p0 = hc + Vector((sg * a * 1.05, 0.0, h * 0.6))
        pts = [p0, p0 + Vector((sg * 0.05, 0.0, 0.03)), p0 + Vector((sg * 0.08, -0.01, 0.09)), p0 + Vector((sg * 0.07, -0.03, 0.15))]
        c.add(tube(pts, [0.018, 0.013, 0.008, 0.002], sides=8), horn, 'hat', subd=1)
    c.add(box(hc + Vector((0, -b * 1.12, h * 0.05)), (0.006, 0.004, h * 0.45)), iron, 'hat')
    return hc + Vector((0, 0, h * 1.15))


@hat('lily_wreath')
def _lilies(c, hc, a, b, h, H):
    stem, petal = c.mat('#3a4a22', 'plant'), c.mat('#b8b090', 'plant')
    ring_ = _crown_ring(hc, a, b, h * 0.75, 1.05)
    c.add(tube(ring_, [0.006] * 29, sides=6, cap_start=False, cap_end=False), stem, 'hat')
    for k in range(9):
        q = ring_[k * 3]
        for j in range(5):
            t = TAU * j / 5
            d = Vector((math.cos(t), math.sin(t), -0.6)).normalized()
            c.add(flatten(tube([q, q + d * 0.025 + Vector((0, 0, 0.005)), q + d * 0.035 - Z * 0.012], [0.003, 0.007, 0.002], sides=6),
                          [q, q + d * 0.025, q + d * 0.035], lambda i, d=d: Vector((d.x, d.y, 0)).cross(Z).normalized(), 0.3), petal, 'hat')
    return hc + Vector((0, 0, h * 0.8))


@hat('miner_hat')
def _miner(c, hc, a, b, h, H):
    m = c.mat('#5a4a2a', 'matte')
    _cap(c, hc, a, b, h, h * 0.45, h * 1.12, 1.12, 0.6, m)
    brim = gb.lathe([(h * 0.42, 1.12), (h * 0.4, 1.45)], 28, lambda i, z, r, th: (a * r * math.cos(th), hc.y + b * r * math.sin(th), hc.z + z))
    c.add_mesh(solidify(gb.finish(brim, role=m, subd=1), 0.004), 'hat')
    return hc + Vector((0, -b * 0.95, h * 0.8))


@hat('mitre_hat')
def _mitre(c, hc, a, b, h, H):
    cloth, gold = c.mat('#f0e8d0', 'cloth'), c.mat('accent', 'metal')
    tall = h * 0.6 + H * 0.35
    for sg in (1, -1):  # front and back panels peaked like a fish's mouth
        rows = []
        for i in range(9):
            z = h * 0.6 + tall * i / 8
            w = a * 1.05 * (1 - 0.55 * (i / 8) ** 1.6)
            rows.append([hc + Vector((x * w, sg * b * 0.35 * (1 - i / 10), z)) for x in (-1, -0.5, 0, 0.5, 1)])
        c.add_mesh(sheet(rows, 0.006, cloth), 'hat')
        c.add(tube([hc + Vector((0, sg * b * 0.36, h * 0.6 + tall * i / 8)) for i in range(9)], [0.005] * 9, sides=6), gold, 'hat')
    c.add(tube(_crown_ring(hc, a, b * 0.45, h * 0.62, 1.05), [0.006] * 29, sides=6, cap_start=False, cap_end=False), gold, 'hat')
    return hc + Vector((0, 0, h * 0.6 + tall))


@hat('plumed_helmet')
def _plumed(c, hc, a, b, h, H):
    steel = c.mat('#8a8a90', 'metal')
    _cap(c, hc, a, b, h, h * 0.0, h * 1.18, 1.16, 0.4, steel)
    plume = c.mat('accent', 'cloth')
    for k in range(14):
        p0 = hc + Vector((0, 0.01 * k - 0.04, h * 1.16))
        c.add(tube([p0, p0 + Vector((0, 0.03 + 0.01 * k, 0.05)), p0 + Vector((0, 0.07 + 0.012 * k, 0.04 - 0.004 * k))], [0.006, 0.008, 0.002], sides=5), plume, 'hat')
    return hc + Vector((0, 0, h * 1.2))


def _tall_hat(c, hc, a, b, h, tall, flare, mat, brim=1.5):
    crown = gb.lathe([(h * 0.62, 1.1), (h * 0.62 + tall * 0.5, 1.1 + flare * 0.5), (h * 0.62 + tall, 1.1 + flare)], 28,
                     lambda i, z, r, th: (a * r * math.cos(th), hc.y + b * r * math.sin(th), hc.z + z), top=(0, hc.y, hc.z + h * 0.62 + tall))
    c.add(crown, mat, 'hat', subd=1)
    if brim:
        b_ = gb.lathe([(h * 0.6, 1.08), (h * 0.62, brim)], 28, lambda i, z, r, th: (a * r * math.cos(th), hc.y + b * r * math.sin(th), hc.z + z))
        c.add_mesh(solidify(gb.finish(b_, role=mat, subd=1), 0.004), 'hat')
    return hc + Vector((0, 0, h * 0.62 + tall))


@hat('stovepipe_hat')
def _stovepipe(c, hc, a, b, h, H):
    return _tall_hat(c, hc, a, b, h, 0.2, 0.06, c.mat('#141416', 'cloth'))


@hat('top_hat')
def _tophat(c, hc, a, b, h, H):
    top = _tall_hat(c, hc, a, b, h, 0.13, 0.08, c.mat('#121214', 'cloth'))
    c.add(tube(_crown_ring(hc, a, b, h * 0.68, 1.12), [0.006] * 29, sides=6, cap_start=False, cap_end=False), c.mat('accent', 'metal'), 'hat')
    return top


@hat('toque_hat')
def _toque(c, hc, a, b, h, H):
    m = c.mat('#e8e4d8', 'cloth')
    _tall_hat(c, hc, a, b, h, 0.1, 0.05, m, brim=0)
    for k in range(9):
        t = TAU * k / 9
        c.add(lump(c.rng, hc + Vector((a * 0.9 * math.cos(t), b * 0.9 * math.sin(t), h * 0.62 + 0.13)), (0.04, 0.04, 0.03), amp=0.2), m, 'hat', subd=1)
    return hc + Vector((0, 0, h * 0.62 + 0.15))


@extends('hood', phases=('shape', 'build'))
def _hood(c, orig, kind='cowl', colour=None):
    """executioner: a close black hood with eye holes, a pointed crown and a cape on the shoulders."""
    if kind == 'cowl':
        return base(orig, c, dict(kind=kind, colour=colour))
    if c.phase == 'shape':
        return
    m = c.mat(colour or 'cloth', 'cloth')
    hc, (a, b, h) = c.sites['head']
    rings = [(-1.6, 0), (-1.2, 0), (-0.8, 0), (-0.3, 0), (0.2, 0), (0.6, 0), (0.95, 0), (1.25, 0)]

    def pt(i, z, r, th):
        u = rings[i][0]
        k = math.sqrt(max(0.0, 1 - min(abs(u), 1.0) ** 2)) * 1.08 if u > -0.8 else 1.0 + 0.9 * (-0.8 - u)
        if u > 0.95:
            k = 0.35
        return (a * 1.1 * k * math.cos(th), hc.y + b * 1.1 * k * math.sin(th), hc.z + u * h)
    bm = gb.lathe(rings, 28, pt, top=(0, hc.y, hc.z + h * 1.55))
    c.add_mesh(solidify(gb.finish(bm, role=m, subd=1), 0.005), 'hood')
    for s in 'lr':  # eye holes: dark rings over the eyes; the eyes glow through
        e, n = c.anchor(f'{s}_eye')
        c.add(torus(e + n * 0.014, n, 0.014, 0.003, segs=14, sides=5), c.mat('#050505', 'cloth'), 'hood')
    c.cut(bmesh.new() if False else _eye_cutter(c), ('hood',), wall=m)


def _eye_cutter(c):
    cut = bmesh.new()
    for s in 'lr':
        e, n = c.anchor(f'{s}_eye')
        blob_into(cut, e + n * 0.012, (0.0135, 0.03, 0.0115), rot=frame(n))
    return cut


@extends('veil', phases=('shape', 'build'))
def _veil(c, orig, kind='nun', trail=0.5):
    """bridal: a yellowed lace veil from a band on the crown down the back, holed and torn."""
    if kind == 'nun':
        return base(orig, c, dict(kind=kind, trail=trail))
    if c.phase == 'shape':
        return
    m = c.mat('#e8e0c8', 'cloth')
    hc, (a, b, h) = c.sites['head']
    rows = []
    for i in range(16):
        z = hc.z + h * 0.9 - i * 0.05
        row = []
        for j in range(11):
            d = math.pi + (j / 10 - 0.5) * (1.4 + 0.08 * i)
            if z > c.anchor('neck')[0].z:
                p = hc + Vector((a * 1.12 * math.cos(FRONT + d), b * 1.12 * math.sin(FRONT + d), z - hc.z))
            else:
                p = c.outer(max(z, 0.3), d, 0.02 + 0.004 * i)[0]
                p.z = max(z, 0.02)
            row.append(p)
        rows.append(row)
    c.add_mesh(lace(rows, 0.18, c.rng, 0.003, m), 'veil')
    c.add(tube(_crown_ring(hc, a, b, h * 0.8, 1.06), [0.005] * 29, sides=6, cap_start=False, cap_end=False), c.mat('#c8c0a0', 'metal'), 'veil')


@part('garment')
def mask(c, kind='beak_mask', crack=0):
    """A mask over the face. beak: a plague doctor's waxed leather mask, long curved beak, round
    glass eyes (the eyes glow through), cracked; grin: a papier-mache grinning face with red
    cheeks (tagged 'mask' so slip can move it). Leaves site 'beak' (the tip) and 'mask'.
    Serves: cracked_plague_beak_mask, grinning_papier_mache_mask."""
    hc, (a, b, h) = c.sites['head']
    if kind == 'beak_mask':
        leather = c.mat('#2a1e14', 'matte', rough=0.4, coat=0.5)
        shell = blob(hc + Vector((0, -0.006, 0)), (a * 1.15, b * 1.15, h * 1.12), u=24, v=16)
        c.add_mesh(solidify(gb.finish(shell, role=leather, subd=1), 0.004), 'mask')
        c.cut(_eye_cutter(c), ('mask',), wall=leather)
        root = hc + Vector((0, -b * 1.05, -h * 0.2))
        pts = [root, root + Vector((0, -0.05, -0.02)), root + Vector((0, -0.1, -0.06)), root + Vector((0, -0.13, -0.11))]
        c.add(tube(pts, [0.028, 0.02, 0.011, 0.002], sides=12), leather, 'mask', subd=1)
        for s in 'lr':
            e, n = c.anchor(f'{s}_eye')
            c.add(torus(e + n * 0.016, n, 0.014, 0.0035, segs=16, sides=6), c.mat('#6a5a3a', 'metal'), 'mask')
            c.add(blob(e + n * 0.016, (0.013, 0.002, 0.013), rot=frame(n)), c.mat('#c8d8c0', 'glass', alpha=0.25), 'mask')
        if crack:
            c.add(tube([pts[1] + Vector((0.012, 0, 0.012)), pts[2] + Vector((0.008, -0.004, 0.006)), pts[2] + Vector((-0.004, -0.012, -0.004))],
                       [0.003, 0.0025, 0.0015], sides=4), c.mat('void'), 'mask')
        c.sites['beak'] = (pts[-1], Vector((0, -0.3, -1)).normalized())
        c.sites['mask'] = (hc, Vector((0, -1, 0)))
        return
    paper = c.mat('accent', 'matte')
    face = blob(hc + Vector((0, -b * 0.95, -0.004)), (a * 1.08, 0.03, h * 1.05), u=20, v=14)
    for v in face.verts:
        if v.co.y > hc.y - b * 0.95:
            v.co.y = hc.y - b * 0.95
    c.add_mesh(solidify(gb.finish(face, role=paper, subd=1), 0.004), 'mask')
    c.cut(_eye_cutter(c), ('mask',), wall=paper)
    grin = [hc + Vector((0.036 * math.sin(t), -b * 1.24, -h * 0.4 + 0.012 * math.cos(t) - 0.004)) for t in [-1.2 + 2.4 * k / 12 for k in range(13)]]
    c.add(tube(grin, [0.005] * 13, sides=6), c.mat('void'), 'mask')
    for sg in (1, -1):
        c.add(blob(hc + Vector((sg * a * 0.55, -b * 1.2, -h * 0.12)), (0.016, 0.004, 0.012)), c.mat('#b02020', 'matte'), 'mask')
    c.sites['mask'] = (hc + Vector((0, -b, 0)), Vector((0, -1, 0)))


@part('garment')
def necklace(c, kind='pearl'):
    """A string round the neck: pearls, or a dead man's teeth.
    Serves: pearl_necklace, necklace_of_teeth."""
    m = c.mat('#f0ece0', 'wet', rough=0.15) if kind == 'pearl' else c.mat('bone')
    nk = c.anchor('neck')[0]
    g = c.p['girth']
    for k in range(22):
        t = FRONT - 1.4 + 2.8 * k / 21
        q = Vector((0.075 * g * math.cos(t), 0.06 * g * math.sin(t) - 0.004, nk.z - 0.05 - 0.025 * math.cos(t - FRONT) ** 4))
        if kind == 'pearl':
            c.add(blob(q, (0.0062,) * 3, u=10, v=8), m, 'necklace')
        else:
            c.add(cone(q, q - Z * 0.016 + Vector((0, -0.004, 0)), 0.0045, sides=6), m, 'necklace')


@part('garment')
def ring(c, at='finger', material='gold', sunk=0):
    """A ring on the ring finger; sunk: swallowed by the swollen flesh round it.
    Serves: wedding_ring_on_one_finger, ring_sunk_into_swollen_finger."""
    gold = c.mat('#d4b040', 'metal', rough=0.2)
    if 'ring_finger' in c.sites:
        p, n = c.sites['ring_finger']
        c.add(torus(p, n, 0.012, 0.004, segs=14, sides=6), gold, 'ring')
        return
    s = 'r' if c.fingers.get('r') else 'l'
    pts, radii, nf = c.fingers[s][2]
    q, d = pts[1], (pts[2] - pts[1]).normalized()
    c.add(torus(q, d, radii[1] * (0.95 if sunk else 1.25), 0.0018, segs=14, sides=5), gold, 'ring')
    if sunk:
        for sg in (1, -1):
            c.add(blob(q + d * sg * 0.004, (radii[1] * 1.35,) * 3), c.mat('skin'), f'{s}_hand')


@part('garment', phases=('shape', 'build'))
def robe(c, kind='papal'):
    """A pope's robes: white cassock to the floor, gold-banded, a short cape (mozzetta) over the
    shoulders and a gold stole down the front. Leaves site 'robe'.
    Serves: papal_robes_soaked_with_pus."""
    if c.phase == 'shape':
        c.p['top'], c.p['bottom'] = 'robe', 'robe'
        return
    gold, cl = c.mat('accent', 'metal'), c.mat('cloth')
    H = c.p['height']
    wrap_band(c, 0.66 * H, 0.82 * H, -math.pi, math.pi, 0.03, cl, 'robe2', rows=5, cols=28, flare=0.04, hem=0.006)
    for sg in (1, -1):
        pts = [c.outer((0.8 - 0.75 * u) * H, sg * 0.25, 0.03 + 0.03 * u)[0] for u in [k / 12 for k in range(13)]]
        for q in pts:
            q.z = max(q.z, 0.02)
        c.add(flatten(tube(pts, [0.016] * 13, sides=6), pts, lambda i: Vector((0, -1, 0)), 0.25), gold, 'robe2')
    c.sites['robe'] = surf(c, 10, tags={'robe', 'robe_top', 'robe2'})


@part('garment')
def ruff(c, kind='choir'):
    """A pleated ruff round the neck; or a ruff made of extra ribs fanned like a collar.
    Serves: choir_ruff_collar, ruff_of_extra_ribs."""
    nk = c.anchor('neck')[0]
    g = c.p['girth']
    if kind == 'ribs':
        bone = c.mat('bone')
        for k in range(18):
            t = TAU * k / 18
            p0 = Vector((0.045 * g * math.cos(t), 0.04 * g * math.sin(t), nk.z - 0.02))
            out = Vector((math.cos(t), math.sin(t), 0))
            c.add(tube([p0, p0 + out * 0.05 + Z * 0.02, p0 + out * 0.09 + Z * 0.005], [0.004, 0.0035, 0.002], sides=6), bone, 'ruff')
        return
    m = c.mat('#e0dccc', 'cloth')
    for k in range(3):
        pts = [Vector(((0.075 + 0.01 * k) * g * math.cos(t), (0.065 + 0.01 * k) * g * math.sin(t), nk.z - 0.025 + 0.012 * math.sin(24 * t) - 0.004 * k))
               for t in [TAU * j / 96 for j in range(97)]]
        c.add(tube(pts, [0.009] * 97, sides=6, cap_start=False, cap_end=False), m, 'ruff')


@part('garment')
def shawl(c):
    """A knitted shawl over the shoulders, its point hanging down the back. Leaves 'shawl_hem'.
    Serves: shawl_singed_at_hem, shawl_pinned_with_bone."""
    m = c.mat('#5a4a3a', 'cloth')
    H = c.p['height']
    rows = []
    for i in range(9):
        z = (0.8 - 0.035 * i) * H
        w = 1.9 - 0.15 * i
        rows.append([c.outer(z, math.pi + (j / 10 - 0.5) * 2 * w, 0.018)[0] for j in range(11)])
    c.add_mesh(sheet(rows, 0.005, m), 'shawl')
    c.sites['shawl_hem'] = [(q, Vector((0, 1, 0))) for q in rows[-1][1::2]]


@part('garment')
def shroud(c, torn=0, float=0):
    """A burial shroud wound loosely round the body to the feet, torn into strips at the hem;
    float: the tatters lift and stream as if under water.
    Serves: burial_shroud_torn, shroud_in_tatters_floating."""
    m = c.mat('cloth')
    H = c.p['height']
    wrap_band(c, 0.02 if not float else 0.3 * H, 0.82 * H, -math.pi, math.pi, 0.014, m, 'shroud', rows=12, cols=28, hem=0.02, flare=0.05)
    for k in range(18 if torn else 0):
        t = TAU * k / 18
        p0, n = c.outer(0.45 * H if float else 0.47 * H, t, 0.016)
        p0.z = (0.3 * H if float else 0.04) + c.rng.uniform(0, 0.05)
        if float:
            pts = [p0 + n * 0.08 * u - Z * 0.05 * u + Vector((0.03 * math.sin(4 * u + k), 0, 0.12 * u * u)) for u in [j / 6 for j in range(7)]]
        else:
            pts = [p0 + n * 0.01 * u - Z * 0.03 * u for u in [j / 4 for j in range(5)]]
            for q in pts:
                q.z = max(q.z, 0.004)
        c.add(flatten(tube(pts, [0.012] * len(pts), sides=6), pts, lambda i, n=n: n, 0.25), m, 'shroud')


@part('garment')
def skin_drape(c, at='l_arm', kind=None):
    """His own skin taken off whole and worn: draped over one arm like a coat (sleeves and the
    empty face hanging), or round the shoulders as a wet red-lined cape.
    Serves: own_skin_draped_over_arm_like_coat, all_bone_body_flesh_worn_as_cape."""
    pale = c.mat('accent', 'flesh') if kind != 'cape' else c.mat('#c8a890', 'flesh')
    inner = c.mat('fluid', 'raw') if kind == 'cape' else c.mat('#a02a2a', 'raw')
    H = c.p['height']
    if kind == 'cape':
        rows = []
        for i in range(12):
            z = (0.82 - 0.068 * i) * H
            rows.append([c.outer(max(z, 0.45 * H), math.pi + (j / 10 - 0.5) * (2.6 + 0.1 * i), 0.02 + 0.006 * i)[0] for j in range(11)])
            for q in rows[-1]:
                q.z = max(z, 0.03)
        c.add_mesh(sheet(rows, 0.006, pale), 'cape')
        c.add_mesh(sheet([[q + Y * -0.004 for q in r] for r in rows], 0.002, inner), 'cape')
        return
    arm = c.limb_frame(f'{at[0]}_fore', 0.3)[0]
    rows = []
    for i in range(10):
        row = []
        for j in range(7):
            q = arm + Vector((0.06 * (j / 6 - 0.5) * 2, -0.01 + 0.04 * (j / 6 - 0.5) ** 2, -0.035 * i))
            row.append(q)
        rows.append(row)
    c.add_mesh(sheet(rows, 0.003, pale), 'skin_drape')
    low = rows[-1][3]
    for sg in (1, -1):  # empty sleeves of skin, hands still on
        top = arm + Vector((sg * 0.05, 0, -0.08))
        pts = [top, top + Vector((sg * 0.01, -0.01, -0.12)), top + Vector((sg * 0.006, -0.012, -0.25))]
        c.add(tube(pts, [0.012, 0.01, 0.008], sides=8), pale, 'skin_drape')
        hand_mesh(c, pts[-1], -Z, Vector((0, -1, 0)), 0.9, pale, 'skin_drape', curl=0.05)
    face = low + Vector((0, -0.01, -0.03))
    c.add(lump(c.rng, face, (0.04, 0.008, 0.05), amp=0.1), pale, 'skin_drape')
    for sg in (1, -1):
        c.add(blob(face + Vector((sg * 0.014, -0.006, 0.012)), (0.007, 0.004, 0.005)), c.mat('void'), 'skin_drape')
    c.add(blob(face + Vector((0, -0.006, -0.018)), (0.01, 0.004, 0.004)), c.mat('void'), 'skin_drape')


@part('garment')
def spectacles(c, kind='pince_nez', crack=0):
    """Eyewear: pince-nez on the nose (one lens cracked), snow goggles, a monocle in an empty socket.
    Serves: cracked_pince_nez, snow_goggles_cracked, monocle_in_empty_socket."""
    metal = c.mat('#b8a878', 'metal')
    glass = c.mat('#d0e0e8', 'glass', alpha=0.25)
    eyes = [(s, c.anchors[f'{s}_eye']) for s in 'lr' if f'{s}_eye' in c.anchors]
    if kind == 'monocle':
        s, (e, n) = eyes[1] if len(eyes) > 1 else eyes[0]
        c.add(torus(e + n * 0.008, n, 0.015, 0.0022, segs=18, sides=5), metal, 'glasses')
        c.add(blob(e + n * 0.008, (0.014, 0.0015, 0.014), rot=frame(n)), glass, 'glasses')
        c.add(tube([e + n * 0.008 + Vector((-0.015, 0, -0.004)), e + Vector((-0.03, -0.02, -0.09)), c.anchor('chest')[0] + Vector((-0.03, -0.01, 0.0))],
                   [0.0008] * 3, sides=4), metal, 'glasses')
        return
    r = 0.017 if kind == 'snow_goggles' else 0.012
    for i, (s, (e, n)) in enumerate(eyes):
        ctr = e + n * (0.014 if kind == 'snow_goggles' else 0.01)
        c.add(torus(ctr, n, r, 0.003 if kind == 'snow_goggles' else 0.0012, segs=18, sides=5),
              c.mat('#3a3028', 'matte') if kind == 'snow_goggles' else metal, 'glasses')
        c.add(blob(ctr, (r * 0.95, 0.0015, r * 0.95), rot=frame(n)), glass if kind != 'snow_goggles' else c.mat('#1a1a14', 'glass', alpha=0.5), 'glasses')
        if crack and i == 0:
            hi = c.mat('#e8f0f0', 'glass', alpha=0.9)
            for k in range(3):
                a = 0.6 + 2.0 * k
                c.add(tube([ctr + n * 0.001, ctr + n * 0.001 + frame(n) @ Vector((r * 0.9 * math.cos(a), 0, r * 0.9 * math.sin(a)))], [0.0006] * 2, sides=4), hi, 'glasses')
    if len(eyes) == 2:
        (_, (e1, n1)), (_, (e2, n2)) = eyes
        c.add(tube([e1 + n1 * 0.01 - X * 0.01, (e1 + e2) / 2 + Vector((0, -0.02, 0.004)), e2 + n2 * 0.01 + X * 0.01], [0.0013] * 3, sides=4),
              metal if kind != 'snow_goggles' else c.mat('#3a3028', 'matte'), 'glasses')
    if kind == 'snow_goggles':
        hc, (a, b, h) = c.sites['head']
        loop = [hc + Vector((a * 1.06 * math.cos(t), b * 1.06 * math.sin(t), h * 0.13)) for t in [TAU * k / 24 for k in range(25)]]
        c.add(tube(loop, [0.004] * 25, sides=5, cap_start=False, cap_end=False), c.mat('#3a3028', 'matte'), 'glasses')


@part('garment')
def wig(c, kind='periwig', height=0.3):
    """A powdered wig: a periwig of rolled curls falling to the shoulders; or a towering pile of
    dirty white curls with a mouse nest in it. Leaves site 'wig'.
    Serves: powdered_periwig, towering_powdered_wig_mouse_nest."""
    hc, (a, b, h) = c.sites['head']
    m = c.mat('#d8d4c8', 'cloth')
    if kind == 'tower':
        tall = height * 0.6
        for k in range(46):
            u = k / 45
            t = u * TAU * 5
            r = (1 - 0.55 * u) * a * 1.1
            q = hc + Vector((r * math.cos(t), b * 0.2 + r * math.sin(t), h * 0.6 + tall * u))
            c.add(lump(c.rng, q, (0.03, 0.03, 0.026), amp=0.2), m, 'wig', subd=1)
        c.sites['wig'] = (hc + Vector((0, -b * 0.3, h * 0.6 + tall * 0.55)), Vector((0, -1, 0)))
        return
    for k in range(30):
        t = c.rng.uniform(0.6, TAU - 0.6)
        e = c.rng.uniform(-0.3, 1.2)
        q = hc + Vector((a * 1.08 * math.cos(FRONT + t) * math.cos(e), b * 1.08 * math.sin(FRONT + t) * math.cos(e), h * 1.02 * math.sin(e)))
        c.add(lump(c.rng, q, (0.024, 0.022, 0.02), amp=0.2), m, 'wig', subd=1)
    for sg in (1, -1):
        for k in range(4):
            q = hc + Vector((sg * a * 1.1, 0.01, -h * 0.3 - 0.03 * k))
            c.add(torus(q, X, 0.014, 0.008, segs=12, sides=6), m, 'wig')
    c.sites['wig'] = (hc + Vector((0, 0, h)), Z)


@part('garment', phases=('build',))
def yoke(c, at='shoulders', kind=None, snapped=0):
    """Carried on the shoulders or from the neck: a milkmaid's wooden yoke snapped in two, the
    broken arm hanging; or a match-seller's tray on a strap with its little boxes.
    Serves: milkmaids_yoke_snapped, matchbox_tray_round_neck."""
    wood = c.mat('#6a4a2a', 'matte')
    if kind == 'matchbox_tray':
        nk = c.anchor('neck')[0]
        belly = c.anchor('belly')[0]
        tray = belly + Vector((0, -0.12, 0.03))
        c.add(box(tray, (0.11, 0.07, 0.008)), wood, 'tray')
        for sg in (1, -1):
            c.add(box(tray + Vector((sg * 0.11, 0, 0.015)), (0.005, 0.07, 0.015)), wood, 'tray')
            c.add(tube([tray + Vector((sg * 0.1, 0.06, 0.02)), nk + Vector((sg * 0.05, 0.0, 0.0))], [0.003] * 2, sides=4), c.mat('#3a2a1a', 'matte'), 'tray')
        for k in range(8):
            q = tray + Vector((-0.08 + 0.023 * k, c.rng.uniform(-0.04, 0.04), 0.016))
            c.add(box(q, (0.009, 0.014, 0.006), rot=(0, 0, c.rng.uniform(-0.3, 0.3))), c.mat('#c8b890' if k % 2 else '#a03020', 'matte'), 'tray')
        return
    nk = c.anchor('neck')[0]
    y = nk.y + 0.02
    left = [Vector((0.0, y, nk.z - 0.01)), Vector((0.18, y + 0.01, nk.z - 0.03)), Vector((0.32, y, nk.z - 0.06))]
    c.add(tube(left, [0.018, 0.016, 0.014], sides=10), wood, 'yoke', subd=1)
    brk = [Vector((-0.02, y, nk.z - 0.01)), Vector((-0.1, y + 0.01, nk.z - 0.03))]
    c.add(tube(brk, [0.018, 0.016], sides=10), wood, 'yoke', subd=1)
    hang = [brk[-1], brk[-1] + Vector((-0.03, 0.02, -0.12)), brk[-1] + Vector((-0.04, 0.03, -0.25))]
    c.add(tube(hang, [0.015, 0.014, 0.013], sides=10), wood, 'yoke', subd=1)
    for q in (brk[-1], hang[0]):
        for k in range(5):
            d = Vector((c.rng.uniform(-1, 1), c.rng.uniform(-1, 1), c.rng.uniform(-1, 1))).normalized()
            c.add(cone(q, q + d * 0.025, 0.004, sides=4), wood, 'yoke')
    c.add(tube([left[-1], left[-1] - Z * 0.3], [0.003] * 2, sides=4), c.mat('#3a2a1a', 'matte'), 'yoke')
    c.add(cyl(left[-1] - Z * 0.3, left[-1] - Z * 0.45, 0.05, sides=14), c.mat('#7a6a5a', 'metal'), 'yoke')


@extends('coat', phases=('shape', 'build'))
def _coat(c, orig, kind='naval', buttons=8, trim='accent', **kw):
    """doublet (short, padded, buttons), greatcoat (long; sheen=wax), parka (fur ruff), ragged and
    rags (open, torn hem strips), sequin costume (scattered sequins), smock, tailcoat (tails),
    waistcoat (strain: buttons popped). Leaves 'pockets', 'parka', 'rags'."""
    if kind == 'naval':
        return base(orig, c, dict(kind=kind, buttons=buttons, trim=trim, **kw))
    p = c.p
    if c.phase == 'shape':
        top, length = {'doublet': ('coat', 0.5), 'greatcoat': ('coat', 0.14), 'parka': ('coat', 0.38),
                       'ragged': ('coat_open', 0.3), 'rags': ('coat_open', 0.36), 'sequin_costume': ('shirt', 0),
                       'smock': ('smock', 0), 'tailcoat': ('coat_open', 0.5), 'waistcoat': (p['top'] if p['top'] != 'none' else 'shirt', 0)}[kind]
        p['top'] = top
        if length:
            p['coat_len'] = length
        if kind == 'smock':
            p['bottom'] = 'trousers'
        return
    H = p['height']
    cl = c.mat('cloth')
    if kind in ('doublet', 'waistcoat'):
        m = c.mat('accent', 'cloth') if kind == 'doublet' else c.mat(trim if trim != 'accent' else '#5a2a4a', 'cloth')
        if kind == 'waistcoat':
            m = c.mat('accent', 'cloth')
            wrap_band(c, 0.5 * H, 0.78 * H, -2.9, 2.9, 0.02, m, 'vest', rows=7, cols=22, solid=0.004)
        popped = int(kw.get('buttons_popped', 0))
        for k in range(6):
            z = (0.52 + 0.045 * k) * H
            q, n = c.outer(z, 0.0, 0.026)
            if k < popped:
                c.add(blob(Vector((c.rng.uniform(-0.15, 0.15), c.rng.uniform(-0.25, -0.1), 0.004)), (0.006, 0.006, 0.003)), c.mat('#c0a060', 'metal'), 'button')
                c.add(blob(q, (0.012, 0.004, 0.02), rot=frame(n)), c.mat('skin'), 'vest')  # flesh bulging through the gap
            else:
                c.add(blob(q, (0.006, 0.003, 0.006), rot=frame(n)), c.mat('#c0a060', 'metal'), 'button')
        if kind == 'doublet':
            for k in range(7):  # padded slashes
                z = (0.58 + 0.03 * k) * H
                for sg in (1, -1):
                    q, n = c.outer(z, sg * 0.5, 0.016)
                    c.add(blob(q, (0.012, 0.004, 0.004), rot=frame(n)), c.mat('#c0a060', 'cloth'), 'coat')
        return
    if kind in ('greatcoat', 'parka', 'tailcoat'):
        collar = [c.outer(0.8 * H, FRONT * 0 + t, 0.026)[0] for t in [math.pi * 0.35 + (TAU - math.pi * 0.7) * k / 16 for k in range(17)]]
        c.add(tube(collar, [0.014] * 17, sides=6), cl, 'coat', subd=1)
        if kw.get('sheen') == 'wax':
            c.mats[cl].node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.2 if 'Principled BSDF' in c.mats[cl].node_tree.nodes else 0.2
        c.sites['pockets'] = [c.outer(0.42 * H, sg * 0.8, 0.03) for sg in (1, -1)]
        for pos, n in c.sites['pockets']:
            c.add(box(pos, (0.04, 0.004, 0.03), rot=frame(n)), cl, 'coat')
        if kind == 'parka':
            fur = c.mat('#5a4030', 'cloth')
            hc, (a, b, h) = c.sites['head']
            for k in range(30):
                t = TAU * k / 30
                q = hc + Vector((a * 1.4 * math.cos(t), b * 1.4 * math.sin(t) + 0.02, -h * 0.9 + 0.02 * math.sin(3 * t)))
                c.add(cone(q, q + Vector((math.cos(t) * 0.02, math.sin(t) * 0.02, 0.01)), 0.008, sides=4), fur, 'coat')
            c.sites['parka'] = surf(c, 8, tags={'coat'})
        if kind == 'tailcoat':
            for sg in (1, -1):
                pts = [c.outer((0.5 - 0.2 * u) * H, math.pi - sg * 0.3, 0.02 + 0.03 * u)[0] for u in (0, 0.5, 1)]
                for q in pts:
                    q.z = max(q.z, 0.25 * H)
                c.add(flatten(tube(pts, [0.03, 0.028, 0.02], sides=8), pts, lambda i: Y, 0.2), cl, 'coat')
        return
    if kind in ('ragged', 'rags'):
        for k in range(22):
            t = TAU * k / 22
            p0, n = c.outer(p['coat_len'] * H + 0.02, t, 0.016)
            L = c.rng.uniform(0.04, 0.12)
            pts = [p0, p0 - Z * L * 0.5 + n * 0.005, p0 - Z * L]
            c.add(flatten(tube(pts, [0.01, 0.009, 0.004], sides=6), pts, lambda i, n=n: n, 0.25), cl, 'coat')
        c.sites['rags'] = surf(c, 8, tags={'coat', 'coat_open'}, outer=True)
        return
    if kind == 'sequin_costume':
        seq = c.mat('accent', 'metal', rough=0.15)
        for q, n in surf(c, 160, tags={'shirt'}, outer=True):
            c.add(blob(q + n * 0.002, (0.004, 0.0008, 0.004), rot=frame(n), u=8, v=4), seq, 'sequin')
        return
    if kind == 'smock':
        return


@extends('apron')
def _apron(c, orig, colour='#8a7a5c', kind=None):
    """leather: a smith's bib apron from chest to knee; loincloth: a cloth wound round the hips
    with a hanging front flap. Leaves 'apron' / 'loincloth'."""
    if kind is None:
        r = orig(c, colour=colour)
        c.sites['apron'] = surf(c, 10, tags={'apron'})
        return r
    H = c.p['height']
    if kind == 'leather':
        m = c.mat('#4a2a18', 'matte', rough=0.5, coat=0.4)
        wrap_band(c, 0.26 * H, 0.76 * H, -1.0, 1.0, 0.016, m, 'apron', rows=12, cols=10, solid=0.005)
        nk = c.anchor('neck')[0]
        for sg in (1, -1):
            c.add(tube([c.outer(0.76 * H, sg * 0.8, 0.017)[0], nk + Vector((sg * 0.04, 0.0, -0.01))], [0.004] * 2, sides=5), m, 'apron')
        c.sites['apron'] = surf(c, 10, tags={'apron'})
        return
    m = c.mat('#c8b898', 'cloth')
    wrap_band(c, 0.42 * H, 0.52 * H, -math.pi, math.pi, 0.012, m, 'loincloth', rows=4, cols=24)
    rows = [[c.outer(0.44 * H, d, 0.02)[0] - Z * 0.05 * i for d in (-0.4, -0.2, 0, 0.2, 0.4)] for i in range(5)]
    c.add_mesh(sheet(rows, 0.004, m), 'loincloth')
    c.sites['loincloth'] = surf(c, 10, tags={'loincloth'})


# ============================================================================ hair

def _scalp_pt(c, d, e, k=1.03):
    hc, (a, b, h) = c.sites['head']
    th = FRONT + d
    return hc + Vector((a * k * math.cos(e) * math.cos(th), b * k * math.cos(e) * math.sin(th), h * k * math.sin(e))), th


@extends('hair_long')
def _hair_long(c, orig, kind='weed', length='ground', colour='#1f4a24', **kw):
    """braid (to the ground or waist), loose strands (to the shoulder, one side only, through cage
    bars), spikes (standing on end; frozen), floating (drifting up in fluid), a frozen swirl,
    streaming upward."""
    if kind == 'weed' and length == 'ground' and not kw:
        return orig(c, kind=kind, length=length, colour=colour)
    hc, (a, b, h) = c.sites['head']
    col = colour if colour != '#1f4a24' else {'braid': '#3a2414', 'spikes': '#8a7a5a', 'upward': '#b8b8b0'}.get(kind, '#4a3a2a')
    m = c.mat(col, 'wet' if kw.get('frozen') else 'cloth')
    H = c.p['height']
    if kind == 'braid':
        z_end = 0.02 if length == 'ground' else 0.55 * H
        for sg in (1, -1):
            start, th = _scalp_pt(c, math.pi - sg * 0.4, 0.3)
            pts = [start]
            z = start.z
            while z > z_end:
                z -= 0.03
                pts.append(c.outer(max(z, 0.45 * H), math.pi - sg * 0.35, 0.02)[0] if z > 0.45 * H else Vector((pts[-1].x, pts[-1].y + 0.004, z)))
            for strand in range(3):
                spts = [q + Vector((0.006 * math.cos(i * 1.2 + strand * TAU / 3), 0.006 * math.sin(i * 1.2 + strand * TAU / 3), 0)) for i, q in enumerate(pts)]
                c.add(tube(spts, [0.007] * len(spts), sides=6), m, 'hair')
            c.sites.setdefault('braids', []).append((pts[-1], Vector((0, 1, 0))))
        _hair_cap(c, m)
        return
    if kind == 'spikes':
        for k in range(int(kw.get('count', 30))):
            d, e = c.rng.uniform(-math.pi, math.pi), c.rng.uniform(0.35, 1.45)
            p0, th = _scalp_pt(c, d, e, 0.98)
            out = (p0 - hc).normalized()
            L = c.rng.uniform(0.05, 0.11)
            c.add(cone(p0, p0 + out * L + Z * 0.02, 0.005, sides=5), m, 'hair')
        _hair_cap(c, m)
        return
    if kind in ('upward', 'floating', 'swirl'):
        L = kw.get('length', length if isinstance(length, float) else 0.3)
        L = L if isinstance(L, float) else 0.3
        for k in range(40):
            d, e = c.rng.uniform(-math.pi, math.pi), c.rng.uniform(0.2, 1.4)
            p0, th = _scalp_pt(c, d, e)
            out = (p0 - hc).normalized()
            pts = [p0]
            for i in range(1, 8):
                u = i / 7
                if kind == 'swirl':
                    ang = th + u * 2.5
                    q = hc + Vector((a * (1.1 + 0.6 * u) * math.cos(ang), b * (1.1 + 0.6 * u) * math.sin(ang), h * (0.6 + 0.6 * u)))
                else:
                    q = p0 + out * L * u * 0.5 + Z * L * u * (1.0 if kind == 'upward' else 0.4) + Vector((0.02 * math.sin(5 * u + k), 0.02 * math.cos(4 * u + k), 0))
                pts.append(q)
            c.add(tube(pts, [0.003 * (1 - 0.7 * j / 7) + 0.0008 for j in range(8)], sides=5), m, 'hair')
        _hair_cap(c, m)
        return
    # strands: lank hair to the shoulders (or one side), or through cage bars
    side = kw.get('side')
    L = 0.5 * H if kw.get('through') else 0.2
    for k in range(50):
        d = c.rng.uniform(0.7, TAU - 0.7)
        if side == 'r' and math.sin(d) < 0.1:
            continue
        e = c.rng.uniform(0.1, 1.3)
        p0, th = _scalp_pt(c, d, e)
        out = Vector((math.cos(th), math.sin(th), 0))
        pts = [p0]
        for i in range(1, 8):
            u = i / 7
            q = p0 + out * (0.012 + 0.03 * u) - Z * L * u
            if kw.get('through'):
                q += out * 0.12 * u * u
            pts.append(q)
        c.add(tube(pts, [0.0035] * 8, sides=5), m, 'hair')
    _hair_cap(c, m, side=side)


def _hair_cap(c, m, side=None):
    hc, (a, b, h) = c.sites['head']
    bm = blob(hc + Vector((0, 0.006, h * 0.12)), (a * 1.04, b * 1.05, h * 0.95), u=24, v=14)
    kill = [f for f in bm.faces if (f.calc_center_median().z < hc.z + h * 0.25 and f.calc_center_median().y < hc.y)
            or f.calc_center_median().z < hc.z - h * 0.2 or (side == 'r' and f.calc_center_median().x > 0.01)]
    bmesh.ops.delete(bm, geom=kill, context='FACES')
    c.add_mesh(gb.finish(bm, role=m, subd=1), 'hair')


@part('hair')
def hair_patch(c, kind='plastered', wet=0, colours=1, bald=0.0, gaps=0):
    """Hair on the scalp only: plastered flat and wet, two colours stitched together from two
    heads, falling out in clumps (some on the floor), real hair glued on in patches.
    Serves: hair_plastered_flat, patched_scalp_two_hair_colours, hair_falling_out_in_clumps,
    real_hair_glued_on."""
    hc, (a, b, h) = c.sites['head']
    if kind == 'plastered':
        m = c.mat('#2a1a10', 'wet')
        _hair_cap(c, m)
        for k in range(24):
            d = c.rng.uniform(-2.6, 2.6)
            pts = [_scalp_pt(c, d, e, 1.06)[0] for e in (1.3, 1.0, 0.7, 0.4, 0.15)]
            c.add(tube(pts, [0.002] * 5, sides=4), m, 'hair')
        return
    if kind == 'patched':
        for sg, col in ((1, '#a06a2a'), (-1, '#2a2420')):
            m = c.mat(col, 'cloth')
            bm = blob(hc + Vector((0, 0.006, h * 0.12)), (a * 1.05, b * 1.06, h * 0.96), u=24, v=14)
            kill = [f for f in bm.faces if f.calc_center_median().x * sg < 0 or (f.calc_center_median().z < hc.z + h * 0.25 and f.calc_center_median().y < hc.y)
                    or f.calc_center_median().z < hc.z - h * 0.2]
            bmesh.ops.delete(bm, geom=kill, context='FACES')
            c.add_mesh(gb.finish(bm, role=m, subd=1), 'hair')
        c.sites['scalp_seam'] = [(_scalp_pt(c, math.pi * 0.5 - 0.0, e, 1.07)[0], Z) for e in (0.3, 0.7, 1.1, 1.45)]
        return
    if kind == 'clumps':
        m = c.mat('#5a4a3a', 'cloth')
        for k in range(14):
            d, e = c.rng.uniform(-math.pi, math.pi), c.rng.uniform(0.3, 1.4)
            if c.rng.random() < bald:
                continue
            p0, th = _scalp_pt(c, d, e)
            for j in range(8):
                o = Vector((c.rng.uniform(-0.01, 0.01), c.rng.uniform(-0.01, 0.01), 0))
                c.add(tube([p0 + o, p0 + o + (p0 - hc).normalized() * 0.03 - Z * 0.02], [0.0018, 0.001], sides=4), m, 'hair')
        for k in range(4):  # fallen clumps on the floor
            q = Vector((c.rng.uniform(-0.15, 0.15), c.rng.uniform(-0.15, -0.05), 0.004))
            for j in range(6):
                c.add(tube([q, q + Vector((c.rng.uniform(-0.03, 0.03), c.rng.uniform(-0.03, 0.03), 0.002))], [0.0015, 0.001], sides=4), m, 'hair')
        return
    m = c.mat('#4a2a14', 'cloth')  # glued: a wig cap in patches, glue drying in yellow beads
    bm = blob(hc + Vector((0, 0.006, h * 0.12)), (a * 1.04, b * 1.05, h * 0.95), u=24, v=14)
    kill = [f for f in bm.faces if (f.calc_center_median().z < hc.z + h * 0.25 and f.calc_center_median().y < hc.y)
            or f.calc_center_median().z < hc.z - h * 0.2 or noise.noise(f.calc_center_median() * 40) > 0.25]
    bmesh.ops.delete(bm, geom=kill, context='FACES')
    c.add_mesh(gb.finish(bm, role=m, subd=1), 'hair')
    glue = c.mat('#d8c070', 'wet')
    for q, n in surf(c, 12, tags={'hair'}):
        c.add(blob(q, (0.003,) * 3, u=6, v=4), glue, 'hair')


@extends('beard', phases=('shape', 'build'))
def _beard(c, orig, kind='rope', length=0.3, **kw):
    """full: a thick curled beard down the chest (to the belt with length=0.4); stubble: singed to
    black prickles. Leaves 'beard' (points along it)."""
    if kind == 'rope':
        return base(orig, c, dict(kind=kind, length=length, **kw))
    if c.phase == 'shape':
        return
    chin, n = c.anchor('chin')
    if kind == 'stubble':
        m = c.mat('#1a1410', 'matte')
        hc, (a, b, h) = c.sites['head']
        for k in range(70):
            t = c.rng.uniform(-1.4, 1.4)
            q = hc + Vector((a * 0.92 * math.sin(t), -b * 0.86 * math.cos(t), -h * c.rng.uniform(0.25, 0.85)))
            c.add(cone(q, q + (q - hc).normalized() * 0.004, 0.0012, sides=3), m, 'beard')
        return
    m = c.mat('#5a4a3a', 'cloth') if c.cond != 'frozen' else c.mat('#a8a8a8', 'cloth')
    L = length if length != 0.3 else 0.22
    pts = []
    for k in range(int(L / 0.018) + 1):
        z = chin.z + 0.02 - 0.018 * k
        p, nn = c.outer(z, 0.0, 0.012) if z < c.anchor('neck')[0].z else (chin + n * 0.01 - Z * 0.018 * k, n)
        w = 0.035 * (1 - 0.5 * k * 0.018 / L)
        for j in range(4):
            q = p + Vector((c.rng.uniform(-w, w), c.rng.uniform(-0.004, 0.006), 0))
            c.add(lump(c.rng, q, (0.012, 0.009, 0.013), amp=0.3), m, 'beard')
        pts.append((p, nn))
    c.sites['beard'] = pts
    c.sites['beard_tip'] = pts[-1]


# ============================================================================ creatures that live on them

def _crow(c, p, fwd, s=1.0, tag='crow'):
    black = c.mat('#0a0a10', 'wet', rough=0.3)
    fwd = Vector((fwd.x, fwd.y, 0)).normalized() if Vector((fwd.x, fwd.y, 0)).length > 1e-3 else Vector((0, -1, 0))
    side = fwd.cross(Z)
    R = Matrix((side, fwd, Z)).transposed()
    c.add(lump(c.rng, p + Z * 0.03 * s, (0.028 * s, 0.05 * s, 0.03 * s), rot=R, amp=0.1), black, tag, subd=1)
    head = p + fwd * 0.045 * s + Z * 0.055 * s
    c.add(blob(head, (0.018 * s,) * 3), black, tag)
    c.add(cone(head + fwd * 0.012 * s, head + fwd * 0.045 * s - Z * 0.006 * s, 0.007 * s, sides=6), c.mat('#1a1a1a', 'matte'), tag)
    for sg in (1, -1):
        c.add(blob(head + side * sg * 0.012 * s + fwd * 0.006 * s, (0.0028 * s,) * 3, u=6, v=4), c.mat('#d8d0b0', 'wet'), tag)
        c.add(flatten(tube([p + side * sg * 0.022 * s + Z * 0.04 * s, p + side * sg * 0.028 * s - fwd * 0.03 * s + Z * 0.035 * s,
                            p + side * sg * 0.02 * s - fwd * 0.07 * s + Z * 0.025 * s], [0.012 * s, 0.014 * s, 0.006 * s], sides=6),
                       [p, p, p], lambda i: side, 0.25), black, tag)
        c.add(tube([p + side * sg * 0.008 * s, p + side * sg * 0.008 * s - Z * 0.02 * s], [0.0015 * s] * 2, sides=4), c.mat('#2a2a2a', 'matte'), tag)
    c.add(flatten(tube([p - fwd * 0.04 * s + Z * 0.03 * s, p - fwd * 0.09 * s + Z * 0.015 * s], [0.012 * s, 0.016 * s], sides=6),
                  [p, p], lambda i: Z, 0.2), black, tag)


@part('creature')
def crow(c, at='ribcage', count=1):
    """Crows: black, glossy, beaks down, perched in the ribcage or on the crown.
    Serves: crow_nesting_in_ribcage, crows_perched_on_crown."""
    pts = spots(c, at)
    if at == 'crown' and 'branches' in c.sites:
        pts = [(q + Z * 0.01, d) for q, d in c.sites['branches']]
    for k in range(int(count)):
        p, n = pts[k % len(pts)]
        _crow(c, p + (n * 0.01 if at == 'ribcage' else Vector()), -n if at != 'ribcage' else Vector((0, -1, 0)), 1.0 if at == 'ribcage' else 1.6)


@part('creature')
def nest(c, at='ribcage'):
    """A nest of twigs and hair woven into the ribs, or into the wig.
    Serves: crow_nesting_in_ribcage, towering_powdered_wig_mouse_nest."""
    p, n = spots(c, at)[0]
    twig = c.mat('#4a3a24', 'matte')
    for k in range(26):
        a = TAU * k / 26
        r = c.rng.uniform(0.03, 0.05)
        q0 = p + Vector((r * math.cos(a), r * math.sin(a) * 0.6, c.rng.uniform(-0.015, 0.01)))
        q1 = p + Vector((r * math.cos(a + 1.2), r * math.sin(a + 1.2) * 0.6, c.rng.uniform(-0.015, 0.01)))
        c.add(tube([q0, (q0 + q1) / 2 + Vector((0, 0, 0.006)), q1], [0.002, 0.0025, 0.0015], sides=4), twig, 'nest')


def _rodent(c, p, fwd, s, mat, tail_to=None, hang=False):
    fwd = fwd.normalized()
    side = fwd.cross(Z).normalized() if abs(fwd.z) < 0.95 else X
    up = side.cross(fwd)
    R = Matrix((side, fwd, up)).transposed()
    c.add(lump(c.rng, p, (0.022 * s, 0.045 * s, 0.022 * s), rot=R, amp=0.12), mat, 'rodent', subd=1)
    head = p + fwd * 0.05 * s
    c.add(cone(head - fwd * 0.012 * s, head + fwd * 0.03 * s, 0.017 * s, sides=8), mat, 'rodent')
    for sg in (1, -1):
        c.add(blob(head + side * sg * 0.012 * s + up * 0.012 * s, (0.008 * s, 0.003 * s, 0.009 * s), rot=R), c.mat('#b89090', 'skin'), 'rodent')
        c.add(blob(head + side * sg * 0.009 * s + up * 0.004 * s + fwd * 0.008 * s, (0.0025 * s,) * 3, u=6, v=4), c.mat('#1a0a0a', 'wet'), 'rodent')
    end = tail_to if tail_to is not None else p - fwd * 0.12 * s - up * 0.03 * s
    mid = (p - fwd * 0.04 * s + end) / 2 + up * 0.01
    c.add(tube([p - fwd * 0.04 * s, mid, end], [0.005 * s, 0.003 * s, 0.0015 * s], sides=5), c.mat('#c09090', 'skin'), 'rodent')


@part('creature')
def rodent(c, kind='rat', count=4, at='belt', knot=0, hang=0):
    """Rats and mice: a rat king knotted by the tails into the hair, dead rats hung by the tail
    from the belt, mice peering out of the wig.
    Serves: rat_king_knotted_into_hair, dead_rats_on_belt, mice_peering_from_wig."""
    s = 1.0 if kind == 'rat' else 0.5
    mat = c.mat('#5a5450', 'cloth') if kind == 'rat' else c.mat('#8a7a6a', 'cloth')
    if knot:
        hub = c.anchor('scalp')[0] + Vector((0, 0.03, 0.03))
        c.add(lump(c.rng, hub, (0.02, 0.02, 0.016), amp=0.4), c.mat('#c09090', 'skin'), 'rodent')
        for k in range(int(count)):
            a = TAU * k / count
            d = Vector((math.cos(a), math.sin(a), 0.2)).normalized()
            _rodent(c, hub + d * 0.12, d, s, mat, tail_to=hub)
        return
    pts = spots(c, at)
    for k in range(int(count)):
        p, n = pts[k % len(pts)]
        if hang:
            body = p - Z * 0.08 + n * 0.02
            _rodent(c, body, -Z, s, mat, tail_to=p)
        else:
            q = p + n * 0.02 + Vector((0.03 * (k - count / 2), 0, 0.01 * k))
            _rodent(c, q, n, s, mat)


@part('creature')
def swarm(c, kind='fly', at='back', count=30):
    """A cloud of flies or moths round a spot, wings out.
    Serves: flies_cloud_over_load, moths_pouring_from_face_holes, towering_mitre_crawling_with_flies."""
    p, n = spots(c, at)[0]
    body = c.mat('#0a0a0a', 'wet') if kind == 'fly' else c.mat('#8a7a5a', 'matte')
    wing = c.mat('#c8c8c0', 'glass', alpha=0.35) if kind == 'fly' else c.mat('#b8a888', 'matte')
    s = 1.0 if kind == 'fly' else 2.4
    spread = 0.15 if kind == 'fly' else 0.25
    for k in range(int(count)):
        u = k / max(count - 1, 1)
        q = p + n * (0.02 + spread * u * (0.6 if kind == 'moth' else 0.4)) + Vector((c.rng.uniform(-1, 1), c.rng.uniform(-1, 1), c.rng.uniform(-0.6, 1))) * spread * (0.3 + 0.7 * u)
        d = Vector((c.rng.uniform(-1, 1), c.rng.uniform(-1, 1), 0)).normalized()
        c.add(blob(q, (0.002 * s, 0.004 * s, 0.002 * s), rot=frame(d)), body, 'swarm')
        side = d.cross(Z)
        for sg in (1, -1):
            c.add(blob(q + side * sg * 0.004 * s + Z * 0.001, (0.0035 * s, 0.0025 * s, 0.0005 * s), rot=frame(d)), wing, 'swarm')


VERMIN = {'maggots': ('#e8e0c0', 'skin'), 'worms': ('#c87a7a', 'wet'), 'scarab_beetle': ('accent', 'metal')}


@part('creature')
def vermin(c, kind='maggots', at='body', count=20, falling=0):
    """Small things crawling on and out of the body: maggots (fat segmented grubs), earthworms,
    turquoise scarab beetles.
    Serves: herbs_and_maggots_spilling_from_beak, maggots_in_peg_sockets, worms_in_nostrils,
    skin_squirming_with_maggots, maggots_dropping_from_ears, worms_pouring_from_soil_skin,
    scarab_beetles_crawling."""
    col, style = VERMIN[kind]
    m = c.mat(col, style)
    if at == 'body' or at is None:
        pts = surf(c, count, outer=True)
    else:
        base_pts = spots(c, at)
        pts = []
        for k in range(int(count)):
            p, n = base_pts[k % len(base_pts)]
            pts.append((p + Vector((c.rng.uniform(-0.012, 0.012), c.rng.uniform(-0.006, 0.006), c.rng.uniform(-0.012, 0.012))), n))
    for i, (p, n) in enumerate(pts):
        d = n.cross(Vector((c.rng.uniform(-1, 1), c.rng.uniform(-1, 1), c.rng.uniform(-1, 1)))).normalized()
        if falling and i % 2:
            p = p + n * 0.02 - Z * c.rng.uniform(0.03, 0.2)
        if kind == 'maggots':
            pts2 = [p + n * 0.003 + d * 0.004 * (j - 2) for j in range(5)]
            c.add(tube(pts2, [0.002, 0.0028, 0.003, 0.0026, 0.0018], sides=6), m, 'vermin')
        elif kind == 'worms':
            out = n
            pts2 = [p - n * 0.004 + out * 0.012 * j + d * 0.008 * math.sin(j * 1.3 + i) - Z * 0.004 * j * j for j in range(7)]
            c.add(tube(pts2, [0.0028] * 6 + [0.0018], sides=6), m, 'vermin')
        else:
            M = frame(n, up=d)
            c.add(blob(p + n * 0.006, (0.011, 0.007, 0.014), rot=M), m, 'vermin')
            c.add(blob(p + n * 0.006 + d * 0.016, (0.006, 0.005, 0.005), rot=M), m, 'vermin')
            for sg in (1, -1):
                for j in range(3):
                    q = p + n * 0.004 + d * (0.008 * (j - 1)) + n.cross(d) * sg * 0.01
                    c.add(tube([q, q + n.cross(d) * sg * 0.008 - n * 0.006], [0.0012, 0.0008], sides=4), c.mat('#0a1a1a', 'matte'), 'vermin')


@part('creature')
def cocoon(c, at='arms', count=8):
    """Moth cocoons hanging from the arms on silk threads.
    Serves: cocoons_hanging_from_arms."""
    silk = c.mat('#e8e0c8', 'cloth')
    limbs = [l for l in ('l_arm', 'r_arm') if l in c.limbs]
    for k in range(int(count)):
        limb = limbs[k % len(limbs)] if limbs else None
        p = c.on_limb(limb, c.rng.uniform(0.2, 0.9), math.pi * 1.0)[0] if limb else c.anchor('chest')[0]
        L = c.rng.uniform(0.03, 0.09)
        c.add(tube([p, p - Z * L], [0.0007] * 2, sides=3), silk, 'cocoon')
        c.add(lump(c.rng, p - Z * (L + 0.03), (0.012, 0.012, 0.032), amp=0.2), silk, 'cocoon', subd=1)


# ============================================================================ fluids

@extends('drip_system')
def _drip_system(c, orig, kind='ooze', fluid='fluid', to=None, count=None, **kw):
    """strand (tar strands), sweat (beads all over), spurt (arterial arcs from a stump), overflow
    (water over boot tops), frozen (drips stopped mid-fall), tear (streams from the eyes), wax
    (from fingertips), rope (thick ropes of gravy to the floor), and ooze from any named spot."""
    src = kw.get('from') or kw.get('at')
    if kind in ('sheet', 'stream', 'pour', 'bead') or (kind == 'ooze' and (src == 'mouth' or where(c, src))):
        return orig(c, kind=kind, fluid=fluid, to=to, count=count, **kw)
    m = P.fmat(c, fluid) if fluid != 'glaze' else c.mat('accent', 'glass', alpha=0.8, rough=0.05)
    if kind in ('strand', 'rope', 'sweat'):
        n_ = {'strand': 30, 'rope': 22, 'sweat': 80}[kind]
        for p, n in surf(c, n_, outer=True, pred=lambda q: q.z > 0.15):
            if kind == 'sweat':
                c.add(blob(p + n * 0.002, (0.0028, 0.0028, 0.0036), u=8, v=6), m, 'fluid')
                continue
            L = c.rng.uniform(0.04, 0.12) if kind == 'strand' else min(p.z, c.rng.uniform(0.1, 0.4))
            r = 0.0025 if kind == 'strand' else 0.008
            pts = [p, p + n * 0.01 - Z * L * 0.3, p + n * 0.012 - Z * L * 0.7, p + n * 0.012 - Z * L]
            c.add(tube(pts, [r * 1.4, r, r * 0.8, r * 0.6], sides=6), m, 'fluid')
            c.add(blob(pts[-1] - Z * r, (r * 1.2, r * 1.2, r * 1.8)), m, 'fluid')
            if kind == 'rope' and pts[-1].z < 0.05:
                P._puddle(c, pts[-1], 0.04, m)
        return
    pts = spots(c, src)
    if kind == 'spurt':
        for p, n in pts:
            for k in range(3):
                a = TAU * k / 3
                arc = [p + Vector((0.02 * math.cos(a) * u * 4, 0.02 * math.sin(a) * u * 4 - 0.03 * u, 0.12 * u - 0.15 * u * u)) for u in [j / 8 for j in range(9)]]
                c.add(tube(arc, [0.006 - 0.004 * j / 8 for j in range(9)], sides=6), m, 'spurt')
                for j in range(4):
                    c.add(blob(arc[-1] + Vector((0.01 * j, -0.01 * j, -0.01 * j)), (0.003,) * 3), m, 'spurt')
        return
    if kind == 'overflow':
        for p, n in pts:
            for k in range(6):
                a = TAU * k / 6
                q = p + Vector((0.034 * math.cos(a), 0.034 * math.sin(a), 0))
                c.add(tube([q, q + Vector((0.006 * math.cos(a), 0.006 * math.sin(a), -0.03)), Vector((q.x * 1.05, q.y * 1.05, 0.002))],
                           [0.003, 0.0028, 0.004], sides=6), m, 'fluid')
            P._puddle(c, p, 0.07, m)
        return
    if kind == 'tear':
        for p, n in pts:
            path = [p + n * 0.006 - Z * 0.018 * j + Vector((0, -0.002 * j, 0)) for j in range(7)]
            c.add(tube(path, [0.003] * 6 + [0.002], sides=6), m, 'fluid')
            c.add(blob(path[-1] - Z * 0.004, (0.004, 0.004, 0.006)), m, 'fluid')
        return
    # ooze, wax, frozen and the bare default: runs from each spot with a hanging drop
    for p, n in pts:
        for k in range(3):
            o = Vector((0.006 * (k - 1), 0, 0))
            L = c.rng.uniform(0.015, 0.05) * (0.6 if kind == 'frozen' else 1.0)
            start = p + o + n * 0.004
            pts2 = [start, start + n * 0.002 - Z * L * 0.5, start + n * 0.002 - Z * L]
            c.add(tube(pts2, [0.0045, 0.0035, 0.002 if kind == 'frozen' else 0.0025], sides=6), m, 'fluid')
            if kind != 'frozen':
                c.add(blob(pts2[-1] - Z * 0.004, (0.004, 0.004, 0.006)), m, 'fluid')


@part('drip_system')
def falling_bits(c, kind='powder', colour=None, **kw):
    """Bits falling from the body to a heap on the floor: herbs from the beak, dirt clods spat out,
    quicklime or moth dust sifting off.
    Serves: herbs_and_maggots_spilling_from_beak, lime_powder_falling, spits_dirt_clods,
    dusty_powder_shedding."""
    src = kw.get('from')
    if src:
        p, n = spots(c, src)[0]
    else:
        p, n = c.anchor('chest')
    col = colour or {'herbs': '#5a6a2a', 'clods': '#4a3424', 'powder': '#e8e8e0'}[kind]
    m = c.mat(col, 'matte')
    r = {'herbs': 0.006, 'clods': 0.012, 'powder': 0.003}[kind]
    n_ = 40 if kind == 'powder' else 18
    for k in range(n_):
        u = c.rng.random()
        if kind == 'powder':
            q = Vector((c.rng.uniform(-0.15, 0.15), c.rng.uniform(-0.12, 0.08), p.z * u))
        else:
            q = p + n * 0.03 * u + Vector((c.rng.uniform(-0.02, 0.02), c.rng.uniform(-0.02, 0.02), 0)) - Z * p.z * u
        q.z = max(q.z, 0.003)
        c.add(lump(c.rng, q, (r, r * 0.8, r * 0.7), amp=0.4, u=6, v=4), m, 'falling')
    heap = Vector((p.x + n.x * 0.05, p.y + n.y * 0.05, 0.0))
    for k in range(10):
        q = heap + Vector((c.rng.uniform(-0.05, 0.05), c.rng.uniform(-0.05, 0.05), 0.004))
        c.add(lump(c.rng, q, (r * 2, r * 2, r), amp=0.4, u=6, v=4), m, 'falling')


@part('drip_system')
def fire(c, at='scalp'):
    """Real flame: on the head (the hair still burning), on top of the stake.
    Serves: burning_stake_lashed_to_back, hair_still_on_fire."""
    p, n = spots(c, at)[0]
    flame(c, p, 0.16 if at == 'scalp' else 0.22, 0.03 if at == 'scalp' else 0.05)


@part('drip_system', phases=('post',))
def floor_stain(c, kind='pool', length=0.5, colour='fluid'):
    """On the floor: a smear dragged out behind, a pool round the feet.
    Serves: blood_smear_trail, drips_pooling_at_feet."""
    m = P.fmat(c, colour) if colour == 'fluid' else c.mat(colour, 'wet')
    lo = min(v.co.z for _t, me in c.meshes for v in me.vertices)
    if kind == 'smear':
        for k in range(10):
            q = Vector((0.02 * math.sin(k), 0.06 + length * k / 9, lo + 0.002))
            c.add(lump(c.rng, q, (0.05 - 0.002 * k, 0.06, 0.002), amp=0.3, u=12, v=4), m, 'stain')
    else:
        P._puddle(c, Vector((0, -0.03, lo)), 0.13, m)
        for k in range(6):
            q = Vector((c.rng.uniform(-0.12, 0.12), c.rng.uniform(-0.12, 0.06), lo + 0.006))
            c.add(lump(c.rng, q, (0.02, 0.02, 0.008), amp=0.4), m, 'stain')


@part('drip_system')
def icicles(c, at='beard', count=6, colour=None, kind=None):
    """Icicles hanging from a beard, a nose, a helmet rim, a wound (red, frozen blood); track:
    tear tracks frozen into ridges of ice down the cheeks.
    Serves: icicles_hanging_from_beard, blood_frozen_in_red_icicles, frozen_tear_tracks,
    horned_helm_iced, nose_dripping_icicle."""
    m = c.mat('fluid', 'glass', alpha=0.8, rough=0.05) if colour == 'fluid' else c.mat('#d8ecf8', 'glass', alpha=0.55, rough=0.04)
    pts = spots(c, at)
    if kind == 'track':
        for p, n in pts:
            path = [p + n * 0.004 + Vector((0, -0.002, 0.01 - 0.014 * j)) for j in range(6)]
            c.add(tube(path, [0.003] * 5 + [0.0015], sides=6), m, 'ice')
        return
    for k in range(int(count)):
        p, n = pts[k % len(pts)]
        q = p + Vector((c.rng.uniform(-0.02, 0.02), c.rng.uniform(-0.01, 0.0), -0.004))
        L = c.rng.uniform(0.02, 0.06) * (1.6 if at == 'nose' else 1.0)
        c.add(cone(q, q - Z * L, c.rng.uniform(0.003, 0.006), sides=6), m, 'ice')


@part('drip_system')
def smoke(c, at='shoulders', colour='#5a5a5a', kind=None):
    """Smoke (or spores) rising in widening translucent puffs from shoulders, a mouth, a doll,
    a staff, a censer.
    Serves: smoke_rising_from_shoulders, coughing_black_soot, clutching_smouldering_rag_doll,
    smoking_crook_in_hand, spore_puffs_from_mouth, censer_swinging_green_smoke."""
    for p, n in spots(c, at)[:3]:
        wisp(c, p + n * 0.01, 0.25 if kind != 'spores' else 0.12, colour, n=8, spread=0.04 if kind != 'spores' else 0.06,
             alpha=0.3 if kind != 'spores' else 0.45)
    if kind != 'spores' and at not in ('mouth',):
        for p, n in spots(c, at)[:2]:
            c.add(blob(p + n * 0.004, (0.006,) * 3), c.mat('#ff5010', 'wet', emit=gb.srgb_to_linear((1, 0.3, 0.05)), strength=20.0), 'ember')


# ============================================================================ organs

@part('organ')
def bellows(c, at='chest'):
    """A pair of leather bellows in place of the lungs, seen through the opened chest, pleats
    dark pink, wooden boards, a nozzle up the throat.
    Serves: bellows_lung_pumping_in_chest."""
    p, n = c.anchor(at)
    ctr = p + n * 0.01 + Vector((0, 0, -0.03))
    wood, hide = c.mat('#4a3020', 'matte'), c.mat('fluid', 'raw')
    M = frame(n)
    for sg in (1, -1):
        c.add(box(ctr + M @ Vector((0, 0.02, sg * 0.04)), (0.05, 0.004, 0.035), rot=M @ Euler((sg * 0.3, 0, 0)).to_matrix()), wood, 'bellows')
    for k in range(5):
        c.add(torus(ctr + M @ Vector((0, 0.02, -0.03 + 0.015 * k)), M @ Vector((0, 0, 1)), 0.045, 0.006, segs=16, sides=6, squash=0.55), hide, 'bellows')
    c.add(cyl(ctr + M @ Vector((0, 0.02, 0.05)), c.anchor('throat')[0], 0.006), c.mat('#8a6a3a', 'metal'), 'bellows')


@part('organ')
def hatch(c, at='belly', kind='hinged_plate', open=70):
    """A removable plate of the belly wall on a brass hinge, swung open on its side, the inner
    face raw; the cavity behind dark.
    Serves: removable_belly_plate_hanging_open."""
    p, n = c.anchor(at)
    M = frame(n)
    hinge = p + M @ Vector((0.07, 0.0, 0.0))
    R = Matrix.Rotation(math.radians(open), 3, 'Z')
    plate = lump(c.rng, Vector(), (0.065, 0.012, 0.075), amp=0.05)
    bmesh.ops.transform(plate, matrix=Matrix.Translation(hinge) @ R.to_4x4() @ Matrix.Translation(M @ Vector((-0.065, 0.02, 0))), verts=plate.verts[:])
    c.add(plate, c.mat('skin'), 'hatch', subd=1)
    c.add(cyl(hinge - Z * 0.07, hinge + Z * 0.07, 0.005), c.mat('#c0a050', 'metal'), 'hatch')
    c.add(blob(p - n * 0.02, (0.06, 0.04, 0.07), rot=M), c.mat('void'), 'wound')


ORGANS = [('heart', '#7a0a14', (0.028, 0.024, 0.032)), ('liver', '#4a1010', (0.05, 0.022, 0.028)),
          ('lung', '#c87a8a', (0.03, 0.022, 0.05)), ('lung', '#c87a8a', (0.03, 0.022, 0.05)),
          ('kidney', '#6a1a24', (0.016, 0.012, 0.024)), ('stomach', '#c89080', (0.034, 0.024, 0.026))]


@part('organ')
def organ_set(c, at='chest', kind=None):
    """The organs laid open in their cavity, glossy as lacquer: heart, liver, lungs, kidney,
    stomach. Leaves site 'organs'.
    Serves: organs_tagged_with_paper_labels, nest_of_organs_in_belly."""
    p, n = c.anchor(at)
    M = frame(n)
    c.add(blob(p - n * 0.03, (0.08, 0.04, 0.09), rot=M), c.mat('void'), 'wound')
    out = []
    for k, (name, col, r) in enumerate(ORGANS):
        a = TAU * k / len(ORGANS)
        q = p - n * 0.004 + M @ Vector((0.045 * math.cos(a), 0.0, 0.05 * math.sin(a)))
        c.add(lump(c.rng, q, r, rot=M, amp=0.18), c.mat(col, 'raw'), 'organ', subd=1)
        out.append((q + n * r[1], n))
    c.sites['organs'] = out


@part('organ')
def organ_out(c, kind='lung', length=0.12, at=None, **kw):
    """An organ forced out: a grey sponge lung coughed half out of the mouth on its windpipe;
    brain bulging pink through trepanned holes.
    Serves: lungs_coughed_halfway_out_mouth, brain_bulging_through_holes."""
    if kind == 'brain':
        m = c.mat('#c88a98', 'raw')
        for p, n in c.sites.get('scalp_holes', spots(c, at)):
            c.add(lump(c.rng, p + n * 0.004, (0.013, 0.008, 0.013), rot=frame(n), amp=0.35), m, 'brain', subd=1)
        return
    m, n = c.anchor('mouth')
    pipe = c.mat('#c89090', 'wet')
    pts = [m - n * 0.01, m + n * 0.02 - Z * 0.01, m + n * 0.03 - Z * length * 0.5]
    c.add(tube(pts, [0.008, 0.008, 0.007], sides=8), pipe, 'lung')
    lobe = pts[-1] - Z * length * 0.45 + n * 0.01
    c.add(lump(c.rng, lobe, (0.035, 0.022, length * 0.5), amp=0.25, u=18, v=12), c.mat('#8a8480', 'raw'), 'lung', subd=1)
    c.sites['lung'] = (lobe, n)


@part('organ')
def tendons(c, at='hands', count=5, taut=0):
    """Tendons bared: white cords on the backs of the hands to each finger; or lifted out of an
    opened forearm and strung taut like fiddle strings over a bridge of bone.
    Serves: own_tendons_strung_as_fiddle_strings, tendons_visible_on_hands."""
    m = c.mat('#efe6d0', 'wet')
    if taut and 'forearm_open' in c.sites:
        a, b = c.sites['forearm_open']
        n = (c.anchor(f'{at[0]}_forearm')[1])
        for k in range(int(count)):
            o = (k - (count - 1) / 2) * 0.004
            c.add(tube([a + n * 0.012 + X * o, b + n * 0.012 + X * o], [0.0012] * 2, sides=4), m, 'tendon')
        mid = a.lerp(b, 0.5)
        c.add(box(mid + n * 0.008, (0.012, 0.002, 0.004), rot=frame(b - a)), c.mat('bone'), 'tendon')
        return
    for s in 'lr':
        if f'{s}_hand' not in c.anchors:
            continue
        w = c.anchors.get(f'{s}_wrist', c.anchors[f'{s}_hand'])[0]
        for pts, radii, nf in c.fingers.get(s, [])[:int(count)]:
            c.add(tube([w, pts[0], pts[min(2, len(pts) - 1)]], [0.0016, 0.0015, 0.0012], sides=4), m, 'tendon')


@extends('gut_coils', phases=('build', 'post'))
def _gut_coils(c, orig, at='belly', **kw):
    """empty: thin, slack and pale; from=hips with drag: trailing behind on the floor like a tail;
    taut: stretched in the air between the two halves of a sawn body."""
    if not kw and at == 'belly':
        return base(orig, c, dict(at=at))
    m = c.mat('#c87a7a', 'wet')
    if kw.get('empty') and c.phase == 'build':
        pos, n = c.anchor(at)
        ctr = pos - n * 0.05
        for loop in range(3):
            pts = [ctr + Vector((0.06 * math.sin(u * TAU * 2 + loop), -0.02 * math.cos(u * 5), 0.04 * math.cos(u * TAU * 2) + (loop - 1) * 0.02)) for u in [i / 30 for i in range(31)]]
            c.add(tube(pts, [0.005] * 31, sides=6), c.mat('#d8b0a8', 'wet'), 'guts')
        return
    if c.phase != 'post':
        return
    if kw.get('taut'):
        def go(c):
            a, b = c.sites['waist_lower'][0], c.sites['waist_upper'][0]
            mid = a.lerp(b, 0.5) - Z * 0.03
            for k in range(3):
                o = Vector((0, 0.01 * (k - 1), 0.006 * k))
                c.add(tube([a + o, a.lerp(mid, 0.5) + o + Z * 0.01 * math.sin(k), mid + o, mid.lerp(b, 0.5) + o, b + o], [0.008] * 5, sides=8), m, 'guts')
        late(c, go)
        return
    def drag(c):  # noqa: E306
        p = c.anchor(kw.get('from', 'hips'))[0]
        lo = min(v.co.z for _t, me in c.meshes for v in me.vertices)
        L = kw.get('length', 0.6)
        pts = [p]
        for i in range(1, 14):
            u = i / 13
            pts.append(Vector((0.03 * math.sin(u * 9), p.y + 0.05 + L * u, max(lo + 0.008, p.z - 0.3 * u * 3))))
        c.add(tube(pts, [0.011] * 14, sides=8), m, 'guts', subd=1)
    late(c, drag)


# ============================================================================ overgrowth

@part('overgrowth')
def mould(c, at='body', colour='#7a8a6a', kind=None):
    """Mould: furred patches spreading over the skin; fur: white fuzz coating the fingers.
    Serves: grey_green_mould_skin, blue_mould_spreading_onto_skin, fingers_furred_white."""
    m = c.mat(colour, 'cloth')
    if kind == 'fur':
        for s in 'lr':
            for pts, radii, nf in c.fingers.get(s, []):
                for q in pts[:nf + 1]:
                    for k in range(5):
                        d = Vector((c.rng.uniform(-1, 1), c.rng.uniform(-1, 1), c.rng.uniform(-1, 1))).normalized()
                        c.add(cone(q + d * radii[0], q + d * (radii[0] + 0.004), 0.0015, sides=3), m, 'mould')
        return
    pts = surf(c, 50 if at == 'body' else 20, pred=None if at == 'body' else near([p for p, _n in spots(c, at)], 0.1))
    paint(c, near([p for p, _n in pts], 0.03), c.mat(colour, 'flesh'))
    for p, n in pts:
        M = frame(n)
        for k in range(6):
            q = p + M @ Vector((c.rng.uniform(-0.012, 0.012), 0, c.rng.uniform(-0.012, 0.012)))
            c.add(blob(q, (0.004, 0.0035, 0.004), rot=M, u=6, v=4), m, 'mould')


@part('overgrowth')
def roots(c, at='ribs', count=3, walk=0):
    """Tree roots grown through the body (between the ribs, out of the mouth, out of an eye
    socket); walk: thick roots spread from the trunk's base as legs.
    Serves: tree_roots_through_ribs, root_out_of_mouth, root_through_eye_socket, roots_as_walking_legs."""
    m = c.mat('#8a7050', 'matte')
    if walk:
        for k in range(int(count)):
            a = TAU * k / count + 0.4
            d = Vector((math.cos(a), math.sin(a), 0))
            p0 = Vector((0, 0, 0.18)) + d * 0.1
            pts = [p0, p0 + d * 0.15 - Z * 0.05, p0 + d * 0.3 - Z * 0.16, p0 + d * 0.42 - Z * 0.18]
            for q in pts:
                q.z = max(q.z, 0.015)
            c.add(tube(pts, [0.07, 0.055, 0.035, 0.012], sides=10), c.mat('skin'), 'root', subd=1)
        c.sites['roots'] = [(Vector((0, 0, 0.1)), Z)]
        return
    pts = spots(c, at)
    out = []
    for k in range(int(count)):
        p, n = pts[k % len(pts)]
        p = p + Vector((0, 0, -0.03 * (k // len(pts))))
        d = (n + Vector((c.rng.uniform(-0.4, 0.4), 0, c.rng.uniform(-0.5, 0.2)))).normalized()
        L = c.rng.uniform(0.12, 0.25)
        path = [p - n * 0.03]
        for i in range(1, 8):
            u = i / 7
            path.append(path[-1] + d * L / 7 + Vector((0.01 * math.sin(i * 2 + k), 0, -0.012 * u)))
        c.add(tube(path, [0.011 * (1 - 0.8 * j / 7) + 0.001 for j in range(8)], sides=8), m, 'root', subd=1)
        for j in (3, 5):
            b0 = path[j]
            c.add(tube([b0, b0 + d.cross(Z).normalized() * 0.03 - Z * 0.02], [0.004, 0.001], sides=5), m, 'root')
        out += [(path[j], d) for j in (2, 4, 6)]
    c.sites['roots'] = out


@extends('overgrowth')
def _overgrowth(c, orig, kind='kelp', at='head', density='high', colour='accent'):
    """bark: plates of grey-brown bark grown over patches of skin; weed: pond weed wound round
    and trailing from the legs."""
    if kind == 'kelp' and at == 'head':
        return orig(c, kind=kind, at=at, density=density, colour=colour)
    n = {'low': 14, 'medium': 24, 'high': 40}.get(density, 20)
    if kind == 'bark':
        m = c.mat('#4a4234', 'matte', rough=0.95)
        for p, nn in surf(c, n):
            M = frame(nn)
            for k in range(4):
                q = p + M @ Vector((c.rng.uniform(-0.02, 0.02), 0.001, 0.012 * (k - 1.5)))
                c.add(box(q, (0.014, 0.004, 0.006), rot=M @ Euler((0, c.rng.uniform(-0.3, 0.3), 0)).to_matrix()), m, 'bark', )
        return
    m = c.mat('#3a5a2a', 'plant')
    for s in 'lr':
        limb = f'{s}_leg'
        if limb not in c.limbs:
            continue
        for k in range(n // 2):
            t = c.rng.uniform(0.2, 0.95)
            a0 = c.rng.uniform(0, TAU)
            pts = [c.on_limb(limb, t - 0.08 * u, a0 + 1.6 * u, off=0.004)[0] - Z * 0.04 * u * u for u in [j / 6 for j in range(7)]]
            c.add(flatten(tube(pts, [0.003, 0.004, 0.005, 0.004, 0.004, 0.003, 0.002], sides=6), pts, lambda i: Vector((0, -1, 0)), 0.3), m, 'weed')


@extends('crust')
def _crust(c, orig, kind='barnacle', at='shins', colour='#9a8a5a'):
    """scab (dark crusted lumps), porridge (grey lumps caked on the apron), sawdust (red-brown
    clotted granules in the bucket)."""
    if kind == 'barnacle' and at == 'shins':
        return orig(c, kind=kind, at=at, colour=colour)
    col = {'scab': '#3a0e0a', 'porridge': '#a8a49a', 'sawdust': '#7a3a1a'}.get(kind, colour)
    if colour == 'fluid':
        col = 'fluid'
    m = c.mat(col, 'matte') if col != 'fluid' else c.mat('fluid', 'matte')
    if at in ('apron', 'face', 'bucket'):
        pts = c.sites.get(at, None) if at != 'face' else None
        if at == 'face':
            hc, (a, b, h) = c.sites['head']
            pts = surf(c, 26, tags={'head'}, pred=lambda q: q.y < hc.y - b * 0.4)
        if not pts:
            pts = spots(c, at)
        if isinstance(pts, tuple):
            pts = [pts]
    else:
        base_pts = spots(c, at)
        pts = [(p + Vector((c.rng.uniform(-0.015, 0.015), 0, c.rng.uniform(-0.015, 0.015))), n) for p, n in base_pts for _ in range(6)]
    r = 0.004 if kind in ('scab', 'sawdust') else 0.01
    for p, n in pts:
        for k in range(3 if kind != 'scab' else 1):
            q = p + Vector((c.rng.uniform(-0.01, 0.01), 0, c.rng.uniform(-0.01, 0.01)))
            c.add(lump(c.rng, q + n * 0.001, (r * c.rng.uniform(0.7, 1.4), r * 0.5, r), rot=frame(n), amp=0.4, u=8, v=6), m, 'crust')


# ============================================================================ stains

def _hex(c, colour):
    return colour


@extends('stain')
def _stain(c, orig, kind='scum', at='washboard', colour='#8f8f86'):
    """droppings, sweat, blood, ink, seep, coal, soot, grease, blood_streak, rust, pus: blotches
    painted into the cloth or skin of the target plus the matter itself (runs, crusts, streaks)."""
    if kind == 'scum' and at in c.sites:
        return orig(c, kind=kind, at=at, colour=colour)
    col = colour if colour not in ('fluid',) else c.pal['fluid']
    col = col if kind not in ('sweat', 'grease') else {'sweat': '#a89a50', 'grease': '#7a6a3a'}[kind]
    seed = c.id + len(c.mats)
    flesh_m = c.mat(col, 'flesh')
    cloth_m = c.mat(col, 'cloth')
    tag_targets = {'bonnet': {'hat'}, 'hat': {'hat'}, 'apron': {'apron'}, 'loincloth': {'loincloth'}, 'robe': {'robe', 'robe_top', 'robe2'},
                   'parka': {'coat'}, 'bandage': {'bandage'}, 'handkerchief': {'hanky'}, 'collar': {'cuirass', 'coat', 'shirt'},
                   'waist': set(WEAR_TAGS)}
    if kind == 'soot' and at == 'body':
        paint(c, lambda q: True, flesh_m)
        paint(c, blotchy(14, -0.2, seed), cloth_m, tags=WEAR_TAGS)
        return
    if at in tag_targets:
        tags = tag_targets[at]
        z = c.anchor('waist')[0].z
        pred = blotchy(18, 0.0 if kind != 'blood' else -0.1, seed)
        if at == 'waist':
            pred = lambda q, p0=pred: abs(q.z - z) < 0.08 and p0(q)  # noqa: E731
        if at == 'collar':
            nz = c.anchor('neck')[0].z
            pred = lambda q, p0=pred: q.z > nz - 0.08 and p0(q)  # noqa: E731
        n_ = paint(c, pred, cloth_m, tags=tags, skin_only=False)
        if kind in ('blood', 'pus', 'seep'):
            wet = c.mat(col, 'wet')
            for p, nn in surf(c, 8, tags=tags):
                c.add(tube([p + nn * 0.003, p + nn * 0.004 - Z * c.rng.uniform(0.02, 0.06)], [0.004, 0.002], sides=5), wet, 'fluid')
        del n_
        return
    pts = spots(c, at)
    if kind == 'droppings':
        m = c.mat(col, 'matte')
        for p, n in pts:
            for k in range(7):
                q = p + Vector((c.rng.uniform(-0.03, 0.03), c.rng.uniform(-0.02, 0.02), 0.004))
                c.add(tube([q, q + Vector((0, -0.006, -0.03 - 0.02 * c.rng.random()))], [0.005, 0.002], sides=5), m, 'stain')
        return
    if kind == 'blood_streak':
        wet = c.mat(col, 'wet', rough=0.5)
        for p, n in pts:
            path = [p + n * 0.002 + Vector((0, 0.002 * j, -0.02 * j)) for j in range(8)]
            c.add(tube(path, [0.003] * 7 + [0.0015], sides=5), wet, 'stain')
        return
    if at == 'body':
        pts = surf(c, 30)
        r = 0.04
    else:
        r = {'fingers': 0.03, 'wounds': 0.05}.get(at, 0.04)
    paint(c, near([p for p, _n in pts], r), flesh_m)
    paint(c, near([p for p, _n in pts], r), cloth_m, tags=WEAR_TAGS, skin_only=False)
    if kind in ('blood', 'rust', 'coal', 'ink'):
        m = c.mat(col, 'wet' if kind == 'blood' else 'matte')
        for p, n in pts[:10]:
            c.add(blob(p + n * 0.002, (0.006, 0.0015, 0.008), rot=frame(n)), m, 'stain')


@part('stain', phases=('build',))
def coat_fluid(c, kind='tar', colour=None, gloss=0, to=None, opacity=1.0):
    """The whole body coated: glossy tar from head to foot; wet clay caked to the waist; a body
    of congealed gravy, semi-clear, fat globules in it.
    Serves: whole_body_tar_coated, clay_caked_to_waist, body_of_congealed_gravy."""
    col = colour or c.pal['body']
    if kind == 'tar':
        m = c.mat(col, 'wet', rough=0.12, coat=1.0)
        paint(c, lambda q: True, m, tags=SKIN_TAGS | WEAR_TAGS, skin_only=False)
        for p, n in surf(c, 30, outer=True):
            c.add(lump(c.rng, p + n * 0.002, (0.012, 0.004, 0.016), rot=frame(n), amp=0.4), m, 'tar')
        return
    if kind == 'clay':
        z = c.anchor('waist')[0].z
        m = c.mat(col, 'matte', rough=0.8)
        paint(c, lambda q: q.z < z + 0.02 * noise.noise(q * 20), m, tags=SKIN_TAGS | WEAR_TAGS, skin_only=False)
        for p, n in surf(c, 40, outer=True, pred=lambda q: q.z < z):
            c.add(lump(c.rng, p + n * 0.002, (0.016, 0.006, 0.014), rot=frame(n), amp=0.45), m, 'clay')
        return
    m = c.mat(col, 'glass', alpha=opacity, rough=0.15, coat=0.6)
    c.p['gravy'] = 1
    paint(c, lambda q: True, m, tags=SKIN_TAGS | WEAR_TAGS, skin_only=False)
    fat = c.mat('#d8c890', 'wet')
    for p, n in surf(c, 40, outer=True):
        c.add(blob(p - n * 0.01, (0.008,) * 3), fat, 'fat')


@part('stain')
def crackle(c, at='body', kind='crust', under=None):
    """A network of cracks through a crust, each crack showing what is under it: meat-pink under
    tar, ember-red under char (glowing), baked meat under fired glaze, dry splits in feet and lips.
    Serves: tar_cracks_showing_pink_meat, skin_cracking_in_plates, crust_cracks_glowing_red_meat,
    skin_glazed_and_crackled, cracks_showing_baked_meat, bare_cracked_feet, lips_cracked_and_bleeding."""
    tree = bvh(c, SKIN_TAGS | WEAR_TAGS)
    col = under or {'plate': '#8a8a80', 'craquelure': '#2a1a10', 'dry': '#6a1a1a'}.get(kind, '#c86a70')
    if kind == 'glow':
        m = c.mat(col, 'wet', emit=gb.srgb_to_linear(tuple(int(col[i:i + 2], 16) / 255 for i in (1, 3, 5))), strength=14.0)
    else:
        m = c.mat(col, 'raw')
    if at == 'body':
        starts = surf(c, {'crust': 40, 'plate': 50, 'glow': 70, 'craquelure': 60, 'deep': 30}.get(kind, 40), outer=True)
        L, r = 0.07, 0.0028 if kind != 'craquelure' else 0.0012
    else:
        base_pts = spots(c, at)
        starts = [(p + Vector((c.rng.uniform(-0.02, 0.02), c.rng.uniform(-0.01, 0.01), c.rng.uniform(-0.01, 0.01))), n) for p, n in base_pts for _ in range(6)]
        L, r = 0.025, 0.0015
    for p, n in starts:
        t = n.cross(Vector((c.rng.uniform(-1, 1), c.rng.uniform(-1, 1), c.rng.uniform(-1, 1)))).normalized()
        path = path_on(c, tree, p, t, L, steps=5, off=0.0005, wobble=0.8)
        c.add(tube([q for q, _n in path], [r * (1.2 if kind == 'deep' else 1.0)] * len(path), sides=4), m, 'crack')
    if kind == 'glow':
        for p, n in starts[::10]:
            c.lights.append((p + n * 0.03, gb.srgb_to_linear((1.0, 0.25, 0.05)), 0.6))


@part('stain')
def flush(c, at='face', colour='#6a2a5a', kind=None, count=8):
    """Blood pooled or bruised under the skin: the face plum-purple, black swollen feet, purple
    hands, blue lips, bruise rings round the neck, dark spots all over.
    Serves: purple_swollen_face, neck_bruised_green_black, bare_feet_swollen_black,
    purple_pooled_blood_hands, blue_lips, lips_and_fingers_blue, dark_spots_under_skin,
    swollen_purple_toes_bursting_boots."""
    m = c.mat(colour, 'flesh')
    if at == 'body':
        pts = surf(c, count)
        paint(c, near([p for p, _n in pts], 0.025), m)
        return
    if at == 'face':
        hc, (a, b, h) = c.sites['head']
        paint(c, lambda q: q.y < hc.y - b * 0.1 and abs(q.z - hc.z) < h * 1.0, m, tags={'head', 'face'})
        return
    if at == 'lips':
        mo = c.anchor('mouth')[0]
        paint(c, near([mo], 0.016), m, tags={'head', 'mouth'}, skin_only=False)
        c.add(tube([mo + Vector((0.02 * math.sin(t), -0.003, 0.006 * math.cos(t))) for t in [TAU * k / 14 for k in range(15)]],
                   [0.0035] * 15, sides=6, cap_start=False, cap_end=False), m, 'mouth')
        return
    if at == 'neck':
        paint(c, lambda q: abs(q.z - c.anchor('neck')[0].z) < 0.03, m, tags={'neck'})
        return
    tags = {'hands': {'l_hand', 'r_hand'}, 'fingers': {'l_hand', 'r_hand'}, 'feet': {'l_foot', 'r_foot'},
            'toes': {'l_foot', 'r_foot', 'toes'}}.get(at, SKIN_TAGS)
    if at == 'fingers':
        tips = [p for p, _n in spots(c, 'fingers')]
        paint(c, near(tips, 0.03), m, tags=tags)
    else:
        paint(c, lambda q: True, m, tags=tags)


@part('stain', phases=('build',))
def frost(c, at='body', colour='#e8f0f4', kind=None):
    """Frost: white crystal needles furring a surface (eyelashes, a hat, a hand, a beard, arrow
    shafts, the shoulders thick with hoar); on the whole body, frost-burned white skin as well.
    Serves: frost_crusted_eyelashes, fur_hat_frozen_stiff, skin_frost_burned_white, axe_frozen_to_hand,
    beard_frozen_solid_to_belt, frost_fur_on_shoulders, arrow_wounds_frosted_over."""
    m = c.mat(colour, 'glass', alpha=0.75, rough=0.3)
    tags = {'hat': {'hat'}, 'beard': {'beard'}, 'arrows': {'arrow'}}.get(at)
    if at == 'body':
        paint(c, blotchy(10, -0.1, c.id), c.mat(colour, 'flesh', cond='frozen'))
        pts = surf(c, 90, outer=True)
    elif tags:
        pts = surf(c, 40, tags=tags)
    else:
        base_pts = spots(c, at)
        n_ = 50 if kind == 'hoar' else 14
        pts = [(p + Vector((c.rng.uniform(-0.03, 0.03), c.rng.uniform(-0.02, 0.02), c.rng.uniform(-0.01, 0.02))), n) for p, n in base_pts
               for _ in range(n_ // max(len(base_pts), 1))]
    L = 0.012 if kind == 'hoar' else 0.006
    for p, n in pts:
        d = (n + Vector((c.rng.uniform(-0.5, 0.5), c.rng.uniform(-0.5, 0.5), c.rng.uniform(0, 0.8)))).normalized()
        c.add(cone(p, p + d * L * c.rng.uniform(0.6, 1.4), 0.0018, sides=3), m, 'frost')


@part('stain', phases=('build',))
def limb_tint(c, count=3, colours='varied'):
    """Limbs from different dead: each of three limbs a different skin tone, seams where they meet.
    Serves: mismatched_skin_tone_limbs."""
    tones = ['#8a6a4a', '#d8c0a8', '#6a7a5a']
    for tag, col in zip(('l_arm', 'r_leg', 'r_arm'), tones[:int(count)]):
        m = c.mat(col, 'flesh')
        paint(c, lambda q: True, m, tags={tag, tag.replace('arm', 'hand').replace('leg', 'foot')})


@part('stain')
def mark(c, at='forehead', kind=None, sigil=None, text=None, colour=None):
    """A mark on the skin: a branded cross (raised, raw), an ash cross smudged on the brow, a
    number inked on the forehead, Lichtenberg fern scars branching over the body, ochre
    handprints on the face.
    Serves: witch_brand_weeping_on_forehead, ash_cross_on_brow, number_seven_inked_on_forehead,
    lichtenberg_fern_scars, ochre_handprints_on_face."""
    p, n = spots(c, at)[0] if at != 'body' else (None, None)
    if kind == 'fern_scar':
        m = c.mat(colour or '#a03060', 'raw')
        tree = bvh(c)
        for start, nn in surf(c, 8, pred=lambda q: q.z > 0.5 * c.p['height']):
            stack = [(start, nn.cross(Z).normalized() if abs(nn.z) < 0.9 else X, 0.06, 0)]
            while stack:
                q0, t, L, depth = stack.pop()
                path = path_on(c, tree, q0, t, L, steps=4, off=0.0005, wobble=0.3)
                c.add(tube([q for q, _n in path], [0.0016 * (1 - 0.2 * depth)] * len(path), sides=4), m, 'scar')
                if depth < 3:
                    end, en = path[-1]
                    for sg in (1, -1):
                        t2 = (t + en.cross(t) * sg * 0.8).normalized()
                        stack.append((end, t2, L * 0.6, depth + 1))
        return
    if kind == 'handprint':
        m = c.mat(colour, 'matte')
        hc, (a, b, h) = c.sites['head']
        for sg in (1, -1):
            q = hc + Vector((sg * a * 0.55, -b * 0.92, -h * 0.15))
            c.add(blob(q, (0.014, 0.003, 0.016)), m, 'mark')
            for k in range(4):
                c.add(blob(q + Vector((sg * (0.006 * k - 0.01), -0.002, 0.02 + 0.002 * k)), (0.0035, 0.0025, 0.008)), m, 'mark')
        return
    if text is not None:
        txt = str(int(text)) if isinstance(text, float) else str(text)
        text_mesh(c, txt, p, n, 0.03, c.mat(colour or '#101030', 'matte'), depth=0.0008, tag='mark')
        return
    m = c.mat('raw', hex='#5a0a08') if kind == 'brand' else c.mat(colour or '#3a3a3a', 'matte')
    M = frame(n)
    w = 0.004 if kind == 'brand' else 0.003
    for a, b in (((0, 0.014), (0, -0.016)), ((-0.011, 0.004), (0.011, 0.004))):
        c.add(tube([p + M @ Vector((a[0], 0.0015, a[1])), p + M @ Vector((b[0], 0.0015, b[1]))], [w, w], sides=6), m, 'mark')
    if kind == 'brand':
        for k in range(10):
            a = TAU * k / 10
            c.add(blob(p + M @ Vector((0.018 * math.cos(a), 0.0005, 0.02 * math.sin(a))), (0.004, 0.0015, 0.004), rot=M), c.mat('#7a2a1a', 'flesh'), 'mark')


@part('stain')
def sheen(c, kind='wet', at='body'):
    """A shine on the whole body: running with sweat, glistening wet muscle, or fired glaze (the
    skin turned to glossy ceramic).
    Serves: skin_slick_pouring_sweat, skin_glazed_and_crackled, muscle_fibres_glistening."""
    if kind == 'glaze':
        m = c.mat(c.skin_hex, 'metal', metal=0.0, rough=0.06, coat=1.0)
        paint(c, lambda q: True, m)
        return
    m = c.mat('fluid', 'wet')
    for p, n in surf(c, 140):
        c.add(blob(p + n * 0.0012, (0.0025, 0.0012, 0.0032), rot=frame(n), u=6, v=4), m, 'sheen')


@extends('translucent_skin', phases=('shape', 'build'))
def _translucent(c, orig, at='belly'):
    """at=body: skin gone thin as paper over the whole trunk, the ribs and spine dark through it."""
    if at == 'belly':
        return base(orig, c, dict(at=at))
    if c.phase == 'shape':
        return
    clear = c.mat('skin_clear', alpha=0.6, glow=0.0)
    H = c.p['height']
    paint(c, lambda q: q.y < 0 and 0.48 * H < q.z < 0.8 * H, clear, tags={'torso'})
    bone = c.mat('bone')
    for k in range(10):
        z = (0.75 - 0.025 * k) * H
        for sg in (1, -1):
            arc = [c.outer(z - 0.012 * d * d, sg * d, -0.012)[0] for d in (0.1, 0.45, 0.8, 1.15, 1.5)]
            c.add(tube(arc, [0.004] * 5, sides=6), bone, 'bone')


@extends('skin_texture', phases=('shape', 'build'))
def _skin_texture(c, orig, kind='wrinkle', colour='body', **kw):
    """leather (tanned bog skin, tight and creased), muscle (red striated, no skin), sponge (the
    lung's grey honeycomb), gravy skin (a wrinkled film on a gravy body)."""
    if kind == 'wrinkle' and not kw:
        return base(orig, c, dict(kind=kind, colour=colour))
    if c.phase == 'shape':
        if kind == 'leather':
            c.cond = 'tight'
            c.p['skin_style'].add('wrinkle')
        return
    if kind == 'muscle':
        paint(c, lambda q: True, c.mat(colour, 'raw'))
    elif kind == 'sponge':
        m = c.mat(colour, 'matte', bump=0.9, scale=120.0)
        for tag, me in c.meshes:
            if tag == kw.get('target', 'lung'):
                me.polygons.foreach_set('material_index', [m] * len(me.polygons))
    elif kind == 'gravy_skin':
        m = c.mat('#4a2810', 'wet', rough=0.4)
        for p, n in surf(c, 60, tags=SKIN_TAGS | WEAR_TAGS, outer=True):
            t = n.cross(Z).normalized() if abs(n.z) < 0.9 else X
            c.add(tube([p - t * 0.012 + n * 0.002, p + n * 0.004, p + t * 0.012 + n * 0.002], [0.0025, 0.004, 0.0025], sides=5), m, 'skin_film')


# ============================================================================ cloth damage

def _holes(c, pts, r, tags, wall):
    cut = bmesh.new()
    for p, n in pts:
        for k in range(3):
            o = Vector((c.rng.uniform(-r, r), 0, c.rng.uniform(-r, r))) * 0.4
            blob_into(cut, p + o, (r * c.rng.uniform(0.6, 0.9), 0.05, r * c.rng.uniform(0.6, 0.9)), rot=frame(n), u=10, v=6)
    c.cut(cut, tags, wall=wall)


@part('cloth_damage')
def breach(c, target='coffin', at='face'):
    """Broken out through the worn coffin: a splintered hole in the lid where the face pushes
    through, the feet out of the bottom.
    Serves: face_through_broken_lid, legs_through_coffin_bottom."""
    if 'coffin' not in c.sites:
        return
    wood = c.mat('#6a4a2a', 'matte')
    if at == 'face':
        p, n = c.anchor('face')
        _holes(c, [(p + n * 0.05, n)], 0.06, ('coffin',), c.mat('#3a2410', 'matte'))
        ring_pts = [(p + n * 0.05 + frame(n) @ Vector((0.065 * math.cos(a), 0, 0.075 * math.sin(a))), a) for a in [TAU * k / 12 for k in range(12)]]
    else:
        lo = c.sites['coffin'][0]
        ring_pts = [(Vector((0.08 * math.cos(a), 0.05 * math.sin(a), 0.04)), a) for a in [TAU * k / 12 for k in range(12)]]
        del lo
    for q, a in ring_pts:
        d = Vector((math.cos(a), 0, math.sin(a)))
        c.add(cone(q, q + d * 0.03 + Vector((0, -0.02, 0)), 0.006, sides=4), wood, 'splinter')


@part('cloth_damage', phases=('build',))
def cloth_burn(c, at='rags', to=None):
    """Cloth burned away: charred holes rimmed with black crust and the last red embers; at the
    hem of a shawl, through a nightdress to the ribs, all over rags.
    Serves: shawl_singed_at_hem, nightdress_burned_to_ribs, burned_rag_clothes."""
    char = c.mat('#0e0a08', 'matte')
    ember = c.mat('#ff4a10', 'wet', emit=gb.srgb_to_linear((1.0, 0.3, 0.05)), strength=16.0)
    if at == 'torso' and to == 'ribs':
        H = c.p['height']
        pts = [c.outer(z * H, d, 0.012) for z, d in ((0.66, 0.5), (0.62, 0.3), (0.7, 0.2))]
        _holes(c, pts, 0.05, ('gown', 'bodice', 'shirt'), char)
    else:
        pts = spots(c, at)
        if at == 'rags':
            pts = pts[:6]
    for p, n in pts:
        M = frame(n)
        for k in range(10):
            a = TAU * k / 10
            q = p + M @ Vector((0.03 * math.cos(a), 0.002, 0.03 * math.sin(a)))
            c.add(lump(c.rng, q, (0.007, 0.004, 0.006), rot=M, amp=0.5, u=8, v=6), char if k % 4 else ember, 'char')


@part('cloth_damage', phases=('build',))
def cloth_shred(c, at='torso', strips=10):
    """Cloth torn into ribbons: slots cut up the shirt and strips hanging loose; a gown's train
    chewed to tatters.
    Serves: shirt_torn_to_ribbons, gown_train_shredded_by_rats."""
    m = c.mat('cloth')
    H = c.p['height']
    if at == 'train':
        p = c.sites.get('train', (Vector((0, 0.4, 0)), Z))[0]
        _holes(c, [(p + Vector((c.rng.uniform(-0.12, 0.12), c.rng.uniform(-0.15, 0.15), 0.01)), Z) for _ in range(int(strips))], 0.03, ('gown',), m)
        return
    cut = bmesh.new()
    for k in range(int(strips) // 2):
        d = -2.6 + 5.2 * k / max(strips // 2 - 1, 1)
        p, n = c.outer(0.6 * H, d, 0.0)
        blob_into(cut, p, (0.008, 0.05, 0.09), rot=frame(n))
    c.cut(cut, ('shirt', 'coat', 'smock'), wall=m)
    for k in range(int(strips)):
        d = c.rng.uniform(-math.pi, math.pi)
        p0, n = c.outer(0.48 * H, d, 0.012)
        pts = [p0, p0 - Z * 0.05 + n * 0.006, p0 - Z * 0.1 + n * 0.004]
        c.add(flatten(tube(pts, [0.01, 0.008, 0.004], sides=6), pts, lambda i, n=n: n, 0.25), m, 'rag')


@part('cloth_damage')
def patches(c, count=5):
    """Patches sewn on a worn coat, each a different cloth, coarse stitches round them.
    Serves: patched_tailcoat."""
    H = c.p['height']
    thread = c.mat('#c8c0a8', 'matte')
    for k in range(int(count)):
        p, n = c.outer(c.rng.uniform(0.3, 0.75) * H, c.rng.uniform(-2.5, 2.5), 0.018)
        M = frame(n) @ Euler((0, c.rng.uniform(-0.4, 0.4), 0)).to_matrix()
        col = ['#4a3a2a', '#3a4a5a', '#5a2a2a', '#4a4a3a', '#2a3a2a'][k % 5]
        c.add(box(p, (0.03, 0.002, 0.026), rot=M), c.mat(col, 'cloth'), 'patch')
        for j in range(10):
            a = TAU * j / 10
            q = p + M @ Vector((0.032 * math.cos(a), 0.003, 0.028 * math.sin(a)))
            c.add(cyl(q - M @ Vector((0.003, 0, 0)), q + M @ Vector((0.003, 0, 0)), 0.0012, sides=3), thread, 'patch')


@extends('cloth_rot_hole')
def _cloth_rot_hole(c, orig, at='hood_l', size=0.1, target=None, count=1):
    """target=bandage: rotted gaps in the wrappings, dried brown flesh showing in each."""
    if at == 'hood_l' and not target:
        return orig(c, at=at, size=size, target=target, count=count)
    pts = surf(c, count, tags={'bandage', 'torso', 'l_arm', 'r_arm'})
    dried = c.mat('#5a3a1a', 'flesh', cond='tight')
    for p, n in pts:
        M = frame(n)
        c.add(lump(c.rng, p + n * 0.004, (0.025, 0.006, 0.03), rot=M, amp=0.3), dried, 'gap')
        for k in range(8):
            a = TAU * k / 8
            q = p + M @ Vector((0.028 * math.cos(a), 0.008, 0.032 * math.sin(a)))
            c.add(tube([q, q + M @ Vector((0.006 * math.cos(a), 0.004, 0.006 * math.sin(a) - 0.012))], [0.003, 0.001], sides=4), c.mat('#a89060', 'cloth'), 'gap')


@extends('cloth_tear')
def _cloth_tear(c, orig, at='l_knee', length=None):
    """Tears anywhere else: a long split down the back of a coat, a torn shoulder."""
    if at in ('l_knee', 'r_knee'):
        return orig(c, at=at, length=length)
    p, n = c.anchor(at)
    cl = c.mat('cloth')
    cut = bmesh.new()
    L = length or 0.08
    for k in range(6):
        blob_into(cut, p + Vector((0, 0, L * (0.5 - k / 5))), (0.018, 0.05, L * 0.2), rot=frame(n))
    c.cut(cut, tuple(WEAR_TAGS), wall=cl)
    for k in range(10):
        q = p + Vector((c.rng.choice((-1, 1)) * 0.02, 0, L * (0.5 - k / 9)))
        c.add(tube([q, q + n * 0.006 - Z * 0.012], [0.0015, 0.0007], sides=4), cl, 'cloth')


@extends('packed_fill')
def _packed_fill(c, orig, at='veil_trail', kind='silt', **kw):
    """soil (mouth, eye sockets, a skull wound), bread crammed in the cheeks, glowing slag in boots,
    packed snow in a crushed side, yellow fluid filling a glass jar."""
    if kind == 'silt' and at in c.sites:
        return orig(c, at=at, kind=kind)
    if kind == 'fluid':
        if 'jar' in c.sites:
            ctr, r, hgt = c.sites['jar']
            c.add(gb.lathe([(0, r * 0.94), (hgt * 0.78, r * 0.94)], 24, lambda i, z, rr, th: (ctr.x + rr * math.cos(th), ctr.y + rr * math.sin(th), ctr.z + z),
                           top=(ctr.x, ctr.y, ctr.z + hgt * 0.78), bottom=(ctr.x, ctr.y, ctr.z)),
                  c.mat(kw.get('colour', 'fluid'), 'glass', alpha=0.38, rough=0.05), 'jar_fluid')
        return
    col = {'soil': '#2e2216', 'bread': '#8a6030', 'slag': '#ff7a20', 'snow': '#e8eef4'}[kind]
    if kind == 'slag':
        m = c.mat(col, 'wet', emit=gb.srgb_to_linear((1.0, 0.45, 0.1)), strength=18.0)
    else:
        m = c.mat(col, 'matte')
    pts = spots(c, 'eyes' if at == 'eyes' else at)
    if at == 'head_wound':
        pts = c.sites.get('head_wound', spots(c, 'scalp'))
        if isinstance(pts, tuple):
            pts = [pts]
    r = {'mouth': 0.016, 'eyes': 0.011, 'head_wound': 0.02, 'boots': 0.026, 'side_r': 0.05}.get(at, 0.02)
    for p, n in pts:
        for k in range(9 if at != 'side_r' else 26):
            q = p + n * r * 0.3 + Vector((c.rng.uniform(-r, r), c.rng.uniform(-r, r) * 0.4, c.rng.uniform(-r, r))) * (2.4 if at == 'side_r' else 1.0)
            c.add(lump(c.rng, q, (r * 0.45, r * 0.4, r * 0.45), amp=0.4, u=8, v=6), m, 'fill')
        if kind == 'slag':
            c.lights.append((p + Z * 0.04, gb.srgb_to_linear((1.0, 0.45, 0.1)), 1.5))


# ============================================================================ prosthetic: things put into and onto the body

@extends('hanging_object')
def _hanging_object(c, orig, kind='cork_float', at='l_ear'):
    """tin_cup: a dented tin cup on a string round the neck."""
    if kind == 'cork_float':
        return orig(c, kind=kind, at=at)
    nk = c.anchor('neck')[0]
    cup = c.anchor('chest')[0] + Vector((0, -0.03, 0.0))
    tin = c.mat('accent', 'metal')
    c.add(tube([nk + Vector((0.04, 0.0, 0)), cup + Vector((0.01, 0, 0.03)), cup + Vector((-0.01, 0, 0.03)), nk + Vector((-0.04, 0, 0))],
               [0.0012] * 4, sides=4), c.mat('#c8c0a0', 'matte'), 'string')
    c.add_mesh(solidify(gb.finish(gb.lathe([(0, 0.022), (0.04, 0.026)], 18, lambda i, z, r, th: (cup.x + r * math.cos(th), cup.y + r * math.sin(th), cup.z - 0.02 + z),
                                           bottom=(cup.x, cup.y, cup.z - 0.02)), role=tin, subd=0), 0.002), 'cup')


@extends('hook')
def _hook(c, orig, at='lower_lip', size=0.05):
    """at=back: a big iron cadaver hook sunk in his own back, the eye standing out with a chain."""
    if at == 'lower_lip':
        return orig(c, at=at, size=size)
    p, n = c.anchor(at)
    iron = c.mat('accent', 'metal')
    k = size / 0.05
    pts = [p - n * 0.02, p + n * 0.01 + Z * 0.01 * k, p + n * 0.03 * k + Z * 0.03 * k, p + n * 0.035 * k + Z * 0.08 * k]
    c.add(tube(pts, [0.003, 0.006, 0.006, 0.006], sides=8), iron, 'hook')
    c.add(torus(pts[-1] + Z * 0.012, X, 0.012, 0.004, segs=12, sides=6), iron, 'hook')
    for j in range(8):
        a = TAU * j / 8
        c.add(lump(c.rng, p + frame(n) @ Vector((0.012 * math.cos(a), 0.0, 0.012 * math.sin(a))), (0.005, 0.004, 0.005), amp=0.4), c.mat('raw', hex='#5a0a0a'), 'wound')


IMPALE = {}


def impale(kind):
    def deco(fn):
        IMPALE[kind] = fn
        return fn
    return deco


@extends('impaled')
def _impaled(c, orig, kind='washboard', at='chest', count=1):
    """spade (the blade cleaving the skull), ice axe through the thigh, ice shards through the
    body, a mammoth tusk through the torso, tiny swords all over a giant."""
    if kind == 'washboard' and at == 'chest':
        return orig(c, kind=kind, at=at)
    IMPALE[kind](c, at, int(count))


def _entry(c, p, n, r, raw=None):
    raw = raw or c.mat('raw', hex='#6a1010')
    M = frame(n)
    for j in range(8):
        a = TAU * j / 8
        c.add(lump(c.rng, p + M @ Vector((r * math.cos(a), 0.0, r * math.sin(a))), (r * 0.4, r * 0.3, r * 0.4), amp=0.4, u=8, v=6), raw, 'wound')


@impale('spade')
def _imp_spade(c, at, count):
    hc, (a, b, h) = c.sites['head']
    iron, wood = c.mat('#5a5a58', 'metal'), c.mat('#6a4a2a', 'matte')
    edge = hc + Vector((0.01, -0.01, h * 0.55))
    c.add(box(edge + Vector((0.03, 0.0, 0.07)), (0.012, 0.055, 0.05), rot=(0, -0.45, 0)), iron, 'spade')
    c.add(cyl(edge + Vector((0.06, 0, 0.12)), edge + Vector((0.32, 0, 0.42)), 0.012), wood, 'spade')
    c.add(cyl(edge + Vector((0.3, -0.04, 0.42)), edge + Vector((0.34, 0.04, 0.42)), 0.01), wood, 'spade')
    c.add(blob(edge, (0.01, 0.05, 0.012)), c.mat('void'), 'wound')
    c.sites['head_wound'] = (edge + Vector((0, 0, 0.004)), Z)
    _entry(c, edge, Z, 0.03)


@impale('ice_axe')
def _imp_axe(c, at, count):
    p, n = c.anchor(at)
    steel, wood = c.mat('#7a8088', 'metal'), c.mat('#5a3a20', 'matte')
    c.add(cyl(p + n * 0.02 + X * 0.15, p - X * 0.2 + Z * 0.08, 0.009), wood, 'axe')
    c.add(cone(p + X * 0.05, p - n * 0.07 + X * 0.02, 0.01, sides=6), steel, 'axe')
    c.add(box(p + n * 0.02 + X * 0.15 + Z * 0.0, (0.008, 0.03, 0.008)), steel, 'axe')
    _entry(c, p, n, 0.014)
    c.sites['l_thigh'] = (p, n)


@impale('ice_shard')
def _imp_shards(c, at, count):
    ice = c.mat('#c8e4f4', 'glass', alpha=0.5, rough=0.05)
    for p, n in surf(c, count, pred=lambda q: q.z > 0.35 * c.p['height'], tags={'torso', 'l_arm', 'r_arm', 'l_leg', 'r_leg'}):
        d = (n + Vector((c.rng.uniform(-0.3, 0.3), c.rng.uniform(-0.3, 0.3), c.rng.uniform(0, 0.4)))).normalized()
        L = c.rng.uniform(0.1, 0.2)
        c.add(cone(p - d * 0.06, p + d * L, 0.016, sides=5), ice, 'shard')
        _entry(c, p, n, 0.014, c.mat('raw', hex='#7a1830'))


@impale('tusk')
def _imp_tusk(c, at, count):
    ivory = c.mat('bone')
    p, n = c.anchor('chest')
    back = c.anchor('back')[0]
    pts = [back + Vector((0.05, 0.25, -0.08)), back + Vector((0.02, 0.05, -0.03)), p + Vector((0, -0.03, 0.0)), p + Vector((-0.05, -0.25, 0.1)),
           p + Vector((-0.04, -0.35, 0.2))]
    c.add(tube(pts, [0.05, 0.045, 0.04, 0.03, 0.006], sides=12), ivory, 'tusk', subd=1)
    _entry(c, p + n * 0.01, n, 0.045)
    _entry(c, back, -n, 0.05)


@impale('tiny_sword')
def _imp_swords(c, at, count):
    steel, hilt = c.mat('#9aa0a8', 'metal'), c.mat('#6a4a20', 'matte')
    for p, n in surf(c, count, outer=True, pred=lambda q: q.z > 0.15):
        d = (-n + Vector((c.rng.uniform(-0.3, 0.3), c.rng.uniform(-0.3, 0.3), c.rng.uniform(-0.3, 0.3)))).normalized()
        out = p - d * 0.03
        c.add(cyl(p + d * 0.01, out, 0.0016, sides=4), steel, 'sword')
        side = d.cross(Z).normalized() if abs(d.z) < 0.9 else X
        c.add(cyl(out - side * 0.006, out + side * 0.006, 0.0014, sides=4), hilt, 'sword')
        c.add(cyl(out, out - d * 0.012, 0.0016, sides=4), hilt, 'sword')
        c.add(blob(p, (0.003,) * 3, u=6, v=4), c.mat('fluid', 'wet'), 'wound')


@extends('rope')
def _rope(c, orig, kind='line', length=0.5, end='snapped', **kw):
    """coil (over a shoulder, at the waist), wire (twisted through the jaw; copper wires trailing
    from the temples), rope up from the neck to above the head (frayed or tied off), spun from
    the hands up into the hair."""
    src = kw.get('from')
    if kind == 'line':
        return orig(c, kind=kind, length=length, end=end, **kw)
    hemp = c.mat('#a08a5a', 'cloth')
    if kind == 'coil':
        at = kw.get('at', 'l_shoulder')
        if at == 'waist':
            p = c.anchor('l_side')[0] + Vector((0.02, 0, -0.04))
            for k in range(6):
                c.add(torus(p + Vector((0.004 * k, 0, -0.008 * k)), X, 0.06, 0.006, segs=22, sides=6), hemp, 'coil')
        else:
            sh = c.anchor(at)[0]
            for k in range(5):
                loop = [sh + Vector((0.004 * k, 0.0, 0.01)) + Matrix.Rotation(math.radians(30), 3, 'Y') @ Vector((0.0, 0.09 * math.sin(t), -0.12 + 0.12 * math.cos(t)))
                        for t in [TAU * j / 24 for j in range(25)]]
                c.add(tube(loop, [0.007] * 25, sides=6, cap_start=False, cap_end=False), hemp, 'coil')
        return
    if kind == 'wire':
        cu = c.mat('#b87333', 'metal') if kw.get('material') == 'copper' or src == 'temples' else c.mat('#b06030', 'metal')
        if src == 'temples':
            for p, n in spots(c, 'temples'):
                pts = [p]
                for i in range(1, 12):
                    u = i / 11
                    pts.append(p + n * 0.05 * u + Vector((0, 0.1 * u, -length * 0.8 * u)) + Vector((0.02 * math.sin(u * 9), 0, 0)))
                    pts[-1].z = max(pts[-1].z, 0.004)
                pts.append(pts[-1] + Vector((0.0, 0.15, 0)))
                c.add(tube(pts, [0.0018] * len(pts), sides=4), cu, 'wire')
            return
        hc, (a, b, h) = c.sites['head']
        for k in range(3):
            loop = [hc + Vector((a * 0.95 * math.cos(t), b * 0.9 * math.sin(t) - 0.005, -h * 0.55 + 0.006 * k + 0.004 * math.sin(4 * t)))
                    for t in [FRONT - 1.2 + 2.4 * j / 16 for j in range(17)]]
            c.add(tube(loop, [0.0015] * 17, sides=4), cu, 'wire')
        top = hc + Vector((0, -b * 0.2, h * 0.3))
        for sg in (1, -1):
            c.add(tube([hc + Vector((sg * a * 0.9, -b * 0.3, -h * 0.55)), hc + Vector((sg * a, -b * 0.1, 0)), top], [0.0015] * 3, sides=4), cu, 'wire')
        return
    if src == 'hands':  # spun from the hands up into the hair
        hands = [p for p, _n in spots(c, 'hands')]
        scalp = c.anchor('scalp')[0]
        for p in hands:
            mid = (p + scalp) / 2 + Vector((0, -0.08, 0))
            c.add(tube([p, mid, scalp + Vector((0, 0.02, -0.01))], [0.004, 0.005, 0.004], sides=6), c.mat('#c08040', 'cloth'), 'rope')
        return
    start = c.anchor(src or 'neck')[0]
    top = c.anchor(kw.get('to', 'above_head'))[0] + Vector((0, 0, 0.25))
    hc = c.sites['head'][0]
    knot = Vector((hc.x + 0.05, hc.y + 0.01, start.z))
    pts = [knot, knot + Vector((0.01, 0.01, 0.1)), (knot + top) / 2 + Vector((0.01, 0, 0)), top]
    c.add(tube(pts, [0.008] * 4, sides=8), hemp, 'rope', subd=1)
    if end == 'frayed':
        for k in range(7):
            a = TAU * k / 7
            c.add(tube([top, top + Vector((0.02 * math.cos(a), 0.02 * math.sin(a), 0.035))], [0.002, 0.0008], sides=4), hemp, 'rope')
    else:
        c.add(torus(top + Z * 0.02, X, 0.02, 0.006, segs=14, sides=6), hemp, 'rope')


@part('prosthetic', phases=('build',))
def noose(c, at='neck', material=None, kind=None, buckle=0, span=None, count=1):
    """A noose: thick hangman's knot under the left ear, the loop bitten into the neck; of lace
    (a twisted bridal veil), leather (a buckled belt, a garotte cord), braided hair; one noose
    shared by two necks; or nooses hanging from every branch of a tree.
    Serves: noose_still_on_neck, wedding_veil_twisted_into_noose, one_noose_shared_by_two_necks,
    belt_noose_buckle_at_throat, hair_braided_into_full_length_noose, leather_cord_around_throat,
    nooses_on_every_branch."""
    col = {'lace': '#e8e0c8', 'leather': '#3a2414', 'hair': '#c07040'}.get(material, '#a08a5a')
    m = c.mat(col, 'cloth' if material != 'leather' else 'matte')
    if at == 'branches':
        for k, (p, d) in enumerate(c.sites.get('branches', [])[:int(count)]):
            L = 0.25 + 0.1 * (k % 3)
            c.add(tube([p, p - Z * L], [0.006] * 2, sides=6), m, 'noose')
            c.add(torus(p - Z * (L + 0.06), X, 0.06, 0.006, segs=18, sides=6), m, 'noose')
            for j in range(4):
                c.add(torus(p - Z * (L - 0.012 * j), Z, 0.01, 0.0055, segs=10, sides=5), m, 'noose')
        return
    r = 0.005 if kind == 'garotte' else (0.009 if material is None else 0.007)
    loop = [c.on_limb('neck', 0.45 + 0.1 * math.cos(a), a, off=r * 0.2)[0] for a in [TAU * k / 28 for k in range(29)]]
    c.add(tube(loop, [r] * 29, sides=7, cap_start=False, cap_end=False), m, 'noose')
    knot = c.on_limb('neck', 0.62, 2.0, off=r * 1.5)[0]
    if buckle:
        c.add(torus(c.anchor('throat')[0] + Vector((0, -r, 0)), Vector((0, -1, 0)), 0.014, 0.003, segs=14, sides=5), c.mat('#8a8a80', 'metal'), 'noose')
        tongue = c.anchor('throat')[0]
        c.add(tube([tongue + Vector((0.01, -0.01, 0)), tongue + Vector((-0.02, -0.03, -0.05))], [0.006, 0.006], sides=6), m, 'noose')
        return
    if kind == 'garotte':
        c.add(cyl(knot, knot + Vector((0.02, 0.03, 0.0)), 0.004), c.mat('#5a3a20', 'matte'), 'noose')
        return
    for j in range(6):
        c.add(torus(knot + Vector((0, 0, 0.011 * (j - 2.5))), Z, r * 1.6, r * 0.9, segs=12, sides=6), m, 'noose')
    if span == 'twin':
        mid = knot + Vector((0, 0.085, 0.02))
        c.add(tube([knot, mid, Vector((-knot.x, 0.17 - knot.y, knot.z))], [r] * 3, sides=6), m, 'noose')
    if material == 'lace':
        for k in range(8):
            a = TAU * k / 8
            c.add(tube([knot, knot + Vector((0.03 * math.cos(a), 0.02 + 0.02 * math.sin(a), -0.08 - 0.02 * k))], [0.004, 0.002], sides=5), m, 'noose')


@part('prosthetic')
def chain(c, at='wrists', links=8, kind=None, count=6):
    """Iron chain of real links: manacles at the wrists with a chain between, across the chest,
    at the waist; keys: a ring of iron keys hanging from the waist chain.
    Serves: iron_chains_on_wrists, chain_across_chest, keys_on_waist_chain."""
    iron = c.mat('#4a4a48', 'metal', rough=0.6)
    H = c.p['height']

    def link_chain(pts, size=0.012):
        for i in range(len(pts) - 1):
            a, b = pts[i], pts[i + 1]
            d = (b - a)
            n = max(1, int(d.length / (size * 1.6)))
            for j in range(n):
                q = a + d * (j + 0.5) / n
                ax = d.normalized().cross(Z if j % 2 else X)
                ax = ax.normalized() if ax.length > 1e-3 else Y
                c.add(torus(q, ax, size * 0.75, size * 0.22, segs=10, sides=4, squash=1.5), iron, 'chain')
    if kind == 'keys':
        p = c.anchor('waist')[0] + Vector((0.06, -0.02, -0.03))
        c.add(torus(p, Vector((0, -1, 0)), 0.02, 0.003, segs=14, sides=5), iron, 'keys')
        for k in range(int(count)):
            a = -0.9 + 1.8 * k / max(count - 1, 1)
            top = p + Vector((0.02 * math.sin(a), 0, -0.02 * math.cos(a)))
            tip = top + Vector((0.01 * math.sin(a), -0.003, -0.07))
            c.add(cyl(top, tip, 0.0025, sides=5), iron, 'keys')
            c.add(box(tip + Vector((0.006, 0, 0.006)), (0.006, 0.0015, 0.004)), iron, 'keys')
        return
    if at == 'wrists':
        cuffs = []
        for s in 'lr':
            if f'{s}_fore' in c.limbs:
                p, tan, r = c.limb_frame(f'{s}_fore', 0.88)
                c.add(torus(p, tan, r + 0.007, 0.006, segs=16, sides=6), iron, 'chain')
                cuffs.append(p + Vector((0, -r - 0.01, 0)))
        if len(cuffs) == 2:
            mid = (cuffs[0] + cuffs[1]) / 2 - Z * 0.1
            link_chain([cuffs[0], mid, cuffs[1]])
            link_chain([mid, mid - Z * 0.12 + Y * 0.02])
        return
    z = (0.68 if at == 'chest' else 0.56) * H
    pts = [c.outer(z + (0.08 * H * u if at == 'chest' else 0), -math.pi + TAU * u, 0.016)[0] for u in [k / 24 for k in range(25)]]
    link_chain(pts, 0.014)


@part('prosthetic')
def arrows(c, count=3, at='chest', scale=1.0):
    """Arrows stuck in the body, fletched, at angles; at scale 0.2 a pincushion of hundreds of
    tiny siege arrows in a giant's back.
    Serves: arrow_wounds_frosted_over, hundreds_of_tiny_arrows_in_back."""
    wood, feather = c.mat('#7a5a30', 'matte'), c.mat('#d8d0c0', 'cloth')
    H = c.p['height']
    if at == 'back':
        pts = surf(c, count, tags={'torso', 'l_arm', 'r_arm', 'neck'}, pred=lambda q: q.y > 0.01 and q.z > 0.5 * H)
    else:
        pts = [c.outer(c.anchor(at)[0].z + c.rng.uniform(-0.06, 0.06), c.rng.uniform(-0.8, 0.8), 0) for _ in range(int(count))]
    L = 0.35 * scale
    for p, n in pts:
        d = (n + Vector((c.rng.uniform(-0.5, 0.5), c.rng.uniform(-0.3, 0.3), c.rng.uniform(-0.1, 0.5)))).normalized()
        tail = p + d * L
        c.add(cyl(p - d * 0.01 * scale, tail, 0.0035 * scale + 0.0008, sides=4), wood, 'arrow')
        side = d.cross(Z).normalized() if abs(d.z) < 0.9 else X
        for k in range(3):
            fv = Matrix.Rotation(TAU * k / 3, 3, d) @ side
            c.add(box(tail - d * 0.03 * scale + fv * 0.006 * scale, (0.0008 + 0.0005 * scale, 0.012 * scale + 0.002, 0.005 * scale + 0.001),
                      rot=frame(d, up=fv)), feather, 'arrow')
        if scale >= 0.5:
            _entry(c, p, n, 0.008)
        else:
            c.add(blob(p, (0.0025,) * 3, u=6, v=4), c.mat('fluid', 'wet'), 'wound')
    c.sites['arrows'] = pts


@part('prosthetic', phases=('build',))
def cage(c, at='body', bars=10, material='iron'):
    """An iron mortsafe cage round the body: hoops at shoulder, waist and knee, vertical bars
    pressed into the flesh. Leaves site 'cage_contacts' (where bars meet skin).
    Serves: iron_mortsafe_cage_round_body."""
    iron = c.mat('accent', 'metal', rough=0.7)
    H = c.p['height']
    hoops = [0.12 * H, 0.5 * H, 0.78 * H, 0.98 * H]
    R = max(c.outer(0.62 * H, d)[0].xy.length for d in (0, 1.5, 3.1)) + 0.012  # bars pressed to the flesh
    for z in hoops:
        c.add(torus(Vector((0, 0, z)), Z, R if z < 0.9 * H else R * 0.55, 0.008, segs=32, sides=6), iron, 'cage')
    contacts = []
    for k in range(int(bars)):
        t = TAU * k / bars
        pts = [Vector(((R if z < 0.9 * H else R * 0.55) * math.cos(t), (R if z < 0.9 * H else R * 0.55) * math.sin(t), z)) for z in [0.01] + hoops]
        c.add(tube(pts, [0.007] * len(pts), sides=6), iron, 'cage')
        contacts.append(c.outer(0.62 * H, t - FRONT, 0.0))
    c.sites['cage_contacts'] = contacts
    c.sites['cage'] = contacts


@part('prosthetic')
def electrode(c, at='temples', count=2):
    """Brass electrodes screwed into the temples: a threaded post, a wing nut, sparks of current.
    Serves: electrodes_screwed_into_temples."""
    brass = c.mat('#b08a40', 'metal')
    spark = c.mat('accent', 'wet', emit=gb.srgb_to_linear((0.5, 0.9, 1.0)), strength=30.0)
    for p, n in spots(c, at)[:int(count)]:
        c.add(cyl(p - n * 0.008, p + n * 0.025, 0.005), brass, 'electrode')
        c.add(box(p + n * 0.026, (0.014, 0.003, 0.004), rot=frame(n)), brass, 'electrode')
        for k in range(4):
            a = TAU * k / 4
            q = p + n * 0.03
            pts = [q, q + frame(n) @ Vector((0.01 * math.cos(a), 0.008, 0.01 * math.sin(a))), q + frame(n) @ Vector((0.016 * math.cos(a + 0.5), 0.02, 0.016 * math.sin(a + 0.5)))]
            c.add(tube(pts, [0.0012, 0.001, 0.0004], sides=4), spark, 'spark')
        c.lights.append((p + n * 0.04, gb.srgb_to_linear((0.4, 0.85, 1.0)), 1.2))


EMBED = {'splinters': ('#6a4a2a', 'matte'), 'clods': ('#3a2a1a', 'matte'), 'straw': ('#c8a050', 'matte'),
         'teeth': ('bone', None), 'bones': ('#d8c890', 'bone')}


@part('prosthetic')
def embedded_bits(c, kind='splinters', at='scalp', count=10):
    """Bits lodged in the body or bursting from it: coffin splinters in the hair, soil clods caught
    in roots, straw stuffed into wounds, teeth spilling from the pockets, meal bones floating in a
    gravy body.
    Serves: coffin_splinters_in_hair, soil_clods_in_roots, straw_stuffed_into_wounds,
    coat_pockets_full_of_teeth, meal_bones_floating_inside."""
    col, style = EMBED[kind]
    m = c.mat(col, style) if style else c.mat('bone')
    if kind == 'bones':
        pts = surf(c, count, tags=SKIN_TAGS | WEAR_TAGS)
        pts = [(p - n * 0.02, n) for p, n in pts]
    elif kind == 'straw' and at == 'wounds':
        pts = surf(c, count // 3, outer=True, pred=lambda q: q.z > 0.3)
    else:
        base_pts = spots(c, at)
        pts = [base_pts[k % len(base_pts)] for k in range(int(count))]
    for k, (p, n) in enumerate(pts):
        d = (n + Vector((c.rng.uniform(-0.7, 0.7), c.rng.uniform(-0.7, 0.7), c.rng.uniform(-0.4, 0.7)))).normalized()
        q = p + Vector((c.rng.uniform(-0.02, 0.02), c.rng.uniform(-0.01, 0.01), c.rng.uniform(-0.02, 0.02)))
        if kind == 'splinters':
            c.add(cone(q - d * 0.01, q + d * 0.04, 0.004, sides=4), m, 'bits')
        elif kind == 'clods':
            c.add(lump(c.rng, q, (0.012, 0.01, 0.01), amp=0.4), m, 'bits')
        elif kind == 'straw':
            for j in range(8):
                dj = (d + Vector((c.rng.uniform(-0.5, 0.5), c.rng.uniform(-0.5, 0.5), c.rng.uniform(-0.5, 0.5)))).normalized()
                c.add(cyl(q - dj * 0.01, q + dj * 0.07, 0.0015, sides=4), m, 'bits')
        elif kind == 'teeth':
            c.add(cone(q, q + d * 0.012, 0.004, sides=5), m, 'bits')
            if k % 3 == 0:
                c.add(cone(Vector((q.x + c.rng.uniform(-0.1, 0.1), q.y - 0.05, 0.004)), Vector((q.x, q.y - 0.05, 0.014)), 0.004, sides=5), m, 'bits')
        else:
            c.add(tube([q - d * 0.03, q + d * 0.03], [0.005, 0.005], sides=6), m, 'bits')
            for e in (q - d * 0.03, q + d * 0.03):
                c.add(blob(e, (0.008,) * 3), m, 'bits')


@part('prosthetic', phases=('shape', 'build'))
def nails(c, kind='broken', colour=None):
    """The fingernails: torn off (raw beds), broken and filthy, perfectly preserved and long, dirt
    packed under every one.
    Serves: dirty_broken_nails, fingernails_torn_off, fingernails_perfectly_preserved,
    dirt_under_every_nail."""
    if c.phase == 'shape':
        return
    if kind == 'torn':
        m = c.mat('raw', hex='#a01a20')
    else:
        m = c.mat(colour or ('#d8c8a0' if kind == 'preserved' else '#8a7a5a'), 'wet' if kind == 'preserved' else 'matte')
    dirt = c.mat('#1a120a', 'matte')
    for s in 'lr':
        for pts, radii, nf in c.fingers.get(s, []):
            tip = pts[nf]
            d = (pts[nf] - pts[nf - 1]).normalized()
            up = d.cross(X).normalized() if abs(d.x) < 0.9 else Z
            L = 0.012 if kind == 'preserved' else 0.006
            c.add(box(tip - d * 0.003 + up * radii[nf] * 0.8 + d * L * 0.4, (radii[nf] * 0.75, L, 0.0009), rot=frame(d, up=up)), m, 'nail')
            if kind in ('dirty', 'broken'):
                c.add(blob(tip + d * 0.002 + up * radii[nf] * 0.4, (radii[nf] * 0.6, 0.0015, 0.0015), rot=frame(d, up=up)), dirt, 'nail')


@part('prosthetic')
def padlock(c, at='chest'):
    """A heavy iron padlock hooked through the skin of the chest.
    Serves: padlock_on_chest."""
    p, n = c.anchor(at)
    iron = c.mat('#3a3a3a', 'metal')
    body = p + n * 0.035 - Z * 0.03
    c.add(box(body, (0.026, 0.012, 0.024), rot=frame(n)), iron, 'padlock')
    c.add(torus(body + Z * 0.03, X, 0.018, 0.004, segs=14, sides=6), iron, 'padlock')
    c.add(blob(body + n * 0.012, (0.004, 0.002, 0.007), rot=frame(n)), c.mat('void'), 'padlock')
    _entry(c, p + Z * 0.015, n, 0.008)


@part('prosthetic')
def pins(c, kind='nail', at='chest', count=4):
    """Things driven through skin: square iron nails, brass dissecting pins with round heads, a
    bone pin through a shawl.
    Serves: maggots_in_peg_sockets, nails_hammered_through_skin_into_pegs, shawl_pinned_with_bone,
    coffin_nails_through_shoulders, brass_pins_through_skin_flaps."""
    m = {'nail': c.mat('#3a3632', 'metal', rough=0.7), 'brass': c.mat('#c8a040', 'metal'), 'bone': c.mat('bone')}[kind]
    pts = spots(c, at)
    pts = [pts[k % len(pts)] for k in range(int(count))]
    for k, (p, n) in enumerate(pts):
        q = p + Vector((c.rng.uniform(-0.015, 0.015), 0, c.rng.uniform(-0.015, 0.015))) * (k >= len(spots(c, at)))
        L = {'nail': 0.035, 'brass': 0.025, 'bone': 0.06}[kind]
        d = (n + Vector((c.rng.uniform(-0.3, 0.3), 0, c.rng.uniform(-0.3, 0.3)))).normalized()
        c.add(cyl(q - d * L * 0.5, q + d * L * 0.4, 0.0018 if kind != 'bone' else 0.003, sides=4 if kind == 'nail' else 6), m, 'pin')
        head = q + d * L * 0.4
        if kind == 'brass':
            c.add(blob(head, (0.0035,) * 3, u=8, v=6), m, 'pin')
        elif kind == 'nail':
            c.add(box(head, (0.004, 0.004, 0.0012), rot=frame(d)), m, 'pin')
        else:
            c.add(blob(head, (0.006, 0.006, 0.006)), m, 'pin')


@part('prosthetic')
def sign(c, at='chest', text=None, material='wood', kind=None, count=1):
    """Words on the body: a placard on a cord (TRAITOR), a misspelled brass nameplate on the coffin
    (HERBET), paper tags on string (toe tag, organ labels).
    Serves: traitor_placard_on_chest, brass_nameplate_misspelled, organs_tagged_with_paper_labels,
    toe_tag_on_ankle."""
    if kind == 'tag':
        paper, ink, string = c.mat('#d8d0b0', 'matte'), c.mat('#1a1a2a', 'matte'), c.mat('#c8c0a0', 'matte')
        pts = spots(c, at)
        for k in range(int(count)):
            p, n = pts[k % len(pts)]
            q = p + n * 0.02 - Z * 0.03
            c.add(tube([p, q + Z * 0.012], [0.0008] * 2, sides=3), string, 'tag')
            c.add(box(q, (0.014, 0.0008, 0.009), rot=frame(n)), paper, 'tag')
            text_mesh(c, str(k + 7 if at == 'organs' else 7), q + n * 0.001, n, 0.01, ink, depth=0.0004, tag='tag')
        return
    if at == 'coffin' and 'coffin' in c.sites:
        p, n = c.sites['coffin_front']
        plate = c.mat('accent', 'metal')
        c.add(box(p, (0.07, 0.002, 0.02), rot=frame(n)), plate, 'sign')
        text_mesh(c, text or 'HERBET', p + n * 0.002, n, 0.022, c.mat('#2a1a08', 'matte'), depth=0.0008)
        return
    p, n = c.anchor(at)
    board = c.mat('#b8a070', 'matte')
    q = p + n * 0.03 - Z * 0.02
    c.add(box(q, (0.11, 0.006, 0.045), rot=frame(n)), board, 'sign')
    text_mesh(c, text or '', q + n * 0.006, n, 0.03, c.mat('#1a1008', 'matte'), depth=0.001)
    nk = c.anchor('neck')[0]
    for sg in (1, -1):
        c.add(tube([q + Vector((sg * 0.1, 0, 0.04)), nk + Vector((sg * 0.04, 0.0, 0.0))], [0.0015] * 2, sides=4), c.mat('#8a7a5a', 'matte'), 'sign')


@part('prosthetic')
def stitches(c, at='seams', colour='#0a0a0a', kind=None):
    """Coarse black stitches: across the seams where the limbs were sewn on, up the scalp between
    two hair colours, the Y of an embalmer's incision down the belly. Leaves site 'seams'.
    Serves: coarse_black_stitches_leaking, patched_scalp_two_hair_colours, belly_stitched_after_embalming."""
    m = c.mat(colour, 'matte')
    seam = c.mat('#4a2020', 'flesh')

    def stitch_line(pts, step=0.012):
        out = []
        for i in range(len(pts) - 1):
            (a, na), (b, nb) = pts[i], pts[i + 1]
            d = (b - a)
            if d.length < 1e-5:
                continue
            side = na.cross(d.normalized()).normalized()
            k = max(1, int(d.length / step))
            for j in range(k):
                q = a + d * (j + 0.5) / k
                c.add(cyl(q - side * 0.006 + na * 0.001, q + side * 0.006 + na * 0.001, 0.0011, sides=4), m, 'stitch')
            c.add(cyl(a, b, 0.0016, sides=4), seam, 'stitch')
            out.append((a, na))
        return out
    if at == 'scalp':
        stitch_line(c.sites.get('scalp_seam', [(c.anchor('scalp')[0], Z)]))
        return
    if kind == 'y_incision':
        H = c.p['height']
        tree = bvh(c)
        left = path_on(c, tree, c.outer(0.76 * H, 0.9)[0], Vector((-1, 0, -0.6)).normalized(), 0.1, steps=6)
        right = path_on(c, tree, c.outer(0.76 * H, -0.9)[0], Vector((1, 0, -0.6)).normalized(), 0.1, steps=6)
        down = path_on(c, tree, left[-1][0], Vector((0, 0, -1)), 0.2, steps=10)
        for line in (left, right, down):
            stitch_line(line)
        return
    seams = []
    for s in 'lr':
        for limb, t in ((f'{s}_arm', 0.02), (f'{s}_leg', 0.06)):
            if limb in c.limbs:
                loop = [c.on_limb(limb, t, a, off=0.001)[:2] for a in [TAU * k / 16 for k in range(17)]]
                seams += stitch_line(loop)
    if 'neck' in c.limbs:
        seams += stitch_line([c.on_limb('neck', 0.2, a, off=0.001)[:2] for a in [TAU * k / 16 for k in range(17)]])
    c.sites['seams'] = seams[::6]


# ============================================================================ extra parts

@part('extra_part', phases=('build',))
def carried_body(c, count=3, at='back', kind=None, frost=0):
    """Dead bodies carried: three corpses roped on the back; hanged corpses from the branches; a
    frozen companion's head on the sledge; a bucket full of cut-off limbs. Leaves site
    'carried_body'.
    Serves: three_corpses_tied_on_back, bucket_full_of_amputated_limbs,
    frozen_companions_head_on_sledge, three_hanged_corpses_on_branches."""
    grey = c.mat('#6a7a62', 'flesh', cond='decay')
    rag = c.mat('#4a4234', 'cloth')
    if kind == 'hanged':
        rope = c.mat('#a08a5a', 'cloth')
        for k, (p, d) in enumerate(c.sites.get('branches', [])[1:int(count) * 2:2]):
            L = 0.2 + 0.08 * k
            neck = p - Z * L
            c.add(tube([p, neck + Z * 0.04], [0.005] * 2, sides=6), rope, 'rope')
            corpse(c, neck - Z * 0.4 * 0.88, Z, Vector((d.x, d.y, 0)).normalized(), 0.42, grey, rag, limp=1.0)
        return
    if kind == 'head':
        p = c.sites.get('sledge', (Vector((0, 0.6, 0.1)), Z))[0]
        c.add(lump(c.rng, p + Z * 0.06, (0.06, 0.065, 0.075), amp=0.12), c.mat('#b8c8d8', 'flesh', cond='frozen'), 'head2', subd=1)
        for sg in (1, -1):
            c.add(blob(p + Vector((sg * 0.022, -0.055, 0.075)), (0.012, 0.006, 0.01)), c.mat('void'), 'head2')
        ice = c.mat('#d8ecf8', 'glass', alpha=0.6)
        for k in range(10):
            q = p + Vector((c.rng.uniform(-0.05, 0.05), c.rng.uniform(-0.05, 0.05), 0.1 + c.rng.uniform(0, 0.03)))
            c.add(cone(q, q + Vector((0, 0, 0.02)), 0.004, sides=4), ice, 'head2')
        return
    if kind == 'limbs':
        p = c.sites.get('bucket', (c.anchor('hips')[0], Z))[0]
        for k in range(int(count)):
            a = TAU * k / count
            d = Vector((0.3 * math.cos(a), 0.3 * math.sin(a), 1)).normalized()
            base_ = p + Vector((0.06 * math.cos(a), 0.06 * math.sin(a), 0.05))
            end = base_ + d * c.rng.uniform(0.15, 0.25)
            c.add(tube([base_, end], [0.026, 0.02], sides=8), c.mat(['#c8a890', '#8a6a4a', '#d8c0b0'][k % 3], 'flesh'), 'limbs', subd=1)
            if k % 2:
                hand_mesh(c, end, d, Vector((0, -1, 0)), 0.9, c.mat('skin'), 'limbs', curl=0.5)
            else:
                c.add(blob(end, (0.022, 0.022, 0.006), rot=frame(d)), c.mat('raw', hex='#8a1418'), 'limbs')
        return
    back, n = c.anchor('back')
    H = c.p['height']
    sites = []
    for k in range(int(count)):
        root = back + n * (0.1 + 0.11 * k) + Vector((0.08 * (k - 1), 0, -0.35 * H + 0.1 * k))
        info = corpse(c, root, Vector((0.1 * (k - 1), 0.25, 1)), n, 0.7, grey, rag, limp=0.6)
        sites.append((info['chest'], -n))
    c.sites['carried_body'] = sites


@part('extra_part')
def extra_limb(c, kind='arm', count=1, at=None, facing=None, hang=0, fuse=0, mismatched=0):
    """Limbs that are not his: the corpses' dead arms dangling down his back, a stranger's darker
    arm grown into his side, a foot sticking out of a sack, three stolen legs out of a bucket;
    with a twin the second body's legs are the four that face both ways.
    Serves: four_legs_two_facing_each_way, dangling_dead_arms_swinging, strangers_arm_fused_to_side,
    sack_over_shoulder_with_foot_out, stolen_limbs_used_as_legs."""
    if kind == 'leg' and facing == 'back' and c.p['twin']:
        return  # the twin copy adds the second pair, facing the other way
    tones = ['#8a6a4a', '#d8c0a8', '#6a7a62', '#b89070']
    if kind == 'foot':
        p = c.sites.get('sack', (c.anchor('l_shoulder')[0] + Vector((0, 0.1, 0.0)), Y))[0]
        skin = c.mat('#9a8a70', 'flesh')
        c.add(tube([p, p + Vector((0.04, 0.05, -0.1))], [0.022, 0.02], sides=8), skin, 'limb', subd=1)
        c.add(blob(p + Vector((0.045, 0.02, -0.12)), (0.024, 0.05, 0.02)), skin, 'limb', subd=1)
        return
    if kind == 'leg':
        p = c.sites.get('bucket', (c.anchor('hips')[0], Z))[0]
        for k in range(int(count)):
            a = TAU * k / count + 0.5
            d = Vector((math.cos(a), math.sin(a), 0))
            top = p + d * 0.09 + Z * 0.02
            knee = top + d * 0.12 - Z * 0.08
            foot = Vector((top.x + d.x * 0.2, top.y + d.y * 0.2, 0.03))
            m = c.mat(tones[k % 4], 'flesh')
            c.add(tube([top, knee, foot], [0.035, 0.028, 0.022], sides=10), m, 'limb', subd=1)
            c.add(blob(foot + Vector((0, -0.03, -0.012)), (0.024, 0.05, 0.02)), m, 'limb', subd=1)
        return
    if at == 'back' and hang:
        sites = c.sites.get('carried_body', [c.anchor('back')])
        for k in range(int(count)):
            p, n = sites[k % len(sites)]
            sh = p + Vector((0.08 * (1 if k % 2 else -1), 0.02, -0.02))
            el, wr = sh - Z * 0.17 + n * 0.02, sh - Z * 0.33 + n * 0.04 + X * 0.02 * (k - 1.5)
            m = c.mat(tones[(k + 2) % 4], 'flesh', cond='decay')
            c.add(tube([sh, el, wr], [0.025, 0.021, 0.017], sides=8), m, 'limb', subd=1)
            hand_mesh(c, wr, wr - el, n, 0.85, m, 'limb', curl=0.5)
        return
    p, n = c.anchor(at or 'l_side')
    m = c.mat(tones[0], 'flesh')
    sh = p + n * 0.01 + Z * 0.04
    el, wr = sh + n * 0.06 - Z * 0.16, sh + n * 0.05 - Z * 0.32 + Vector((0, -0.04, 0))
    c.add(tube([sh, el, wr], [0.03, 0.025, 0.019], sides=10), m, 'limb', subd=1)
    hand_mesh(c, wr, wr - el, n, 1.0, m, 'limb', curl=0.35)
    if fuse:
        for k in range(10):
            a = TAU * k / 10
            c.add(lump(c.rng, sh + frame(n) @ Vector((0.03 * math.cos(a), -0.008, 0.035 * math.sin(a))), (0.009, 0.007, 0.009), amp=0.4),
                  c.mat('raw', hex='#6a1a1a') if k % 3 == 0 else c.mat('skin'), 'fuse')


@part('extra_part')
def finger_legs(c, count=8):
    """Long fingers on a ball of hands used as spider legs, knuckles high, tips on the floor.
    Serves: fingers_used_as_legs."""
    core = c.sites.get('core', (Vector((0, 0, 0.3)), Z))[0]
    skin = c.mat('skin')
    for k in range(int(count)):
        a = TAU * k / count + 0.2
        d = Vector((math.cos(a), math.sin(a), 0))
        base_ = core + d * 0.1 - Z * 0.04
        knuckle = core + d * 0.24 + Z * 0.08
        tip = Vector((core.x + d.x * 0.36, core.y + d.y * 0.36, 0.008))
        pts = [base_, base_.lerp(knuckle, 0.5) + Z * 0.02, knuckle, knuckle.lerp(tip, 0.5) + Z * 0.01, tip]
        c.add(tube(pts, [0.016, 0.015, 0.014, 0.012, 0.009], sides=10), skin, 'finger_leg', subd=1)
        for j in (1, 2, 3):
            c.add(blob(pts[j], (0.016, 0.016, 0.015)), skin, 'finger_leg')
        c.add(box(tip + Z * 0.008 + d * 0.004, (0.008, 0.009, 0.0015), rot=frame(d)), c.mat('#c8b890', 'matte'), 'finger_leg')


@part('extra_part')
def hand_cluster(c, count=14):
    """A ball of severed hands fused at the wrists, pointing every way, every one a different
    person's. Leaves site 'ring_finger' on one of them.
    Serves: ball_of_severed_hands_fused_at_wrists."""
    core = c.sites.get('core', (Vector((0, 0, 0.3)), Z))[0]
    tones = ['#c8a890', '#8a6a4a', '#d8c0b0', '#a08060', '#e0c8b8', '#6a5040']
    phi = math.pi * (3 - math.sqrt(5))
    for k in range(int(count)):
        z = 1 - 2 * (k + 0.5) / count
        r = math.sqrt(1 - z * z)
        d = Vector((r * math.cos(phi * k), r * math.sin(phi * k), z * 0.8 + 0.2)).normalized()
        wrist = core + d * 0.09
        m = c.mat(tones[k % len(tones)], 'flesh')
        c.add(tube([core + d * 0.04, wrist], [0.024, 0.022], sides=8), m, 'hands')
        up = d.cross(Z).normalized() if abs(d.z) < 0.95 else X
        tips = hand_mesh(c, wrist, d, up, 1.35, m, 'hands', curl=c.rng.uniform(0.1, 0.5))
        if k == 3:
            c.sites['ring_finger'] = (wrist + d * 0.06 * 1.35, d)
        del tips


@part('extra_part', phases=('build',))
def limb_reattach(c, count=4, kind='rope'):
    """Limbs that came off, tied back on with rope: a raw gap at each shoulder and hip, the rope
    lashed round and round across it.
    Serves: four_limbs_tied_on_with_rope."""
    hemp, raw = c.mat('#b8a070', 'cloth'), c.mat('raw', hex='#8a1418')
    joints = []
    for s in 'lr':
        if f'{s}_arm' in c.limbs:
            joints.append((f'{s}_arm', 0.06))
        if f'{s}_leg' in c.limbs:
            joints.append((f'{s}_leg', 0.08))
    for limb, t in joints[:int(count)]:
        p, tan, r = c.limb_frame(limb, t)
        c.add(torus(p, tan, r * 1.02, 0.006, segs=18, sides=6), raw, 'wound')
        for k in range(5):
            q = p + tan * (k - 2) * 0.008
            c.add(torus(q, (tan + Vector((0.3 * (k % 2), 0, 0))).normalized(), r + 0.008, 0.004, segs=16, sides=5), hemp, 'rope')


@part('extra_part')
def organ_pipes(c, count=9, material='bone'):
    """A rank of organ pipes grown out of his back, bone, fanned from short to tall, each with a
    dark mouth cut in it.
    Serves: organ_pipes_of_bone_grown_from_back."""
    bone = c.mat('bone')
    back, n = c.anchor('back')
    for k in range(int(count)):
        x = (k - (count - 1) / 2) * 0.034
        h = 0.18 + 0.06 * (count / 2 - abs(k - (count - 1) / 2))
        base_ = back + Vector((x, 0.03, -0.08))
        top = base_ + Vector((x * 0.4, 0.04, h))
        c.add(gb.lathe([(0, 0.012), (0.03, 0.016), (h, 0.016)], 14, lambda i, z, r, th, b=base_, t=top, hh=h: tuple(
            b + (t - b) * (z / hh) + Vector((r * math.cos(th), r * math.sin(th), 0)))), bone, 'pipe')
        c.add(blob(base_ + (top - base_) * 0.25 + Vector((0, -0.016, 0)), (0.008, 0.004, 0.012)), c.mat('void'), 'pipe')
        c.add(blob(top, (0.013, 0.013, 0.004)), c.mat('void'), 'pipe')


@part('extra_part', phases=('shape', 'build'))
def peg_limb(c, count=3):
    """Wooden pegs for three limbs: both legs from the knee and the left arm from the elbow, iron
    ferrules, straps. Leaves site 'peg_joints'.
    Serves: three_wooden_peg_limbs."""
    if c.phase == 'shape':
        c.p['amputate'].update({'l_knee', 'r_knee', 'l_elbow'} if count >= 3 else {'l_knee', 'r_knee'})
        return
    oak, iron = c.mat('accent', 'matte'), c.mat('#3a3a38', 'metal')
    joints = []
    for s in 'lr':
        if f'{s}_leg' in c.limbs:
            knee = c.limbs[f'{s}_leg'][0][-1]
            foot = Vector((knee.x * 1.1, knee.y - 0.02, 0.0))
            c.add(tube([knee + Z * 0.02, knee.lerp(foot, 0.5), foot + Z * 0.02], [0.03, 0.02, 0.014], sides=10), oak, 'peg', subd=1)
            c.add(cyl(foot + Z * 0.02, foot, 0.016, sides=10), iron, 'peg')
            joints.append((knee, Vector((0, -1, 0))))
    if count >= 3 and 'l_upper' in c.limbs:
        el = c.limbs['l_upper'][0][-1]
        d = (el - c.limbs['l_upper'][0][-2]).normalized()
        tip = el + d * 0.14 + Vector((0, -0.04, 0))
        c.add(tube([el, tip], [0.022, 0.012], sides=10), oak, 'peg', subd=1)
        c.add(cyl(tip, tip + d * 0.015, 0.01, sides=8), iron, 'peg')
        joints.append((el, Vector((1, 0, 0))))
    c.sites['peg_joints'] = joints


@part('extra_part', phases=('shape',))
def twin(c, layout='back_to_back', offset=0.5):
    """Two bodies in one creature: back to back (the base copies every part onto the second);
    lower_half: the legs walk on their own, offset to the side (halve does the cut).
    Serves: two_bodies_back_to_back, lower_half_walking_separately."""
    if layout == 'back_to_back':
        c.p['twin'] = 1
    else:
        c.p['twin'] = 0
        c.p['half_offset'] = offset


@part('extra_part')
def wings(c, kind='lace', rot=0):
    """Wings of rotten lace on bone ribs, spread from the shoulder blades, full of holes.
    Serves: wings_of_rotten_lace."""
    back, n = c.anchor('back')
    bone, lacem = c.mat('bone'), c.mat('#d8ccb0', 'cloth')
    for sg in (1, -1):
        root = back + Vector((sg * 0.05, 0.02, 0.05))
        tips = [root + Vector((sg * (0.25 + 0.12 * k), 0.08, 0.25 - 0.18 * k)) for k in range(4)]
        for t in tips:
            c.add(tube([root, (root + t) / 2 + Vector((0, 0.03, 0.03)), t], [0.008, 0.005, 0.002], sides=6), bone, 'wing')
        rows = []
        for i in range(8):
            u = i / 7
            rows.append([root.lerp(t, u) + Vector((0, 0.03 * math.sin(math.pi * u), 0.03 * math.sin(math.pi * u))) for t in
                         [tips[0].lerp(tips[1], v) for v in (0, 0.5)] + [tips[1]] + [tips[1].lerp(tips[2], v) for v in (0.5,)] + [tips[2], tips[2].lerp(tips[3], 0.5), tips[3]]])
        c.add_mesh(lace(rows, 0.3 if rot else 0.1, c.rng, 0.002, lacem), 'wing')


# ============================================================================ props

def held_shaft(c, s, length, r, mat, tilt=0.15, below=0.5, tag='prop'):
    """A pole held in hand s: the fist round it, a share below the hand, the rest above.
    Returns (bottom, top, axis)."""
    p, f, n = grip(c, s)
    ax = (Z + Vector(((1 if s == 'l' else -1) * tilt, -tilt * 0.5, 0))).normalized()
    bot, top = p - ax * length * below, p + ax * length * (1 - below)
    if bot.z < 0.005:
        shift = 0.005 - bot.z
        bot.z += shift
        top.z += shift
    c.add(cyl(bot, top, r, sides=8), mat, tag)
    return bot, top, ax


@part('prop')
def blade(c, kind='axe', at='r_hand'):
    """Bladed things: a woodsman's axe frozen to the hand, a bone saw, a meat cleaver through the belt.
    Serves: axe_frozen_to_hand, meat_cleaver_in_belt, bone_saw_in_one_hand."""
    steel, wood = c.mat('#8a9098', 'metal'), c.mat('#5a3a20', 'matte')
    if at == 'belt':
        p, n = c.sites.get('belt', [c.anchor('waist')])[2]
        c.add(box(p + n * 0.02 - Z * 0.05, (0.035, 0.002, 0.045), rot=frame(n)), steel, 'blade')
        c.add(cyl(p + n * 0.02 + Z * 0.0, p + n * 0.02 + Z * 0.08, 0.008), wood, 'blade')
        return
    s = side_of(at)
    p, f, n = grip(c, s)
    if kind == 'axe':
        bot, top, ax = held_shaft(c, s, 0.5, 0.011, wood, below=0.2)
        side = ax.cross(Vector((0, -1, 0))).normalized()
        c.add(box(top - ax * 0.04 + side * 0.04, (0.04, 0.006, 0.035), rot=frame(Vector((0, -1, 0)), up=ax)), steel, 'blade')
        c.sites['axe'] = (top, ax)
    else:  # bone saw: an open frame, a toothed blade
        d = f
        c.add(cyl(p - d * 0.02, p + d * 0.05, 0.01), wood, 'blade')
        tip = p + d * 0.25
        c.add(box((p + tip) / 2 + d * 0.03 + Z * -0.02, (0.004, 0.11, 0.018), rot=frame(d)), steel, 'blade')
        c.add(tube([p + d * 0.05, p + d * 0.06 + Z * 0.05, tip + Z * 0.05, tip], [0.004] * 4, sides=5), steel, 'blade')


@part('prop')
def bouquet(c, kind='finger_bones'):
    """A wedding bouquet made of finger bones, tied with a ribbon, held in both hands.
    Serves: bouquet_of_finger_bones."""
    hands = [p for p, _n in spots(c, 'hands')]
    p = sum(hands, Vector()) / max(len(hands), 1) + Vector((0, -0.03, 0.02))
    bone = c.mat('bone')
    for k in range(18):
        d = Vector((c.rng.uniform(-0.6, 0.6), c.rng.uniform(-0.8, 0.2), 1)).normalized()
        base_ = p - Z * 0.04
        pts = [base_ + d * 0.03 * j for j in range(4)]
        c.add(tube(pts, [0.004, 0.0036, 0.0032, 0.0026], sides=6), bone, 'bouquet')
        for q in pts[1:]:
            c.add(blob(q, (0.0045,) * 3, u=8, v=6), bone, 'bouquet')
    c.add(torus(p - Z * 0.03, Z, 0.018, 0.004, segs=14, sides=5), c.mat('accent', 'cloth'), 'bouquet')


@part('prop')
def bow(c, kind='rib', at='r_hand'):
    """A fiddle bow made from a rib, strung with a tendon.
    Serves: bow_of_rib_bone."""
    p, f, n = grip(c, side_of(at))
    d = (f + Vector((0, 0, 0.4))).normalized()
    bone = c.mat('bone')
    tip = p + d * 0.3
    c.add(tube([p - d * 0.02, (p + tip) / 2 + n * 0.02, tip], [0.004, 0.0045, 0.003], sides=6), bone, 'bow')
    c.add(cyl(p, tip, 0.0012, sides=4), c.mat('#e8dcc8', 'wet'), 'bow')


@part('prop')
def brush(c, kind='sweep', at='r_shoulder'):
    """A chimney sweep's round brush on its rods, over the shoulder.
    Serves: sweeps_brush_on_shoulder."""
    sh = c.anchor(at)[0]
    wood, bristle = c.mat('#5a3a20', 'matte'), c.mat('#1a1814', 'matte')
    a, b = sh + Vector((0.0, 0.25, -0.15)), sh + Vector((0.0, -0.15, 0.12))
    c.add(cyl(a, b, 0.008), wood, 'brush')
    d = (b - a).normalized()
    for k in range(40):
        t = TAU * k / 40
        o = frame(d) @ Vector((math.cos(t), 0, math.sin(t)))
        c.add(cone(b + d * 0.02, b + d * 0.02 + o * 0.08, 0.003, sides=3), bristle, 'brush')


@part('prop')
def candle(c, at='hat', kind=None):
    """A lit candle: stuck to the miner's hat in its own wax, or a wick burning from the top of
    the skull itself.
    Serves: candle_on_hard_hat, wick_in_top_of_skull."""
    p, n = spots(c, at)[0]
    wax = c.mat('#e8dcb0', 'skin')
    if kind == 'wick':
        c.add(cyl(p, p + Z * 0.02, 0.0018, sides=5), c.mat('#0a0806', 'matte'), 'candle')
        flame(c, p + Z * 0.02, 0.05, 0.01)
        return
    c.add(cyl(p, p + Z * 0.06, 0.011, sides=12), wax, 'candle')
    c.add(blob(p, (0.018, 0.018, 0.006)), wax, 'candle')
    c.add(cyl(p + Z * 0.06, p + Z * 0.07, 0.0015, sides=4), c.mat('#0a0806', 'matte'), 'candle')
    flame(c, p + Z * 0.07, 0.04, 0.009)


@part('prop', phases=('post',))
def cart(c, kind='cart_board', wheels=4):
    """Under him or behind him: a low plank cart on four iron wheels for a man with no legs; a
    wooden sledge on the snow behind, the harness traces running to it. Leaves site 'sledge'.
    Serves: wheeled_cart_board, frozen_companions_head_on_sledge."""
    wood, iron = c.mat('#5a4028', 'matte'), c.mat('#3a3a38', 'metal')
    if kind == 'sledge':
        base_ = Vector((0, 0.62, 0.06))
        c.add(box(base_, (0.14, 0.2, 0.012)), wood, 'sledge')
        for sg in (1, -1):
            pts = [base_ + Vector((sg * 0.12, -0.24, 0.04)), base_ + Vector((sg * 0.12, -0.2, -0.05)), base_ + Vector((sg * 0.12, 0.22, -0.055))]
            c.add(tube(pts, [0.008] * 3, sides=6), iron, 'sledge')
        c.sites['sledge'] = (base_ + Z * 0.012, Z)
        return
    lo = min(v.co.z for _t, me in c.meshes for v in me.vertices)
    xs = [v.co.x for _t, me in c.meshes for v in me.vertices]
    ys = [v.co.y for _t, me in c.meshes for v in me.vertices]
    cx, cy = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2
    top = lo - 0.002
    c.add(box(Vector((cx, cy, top - 0.012)), (0.14, 0.2, 0.012)), wood, 'cart')
    for sx in (1, -1):
        for sy in (1, -1):
            w = Vector((cx + sx * 0.13, cy + sy * 0.15, top - 0.045))
            c.add(torus(w, X, 0.03, 0.008, segs=16, sides=6), iron, 'cart')
            c.add(cyl(w - X * 0.01, w + X * 0.01, 0.006, sides=6), iron, 'cart')


@part('prop', phases=('shape', 'build'))
def coffin(c, kind='shell', count=1, at='belly'):
    """A coffin: worn upright as a shell (the lid hinged open in front, his face through the
    broken top), or the broken ends of two coffins lodged in a grave mound's belly. Leaves sites
    'coffin' and 'coffin_front'.
    Serves: wearing_upright_coffin_as_shell, face_through_broken_lid, legs_through_coffin_bottom,
    brass_nameplate_misspelled, coffin_ends_lodged_in_belly."""
    if c.phase == 'shape':
        return
    wood = c.mat('#6a4a2a', 'matte')
    if kind == 'end':
        p, n = c.anchor(at)
        for k in range(int(count)):
            q = p + Vector((0.18 * (k - 0.5), 0, -0.05 * k))
            d = (n + Vector((0.3 * (k - 0.5), 0, 0.2))).normalized()
            c.add(box(q + d * 0.08, (0.11, 0.14, 0.06), rot=frame(d)), wood, 'coffin')
            c.add(box(q + d * 0.2, (0.1, 0.004, 0.055), rot=frame(d)), c.mat('#3a2614', 'matte'), 'coffin')
        return
    H = c.p['height']
    hc = c.sites['head'][0]
    top = hc.z + 0.12
    # a hexagonal coffin outline (wide at the shoulders), open in front
    prof = [(0.0, 0.16), (0.55 * H, 0.2), (0.78 * H, 0.24), (top, 0.15)]
    for (z0, w0), (z1, w1) in zip(prof, prof[1:]):
        for sg in (1, -1):
            c.add(box(Vector((sg * (w0 + w1) / 2, 0.02, (z0 + z1) / 2)), (0.01, 0.12, (z1 - z0) / 2 + 0.01),
                      rot=(0, -sg * math.atan2(w1 - w0, z1 - z0), 0)), wood, 'coffin')
    c.add(box(Vector((0, 0.15, top / 2)), (0.2, 0.01, top / 2)), wood, 'coffin')
    c.add(box(Vector((0, 0.02, top)), (0.15, 0.12, 0.01)), wood, 'coffin')
    lid = Vector((-0.35, -0.12, top / 2))
    c.add(box(lid, (0.01, 0.2, top / 2), rot=(0, 0, 0.6)), wood, 'coffin')
    c.sites['coffin'] = (Vector((0, 0.02, 0.05)), Z)
    c.sites['coffin_front'] = (Vector((lid.x + 0.06, lid.y - 0.06, top * 0.6)), Vector((0.5, -0.8, 0)).normalized())


@part('prop')
def doll(c, kind='rag', at='hands'):
    """A rag doll clutched in both hands, button eyes, smouldering. Leaves site 'doll'.
    Serves: clutching_smouldering_rag_doll."""
    hands = [p for p, _n in spots(c, at)]
    p = sum(hands, Vector()) / max(len(hands), 1) + Vector((0, -0.04, 0.02))
    rag = c.mat('#b8a888', 'cloth')
    c.add(lump(c.rng, p, (0.03, 0.022, 0.045), amp=0.2), rag, 'doll', subd=1)
    head = p + Z * 0.06
    c.add(blob(head, (0.026,) * 3), rag, 'doll', subd=1)
    for sg in (1, -1):
        c.add(blob(head + Vector((sg * 0.009, -0.024, 0.004)), (0.005, 0.002, 0.005)), c.mat('#0a0a0a', 'wet'), 'doll')
        c.add(tube([p + Vector((sg * 0.03, 0, 0.02)), p + Vector((sg * 0.05, -0.01, -0.02))], [0.009, 0.008], sides=6), rag, 'doll')
        c.add(tube([p + Vector((sg * 0.015, 0, -0.04)), p + Vector((sg * 0.02, -0.01, -0.08))], [0.01, 0.009], sides=6), rag, 'doll')
    c.add(blob(p + Vector((0.02, -0.02, -0.02)), (0.015, 0.004, 0.02)), c.mat('#1a0a06', 'matte'), 'doll')
    c.sites['doll'] = (head + Vector((0.01, 0, 0.02)), Z)


@part('prop')
def handkerchief(c, at='l_hand'):
    """A crumpled handkerchief in the hand, pressed to nothing now. Leaves site 'handkerchief'.
    Serves: bloodied_handkerchief."""
    p, n = c.anchor(at)
    m = c.mat('#e8e4d8', 'cloth')
    c.add(lump(c.rng, p + n * 0.01, (0.03, 0.02, 0.03), amp=0.4), m, 'hanky', subd=1)
    c.add(tube([p, p - Z * 0.04 + n * 0.01, p - Z * 0.07], [0.012, 0.01, 0.004], sides=6), m, 'hanky')


@part('prop')
def headstone(c, at='back'):
    """A granite headstone fused into the back, rounded top, an inscription worn to nothing, moss.
    Serves: headstone_fused_into_back."""
    p, n = c.anchor(at)
    stone = c.mat('accent', 'matte')
    ctr = p + n * 0.08 + Z * 0.1
    c.add(box(ctr, (0.2, 0.05, 0.22), rot=frame(n)), stone, 'headstone', subd=0)
    c.add(gb.lathe([(-0.05, 0.2), (0.05, 0.2)], 24, lambda i, z, r, th: tuple(ctr + Z * 0.22 + frame(n) @ Vector((r * math.cos(th), z, abs(r * math.sin(th)) * 0.5)))),
          stone, 'headstone')
    text_mesh(c, 'R I P', ctr + n * 0.052 + Z * 0.08, n, 0.06, c.mat('#2a2a28', 'matte'), depth=0.003)
    for k in range(10):
        q = ctr + frame(n) @ Vector((c.rng.uniform(-0.18, 0.18), 0.05, c.rng.uniform(-0.2, 0.25)))
        c.add(lump(c.rng, q, (0.02, 0.008, 0.015), amp=0.4), c.mat('#3a4a22', 'plant'), 'moss')
    c.sites['headstone'] = (p + n * 0.02, n)


@part('prop')
def jar(c, kind='specimen', at='head', count=1):
    """Glass: the whole head inside a specimen jar (thick glass, a corked base seated on the neck
    stump); a cork stopper; canopic jars with animal-head lids hung from a belt. Leaves 'jar',
    'jar_base'.
    Serves: head_inside_glass_jar, neck_stump_corked_into_jar_base, canopic_jars_hanging_from_belt,
    yellow_preserving_fluid_in_jar."""
    if kind == 'canopic':
        pts = c.sites.get('belt', [c.anchor('waist')])
        clay = c.mat('#b8a070', 'matte')
        for k in range(int(count)):
            p, n = pts[k % len(pts)]
            q = p + n * 0.04 - Z * 0.09
            c.add(gb.lathe([(0, 0.02), (0.03, 0.035), (0.07, 0.03), (0.08, 0.02)], 16, lambda i, z, r, th, q=q: (q.x + r * math.cos(th), q.y + r * math.sin(th), q.z + z),
                           bottom=(q.x, q.y, q.z)), clay, 'canopic', subd=1)
            c.add(lump(c.rng, q + Z * 0.1, (0.022, 0.026, 0.024), amp=0.25), c.mat('accent', 'metal'), 'canopic', subd=1)
            c.add(tube([p, q + Z * 0.09], [0.002] * 2, sides=4), c.mat('#4a3a2a', 'matte'), 'canopic')
        return
    if kind == 'cork':
        p = c.sites.get('jar_base', (c.anchor('neck')[0], Z))[0]
        c.add(cyl(p - Z * 0.02, p + Z * 0.012, 0.05, sides=20), c.mat('#9a7a4a', 'matte'), 'cork')
        return
    hc, (a, b, h) = c.sites['head']
    r, hgt = max(a, b) * 1.65, h * 3.0
    base_ = Vector((hc.x, hc.y, hc.z - h * 1.15))
    glass = c.mat('accent', 'glass', alpha=0.2, rough=0.02)
    shell = gb.lathe([(0, r), (hgt * 0.9, r), (hgt, r * 0.75)], 32, lambda i, z, rr, th: (base_.x + rr * math.cos(th), base_.y + rr * math.sin(th), base_.z + z))
    c.add_mesh(solidify(gb.finish(shell, role=glass, subd=1), 0.004), 'jar')
    c.add(cyl(base_ + Z * hgt, base_ + Z * (hgt + 0.02), r * 0.8, sides=24), c.mat('#4a4a46', 'metal'), 'jar')
    c.sites['jar'] = (base_, r, hgt)
    c.sites['jar_base'] = (base_, Vector((0, -1, 0)))


@part('prop')
def ladder(c, count=3, scale=0.2, at='legs'):
    """Tiny siege ladders left leaning against the giant's legs.
    Serves: tiny_ladders_left_on_legs."""
    wood = c.mat('#7a5a30', 'matte')
    s = scale * 2.5
    for k in range(int(count)):
        limb = ('l_leg', 'r_leg')[k % 2]
        if limb not in c.limbs:
            continue
        p, n, _ = c.on_limb(limb, 0.3 + 0.2 * k, (-0.6 + 0.6 * k))
        foot = Vector((p.x + n.x * 0.12 * s, p.y + n.y * 0.12 * s, 0.0))
        side = n.cross(Z).normalized()
        for sg in (1, -1):
            c.add(cyl(foot + side * sg * 0.02 * s, p + side * sg * 0.02 * s + n * 0.01, 0.003 * s + 0.001, sides=4), wood, 'ladder')
        for j in range(6):
            u = (j + 0.5) / 6
            q = foot.lerp(p + n * 0.01, u)
            c.add(cyl(q - side * 0.02 * s, q + side * 0.02 * s, 0.002 * s + 0.0008, sides=4), wood, 'ladder')


@part('prop')
def ladle(c, at='r_hand', size=0.3, kind=None):
    """A ladle in the fist (a giant serving ladle for a giant dinner lady), or a wooden spoon
    tucked in the hair.
    Serves: gravy_ladle_in_hand, giant_ladle_in_hand, wooden_spoon_tucked_in_hair."""
    if kind == 'spoon':
        p, n = c.anchor('scalp')
        wood = c.mat('#c8a870', 'matte')
        d = Vector((0.4, 0.3, 0.6)).normalized()
        c.add(cyl(p - d * 0.06, p + d * 0.1, 0.004), wood, 'spoon')
        c.add(blob(p + d * 0.12, (0.016, 0.006, 0.022), rot=frame(d.cross(X))), wood, 'spoon')
        return
    s = side_of(at)
    iron = c.mat('#5a5a56', 'metal')
    bot, top, ax = held_shaft(c, s, size, 0.006 + 0.004 * size, iron, below=0.85)
    c.add_mesh(solidify(gb.finish(blob(bot + Vector((0, -0.02, 0)), (0.05 * size + 0.015, 0.05 * size + 0.015, 0.03 * size + 0.01), u=16, v=10), role=iron, subd=1), 0.003), 'ladle')
    c.add(blob(bot + Vector((0, -0.02, 0.008)), (0.045 * size + 0.012, 0.045 * size + 0.012, 0.004)), c.mat('fluid', 'wet'), 'ladle')


@part('prop')
def lantern(c, at='l_hand', kind=None):
    """A lantern held out, amber glass, a real light inside; or a censer swung on chains, green
    smoke leaking. Leaves site 'censer'.
    Serves: lantern_in_hand, censer_swinging_green_smoke."""
    p, f, n = grip(c, side_of(at, 'l'))
    brass = c.mat('#8a6a2a', 'metal')
    body = p - Z * (0.12 if kind == 'censer' else 0.08)
    c.add(tube([p, body + Z * 0.05], [0.0015] * 2, sides=4), brass, 'lantern')
    if kind == 'censer':
        c.add(blob(body, (0.04, 0.04, 0.035)), brass, 'lantern', subd=1)
        for k in range(8):
            a = TAU * k / 8
            c.add(blob(body + Vector((0.04 * math.cos(a), 0.04 * math.sin(a), 0.005)), (0.006, 0.006, 0.004)), c.mat('void'), 'lantern')
        c.lights.append((body, gb.srgb_to_linear((0.4, 0.9, 0.3)), 2.0))
        c.sites['censer'] = (body + Z * 0.03, Z)
        return
    glow = c.mat('#ffb040', 'wet', emit=gb.srgb_to_linear((1.0, 0.6, 0.2)), strength=22.0)
    c.add(cyl(body - Z * 0.04, body + Z * 0.04, 0.03, sides=10), c.mat('#c09040', 'glass', alpha=0.5), 'lantern')
    c.add(blob(body, (0.012, 0.012, 0.02)), glow, 'lantern')
    for k in range(4):
        a = TAU * k / 4
        c.add(cyl(body + Vector((0.032 * math.cos(a), 0.032 * math.sin(a), -0.045)), body + Vector((0.032 * math.cos(a), 0.032 * math.sin(a), 0.045)), 0.003, sides=4), brass, 'lantern')
    c.add(cone(body + Z * 0.045, body + Z * 0.08, 0.034, sides=10), brass, 'lantern')
    c.lights.append((body, gb.srgb_to_linear((1.0, 0.6, 0.25)), 5.0))


@part('prop')
def rockets(c, count=4, at='belt'):
    """Firework rockets stuck in the belt, paper tubes with sticks and fuses.
    Serves: firework_rockets_in_belt."""
    pts = c.sites.get('belt', [c.anchor('waist')])
    for k in range(int(count)):
        p, n = pts[k % len(pts)]
        q = p + n * 0.02
        c.add(cyl(q - Z * 0.02, q + Z * 0.09, 0.012, sides=10), c.mat(['#a02020', '#2a4a8a', '#c0a020', '#2a6a2a'][k % 4], 'matte'), 'rocket')
        c.add(cone(q + Z * 0.09, q + Z * 0.12, 0.013, sides=10), c.mat('#d8d0b0', 'matte'), 'rocket')
        c.add(cyl(q - Z * 0.02 + n * 0.012, q - Z * 0.2 + n * 0.012, 0.0025, sides=4), c.mat('#6a4a2a', 'matte'), 'rocket')


@part('prop')
def sack(c, at='l_shoulder'):
    """A body-snatcher's sack slung over the shoulder, lumpy with what is in it. Leaves site 'sack'.
    Serves: sack_over_shoulder_with_foot_out."""
    sh = c.anchor(at)[0]
    m = c.mat('#8a7a5a', 'cloth')
    ctr = sh + Vector((0.02, 0.14, -0.06))
    c.add(lump(c.rng, ctr, (0.12, 0.1, 0.18), amp=0.25, u=20, v=14), m, 'sack', subd=1)
    c.add(tube([sh + Vector((0, -0.02, 0.0)), sh + Vector((0, 0.06, 0.03)), ctr + Vector((0, -0.02, 0.15))], [0.02, 0.025, 0.03], sides=8), m, 'sack')
    c.sites['sack'] = (ctr + Vector((0.05, 0.05, -0.15)), Vector((0.3, 0.5, -0.8)).normalized())


@part('prop')
def scourge(c, at='r_hand'):
    """A scourge: a short handle, knotted thongs hanging with iron barbs, wet.
    Serves: knotted_scourge_in_hand."""
    p, f, n = grip(c, side_of(at))
    wood, thong = c.mat('#4a3020', 'matte'), c.mat('fluid', 'wet')
    c.add(cyl(p - f * 0.02, p + f * 0.08, 0.008), wood, 'scourge')
    end = p + f * 0.08
    for k in range(6):
        a = TAU * k / 6
        pts = [end + Vector((0.01 * math.cos(a), 0.01 * math.sin(a), 0)) - Z * 0.06 * j + Vector((0.008 * j * math.cos(a), 0.008 * j * math.sin(a), 0)) for j in range(5)]
        c.add(tube(pts, [0.0025] * 5, sides=4), thong, 'scourge')
        for q in pts[1::2]:
            c.add(blob(q, (0.005,) * 3, u=6, v=4), c.mat('#3a3a38', 'metal'), 'scourge')


@part('prop')
def spade(c, at='r_hand', replace=0):
    """A grave digger's spade in the hand; replace: the hands themselves are iron spade blades
    on wooden shafts grown from the wrists.
    Serves: shovel_in_hand, hands_are_iron_spades."""
    iron, wood = c.mat('accent', 'metal') if replace else c.mat('#5a5a58', 'metal'), c.mat('#6a4a2a', 'matte')
    if replace:
        for s in 'lr':
            if f'{s}_wrist' not in c.anchors and f'{s}_hand' not in c.anchors:
                continue
            p, d = c.anchors.get(f'{s}_wrist', c.anchors[f'{s}_hand'])
            tip = p + d * 0.12
            c.add(cyl(p, tip, 0.018), wood, 'spade')
            c.add(box(tip + d * 0.08, (0.07, 0.008, 0.09), rot=frame(Vector((0, -1, 0)), up=d)), iron, 'spade')
        return
    bot, top, ax = held_shaft(c, side_of(at), 0.8, 0.011, wood, below=0.55, tilt=0.1)
    c.add(box(bot + Z * 0.05, (0.06, 0.006, 0.07)), iron, 'spade')
    c.add(cyl(top - X * 0.04, top + X * 0.04, 0.009), wood, 'spade')


@part('prop')
def staff(c, kind='crook', at='r_hand', material=None):
    """A staff: a shepherd's crook (smoking from the strike), a walking cane made of a femur,
    a spear of bone. Leaves site 'staff'.
    Serves: smoking_crook_in_hand, walking_cane_of_femur, bone_spear_in_hand."""
    s = side_of(at)
    if kind == 'femur':
        bone = c.mat('bone')
        bot, top, ax = held_shaft(c, s, 0.55, 0.012, bone, below=0.9, tilt=0.05)
        for e in (bot, top):
            c.add(lump(c.rng, e, (0.022, 0.02, 0.018), amp=0.15), bone, 'staff')
        c.sites['staff'] = (top, Z)
        return
    if kind == 'spear':
        bone, wood = c.mat('bone'), c.mat('#5a3a20', 'matte')
        bot, top, ax = held_shaft(c, s, 1.2, 0.01, wood, below=0.45, tilt=0.05)
        c.add(cone(top, top + ax * 0.16, 0.02, sides=6), bone, 'staff')
        for k in range(4):
            c.add(torus(top - ax * 0.01 * k, ax, 0.012, 0.003, segs=10, sides=4), c.mat('#4a3020', 'matte'), 'staff')
        return
    wood = c.mat('#3a2a1a', 'matte')
    bot, top, ax = held_shaft(c, s, 1.0, 0.01, wood, below=0.45, tilt=0.05)
    hook_ = [top, top + ax * 0.08 + X * 0.03, top + ax * 0.1 + X * 0.08, top + ax * 0.05 + X * 0.1]
    c.add(tube(hook_, [0.01] * 4, sides=8), wood, 'staff')
    c.sites['staff'] = (hook_[-1], Z)


@part('prop')
def stake(c, at='back'):
    """A burning stake lashed along the back, charred, taller than she is. Leaves 'stake_top'.
    Serves: burning_stake_lashed_to_back."""
    p, n = c.anchor(at)
    wood = c.mat('#1a120c', 'matte')
    bot = Vector((p.x, p.y + 0.06, 0.0))
    top = Vector((p.x, p.y + 0.06, c.p['height'] * 1.15))
    c.add(tube([bot, top], [0.035, 0.03], sides=10), wood, 'stake', subd=1)
    c.sites['stake_top'] = (top, Z)


@part('prop')
def tool(c, kind='clapper', at='r_hand', fused=0):
    """Tools in the hand: a leper's wooden clapper, a bone drill (brace and bit), a smith's
    hammer melted into the hand.
    Serves: leper_clapper_in_hand, bone_drill_in_hand, arm_melted_into_hammer."""
    p, f, n = grip(c, side_of(at))
    wood, iron = c.mat('#6a4a2a', 'matte'), c.mat('#4a4a48', 'metal')
    if kind == 'clapper':
        c.add(cyl(p - f * 0.02, p + f * 0.05, 0.007), wood, 'tool')
        for k in range(3):
            c.add(box(p + f * (0.1 + 0.004 * k) + n * 0.006 * (k - 1), (0.03, 0.003, 0.05), rot=frame(n, up=f)), wood, 'tool')
    elif kind == 'drill':
        c.add(tube([p, p + f * 0.06 + n * 0.04, p + f * 0.12, p + f * 0.18 - n * 0.04, p + f * 0.24], [0.004] * 5, sides=6), iron, 'tool')
        c.add(cone(p + f * 0.24, p + f * 0.3, 0.004, sides=6), iron, 'tool')
        c.add(blob(p + f * 0.24, (0.012,) * 3), wood, 'tool')
    else:
        c.add(cyl(p - f * 0.03, p + f * 0.15, 0.009), wood, 'tool')
        c.add(box(p + f * 0.17, (0.06, 0.022, 0.022), rot=frame(f)), iron, 'tool')
        if fused:
            for k in range(8):
                q = p + f * c.rng.uniform(-0.02, 0.05)
                c.add(lump(c.rng, q + Vector((c.rng.uniform(-0.02, 0.02), c.rng.uniform(-0.02, 0.02), 0)), (0.012, 0.01, 0.012), amp=0.4), c.mat('skin'), 'fuse')


@part('prop')
def trap(c, kind='cage', at='r_hand', count=1):
    """Traps: a wire rat-cage trap swinging from the hand; iron gin traps hung on the bandolier.
    Serves: cage_trap_in_hand, traps_hung_on_bandolier."""
    iron = c.mat('#4a4a46', 'metal')
    if kind == 'cage':
        p, f, n = grip(c, side_of(at))
        ctr = p - Z * 0.1
        c.add(cyl(p, ctr + Z * 0.04, 0.0015, sides=4), iron, 'trap')
        for k in range(10):
            x = -0.06 + 0.012 * k
            c.add(tube([ctr + Vector((x, -0.04, -0.04)), ctr + Vector((x, -0.04, 0.04)), ctr + Vector((x, 0.04, 0.04)), ctr + Vector((x, 0.04, -0.04))],
                       [0.0012] * 4, sides=3), iron, 'trap')
        c.add(box(ctr - Z * 0.04, (0.065, 0.045, 0.002)), c.mat('#5a4028', 'matte'), 'trap')
        return
    pts = c.sites.get('bandolier', [c.anchor('chest')])
    for k in range(int(count)):
        p, n = pts[k % len(pts)]
        q = p + n * 0.02 - Z * 0.05
        M = frame(n)
        for sg in (1, -1):
            jaw = [q + M @ Vector((0.045 * math.cos(t), 0.0, sg * 0.012 + sg * 0.03 * math.sin(t))) for t in [math.pi * j / 10 for j in range(11)]]
            c.add(tube(jaw, [0.003] * 11, sides=4), iron, 'trap')
            for j in range(1, 10, 2):
                c.add(cone(jaw[j], jaw[j] - M @ Vector((0, 0, sg * 0.01)), 0.002, sides=3), iron, 'trap')
        c.add(torus(q, M @ Vector((0, 0, 1)), 0.02, 0.003, segs=12, sides=4), iron, 'trap')


@part('prop')
def vessel(c, kind='bowl', at='hands'):
    """Vessels: an empty wooden bowl held out in both hands; a black iron stewpot on the hip; a
    galvanised surgeon's bucket he sits in. Leaves site 'bucket'.
    Serves: empty_bowl_held_out, stewpot_carried_on_hip, torso_sitting_in_surgeons_bucket."""
    if kind == 'bowl':
        hands = [p for p, _n in spots(c, 'hands')]
        p = sum(hands, Vector()) / max(len(hands), 1) + Vector((0, -0.02, 0.03))
        wood = c.mat('#6a4a2a', 'matte')
        c.add_mesh(solidify(gb.finish(gb.lathe([(0, 0.02), (0.02, 0.05), (0.04, 0.065)], 20, lambda i, z, r, th: (p.x + r * math.cos(th), p.y + r * math.sin(th), p.z + z),
                                               bottom=(p.x, p.y, p.z)), role=wood, subd=1), 0.004), 'bowl')
        return
    if kind == 'pot':
        p, n = spots(c, at)[0]
        iron = c.mat('#1a1a1a', 'metal', rough=0.6)
        q = p + n * 0.11
        c.add_mesh(solidify(gb.finish(gb.lathe([(0, 0.06), (0.04, 0.1), (0.13, 0.1), (0.15, 0.085)], 22, lambda i, z, r, th: (q.x + r * math.cos(th), q.y + r * math.sin(th), q.z - 0.07 + z),
                                               bottom=(q.x, q.y, q.z - 0.07)), role=iron, subd=1), 0.005), 'pot')
        c.add(blob(q + Z * 0.07, (0.09, 0.09, 0.006)), c.mat('#4a2010', 'wet'), 'pot')
        c.add(torus(q + Z * 0.08 + n * 0.0, Vector((0, -1, 0)), 0.1, 0.004, segs=16, sides=4), iron, 'pot')
        return
    hips = c.anchor('hips')[0]
    zinc = c.mat('accent', 'metal', rough=0.5)
    base_ = Vector((0, hips.y, 0.0))
    hgt = hips.z + 0.04
    c.add_mesh(solidify(gb.finish(gb.lathe([(0, 0.13), (hgt, 0.17), (hgt + 0.01, 0.175)], 28, lambda i, z, r, th: (base_.x + r * math.cos(th), base_.y + r * math.sin(th), z),
                                           bottom=(base_.x, base_.y, 0.0)), role=zinc, subd=1), 0.006), 'bucket')
    for k in range(3):
        c.add(torus(Vector((0, base_.y, hgt * (0.2 + 0.35 * k))), Z, 0.135 + 0.035 * (0.2 + 0.35 * k), 0.004, segs=28, sides=4), zinc, 'bucket')
    c.add(tube([Vector((-0.17, base_.y, hgt)), Vector((0, base_.y - 0.02, hgt + 0.2)), Vector((0.17, base_.y, hgt))], [0.003] * 3, sides=4), zinc, 'bucket')
    c.add(blob(Vector((0, base_.y, hgt - 0.02)), (0.16, 0.16, 0.01)), c.mat('#7a3a1a', 'matte'), 'bucket')
    c.sites['bucket'] = (Vector((0, base_.y, hgt - 0.02)), Z)


@part('prop')
def crank(c, at='ribs'):
    """An organ grinder's iron crank driven in through the ribs, its handle standing out at the
    side, the shaft coming out the other side.
    Serves: crank_through_his_ribs."""
    p, n = c.anchor('chest_r')
    iron, wood = c.mat('#3a3a38', 'metal'), c.mat('#6a4a2a', 'matte')
    out = p + Vector((-0.12, -0.02, 0))
    c.add(cyl(c.anchor('chest_l')[0] + Vector((0.03, 0, 0)), out, 0.008), iron, 'crank')
    arm = out + Vector((0, -0.06, -0.06))
    c.add(cyl(out, arm, 0.007), iron, 'crank')
    c.add(cyl(arm, arm + Vector((-0.06, 0, 0)), 0.011), wood, 'crank')
    _entry(c, p, n, 0.012)


@extends('slough', phases=('shape', 'build'))
def _slough(c, orig, at='fingertips', drop=None):
    """at=cheeks: the cheek flesh slid down off the bone in a heavy fold, hanging at the jaw."""
    if at == 'fingertips':
        return base(orig, c, dict(at=at, drop=drop))
    if c.phase != 'build':
        return
    skin, raw = c.mat('skin'), c.mat('raw', hex='#7a1a20')
    d = drop or 0.04
    for p, n in spots(c, 'cheeks'):
        c.add(blob(p + n * 0.001, (0.016, 0.003, 0.018), rot=frame(n)), raw, 'raw')
        fold = [p + n * 0.006 - Z * 0.004, p + n * 0.01 - Z * d * 0.6, p + n * 0.008 - Z * d]
        c.add(tube(fold, [0.012, 0.014, 0.01], sides=10), skin, 'slough', subd=1)
