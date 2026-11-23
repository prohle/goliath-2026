# GOLIATH parts library (task 3.7). Each part is a function part(c, **params) that applies
# geometry and material to a creature `c` (see build_creatures.Creature): it adds meshes,
# boolean-cuts existing ones, or, in the 'shape' phase, changes proportions before the base is
# meshed. design/parts-map.md maps every bestiary token to calls of these functions.
#
# Stage 1 builds every part The Drowned (ids 1-10) use. A part asked for a variant that is not
# built yet (another kind= or at=) returns UNBUILT, and the assembler records it as skipped.
# No assets: primitives, sweeps, lathes, subdivision and booleans only.
import functools
import math

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

import ghost_bodies as gb

PARTS = {}
UNBUILT = 'UNBUILT'
Z = Vector((0, 0, 1))
TAU = 2 * math.pi
FRONT = -math.pi / 2


# ---------------------------------------------------------------------------- vertex colour (brief 22)
# Quest renders the glb's COLOR_0, not the Blender node trees: without a 'Col' layer every creature
# was white on the headset. Every part's meshes get one, filled per face corner with the face's
# material tone (the bestiary palette, value-darkened as the shaders are), and the vertices on open
# boundaries (wound rims, torn hems, stumps) take a contrasting tone.

BLOOD = '#4a0a06'  # the crack/wound red the skin shader already uses
COL = 'Col'


def slot_kind(c, i):
    """flesh, bone, void, glow (eyes; colour lives in the material factor) or other."""
    name = c.mats[i].name.lower()
    if i in c.skin_slots or '_raw_' in name or '_skin_' in name:
        return 'flesh'
    if 'eye' in name or 'pupil' in name:
        return 'glow'
    if '_void_' in name:
        return 'void'
    if '_bone_' in name or name.endswith('_bone'):
        return 'bone'
    return 'other'


def slot_tones(c):
    """Per material slot: (fill rgb, open-boundary rgb), linear."""
    blood = gb.srgb_to_linear(tuple(int(BLOOD[k:k + 2], 16) / 255 for k in (1, 3, 5)))
    bone = gb.srgb_to_linear(tuple(int(c.pal['bone'][k:k + 2], 16) / 255 for k in (1, 3, 5)))
    fill, edge = [], []
    for i, m in enumerate(c.mats):
        kind = slot_kind(c, i)
        if kind in ('glow', 'void'):  # unlit on Quest from the material factor: keep factor x 1
            fill.append((1.0, 1.0, 1.0))
            edge.append((1.0, 1.0, 1.0))
            continue
        fill.append(tuple(m.diffuse_color[:3]))
        edge.append(blood if kind == 'flesh' else bone if kind == 'bone' else (0.0, 0.0, 0.0))
    return np.array(fill, dtype=np.float32), np.array(edge, dtype=np.float32)


def ensure_vertex_colour(me, c, tones=None):
    """(Re)write the corner colour layer 'Col' of one mesh from its faces' material slots."""
    fill, edge = tones if tones is not None else slot_tones(c)
    nl, ne, npoly = len(me.loops), len(me.edges), len(me.polygons)
    if nl == 0 or len(fill) == 0:
        return
    mat = np.zeros(npoly, dtype=np.int32)
    me.polygons.foreach_get('material_index', mat)
    total = np.zeros(npoly, dtype=np.int32)
    me.polygons.foreach_get('loop_total', total)
    mat = np.clip(np.repeat(mat, total), 0, len(fill) - 1)  # per loop, polygons store loops in order
    lv, le = np.zeros(nl, dtype=np.int32), np.zeros(nl, dtype=np.int32)
    me.loops.foreach_get('vertex_index', lv)
    me.loops.foreach_get('edge_index', le)
    ev = np.zeros(ne * 2, dtype=np.int32)
    me.edges.foreach_get('vertices', ev)
    open_edges = np.bincount(le, minlength=ne) == 1
    rim = np.zeros(len(me.vertices), dtype=bool)
    rim[ev.reshape(-1, 2)[open_edges].ravel()] = True
    rgb = np.where(rim[lv][:, None], edge[mat], fill[mat])
    out = np.ones((nl, 4), dtype=np.float32)
    out[:, :3] = rgb
    ca = me.color_attributes.get(COL)
    if ca is not None and (ca.domain != 'CORNER' or ca.data_type != 'FLOAT_COLOR'):
        me.color_attributes.remove(ca)
        ca = None
    if ca is None:
        ca = me.color_attributes.new(COL, 'FLOAT_COLOR', 'CORNER')
    ca.data.foreach_set('color', out.ravel())
    me.color_attributes.active_color = ca


def colour_new_meshes(c, before):
    """Colour every mesh a part added or replaced (a cut returns a new mesh), and any still bare."""
    tones = None
    for _tag, me in c.meshes:
        if me.as_pointer() in before and me.color_attributes.get(COL) is not None:
            continue
        tones = tones or slot_tones(c)
        ensure_vertex_colour(me, c, tones)


def coloured(fn):
    """Wrap a part so the meshes it leaves behind carry their palette as vertex colour."""
    @functools.wraps(fn)
    def wrapper(c, *args, **kwargs):
        before = {me.as_pointer() for _t, me in getattr(c, 'meshes', ())}
        out = fn(c, *args, **kwargs)
        if hasattr(c, 'meshes'):
            colour_new_meshes(c, before)
        return out
    return wrapper


def part(family, phases=('build',)):
    def deco(fn):
        wrapped = coloured(fn)
        wrapped.family = family
        wrapped.phases = phases
        PARTS[fn.__name__] = wrapped
        return wrapped
    return deco


# ---------------------------------------------------------------------------- geometry helpers

def frame(n, up=Z):
    """3x3 basis with columns (side, n, up'): local y points along n, local z toward up."""
    n = n.normalized()
    if abs(n.dot(up)) > 0.95:
        up = Vector((0, 1, 0)) if abs(n.y) < 0.95 else Vector((1, 0, 0))
    u = (up - n * up.dot(n)).normalized()
    return Matrix((n.cross(u), n, u)).transposed()


def blob_into(bm, center, radii, rot=None, u=12, v=8):
    if rot is None:
        R = Matrix.Identity(3)
    elif isinstance(rot, Matrix):
        R = rot
    else:
        R = Euler(rot).to_matrix()
    m = Matrix.Translation(center) @ R.to_4x4() @ Matrix.Diagonal((*radii, 1))
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0, matrix=m)
    return bm


def blob(center, radii, rot=None, u=12, v=8):
    return blob_into(bmesh.new(), center, radii, rot, u, v)


def lump(rng, center, radii, rot=None, amp=0.25, u=14, v=10):
    """A blob with noisy, fleshy displacement."""
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
    ph = [rng.uniform(0, TAU) for _ in range(6)]
    for vert in bm.verts:
        x, y, z = vert.co
        k = 1 + amp * (0.5 * math.sin(3 * x + ph[0]) * math.sin(2 * y + ph[1]) + 0.35 * math.sin(5 * z + ph[2])
                       + 0.25 * math.sin(7 * x + 4 * z + ph[3]))
        vert.co = Vector((x * k, y * k, z * k))
    R = Matrix.Identity(3) if rot is None else (rot if isinstance(rot, Matrix) else Euler(rot).to_matrix())
    bmesh.ops.transform(bm, matrix=Matrix.Translation(center) @ R.to_4x4() @ Matrix.Diagonal((*radii, 1)), verts=bm.verts[:])
    return bm


def tube(pts, radii, sides=8, cap_start=True, cap_end=True):
    return gb.sweep([Vector(p) for p in pts], radii, sides=sides, cap_start=cap_start, cap_end=cap_end)


def flatten(bm, pts, axis_fn, k):
    """Squash a swept tube toward its centreline along axis_fn(i) (a unit vector per point)."""
    pts = [Vector(p) for p in pts]
    for v in bm.verts:
        i = min(range(len(pts)), key=lambda j: (pts[j] - v.co).length_squared)
        a = axis_fn(i)
        d = v.co - pts[i]
        v.co = pts[i] + d - a * d.dot(a) * (1 - k)
    return bm


def merge_bm(dst, src):
    """Append src's geometry into dst (src is freed)."""
    me = bpy.data.meshes.new('_m')
    src.to_mesh(me)
    src.free()
    dst.from_mesh(me)
    bpy.data.meshes.remove(me)
    return dst


def ring(center, rx, ry, n=24, z_wave=0.0, phase=0.0):
    return [center + Vector((rx * math.cos(TAU * k / n + phase), ry * math.sin(TAU * k / n + phase),
                             z_wave * math.sin(3 * TAU * k / n))) for k in range(n + 1)]


def outward(me):
    """Point an open cloth surface's normals away from its centroid, so the solidified shell is
    a right-way-out volume (an inside-out one makes boolean cuts delete the whole garment)."""
    if not me.polygons:
        return me
    cen = sum((p.center for p in me.polygons), Vector()) / len(me.polygons)
    score = sum(p.normal.dot(p.center - cen) * p.area for p in me.polygons)
    if score < 0:
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
        bm.to_mesh(me)
        bm.free()
    return me


def solidify(me, thickness):
    outward(me)
    ob = gb._tmp_object(me)
    mod = ob.modifiers.new('solid', 'SOLIDIFY')
    mod.thickness = thickness
    mod.offset = -1.0
    out = gb._evaluated(ob)
    bpy.data.objects.remove(ob)
    bpy.data.meshes.remove(me)
    return out


def fmat(c, fluid):
    return c.mat('fluid') if fluid == 'fluid' else c.mat(fluid, 'wet')


def cmat(c, colour, style):
    return c.mat(colour, style)


def where(c, at):
    """Resolve at= to [(pos, normal)]: a site a previous part left, else anchors (group aware)."""
    if at in c.sites:
        s = c.sites[at]
        if isinstance(s, list):
            return [(x[0], x[1]) for x in s]
        return [(s[0], s[1])]
    g = c.group(at)
    return [(p, n) for _name, p, n in g]


CLOTH_TAGS = ('shirt', 'coat', 'bodice', 'smock', 'robe_top', 'robe', 'skirt', 'trousers', 'apron', 'rag')


# ---------------------------------------------------------------------------- deform

@part('deform', phases=('shape',))
def bloat(c, factor=1.5, at='body'):
    """Swells the body before it is meshed: girth, belly, head, limbs.
    Serves: bloated_body_double_size, bloated_white_segmented_body, lower_body_waterlogged_and_bloated."""
    k = factor - 1
    if at == 'legs':
        return UNBUILT
    c.p['girth'] *= 1 + 0.42 * k
    c.p['belly'] += 0.05 * k
    c.p['head'] *= 1 + 0.1 * k
    c.p['limb'] *= 1 + 0.12 * k


@part('deform', phases=('shape', 'build'))
def bind_limbs(c, at='legs', kind='rope'):
    """Draws the legs together and lashes them with rope coils at knee, shin and ankle.
    Serves: legs_bound_together, burning_stake_lashed_to_back."""
    if at != 'legs':
        return UNBUILT
    if c.phase == 'shape':
        c.p['legs_together'] = 1
        return
    rope = c.mat('accent', 'cloth')
    for limb_t in (0.3, 0.62, 0.86):
        (pl, _t, rl), (pr, _t2, rr) = c.limb_frame('l_leg', limb_t), c.limb_frame('r_leg', limb_t)
        mid = (pl + pr) / 2
        rx = (pl - pr).length / 2 + max(rl, rr) + 0.005
        for turn in range(3):
            pts = ring(mid + Vector((0, 0, 0.007 * (turn - 1))), rx, max(rl, rr) + 0.006, n=20, z_wave=0.002, phase=turn)
            c.add(tube(pts, [0.0042] * len(pts), sides=6, cap_start=False, cap_end=False), rope, 'rope')


# ---------------------------------------------------------------------------- wounds

def _limb_side(c, at):
    s = {'forearms': 'lr', 'l_forearm': 'l', 'r_forearm': 'r'}.get(at)
    return s


@part('wound')
def skin_split(c, at='forearms', count=3, length=0.1):
    """Long splits in the skin: two curled lips around a wet raw slit, along the limb axis.
    Leaves sites 'skin_split' for fat_bulge.
    Serves: split_skin_forearms, skin_split_over_elbows, skin_split_down_back, cheeks_split_by_frost."""
    sides = _limb_side(c, at)
    if not sides:
        return UNBUILT
    skin, raw = c.mat('skin'), c.mat('raw', hex='#8a2a1a')
    for s in sides:
        limb = f'{s}_fore'
        pts, _r = c.limbs[limb]
        llen = sum((pts[i + 1] - pts[i]).length for i in range(len(pts) - 1))
        span = min(length / llen, 0.8)
        sg = 1 if s == 'l' else -1
        for k in range(int(count)):
            t0 = 0.12 + (0.8 - span) * (k / max(count - 1, 1))
            ang = sg * (0.5 + 1.3 * k) + c.rng.uniform(-0.2, 0.2)
            centre, lips = [], ([], [])
            for i in range(9):
                u = i / 8
                w = 0.32 * math.sin(math.pi * u) + 0.02
                t = t0 + span * u
                pc, n, tan = c.on_limb(limb, t, ang, off=-0.001)
                centre.append((pc, n, tan, w))
                for j, sgn in enumerate((1, -1)):
                    lips[j].append(c.on_limb(limb, t, ang + sgn * w, off=0.0015 + 0.002 * math.sin(math.pi * u))[0])
            radii = [0.0022 + 0.0028 * math.sin(math.pi * i / 8) for i in range(9)]
            for lip in lips:
                c.add(tube(lip, radii, sides=6), skin, 'wound')
            core = [x[0] for x in centre]
            c.add(tube(core, [0.002 + 0.006 * math.sin(math.pi * i / 8) for i in range(9)], sides=6), raw, 'wound')
            c.sites.setdefault('skin_split', []).append((centre[4][0], centre[4][1], centre))


@part('wound')
def wound_hole(c, at='belly', radius=0.05, ragged=0, count=1, clean=0):
    """A hole through flesh and cloth: boolean pocket with dark walls, a ragged raw rim.
    Leaves site 'wound_hole'.
    Serves: ragged_hole_below_ribs, cheeks_pecked_open_teeth_showing, musket_ball_holes_in_tunic,
    beauty_spot_rotted_into_hole, five_trepanned_holes_in_skull, moth_eaten_holes_through_skin."""
    if at != 'belly' or count != 1:
        return UNBUILT
    z = c.anchor('belly')[0].z + 0.045
    pos, n = c.outer(z, 0.12)
    skin_pos, _ = c.outer(z, 0.12, 0.0)
    cut = bmesh.new()
    for k in range(7 if ragged else 1):
        a = TAU * k / 7
        off = Vector((math.cos(a), 0, math.sin(a))) * radius * 0.45 * (1 if k else 0)
        blob_into(cut, pos + off - n * 0.02, (radius * c.rng.uniform(0.62, 0.8), 0.075, radius * c.rng.uniform(0.62, 0.8)),
                  rot=frame(n))
    c.cut(cut, ('torso',) + CLOTH_TAGS, wall=c.mat('raw', hex='#3a0a0c'))
    c.add(blob(pos - n * 0.07, (radius * 0.8, 0.02, radius * 0.8), rot=frame(n)), c.mat('void'), 'wound')
    raw = c.mat('raw', hex='#6a1216')
    for k in range(12):
        a = TAU * k / 12 + c.rng.uniform(-0.15, 0.15)
        M = frame(n)
        rim = pos + M @ Vector((math.cos(a) * radius * 0.95, -0.006, math.sin(a) * radius * 0.95))
        c.add(lump(c.rng, rim, (0.011, 0.007, 0.009), rot=M @ Euler((0, a, 0)).to_matrix(), amp=0.4), raw, 'wound', subd=0)
    c.sites['wound_hole'] = (pos, n, radius)


@part('wound')
def weeping_wound(c, at='rib_gap', fluid='fluid'):
    """Glossy fluid welling at a wound's lips and starting to run.
    Serves: gap_weeping_black_to_knees, shared_rope_burn_weeping, witch_brand_weeping_on_forehead,
    coarse_black_stitches_leaking, weeping_burn_blisters_on_arm, old_wounds_reopened."""
    spots = where(c, at)
    if at != 'rib_gap' or not spots:
        return UNBUILT
    m = fmat(c, fluid)
    for pos, n in spots:
        M = frame(n)
        for k in range(9):
            a = TAU * k / 9
            q = pos + M @ Vector((0.024 * math.cos(a), 0.004, 0.012 * math.sin(a) - 0.004))
            c.add(lump(c.rng, q, (0.008, 0.005, 0.01), rot=M, amp=0.3), m, 'fluid')


@part('wound')
def skin_peel(c, at='cheeks', sheets=4):
    """Sheets of skin peeling off and curling down, attached along their top edge.
    Serves: cheek_skin_peeling_in_sheets, forearm_skin_peeled_in_sheets."""
    if at != 'cheeks':
        return UNBUILT
    skin = c.mat('skin')
    for _name, e, n in c.group('cheeks'):
        for k in range(int(sheets)):
            M = frame(n) @ Euler((0, c.rng.uniform(-0.5, 0.5), 0)).to_matrix()
            o = e + M @ Vector((c.rng.uniform(-0.01, 0.01), 0.001, 0.012 - 0.009 * k))
            w, hgt = c.rng.uniform(0.009, 0.013), c.rng.uniform(0.014, 0.022)
            bm = bmesh.new()
            grid = [[bm.verts.new(o + M @ Vector((u * w * (1 + 0.3 * v), 0.002 + 0.014 * v * v, -v * hgt)))
                     for u in (-1, -0.5, 0, 0.5, 1)] for v in (0, 0.25, 0.5, 0.75, 1.0)]
            for i in range(4):
                for j in range(4):
                    bm.faces.new((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]))
            me = gb.finish(bm, role=skin, subd=1)
            c.add_mesh(solidify(me, 0.0012), 'peel')


@part('wound')
def raw_patch(c, at='cheeks', colour='accent'):
    """Raw, wet flesh where the skin has gone.
    Serves: raw_pink_under_peel, raw_red_palms, knuckles_worn_bloody, feet_burned_raw, knees_worn_through."""
    if at != 'cheeks':
        return UNBUILT
    raw = c.mat(colour, 'raw')
    for _name, e, n in c.group('cheeks'):
        c.add(lump(c.rng, e + n * 0.0005, (0.017, 0.0035, 0.02), rot=frame(n), amp=0.2), raw, 'raw')


@part('wound')
def gill_slits(c, count=6, at='throat'):
    """Slits in the neck, three a side: lipped ridges around a dark red core. Leaves sites 'gills'.
    Serves: six_throat_gills."""
    skin, core = c.mat('skin'), c.mat('raw', hex='#5a0a14')
    per = int(count) // 2
    for sg in (1, -1):
        for k in range(per):
            t = 0.28 + 0.5 * k / max(per - 1, 1)
            arc = [sg * (0.55 + 0.8 * i / 6) for i in range(7)]
            mid = [c.on_limb('neck', t, a, off=-0.001)[0] for a in arc]
            for dz in (0.0032, -0.0032):
                lip = [p + Vector((0, 0, dz)) + c.on_limb('neck', t, a)[1] * 0.0015 for p, a in zip(mid, arc)]
                c.add(tube(lip, [0.0014, 0.0024, 0.003, 0.003, 0.003, 0.0024, 0.0014], sides=5), skin, 'neck')
            c.add(tube(mid, [0.0018] * 7, sides=5), core, 'neck')
            pos, n, _ = c.on_limb('neck', t, arc[3])
            c.sites.setdefault('gills', []).append((pos, n))


@part('wound', phases=('shape', 'build'))
def missing_rib(c, index=4):
    """One rib gone: a slot through habit and flesh where it was, dark inside. Leaves site 'rib_gap'.
    Serves: missing_fourth_rib_gap."""
    if c.phase == 'shape':
        c.p['missing_rib'] = int(index)
        return
    z = _rib_z(c, int(index))
    cut = bmesh.new()
    for i in range(5):
        d = 0.35 + 0.18 * i
        p, n = c.outer(z - 0.012 * d * d, d)
        blob_into(cut, p, (0.016, 0.03, 0.009), rot=frame(n))
    c.cut(cut, ('torso',) + CLOTH_TAGS, wall=c.mat('raw', hex='#1a0606'))
    pos, n = c.outer(z - 0.012 * 0.55 ** 2, 0.7)
    c.add(blob(pos - n * 0.012, (0.04, 0.008, 0.01), rot=frame(n)), c.mat('void'), 'wound')
    c.sites['rib_gap'] = (pos, n)


# ---------------------------------------------------------------------------- exposed bone

def _rib_z(c, k):
    top = c.anchor('chest')[0].z + 0.045
    return top - (k - 1) * 0.026 * c.p['height']


@part('exposed_bone')
def exposed_ribs(c, count=3, at='chest', through='cloth', mode=None):
    """Ribs breaking out through the cloth and flesh on the left chest, each arc poking out in the
    middle and sinking back at the ends; slots are cut in the garment around them.
    Serves: three_ribs_through_habit, nightdress_burned_to_ribs, every_rib_visible."""
    if mode is not None or at != 'chest':
        return UNBUILT
    bone = c.mat('bone')
    gap = c.p.get('missing_rib')
    for k in range(1, int(count) + 1 + (1 if gap and gap <= count else 0)):
        if k == gap:
            continue
        z = _rib_z(c, k)
        arc, rad = [], []
        for i in range(9):
            u = i / 8
            d = 0.2 + 1.15 * u
            p, n = c.outer(z - 0.012 * d * d, d, 0.0015 + 0.012 * math.sin(math.pi * u) ** 1.5)
            arc.append(p)
            rad.append(0.0062 - 0.0012 * u)
        cut = tube(arc, [r * 2.1 for r in rad], sides=8)
        c.cut(cut, CLOTH_TAGS, wall=c.mat('void'))
        tip = arc[-1] + (arc[-1] - arc[-2]).normalized() * 0.012 + Vector((0, 0, 0.004))
        c.add(tube(arc + [tip], rad + [0.0015], sides=8), bone, 'bone', subd=1)


@part('exposed_bone')
def exposed_ribcage(c, clean=0, open=0, flare=0):
    """A ribcage inside an opened chest: sternum and six pairs of ribs, bleached clean.
    Serves: ribcage_picked_clean_under_coat, crow_nesting_in_ribcage, ribs_flared_open."""
    if open or flare:
        return UNBUILT
    bone = c.mat('bone')
    chest = c.anchor('chest')[0]
    top = chest.z + 0.05
    sternum = []
    for i in range(6):
        z = top - 0.022 * i
        p, _n = c.outer(z, 0.0, -0.004)
        sternum.append(p)
        for sg in (1, -1):
            arc = [c.outer(z - 0.014 * d * d, sg * d, -0.003 - 0.004 * d)[0] for d in (0.05, 0.3, 0.55, 0.8, 1.05, 1.3)]
            c.add(tube(arc, [0.0052, 0.0056, 0.0055, 0.0052, 0.0048, 0.0042], sides=8), bone, 'bone', subd=1)
    c.add(tube(sternum, [0.008, 0.009, 0.009, 0.0085, 0.008, 0.006], sides=8), bone, 'bone', subd=1)


@part('exposed_bone', phases=('shape',))
def skull_head(c):
    """Replaces the flesh head with a bare skull: cranium, sockets, nasal cavity, upper teeth.
    Serves: skull_grown_with_kelp, top_hat_on_bare_skull."""
    c.p['head_kind'] = 'skull'


@part('exposed_bone')
def bone_stump(c, at='r_elbow', splinters=4):
    """A limb ending in splintered bone: the shaft, jagged splinters at the break, a raw collar.
    Serves: elbow_stump_splintered_bone."""
    if at not in ('l_elbow', 'r_elbow'):
        return UNBUILT
    s = at[0]
    upper, radii = c.limbs[f'{s}_upper']
    el = upper[-1]
    d = (upper[-1] - upper[-2]).normalized()
    bone, raw = c.mat('bone'), c.mat('raw', hex='#5a1010')
    end = el + d * 0.05
    c.add(tube([el - d * 0.01, el + d * 0.025, end], [0.011, 0.0095, 0.009], sides=10), bone, 'bone', subd=1)
    M = frame(d)
    for k in range(int(splinters)):
        a = TAU * k / splinters + c.rng.uniform(-0.3, 0.3)
        base = end + M @ Vector((0.006 * math.cos(a), 0, 0.006 * math.sin(a)))
        tip = base + d * c.rng.uniform(0.012, 0.03) + M @ Vector((0.006 * math.cos(a), 0, 0.006 * math.sin(a)))
        c.add(tube([base, tip], [0.0035, 0.0004], sides=5, cap_end=False), bone, 'bone')
    for k in range(9):
        a = TAU * k / 9
        q = el + M @ Vector((radii[-1] * 0.85 * math.cos(a), 0.004, radii[-1] * 0.85 * math.sin(a)))
        c.add(lump(c.rng, q, (0.009, 0.007, 0.008), amp=0.4), raw, 'wound')


@part('exposed_bone')
def bone_segment(c, at='l_knee'):
    """Bone showing through torn flesh: kneecap and condyles in a ring of raw flesh.
    Serves: torn_knee_bone_showing, ankles_gnawed_to_bone, knuckles_worn_to_bone,
    wrists_rope_cut_to_bone, feet_charred_to_bone, knees_worn_through."""
    if at not in ('l_knee', 'r_knee'):
        return UNBUILT
    k, n = c.anchor(at)
    M = frame(n)
    bone, raw = c.mat('bone'), c.mat('raw', hex='#6a1a1a')
    c.add(lump(c.rng, k + n * 0.004, (0.016, 0.01, 0.02), rot=M, amp=0.12), bone, 'bone', subd=1)
    for sg in (1, -1):
        c.add(blob(k + M @ Vector((sg * 0.014, -0.004, -0.014)), (0.011, 0.009, 0.012)), bone, 'bone')
    for i in range(11):
        a = TAU * i / 11
        q = k + M @ Vector((0.026 * math.cos(a), 0.002, 0.03 * math.sin(a)))
        c.add(lump(c.rng, q, (0.008, 0.006, 0.009), rot=M, amp=0.4), raw, 'wound')


@part('exposed_bone', phases=('shape', 'build'))
def finger_bones(c, at='hands', count=8, length=None):
    """Bare phalanges where the finger flesh has gone: thin bone shafts with knuckle beads.
    Serves: bare_finger_bones, fingertips_scraped_to_bone, fingers_worn_to_bone_from_cranking."""
    if at != 'hands':
        return UNBUILT
    if c.phase == 'shape':
        c.p['finger_flesh'] = min(c.p['finger_flesh'], 0.5)
        return
    bone = c.mat('bone')
    left = int(count)
    for s in 'lr':
        for pts, radii, nf in c.fingers.get(s, []):
            if left <= 0:
                return
            left -= 1
            bp = pts[nf:]
            c.add(tube(bp, [r * 0.55 for r in radii[nf:]], sides=6), bone, 'bone')
            for q, r in zip(bp[1:], radii[nf + 1:]):
                c.add(blob(q, (r * 0.75,) * 3, u=8, v=6), bone, 'bone')


# ---------------------------------------------------------------------------- missing parts

@part('missing_part', phases=('shape',))
def amputate(c, at='r_elbow'):
    """Removes a limb from a joint down before the base is meshed (the sleeve hangs ragged).
    Serves: elbow_stump_splintered_bone, no_legs_torso_only, legs_gone_at_hip,
    torso_sitting_in_surgeons_bucket, no_legs_below_knees."""
    if at not in ('l_elbow', 'r_elbow'):
        return UNBUILT
    c.p['amputate'].add(at)


@part('missing_part', phases=('shape', 'build'))
def empty_socket(c, side='l', ragged=0):
    """An eye socket with no eye: deep void and a dark raw lining.
    Serves: crab_in_left_eye_socket, eyes_pecked_out_sockets, eye_sockets_full_of_earth,
    root_through_eye_socket, monocle_in_empty_socket."""
    if ragged:
        return UNBUILT
    if c.phase == 'shape':
        c.p['no_eye'].add(side)
        return
    for s in ('lr' if side == 'both' else side):
        e, n = c.anchor(f'{s}_eye')
        c.add(blob(e + n * 0.001, (0.017, 0.005, 0.014), rot=frame(n)), c.mat('raw', hex='#2a0808'), 'head')


@part('missing_part', phases=('shape', 'build'))
def missing_part(c, at='lower_face', count=None):
    """Cuts a body region away. lower_face: everything below the nose, leaving the upper teeth,
    a raw rim and the dark throat.
    Serves: face_gone_below_nose, rotted_off_nose, fingers_missing_under_wraps, lower_jaw_blown_off,
    three_fingers_missing_right_hand, lips_burned_away_teeth_bared, fingers_gnawed_to_knuckle,
    index_finger_missing_stump."""
    if at != 'lower_face':
        return UNBUILT
    if c.phase == 'shape':
        c.p['no_lower_face'] = 1
        return
    hc, (a, b, h) = c.sites['head']
    cut = lump(c.rng, hc + Vector((0, -b * 0.55, -h * 0.72)), (a * 1.25, b * 0.85, h * 0.5), amp=0.12)
    c.cut(cut, ('head', 'neck'), wall=c.mat('raw', hex='#4a0c10'))
    c.add(blob(hc + Vector((0, -b * 0.2, -h * 0.55)), (a * 0.5, b * 0.4, h * 0.3)), c.mat('void'), 'head')
    bone, raw = c.mat('bone'), c.mat('raw', hex='#6a1418')
    for i in range(8):
        phi = -0.75 + 1.5 * i / 7
        c.add(gb.box(hc + Vector((0.036 * math.sin(phi), -b * 0.78 * math.cos(phi) + 0.002, -h * 0.36)),
                     (0.0042, 0.003, 0.007 + 0.002 * (i % 3 == 0)), (0.1 * (i % 2), 0, phi)), bone, 'teeth')
    for i in range(14):
        phi = -1.5 + 3.0 * i / 13
        q = hc + Vector((a * 0.95 * math.sin(phi), -b * 0.85 * math.cos(phi) + 0.006, -h * (0.3 + 0.12 * abs(phi))))
        c.add(lump(c.rng, q, (0.008, 0.007, 0.009), amp=0.45), raw, 'wound')


@part('missing_part')
def dangling_jaw(c, tendons=1):
    """A lower jaw hanging off the skull by one tendon, swung down to one side, teeth and all.
    Serves: jaw_hanging_on_one_tendon."""
    hc, (a, b, h) = c.sites['head']
    bone, raw = c.mat('bone'), c.mat('raw', hex='#8a1a1a')
    hinge = hc + Vector((-a * 0.8, -b * 0.1, -h * 0.5))
    rot = Matrix.Rotation(math.radians(55), 3, 'X') @ Matrix.Rotation(math.radians(-28), 3, 'Y')
    drop = Vector((0.012, -0.01, -0.075))

    def X(p):
        return hinge + drop + rot @ (p - hinge)
    pts = []
    for i in range(11):
        phi = -1.35 + 2.7 * i / 10
        pts.append(X(hc + Vector((0.04 * math.sin(phi), -0.048 * math.cos(phi) - b * 0.25, -h * 0.78 + 0.01 * abs(phi) ** 2))))
    rami = [X(hc + Vector((sg * 0.038, -b * 0.1, -h * 0.45))) for sg in (1, -1)]
    pts = [rami[1]] + pts + [rami[0]]
    c.add(tube(pts, [0.006] + [0.0075] * 11 + [0.006], sides=8), bone, 'bone', subd=1)
    for i in range(7):
        phi = -0.7 + 1.4 * i / 6
        c.add(gb.box(X(hc + Vector((0.034 * math.sin(phi), -0.044 * math.cos(phi) - b * 0.25, -h * 0.68))),
                     (0.0038, 0.003, 0.0055), (0.5, 0, phi)), bone, 'teeth')
    anchor = hc + Vector((a * 0.75, -b * 0.25, -h * 0.4))
    for k in range(int(tendons)):
        sag = (anchor + rami[0]) / 2 + Vector((0.006, -0.012, -0.02))
        c.add(tube([anchor, sag, rami[0]], [0.0035, 0.0028, 0.0032], sides=6), raw, 'wound')


# ---------------------------------------------------------------------------- overgrowth and crust

@part('overgrowth')
def overgrowth(c, kind='kelp', at='head', density='high', colour='accent'):
    """Kelp ribbons grown out of the skull and hanging with bladders; through the hood's openings.
    Serves: skull_grown_with_kelp, bark_grown_over_skin_patches, pond_weed_on_legs."""
    if kind != 'kelp' or at != 'head':
        return UNBUILT
    hc, (a, b, h) = c.sites['head']
    m = c.mat(colour, 'plant')
    n = {'low': 6, 'medium': 11, 'high': 18}.get(density, 11)
    hood = 'hood' in c.sites
    for i in range(n):
        if hood:  # out of the face opening or the rotted hole on the left
            d = c.rng.uniform(-0.55, 0.55) if i % 2 else c.rng.uniform(1.15, 1.75)
            e = c.rng.uniform(0.2, 0.85)
        else:
            d, e = c.rng.uniform(-math.pi, math.pi), c.rng.uniform(0.0, 1.3)
        th = FRONT + d
        out = Vector((math.cos(th), math.sin(th), 0))
        p = hc + Vector((a * math.cos(e) * math.cos(th), b * math.cos(e) * math.sin(th), h * math.sin(e))) * 0.98
        L = c.rng.uniform(0.09, 0.24)
        pts, step = [p], L / 8
        for k in range(8):
            dirn = (out * (0.6 - 0.07 * k) - Z * (0.4 + 0.12 * k) + Vector((0, 0, 0))).normalized()
            p = p + dirn * step + out.cross(Z) * 0.006 * math.sin(k * 1.7 + i)
            pts.append(p)
        radii = [0.004 + 0.004 * math.sin(math.pi * k / 8) for k in range(9)]
        bm = flatten(tube(pts, radii, sides=8), pts, lambda j, o=out: o, 0.22)
        c.add(bm, m, 'kelp', subd=0)
        if i % 3 == 0:
            c.add(blob(pts[5] + out * 0.004, (0.0055, 0.0055, 0.007)), m, 'kelp')


@part('overgrowth')
def crust(c, kind='barnacle', at='shins', colour='#9a8a5a'):
    """Barnacles crusting a limb: small open-topped cones, dark inside, packed over the shins.
    Serves: barnacle_crusted_shins, burst_pustules_crusting, knees_scabbed_from_flues,
    apron_with_grey_porridge_crust, sawdust_clotted_with_blood, scabbed_chilblains_on_knuckles."""
    if kind != 'barnacle' or at != 'shins':
        return UNBUILT
    m, void = c.mat(colour, 'matte'), c.mat('void')
    for s in 'lr':
        limb = f'{s}_shinbone'
        for k in range(34):
            t = c.rng.uniform(0.05, 0.92)
            ang = c.rng.uniform(-2.2, 2.2)
            p, n, _ = c.on_limb(limb, t, ang, off=-0.001)
            r, hh = c.rng.uniform(0.0035, 0.0075), c.rng.uniform(0.004, 0.009)
            M = frame(n)
            bm = gb.lathe([(0.0, r), (hh * 0.6, r * 0.78), (hh, r * 0.42)], 9,
                          lambda i, zz, rr, th, M=M, p=p: tuple(p + M @ Vector((rr * math.cos(th), zz, rr * math.sin(th)))),
                          bottom=tuple(p))
            c.add(bm, m, 'crust')
            c.add(blob(p + n * (hh * 0.92), (r * 0.36, 0.0012, r * 0.36), rot=M, u=8, v=4), void, 'crust')


# ---------------------------------------------------------------------------- drips and fluids

def _puddle(c, pos, r, m):
    c.add(lump(c.rng, Vector((pos.x, pos.y, 0.002)), (r, r * 0.8, 0.003), amp=0.35, u=18, v=6), m, 'fluid')


@part('drip_system')
def drip_system(c, kind='ooze', fluid='fluid', to=None, count=None, **kw):
    """Fluid leaving the body: sheet (a run down the cloth to the knees), stream (thin threads
    from the cuffs to a puddle), pour (a thick arc to a puddle), ooze (rivulets with hanging
    drops), bead (drops along the net cords).
    Serves: gap_weeping_black_to_knees, sleeves_streaming_water, water_pouring_from_knee,
    net_cuts_weeping_red, mouth_leaking_lamp_oil, beard_fused_into_dripping_rope,
    tar_dripping_in_strands, wax_dripping_from_fingers, one_burst_bubo_oozing,
    skin_slick_pouring_sweat, neck_stump_spurting_rhythm, boots_full_of_grave_water,
    glaze_drips_frozen_on_chin, toothless_bleeding_gums, bleeding_gums_dripping,
    formaldehyde_drip_down_collar, lips_cracked_and_bleeding, blood_tears_streaming,
    gravy_dripping_in_thick_ropes."""
    src = kw.get('from')
    m = fmat(c, fluid)
    if kind == 'sheet':
        pos, n = where(c, src)[0]
        d = gb.front_angle(math.atan2(n.y, n.x))
        z_end = c.anchor('l_knee')[0].z if to == 'knees' else 0.05
        pts, rad = [], []
        steps = 16
        for i in range(steps + 1):
            u = i / steps
            z = pos.z + (z_end - pos.z) * u
            p, nn = c.outer(z, d + 0.08 * math.sin(5 * u), 0.003)
            pts.append(p)
            rad.append(0.007 + 0.009 * math.sin(math.pi * min(u * 1.3, 1)) + 0.002 * math.sin(11 * u))
        bm = flatten(tube(pts, rad, sides=10), pts, lambda j: c.outer(pts[j].z, d)[1], 0.25)
        c.add(bm, m, 'fluid', subd=1)
        for k in range(3):
            q = pts[-1] + Vector((0.01 * (k - 1), -0.004, -0.008 - 0.008 * k))
            c.add(blob(q, (0.005, 0.004, 0.009 + 0.002 * k)), m, 'fluid')
    elif kind == 'stream':
        for pos, n in where(c, src):
            floor = Vector((pos.x, pos.y - 0.02, 0.0))
            for k in range(3):
                o = Vector((c.rng.uniform(-0.012, 0.012), c.rng.uniform(-0.012, 0.012), 0))
                top = pos + o - Vector((0, 0, 0.01))
                pts = [top.lerp(floor + o * 1.6, u) + Vector((0.003 * math.sin(9 * u + k), 0, 0)) for u in (0, 0.2, 0.45, 0.7, 1.0)]
                c.add(tube(pts, [0.004, 0.0028, 0.0024, 0.0022, 0.003], sides=6), m, 'fluid')
            _puddle(c, floor, 0.06, m)
    elif kind == 'pour':
        pos, n = where(c, src)[0]
        pts = []
        for i in range(10):
            u = i / 9
            pts.append(pos + n * (0.005 + 0.06 * u) + Vector((0, 0, -pos.z * u * u)) + Vector((0, 0, 0.0)))
        pts[-1].z = 0.002
        c.add(tube(pts, [0.012, 0.011, 0.0095, 0.009, 0.0085, 0.008, 0.008, 0.0085, 0.01, 0.014], sides=10), m, 'fluid', subd=1)
        _puddle(c, pts[-1], 0.09, m)
        for k in range(8):
            a = TAU * k / 8
            c.add(blob(pts[-1] + Vector((0.05 * math.cos(a), 0.05 * math.sin(a), 0.006 + 0.01 * (k % 3))), (0.003,) * 3), m, 'fluid')
    elif kind == 'ooze':
        spots = where(c, src) if src != 'mouth' else [c.anchor('mouth')]
        for pos, n in spots:
            chin = c.anchor('chin')[0] if src == 'mouth' else pos + Vector((0, 0, -0.03))
            for k in range(3 if src == 'mouth' else 4):
                o = Vector((0.008 * (k - 1), 0, 0))
                L = 0.03 + 0.025 * (k % 2) + c.rng.uniform(0, 0.02)
                start = pos + o + n * 0.004
                mid = (chin + o + n * 0.01) if src == 'mouth' else start + Vector((0, -0.003, -L * 0.5))
                end = mid + Vector((0, -0.002, -L))
                c.add(tube([start, mid, end], [0.0045, 0.004, 0.0025], sides=6), m, 'fluid')
                c.add(blob(end + Vector((0, 0, -0.004)), (0.004, 0.004, 0.006)), m, 'fluid')
    elif kind == 'bead':
        nodes = c.sites.get('net_nodes', [])
        picks = c.rng.sample(nodes, min(int(count or 12), len(nodes)))
        for pos, n in picks:
            L = c.rng.uniform(0.01, 0.035)
            c.add(tube([pos + n * 0.003, pos + n * 0.004 - Z * L], [0.0028, 0.0018], sides=6), m, 'fluid')
            c.add(blob(pos + n * 0.004 - Z * (L + 0.003), (0.0032, 0.0032, 0.0045)), m, 'fluid')
    else:
        return UNBUILT


@part('fluid')
def froth(c, at='throat', colour='fluid'):
    """Clusters of foam bubbles at the gills or piling out of the mouth and down the chin.
    Serves: pink_froth_from_gills, suds_foaming_from_mouth."""
    m = c.mat(colour, 'wet') if colour != 'fluid' else c.mat('fluid', mottle=0.0)
    if at == 'throat':
        spots, per, spread = c.sites.get('gills', []), 10, 0.012
    elif at == 'mouth':
        spots, per, spread = [c.anchor('mouth'), c.anchor('lower_lip'), c.anchor('chin')], 22, 0.018
    else:
        return UNBUILT
    for pos, n in spots:
        M = frame(n)
        for k in range(per):
            o = M @ Vector((c.rng.uniform(-spread, spread), c.rng.uniform(0.0, 0.006), c.rng.uniform(-spread, spread * 0.4)))
            r = c.rng.uniform(0.0015, 0.0055)
            c.add(blob(pos + o, (r, r, r), u=8, v=6), m, 'froth')


@part('fluid')
def packed_fill(c, at='veil_trail', kind='silt'):
    """Something packed full: the trailing veil swollen into a sack of silt, spilling grey.
    Serves: silt_filled_veil_dragging, mouth_packed_with_soil, eye_sockets_full_of_earth,
    dirt_packed_in_skull_wound, glowing_slag_in_boots, crust_crammed_in_cheeks,
    yellow_preserving_fluid_in_jar, packed_snow_in_crushed_side."""
    if kind != 'silt' or at not in c.sites:
        return UNBUILT
    pos, n = c.sites[at][:2]
    cloth, silt = c.mat('cloth'), c.mat('accent', 'matte')
    c.add(lump(c.rng, pos + Vector((0, 0.06, 0.07)), (0.13, 0.17, 0.075), amp=0.18, u=20, v=12), cloth, 'sack', subd=1)
    mouth = pos + Vector((0, 0.24, 0.03))
    for k in range(16):
        q = mouth + Vector((c.rng.uniform(-0.07, 0.07), c.rng.uniform(0, 0.12), 0))
        q.z = c.rng.uniform(0.004, 0.025)
        r = c.rng.uniform(0.012, 0.03)
        c.add(lump(c.rng, q, (r, r * 1.2, r * 0.5), amp=0.4), silt, 'silt')


# ---------------------------------------------------------------------------- cloth damage

@part('cloth_damage')
def cloth_rot_hole(c, at='hood_l', size=0.1, target=None, count=1):
    """A rotted-through hole in a garment, ragged from overlapping bites, threads hanging.
    Serves: hood_rotted_open_one_side, dried_flesh_showing_through_gaps."""
    if at != 'hood_l' or target:
        return UNBUILT
    pos, n = c.anchor(at)
    cut = bmesh.new()
    for k in range(6):
        o = Vector((0, c.rng.uniform(-0.6, 0.6), c.rng.uniform(-0.6, 0.6))) * size * 0.45
        blob_into(cut, pos + o, (0.05, size * c.rng.uniform(0.35, 0.55), size * c.rng.uniform(0.35, 0.55)))
    c.cut(cut, ('hood',), wall=c.mat('cloth'))
    cl = c.mat('cloth')
    for k in range(7):
        a = c.rng.uniform(-2.6, -0.5)
        q = pos + Vector((-0.004, size * 0.45 * math.cos(a), size * 0.45 * math.sin(a)))
        c.add(tube([q, q + Vector((0.004, 0.002, -0.025 - 0.02 * c.rng.random()))], [0.0016, 0.0008], sides=4), cl, 'cloth')


@part('cloth_damage')
def cloth_bite_holes(c, at='apron_pocket', count=6):
    """Fish-bite holes: scalloped arcs of overlapping circles bitten out of the cloth.
    Serves: fish_eaten_apron_pocket."""
    if at not in c.sites:
        return UNBUILT
    pos, n = c.sites[at]
    M = frame(n)
    cut = bmesh.new()
    for k in range(int(count)):
        o = M @ Vector((c.rng.uniform(-0.06, 0.06), 0, c.rng.uniform(-0.05, 0.04)))
        r = c.rng.uniform(0.008, 0.014)
        for j in range(3):
            a = 2.2 * (j - 1) * 0.45
            blob_into(cut, pos + o + M @ Vector((r * math.sin(a), 0, r * math.cos(a) * 0.5)), (r * 0.8, 0.03, r * 0.8), u=10, v=6)
    c.cut(cut, ('apron',), wall=c.mat('cloth'))


@part('cloth_damage')
def cloth_open(c, at='chest', width=0.15):
    """The coat torn open over the chest, flaps turned back, the flesh beneath gone to a pocket.
    Serves: ribcage_picked_clean_under_coat."""
    if at != 'chest':
        return UNBUILT
    pos, n = c.anchor('chest')
    cut = lump(c.rng, pos + Vector((0, -0.03, 0.005)), (width * 0.5, 0.09, 0.07), amp=0.15)
    c.cut(cut, CLOTH_TAGS, wall=c.mat('cloth'))
    flesh = blob(pos + Vector((0, 0.02, 0.005)), (width * 0.45, 0.06, 0.062))
    c.cut(flesh, ('torso',), wall=c.mat('void'))
    cl = c.mat('cloth')
    for sg in (1, -1):
        q, nn = c.outer(pos.z + 0.01, sg * 0.75, 0.004)
        c.add(blob(q, (0.022, 0.006, 0.05), rot=frame(nn) @ Euler((0, sg * 0.3, 0)).to_matrix()), cl, 'cloth', subd=1)


@part('cloth_damage')
def cloth_tear(c, at='l_knee', length=None):
    """A torn hole in a garment with frayed threads around the rim.
    Serves: torn_knee_bone_showing, one_epaulette_torn_off, waxed_leather_coat_split."""
    if at not in ('l_knee', 'r_knee'):
        return UNBUILT
    k, n = c.anchor(at)
    cut = bmesh.new()
    for i in range(5):
        o = Vector((c.rng.uniform(-0.012, 0.012), 0, c.rng.uniform(-0.016, 0.016)))
        blob_into(cut, k + o, (0.026, 0.04, 0.03))
    c.cut(cut, (f'{at[0]}_trouser',), wall=c.mat('cloth'))
    cl = c.mat('cloth')
    for i in range(10):
        a = TAU * i / 10
        q = k + Vector((0.033 * math.cos(a), -0.004, 0.036 * math.sin(a)))
        c.add(tube([q, q + Vector((0.006 * math.cos(a), -0.004, -0.012))], [0.0015, 0.0007], sides=4), cl, 'cloth')


# ---------------------------------------------------------------------------- garments

def hood_shell(c, mat, scale=1.32, open_d=0.78, open_lo=0.95, open_hi=0.72, drape=1.4, tag='hood'):
    """A cloth shell around the head with an oval face opening, draping onto the shoulders."""
    hc, (a, b, h) = c.sites['head']
    rings = [(-1.25, 0), (-1.0, 0), (-0.6, 0), (-0.2, 0), (0.2, 0), (0.55, 0), (0.85, 0), (1.05, 0)]
    sa, sb, sh = a * scale, b * scale, h * (scale - 0.02)

    def pt(i, z, r, th):
        u = rings[i][0]
        k = math.sqrt(max(0.0, 1 - min(u, 1.0) ** 2)) if u > -0.6 else 0.8 + 0.7 * (-0.6 - u)
        x = sa * k * math.cos(th)
        y = sb * k * math.sin(th) + 0.012 * u * u
        if u < -0.6:
            x *= drape
            y *= 1 + (drape - 1) * 0.6
        if u > 0.8:
            y += 0.03 * (u - 0.8)
        return (x, hc.y + y + 0.006, hc.z + u * sh)
    bm = gb.lathe(rings, 28, pt, top=(0, hc.y + 0.03, hc.z + sh * 1.12))
    kill = []
    for f in bm.faces:
        q = f.calc_center_median()
        d = gb.front_angle(math.atan2(q.y - hc.y, q.x))
        if abs(d) < open_d and -open_lo * h < q.z - hc.z < open_hi * h:
            kill.append(f)
    bmesh.ops.delete(bm, geom=kill, context='FACES')
    c.add_mesh(solidify(gb.finish(bm, role=mat, subd=1), 0.007), tag)
    return sa, sb, sh


@part('garment', phases=('shape',))
def hood(c, kind='cowl', colour=None):
    """A cowl over the head, open at the face.
    Serves: hood_rotted_open_one_side, black_executioner_hood."""
    if kind != 'cowl':
        return UNBUILT
    c.p['hood'] = 'cowl'


@part('garment', phases=('shape', 'build'))
def veil(c, kind='nun', trail=0.5):
    """A nun's veil: a close hood with a soiled wimple band framing the face, falling down the
    back to the floor and trailing behind. Leaves site 'veil_trail'.
    Serves: silt_filled_veil_dragging, wedding_veil_twisted_into_noose."""
    if kind != 'nun':
        return UNBUILT
    if c.phase == 'shape':
        c.p['hood'] = 'none'
        return
    cl = c.mat('cloth')
    sa, sb, sh = hood_shell(c, cl, scale=1.22, open_d=0.85, open_lo=1.3, open_hi=0.62, drape=1.25, tag='veil')
    hc, (a, b, h) = c.sites['head']
    band = [hc + Vector((sa * 0.93 * math.cos(FRONT + d), sb * 0.93 * math.sin(FRONT + d) + 0.004, h * 0.6 * math.cos(d * 1.6)))
            for d in [x / 6 * 1.4 - 0.7 for x in range(7)]]
    c.add(tube(band, [0.007] * 7, sides=8), c.mat('bone', ), 'veil', subd=1)
    rows = []
    zs = [hc.z + sh * 0.6 - k * 0.07 for k in range(30)]
    zs = [z for z in zs if z > 0.02] + [0.02]
    bm = bmesh.new()
    cols = 9
    for i, z in enumerate(zs):
        row = []
        for j in range(cols):
            d = math.pi + (j / (cols - 1) - 0.5) * (1.3 + 0.5 * i / len(zs))
            p, n = c.outer(z, d, 0.016 + 0.01 * i / len(zs))
            if z > 0.835 * c.p['height']:
                p = hc + Vector((sa * 1.05 * math.cos(FRONT + d), sb * 1.05 * math.sin(FRONT + d), z - hc.z))
            row.append(bm.verts.new(p))
        rows.append(row)
    for k in range(1, 8):  # the trail along the floor behind
        row = []
        for j in range(cols):
            last = rows[-1][j].co
            row.append(bm.verts.new(Vector((last.x * (1 + 0.04 * k), last.y + trail * k / 7, 0.012))))
        rows.append(row)
    for i in range(len(rows) - 1):
        for j in range(cols - 1):
            bm.faces.new((rows[i][j], rows[i + 1][j], rows[i + 1][j + 1], rows[i][j + 1]))
    end = rows[-1][cols // 2].co.copy()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    c.add_mesh(solidify(gb.finish(bm, role=cl, subd=1), 0.006), 'veil')
    c.sites['veil_trail'] = (Vector((end.x, end.y - 0.12, 0.0)), Vector((0, 1, 0)))


@part('garment', phases=('shape', 'build'))
def coat(c, kind='naval', buttons=8, trim='accent', **kw):
    """A coat over the torso and arms. naval: knee-length, double-breasted brass buttons, trim at
    collar and cuffs.
    Serves: buttoned_naval_coat, page_boy_velvet_doublet, waxed_leather_coat_split,
    sequined_costume_bloodied, gravediggers_waistcoat, waistcoat_buttons_popping, burned_rag_clothes,
    potters_smock_fused_on, patched_tailcoat, coat_pockets_full_of_teeth, newspaper_stuffed_in_coat,
    fur_parka_matted_with_blood."""
    if kind != 'naval':
        return UNBUILT
    if c.phase == 'shape':
        c.p['top'] = 'coat'
        c.p['coat_len'] = 0.3
        return
    brass = c.mat(trim, 'metal')
    rows = int(buttons) // 2
    for k in range(rows):
        z = c.anchor('belly')[0].z - 0.04 + k * 0.034
        for sg in (1, -1):
            p, n = c.outer(z, sg * 0.42, 0.004)
            c.add(blob(p, (0.0062, 0.003, 0.0062), rot=frame(n), u=10, v=6), brass, 'button')
    for s in 'lr':
        pts, radii = c.limbs[f'{s}_arm']
        i = len(pts) - 2
        cuff = ring(Vector(), 1, 1, n=16)
        a, b2 = pts[i], pts[i + 1]
        tan = (b2 - a).normalized()
        M = frame(tan)
        loop = [a + M @ Vector((q.x * (radii[i] + 0.015), 0, q.y * (radii[i] + 0.015))) for q in cuff]
        c.add(tube(loop, [0.006] * len(loop), sides=6, cap_start=False, cap_end=False), brass, 'trim')
    nk, _n = c.anchor('neck')
    collar = [Vector((0.06 * c.p['girth'] * math.cos(t), 0.05 * c.p['girth'] * math.sin(t) + 0.004, nk.z - 0.028))
              for t in [FRONT + 0.5 + (TAU - 1.0) * k / 16 for k in range(17)]]
    c.add(tube(collar, [0.008] * 17, sides=6), c.mat('cloth'), 'coat', subd=1)


@part('garment')
def apron(c, colour='#8a7a5c', kind=None):
    """An apron over the skirt front, tied at the waist, with a patch pocket. Leaves site
    'apron_pocket'.
    Serves: fish_eaten_apron_pocket, belly_split_under_leather_apron, blood_soaked_loincloth,
    leather_apron_burned_into_chest, apron_with_grey_porridge_crust, blood_stiff_apron."""
    if kind is not None:
        return UNBUILT
    m = c.mat(colour, 'cloth')
    H = c.p['height']
    zs = [0.58 * H - (0.58 - 0.24) * H * k / 10 for k in range(11)]
    ds = [-0.95 + 1.9 * j / 10 for j in range(11)]
    bm = bmesh.new()
    grid = [[bm.verts.new(c.outer(z, d * (1 + 0.15 * i / 10), 0.01)[0]) for d in ds] for i, z in enumerate(zs)]
    for i in range(10):
        for j in range(10):
            bm.faces.new((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    c.add_mesh(solidify(gb.finish(bm, role=m, subd=1), 0.005), 'apron')
    pz = [0.46 * H - 0.09 * H * k / 4 for k in range(5)]
    pd = [0.2 + 0.36 * j / 4 for j in range(5)]
    bm = bmesh.new()
    grid = [[bm.verts.new(c.outer(z, d * (1 + 0.15 * (0.58 * H - z) / (0.34 * H)), 0.018)[0]) for d in pd] for z in pz]
    for i in range(4):
        for j in range(4):
            bm.faces.new((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    c.add_mesh(solidify(gb.finish(bm, role=m, subd=0), 0.004), 'apron')
    wz = 0.585 * H
    band = [c.outer(wz, d, 0.012)[0] for d in [k * TAU / 24 for k in range(25)]]
    c.add(tube(band, [0.005] * 25, sides=6, cap_start=False, cap_end=False), m, 'apron')
    c.sites['apron_pocket'] = c.outer(0.42 * H, 0.38, 0.02)


# ---------------------------------------------------------------------------- headgear

@part('garment', phases=('shape', 'build'))
def diving_helmet(c, colour='accent', crack=1):
    """A brass diving helmet with a front porthole and two side ports, glass full of murky water,
    a bolted corselet on the shoulders, and a crack across the front glass.
    Serves: cracked_brass_diving_helmet."""
    if c.phase == 'shape':
        c.p['head_cover'] = 'helmet'
        return
    hc, (a, b, h) = c.sites['head']
    hc = hc + Vector((0, c.p['face_forward'], 0))
    R = max(a, b, h) * 1.58
    brass = c.mat(colour, 'metal')
    glass = c.mat('#3e5a46', 'glass')
    shell = gb.finish(blob(hc + Vector((0, 0, 0.01)), (R, R, R * 1.05), u=32, v=20), role=brass, subd=1)
    cut = bmesh.new()
    ports = [(Vector((0, -1, 0)), R * 0.58), (Vector((1, 0, 0)), R * 0.32), (Vector((-1, 0, 0)), R * 0.32)]
    for d, r in ports:
        blob_into(cut, hc + d * R, (r, r, r) if d.y == 0 else (r, r, r), rot=frame(d), u=20, v=10)
    for f in cut.faces:
        f.material_index = brass
    shell = gb.boolean_cut(solidify(shell, 0.006), cut)
    c.add_mesh(shell, 'helmet')
    for d, r in ports:
        M = frame(d)
        plane = hc + d * R * (0.83 if d.y else 0.95)
        rr = r * 0.97
        loop = [plane + M @ Vector((rr * math.cos(t), 0, rr * math.sin(t))) for t in [TAU * k / 28 for k in range(29)]]
        c.add(tube(loop, [0.0085 if d.y else 0.006] * 29, sides=8, cap_start=False, cap_end=False), brass, 'helmet', subd=1)
        c.add(blob(plane - d * 0.002, (rr, 0.003, rr), rot=M, u=24, v=8), glass, 'glass')
        for k in range(6 if d.y else 4):
            t = TAU * k / (6 if d.y else 4) + 0.3
            c.add(blob(plane + M @ Vector((rr * 1.12 * math.cos(t), 0.004, rr * 1.12 * math.sin(t))), (0.006, 0.006, 0.006), u=8, v=6), brass, 'bolt')
        if d.y and crack:
            c.sites['helmet_glass'] = (plane, d)
            hi = c.mat('#d8e6dc', 'glass', alpha=0.9, emit=(0.5, 0.6, 0.55), strength=0.6)
            o = plane + d * 0.004 + M @ Vector((rr * 0.25, 0, rr * 0.35))
            for br in range(4):
                p, pts = o, [o]
                ang = br * 1.6 + 0.4
                for s in range(5):
                    ang += c.rng.uniform(-0.6, 0.6)
                    p = p + M @ Vector((math.cos(ang), 0, math.sin(ang))) * rr * 0.17
                    pts.append(p)
                c.add(tube(pts, [0.0016] * len(pts), sides=4), hi, 'glass')
    c.add(tube([hc + Vector((0, 0.02, R * 1.0)), hc + Vector((0, 0.03, R * 1.12))], [0.012, 0.01], sides=10), brass, 'helmet', subd=1)
    nk = c.anchor('neck')[0]
    g = c.p['girth']
    corselet = gb.lathe([(nk.z - 0.11, 0.17 * g), (nk.z - 0.07, 0.15 * g), (nk.z - 0.035, 0.115 * g), (nk.z - 0.005, R * 0.62),
                         (nk.z + 0.012, R * 0.62)], 30,
                        lambda i, z, r, th: (r * math.cos(th), r * math.sin(th) * 0.82 + 0.005, z))
    c.add_mesh(solidify(gb.finish(corselet, role=brass, subd=1), 0.006), 'helmet')
    for k in range(12):
        t = TAU * k / 12
        c.add(blob(Vector((0.163 * g * math.cos(t), 0.163 * g * math.sin(t) * 0.82, nk.z - 0.1)), (0.007,) * 3, u=8, v=6), brass, 'bolt')


@part('face', phases=('shape', 'build'))
def face_pressed(c, at='helmet_glass', colour='fluid'):
    """The face pushed forward against the helmet glass, flesh flattened and blood-dark where it touches.
    Serves: face_pressed_to_glass."""
    if c.phase == 'shape':
        c.p['face_forward'] = 0.022
        return
    if at not in c.sites:
        return UNBUILT
    plane, d = c.sites[at]
    M = frame(d)
    m = c.mat(colour, 'skin')
    c.add(lump(c.rng, plane - d * 0.009, (0.034, 0.005, 0.034), rot=M, amp=0.15), m, 'face', subd=1)
    nose = c.anchor('nose')[0]
    c.add(blob(Vector((nose.x, plane.y + 0.006, nose.z)), (0.013, 0.004, 0.016)), m, 'face')


@part('eye_variant', phases=('shape',))
def eye_variant(c, kind='milky', **kw):
    """Changes the eyes. milky: white, pupil-less, glowing faintly like a drowned man's.
    Serves: white_drowned_eyes, bulging_red_eyes, eyes_bulging_on_stalks, fever_red_eyes,
    eyes_burned_milky, eyes_rolling_in_carried_head, different_coloured_eyes,
    glass_eyes_slipping_down_cheeks, eyes_sunk_deep_in_skull, lidless_eyes, glass_eyelashes,
    eyes_frozen_to_ice_crystals, eye_popped_from_crushed_side."""
    if kind != 'milky' or kw:
        return UNBUILT
    c.p['eye'] = 'milky'


@part('mouth_variant')
def tongue_out(c, length=0.08, swell=1.0, colour='#7a3b4a', to=None, free=0):
    """A tongue lolling out of the mouth over the lip and down past the chin, swollen and flattened.
    Serves: swollen_tongue_to_chin, black_tongue_out, tongue_hanging_free, licking_floor_tongue_out."""
    if to or free:
        return UNBUILT
    m, n = c.anchor('mouth')
    chin, cn = c.anchor('chin')
    c.add(blob(m, (0.022, 0.008, 0.009)), c.mat('void'), 'mouth')
    pts = [m + n * -0.004, m + n * 0.01 - Z * 0.006, chin + cn * 0.004 - n * 0.008 + n * 0.02,
           chin + n * 0.02 - Z * length * 0.5, chin + n * 0.016 - Z * length]
    radii = [r * swell for r in (0.009, 0.0105, 0.0115, 0.011, 0.0075)]
    bm = flatten(tube(pts, radii, sides=12), pts, lambda i: n, 0.5)
    c.add(bm, c.mat(colour, 'wet'), 'tongue', subd=1)


# ---------------------------------------------------------------------------- hair

@part('hair')
def hair_long(c, kind='weed', length='ground', colour='#1f4a24', **kw):
    """Long hair from the scalp falling over the outer surface; weed: flat slimy ribbons that
    reach the floor and drag behind.
    Serves: weed_hair_to_ground, hair_braided_into_full_length_noose, hair_dyed_red_by_peat,
    scorched_hair_one_side, hair_standing_on_end, hair_floating_in_jar, hair_growing_through_bars,
    hair_frozen_into_spikes, hair_frozen_in_swirl, perfectly_preserved_braids, grey_hair_streaming_upward."""
    if kind != 'weed' or length != 'ground' or kw:
        return UNBUILT
    hc, (a, b, h) = c.sites['head']
    m = c.mat(colour, 'plant')
    for i in range(52):
        d = c.rng.uniform(0.85, TAU - 0.85)
        e = c.rng.uniform(0.15, 1.35)
        th = FRONT + d
        p0 = hc + Vector((a * 1.03 * math.cos(e) * math.cos(th), b * 1.03 * math.cos(e) * math.sin(th), h * 1.02 * math.sin(e)))
        pts, r_prev = [p0], math.hypot(p0.x, p0.y - hc.y)
        z = p0.z
        dz = 0.045
        while z > 0.02:
            z = max(z - dz, 0.012)
            p, _n = c.outer(z, d + 0.05 * math.sin(z * 9 + i), 0.012 + 0.01 * (i % 4) / 3)
            r = math.hypot(p.x, p.y)
            if r < r_prev * 0.92:
                k = r_prev * 0.92 / max(r, 1e-4)
                p = Vector((p.x * k, p.y * k, p.z))
                r = r_prev * 0.92
            r_prev = r
            pts.append(p)
        back = Vector((math.cos(th), math.sin(th), 0))
        for k in range(1, 4):
            pts.append(pts[-1] + (back * 0.4 + Vector((0, 1, 0))).normalized() * 0.05 + Vector((0.01 * math.sin(k + i), 0, 0)))
            pts[-1].z = 0.006
        radii = [0.0035 + 0.003 * min(1.0, k / 4) for k in range(len(pts))]
        bm = flatten(tube(pts, radii, sides=6), pts, lambda j, th=th: Vector((math.cos(th), math.sin(th), 0)), 0.3)
        c.add(bm, m, 'hair')


@part('hair')
def beard(c, kind='rope', length=0.3, **kw):
    """A beard fused into one twisted, dripping rope from the chin down over the chest and belly.
    Leaves site 'beard_tip'.
    Serves: beard_fused_into_dripping_rope, beard_singed_to_stubble, icicles_hanging_from_beard,
    beard_frozen_solid_to_belt."""
    if kind != 'rope':
        return UNBUILT
    chin, n = c.anchor('chin')
    m = c.mat('#2a241e', 'wet')
    centre = [chin + n * 0.006]
    z = chin.z
    while z > chin.z - length:
        z -= 0.025
        p, nn = c.outer(z, 0.0, 0.016)
        centre.append(p if z < c.anchor('neck')[0].z else centre[-1] + Vector((0, -0.004, -0.025)))
    for s in range(3):
        pts = []
        for i, q in enumerate(centre):
            a = s * TAU / 3 + i * 1.1
            rr = 0.009 * (1 - 0.5 * i / len(centre))
            pts.append(q + Vector((rr * math.cos(a), rr * math.sin(a) * 0.6, 0)))
        c.add(tube(pts, [0.0085 * (1 - 0.6 * i / len(pts)) for i in range(len(pts))], sides=7), m, 'beard', subd=1)
    c.sites['beard_tip'] = (centre[-1], Vector((0, -1, 0)))
    c.add(blob(chin + n * 0.004, (0.03, 0.012, 0.014)), m, 'beard', subd=1)


# ---------------------------------------------------------------------------- creatures that live on them

@part('creature')
def crab(c, at='l_eye', colour='accent'):
    """A crab living in an eye socket: carapace jammed in, legs gripping the face, claws raised.
    Serves: crab_in_left_eye_socket."""
    e, n = c.anchor(at)
    M = frame(n)
    m = c.mat(colour, 'wet')
    o = e + n * 0.007

    def L(x, y, z):
        return o + M @ Vector((x, y, z))
    c.add(lump(c.rng, o, (0.022, 0.009, 0.017), rot=M, amp=0.1), m, 'crab', subd=1)
    for sg in (1, -1):
        for k in range(3):
            zz = (k - 1) * 0.009
            c.add(tube([L(sg * 0.016, 0.0, zz), L(sg * 0.03, 0.012, zz + 0.006), L(sg * 0.042, -0.006, zz - 0.002)],
                       [0.0028, 0.0022, 0.0009], sides=5), m, 'crab')
        el, cl = L(sg * 0.024, 0.016, 0.02), L(sg * 0.018, 0.03, 0.028)
        c.add(tube([L(sg * 0.012, 0.004, 0.012), el, cl], [0.0035, 0.0038, 0.004], sides=6), m, 'crab')
        c.add(lump(c.rng, cl + M @ Vector((0, 0.006, 0.006)), (0.008, 0.006, 0.012), rot=M, amp=0.15), m, 'crab', subd=1)
        c.add(tube([cl + M @ Vector((sg * 0.003, 0.008, 0.012)), cl + M @ Vector((sg * 0.006, 0.012, 0.024))], [0.003, 0.0008], sides=5), m, 'crab')
        c.add(tube([L(sg * 0.006, 0.006, 0.012), L(sg * 0.008, 0.012, 0.02)], [0.0012, 0.0012], sides=4), m, 'crab')
        c.add(blob(L(sg * 0.008, 0.012, 0.021), (0.0022,) * 3, u=6, v=4), c.mat('pupil'), 'crab')


@part('creature')
def eel(c, count=3, at='wound_hole', colour='accent'):
    """Eels half in, half out of a hole in the body, their heads hanging down, mouths open.
    Serves: three_eels_hanging_from_hole."""
    if at not in c.sites:
        return UNBUILT
    pos, n, r = c.sites[at]
    M = frame(n)
    m = c.mat(colour, 'wet')
    for k in range(int(count)):
        lat = M @ Vector(((k - (count - 1) / 2) * r * 0.55, 0, c.rng.uniform(-0.3, 0.3) * r))
        L = c.rng.uniform(0.2, 0.32)
        pts = [pos - n * 0.035 + lat]
        for i in range(1, 12):
            u = i / 11
            p = pos + lat * (1 + 1.4 * u) + n * (0.02 + 0.05 * math.sin(min(u * 2.2, 1.0) * math.pi / 2)) - Z * L * u ** 1.4
            p += M @ Vector((0.012 * math.sin(u * 9 + k), 0, 0))
            pts.append(p)
        radii = [0.0095, 0.0105, 0.011, 0.011, 0.0105, 0.01, 0.0095, 0.009, 0.0088, 0.0085, 0.0085, 0.0078]
        c.add(tube(pts, radii, sides=10), m, 'eel', subd=1)
        head, d = pts[-1], (pts[-1] - pts[-2]).normalized()
        hm = frame(d)
        c.add(blob(head + d * 0.008, (0.009, 0.016, 0.0075), rot=hm), m, 'eel', subd=1)
        c.add(blob(head + d * 0.022, (0.006, 0.006, 0.0025), rot=hm), c.mat('void'), 'eel')
        for sg in (1, -1):
            c.add(blob(head + d * 0.01 + hm @ Vector((sg * 0.008, 0, 0.003)), (0.0018,) * 3, u=6, v=4), c.mat('#d8d0a0', 'wet'), 'eel')


@part('creature')
def leech(c, count=7, at='neck', colour='fluid'):
    """Fat leeches clamped to the neck, swollen with blood, glistening.
    Serves: blood_fat_leeches_on_neck."""
    if at != 'neck':
        return UNBUILT
    m = c.mat(colour, 'wet')
    for k in range(int(count)):
        t = c.rng.uniform(0.15, 0.9)
        a0 = c.rng.uniform(-1.6, 1.6)
        pts, radii = [], []
        for i in range(6):
            u = i / 5
            p, nn, _ = c.on_limb('neck', t - 0.18 * u, a0 + 0.35 * u, off=0.004 + 0.003 * math.sin(math.pi * u))
            pts.append(p)
            radii.append(0.004 + 0.0055 * math.sin(math.pi * (0.15 + 0.75 * u)))
        c.add(tube(pts, radii, sides=8), m, 'leech', subd=1)


# ---------------------------------------------------------------------------- impaled and bound

@part('prosthetic')
def impaled(c, kind='washboard', at='chest'):
    """An object driven into the body. washboard: frame and corrugated board through the chest
    like a shield, posts out of the back, a raw ring at the entry. Leaves site 'washboard'.
    Serves: washboard_driven_through_chest, spade_blade_cleaving_skull, ice_axe_through_thigh,
    ice_shards_through_body, mammoth_tusk_through_torso, giant_body_pierced_by_tiny_swords."""
    if kind != 'washboard' or at != 'chest':
        return UNBUILT
    wood = c.mat('accent', 'matte')
    zinc = c.mat('#9a9a8e', 'metal')
    pos, n = c.anchor('chest')
    o = pos + Vector((0, -0.035, -0.05))
    R = Matrix.Rotation(math.radians(-28), 3, 'X')

    def X(x, y, z):
        return o + R @ Vector((x, y, z))
    W, Ht = 0.095, 0.16
    for sg in (1, -1):
        c.add(gb.box(X(sg * W, 0.03, -0.02), (0.011, 0.011, Ht + 0.06)), wood, 'board', subd=0)
    c.add(gb.box(X(0, 0.03, Ht + 0.02), (W + 0.011, 0.011, 0.022)), wood, 'board', subd=0)
    ridges = []
    for k in range(16):
        z = Ht - 0.02 - k * 0.02
        ridges.append(X(0, 0.026, z))
        c.add(tube([X(-W, 0.026, z), X(W, 0.026, z)], [0.0055, 0.0055], sides=8), zinc, 'board')
    c.add(gb.box(X(0, 0.038, Ht * 0.25), (W, 0.004, Ht * 0.85)), wood, 'board', subd=0)
    for sg in (1, -1):  # the post ends burst out of her back
        b = c.outer(pos.z - 0.03, math.pi - sg * 0.35, 0.0)[0]
        c.add(gb.box(b + Vector((0, 0.02, 0)), (0.011, 0.03, 0.011), (0.3, 0, 0)), wood, 'board')
        for j in range(5):
            a = TAU * j / 5
            c.add(lump(c.rng, b + Vector((0.018 * math.cos(a), 0.0, 0.018 * math.sin(a))), (0.007, 0.006, 0.007), amp=0.4),
                  c.mat('raw', hex='#6a1414'), 'wound')
    raw = c.mat('raw', hex='#5a1012')
    for k in range(14):
        x = -W - 0.01 + (2 * W + 0.02) * k / 13
        p, nn = c.outer(pos.z - 0.06, x / 0.13, 0.0)
        c.add(lump(c.rng, p, (0.009, 0.007, 0.008), amp=0.45), raw, 'wound')
    c.sites['washboard'] = [(r, R @ Vector((0, -1, 0))) for r in ridges]


@part('prosthetic')
def hook(c, at='lower_lip', size=0.05):
    """A fish hook through the lower lip: the point out above the lip, the shank hanging, an eye
    for the line. Leaves site 'hook_eye'.
    Serves: hook_through_lower_lip, cadaver_hook_in_own_back."""
    if at != 'lower_lip':
        return UNBUILT
    lip, n = c.anchor(at)
    k = size / 0.05
    steel = c.mat('#4a4a46', 'metal')
    pts = [lip + n * 0.006 + Z * 0.009 * k, lip + n * 0.002 + Z * 0.003, lip - n * 0.002 - Z * 0.006 * k,
           lip + n * 0.008 - Z * 0.014 * k, lip + n * 0.018 - Z * 0.01 * k, lip + n * 0.022 - Z * 0.03 * k]
    c.add(tube(pts, [0.0006, 0.0018, 0.0022, 0.0022, 0.0022, 0.0022], sides=6), steel, 'hook')
    c.add(blob(pts[-1] - Z * 0.003, (0.0035, 0.0012, 0.0035), rot=frame(Vector((1, 0, 0)))), steel, 'hook')
    c.add(lump(c.rng, lip + n * 0.002, (0.008, 0.004, 0.005), amp=0.4), c.mat('raw', hex='#8a2030'), 'wound')
    c.sites['hook_eye'] = (pts[-1] - Z * 0.005, n)


@part('prosthetic')
def rope(c, kind='line', length=0.5, end='snapped', **kw):
    """Rope, line or wire from an anchor. line: a fishing line hanging from the hook down the coat
    front, ending in a snapped, splayed end.
    Serves: snapped_line_trailing, rope_end_frayed_above_head, rope_coil_over_shoulder,
    bell_rope_around_neck, hands_spinning_hair_into_rope, wired_jaw, copper_wires_trailing,
    rope_coiled_at_waist."""
    if kind != 'line':
        return UNBUILT
    src = kw.get('from')
    start, n = c.sites['hook_eye'] if 'hook_eye' in c.sites else c.anchor(src)
    m = c.mat('#c8c0a0', 'matte')
    pts, z = [start], start.z
    for i in range(1, 12):
        z = start.z - length * i / 11
        p, _n = c.outer(z, 0.15 + 0.25 * math.sin(i * 0.5), 0.012 + 0.03 * (1 - i / 11))
        if p.y > pts[-1].y + 0.02:
            p.y = pts[-1].y + 0.02
        pts.append(p if z < c.anchor('chest')[0].z + 0.05 else start + (p - start) * 0.5 + n * 0.02)
    c.add(tube(pts, [0.0022] * len(pts), sides=5), m, 'line')
    if end == 'snapped':
        e, d = pts[-1], (pts[-1] - pts[-2]).normalized()
        for k in range(4):
            a = TAU * k / 4
            c.add(tube([e, e + d * 0.014 + Vector((0.006 * math.cos(a), 0.006 * math.sin(a), 0))], [0.0012, 0.0005], sides=4), m, 'line')


@part('prosthetic')
def net_wrap(c, cell=0.075, depth=0.012, colour='accent'):
    """A fishing net wound round the torso and arms, its tarred cords sunk into the flesh in a
    diamond lattice, a loose fold dragging from the shoulder. Leaves sites 'net_nodes', 'net_cells'.
    Serves: net_cut_deep_into_flesh."""
    m = c.mat(colour, 'wet')
    H = c.p['height']
    z0, z1 = 0.47 * H, 0.8 * H
    r_mean = c.outer(0.62 * H, 0.0)[0].length
    lines = max(8, int(round(TAU * r_mean / cell)))
    dd = TAU / lines
    s = dd / (cell * 1.25)
    cr = 0.0032
    sunk = cr - depth * 0.35
    for i in range(lines):
        for sign in (1, -1):
            pts = []
            z = z0
            while z <= z1 + 1e-6:
                d = i * dd + sign * s * (z - z0)
                pts.append(c.outer(z, d, sunk)[0])
                z += 0.024
            c.add(tube(pts, [cr] * len(pts), sides=4), m, 'net')
    nodes, cells = [], []
    vmax = int((z1 - z0) * s / dd)
    for i in range(lines):
        for v in range(vmax + 1):
            for half in (0.0, 0.5):
                u = i + half
                vv = v + half
                z = z0 + vv * dd / s
                if z0 + 0.01 < z < z1 - 0.01:
                    nodes.append(c.outer(z, u * dd, sunk + cr))
                zc = z0 + (vv + 0.5) * dd / s
                if z0 + 0.02 < zc < z1 - 0.02:
                    cells.append(c.outer(zc, u * dd, 0.0))
    c.sites['net_nodes'] = nodes
    c.sites['net_cells'] = cells
    for limb in ('l_arm', 'r_arm'):
        if limb not in c.limbs:
            continue
        for k in range(5):
            pts = [c.on_limb(limb, 0.05 + 0.85 * u, TAU * 1.5 * u + k * TAU / 5, off=-0.0015)[0] for u in [j / 12 for j in range(13)]]
            c.add(tube(pts, [cr * 0.9] * len(pts), sides=4), m, 'net')
    sh = c.anchor('l_shoulder')[0]
    for j in range(7):  # the loose fold of net dragging from the left shoulder to the floor
        for sign in (1, -1):
            pts = []
            for i in range(14):
                u = i / 13
                x = sh.x + 0.02 + 0.06 * u + sign * 0.02 * math.sin(u * 14 + j) + 0.012 * j
                pts.append(Vector((x, sh.y + 0.04 + 0.08 * u + 0.01 * j, sh.z * (1 - u) + 0.008)))
            c.add(tube(pts, [0.0026] * 14, sides=4), m, 'net')


@part('prosthetic')
def hanging_object(c, kind='cork_float', at='l_ear'):
    """Something hanging from the body. cork_float: a red-banded cork float on a short line through
    the ear lobe.
    Serves: cork_float_from_ear, tin_cup_tied_to_neck."""
    if kind != 'cork_float':
        return UNBUILT
    ear, n = c.anchor(at)
    lobe = ear + Vector((0, 0, -0.016))
    top = lobe + n * 0.012 - Z * 0.035
    c.add(tube([lobe, lobe + n * 0.006 - Z * 0.015, top], [0.0012] * 3, sides=4), c.mat('#c8c0a0', 'matte'), 'float')
    cork = c.mat('#b08a5a', 'matte')
    ctr = top - Z * 0.02
    c.add(blob(ctr, (0.011, 0.011, 0.021)), cork, 'float', subd=1)
    c.add(tube(ring(ctr, 0.0112, 0.0112, n=16), [0.0032] * 17, sides=6, cap_start=False, cap_end=False), c.mat('#a02020', 'wet'), 'float')
    c.add(tube([ctr - Z * 0.02, ctr - Z * 0.032], [0.002, 0.001], sides=4), cork, 'float')


@part('organ')
def inner_light(c, at='belly', colour='accent', power=6):
    """A lit lamp swallowed into the stomach: a glowing globe in a brass cage, plus a real point
    light so the glow spills out through translucent skin.
    Serves: lamp_glowing_in_stomach."""
    pos, n = c.anchor(at)
    ctr = pos - n * 0.065 * c.p['girth']
    rgb = c.mat(colour, 'wet')  # ensures the colour exists in the palette
    del rgb
    col = c.rgb(colour)
    glow = c.mat(colour, 'wet', emit=col, strength=30.0)
    c.add(blob(ctr, (0.03, 0.03, 0.036), u=16, v=10), glow, 'lamp')
    brass = c.mat('#8a6a2a', 'metal')
    for k in range(4):
        a = TAU * k / 4
        c.add(tube([ctr + Vector((0, 0, -0.045)), ctr + Vector((0.036 * math.cos(a), 0.036 * math.sin(a), 0)), ctr + Vector((0, 0, 0.048))],
                   [0.0025] * 3, sides=5), brass, 'lamp')
    c.add(blob(ctr + Vector((0, 0, 0.05)), (0.014, 0.014, 0.008)), brass, 'lamp')
    c.lights.append((ctr, col, float(power)))


@part('stain', phases=('shape',))
def translucent_skin(c, at='belly'):
    """Skin thinned to translucency: the belly faces get a see-through, back-lit material.
    Serves: guts_backlit_through_belly, paper_thin_skin_over_bones, translucent_belly_showing_empty_gut."""
    if at != 'belly':
        return UNBUILT
    c.p['translucent'].add(at)


@part('organ')
def gut_coils(c, at='belly', **kw):
    """Coiled intestines inside the belly, dark against whatever lights them.
    Serves: guts_backlit_through_belly, intestines_dragging_as_tail, stretched_gut_linking_halves,
    translucent_belly_showing_empty_gut."""
    if kw or at != 'belly':
        return UNBUILT
    pos, n = c.anchor(at)
    g = c.p['girth']
    ctr = pos - n * 0.06 * g
    m = c.mat('raw', hex='#3a1810')
    for loop in range(3):
        pts = []
        for i in range(40):
            u = i / 39
            a = u * TAU * 2.5 + loop * 2.1
            pts.append(ctr + Vector((0.075 * g * math.sin(a) * (0.6 + 0.4 * math.sin(u * 7 + loop)),
                                     -0.035 * g * math.cos(a * 0.7) + 0.02 * loop * g,
                                     0.05 * g * math.cos(a) * (0.7 + 0.3 * math.cos(u * 5)) + (loop - 1) * 0.022 * g)))
        c.add(tube(pts, [0.0105 * g] * 40, sides=8), m, 'guts')


@part('stain')
def stain(c, kind='scum', at='washboard', colour='#8f8f86'):
    """Something caked onto a surface. scum: grey lye scum packed in the washboard's ridges.
    Serves: grey_scum_in_ridges, bird_droppings_streaking_shoulders, stained_bonnet,
    blood_soaked_loincloth, ink_stained_fingers, bloodied_handkerchief, bandages_stained_through,
    bloodied_cuirass_collar, sequined_costume_bloodied, coal_dust_in_wounds,
    soot_black_from_head_to_toe, blood_stiff_apron, tall_toque_stained, fingers_bloody_from_playing,
    dried_blood_down_temples, rust_stains_on_skin, fur_parka_matted_with_blood,
    bandages_rotting_with_brown_seepage, papal_robes_soaked_with_pus."""
    if kind != 'scum' or at not in c.sites:
        return UNBUILT
    m = c.mat(colour, 'matte')
    ridges = c.sites[at]
    for k in range(46):
        p, n = ridges[c.rng.randrange(len(ridges) - 1)]
        q = p + Vector((c.rng.uniform(-0.085, 0.085), 0, 0)) + n * 0.004 - Z * 0.008
        c.add(lump(c.rng, q, (c.rng.uniform(0.006, 0.018), 0.004, 0.005), amp=0.4, u=10, v=6), m, 'scum')


@part('deform', phases=('shape', 'build'))
def slough(c, at='fingertips', drop=None):
    """Soft flesh sloughing off: the finger flesh ends early in a drooping, loose sleeve of skin.
    Serves: sloughed_soft_fingertips, cheek_flesh_sliding_off_bone."""
    if at != 'fingertips':
        return UNBUILT
    if c.phase == 'shape':
        c.p['finger_flesh'] = min(c.p['finger_flesh'], 0.5)
        return
    skin = c.mat('skin')
    for s in 'lr':
        for pts, radii, nf in c.fingers.get(s, []):
            e, d = pts[nf], (pts[nf] - pts[nf - 1]).normalized()
            c.add(tube([e - d * 0.003, e + d * 0.004 - Z * 0.004, e + d * 0.006 - Z * 0.011],
                       [radii[nf] * 1.15, radii[nf] * 1.3, radii[nf] * 0.8], sides=6, cap_end=False), skin, 'slough')


@part('deform')
def flesh_bulge(c, pattern='net'):
    """Flesh bulging out between cords, one swollen diamond per net cell.
    Serves: flesh_bulging_in_diamonds."""
    if pattern != 'net':
        return UNBUILT
    # No extra geometry: the skin itself swells between the cords (the assembler's skin pass
    # displaces skin vertices by these fields and fades them to zero against the cords).
    c.sites.setdefault('bulges', [])
    for p, _n in c.sites.get('net_cells', []):
        c.sites['bulges'].append((p, 0.022, c.rng.uniform(0.006, 0.009)))


@part('fluid')
def fat_bulge(c, at='forearms', colour='#f2e7b5'):
    """Yellow-white fat bulging out of skin splits in wet lobes.
    Serves: fat_bulging_through_splits."""
    m = c.mat(colour, 'wet')
    for _p, _n, centre in c.sites.get('skin_split', []):
        for i in (2, 3, 4, 5, 6):
            pc, n, tan, w = centre[i]
            M = frame(n, up=tan)
            k = math.sin(math.pi * i / 8)
            c.add(lump(c.rng, pc + n * 0.0035 * k, (0.0045 * k + 0.002, 0.004 * k + 0.001, 0.008), rot=M, amp=0.35, u=10, v=6), m, 'fat')


@part('skin', phases=('shape',))
def skin_texture(c, kind='wrinkle', colour='body', **kw):
    """Changes the skin's surface. wrinkle: the fine ridged pucker of skin left too long in water.
    Serves: bath_wrinkled_white_skin, grey_sponge_lung_hanging, tanned_leather_skin,
    entirely_skinless_red_muscle, dried_flesh_showing_through_gaps, gravy_skin_wrinkling_on_surface."""
    if kind != 'wrinkle' or kw:
        return UNBUILT
    c.p['skin_style'].add('wrinkle')
