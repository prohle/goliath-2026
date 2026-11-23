# GOLIATH creature assembler (task 3.7). Every bestiary creature is built as
#   base family (by archetype) -> shape parts -> base mesh -> feature parts -> palette -> size.
# The token -> part map is parsed from design/parts-map.md; the parts live in blender/parts.py.
#   blender -b --python blender/build_creatures.py                 # build all 100, export the built themes
#   blender -b --python blender/build_creatures.py -- --ids 1-10   # build a subset
# A part the map names but parts.py does not define yet is skipped and counted: today only
# The Drowned (ids 1-10) are fully built; the other 90 are stubs (base + palette + whichever of
# their parts already exist) and are not exported.
import inspect
import json
import math
import os
import random
import re
import sys
import time
import traceback

import bmesh
import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import ghost_bodies as gb  # noqa: E402
import parts as P  # noqa: E402
import parts_themes  # noqa: E402,F401  (registers the parts for ids 11-100 and the variants)

REPO = gb.REPO
FRONT = gb.FRONT
TAU = gb.TAU
BUILT_THEMES = ('The Drowned', 'The Hanged', 'The Plague-Dead', 'The Dismembered', 'The Buried Alive',
                'The Burned', 'The Starved', 'The Anatomised', 'The Frozen', 'The Grand Dead')

# ---------------------------------------------------------------------------- the map

def _value(v):
    v = v.strip()
    try:
        return float(v)
    except ValueError:
        return v


def parse_expr(expr):
    out = []
    for name, args in re.findall(r'([a-z_]+)\(([^)]*)\)', expr):
        kw = {}
        for a in filter(None, (s.strip() for s in args.split(','))):
            k, v = a.split('=', 1)
            kw[k.strip()] = _value(v)
        out.append((name, kw))
    return out


def load_map():
    with open(os.path.join(REPO, 'design', 'parts-map.md'), encoding='utf-8') as f:
        md = f.read()
    return {tok: parse_expr(expr) for _id, tok, expr in
            re.findall(r'^\| (\d+) \| `([a-z0-9_]+)` \| (.+) \|$', md, re.M)}


def load_bestiary():
    with open(os.path.join(REPO, 'data', 'bestiary.json'), encoding='utf-8') as f:
        return json.load(f)['creatures']


# ---------------------------------------------------------------------------- base families

# base family defaults; every archetype maps to one base plus proportion overrides
BASES = {
    'figure_stout': dict(girth=1.18, shoulder=1.12, top='shirt', bottom='trousers', belly=0.02),
    'figure_lean': dict(girth=0.9, shoulder=0.96, top='shirt', bottom='trousers'),
    'figure_gown': dict(girth=0.98, shoulder=0.9, female=1, top='bodice', bottom='skirt'),
    'figure_child': dict(height=0.82, head=1.32, girth=0.86, shoulder=0.82, top='smock', bottom='none'),
    'robed': dict(top='robe', bottom='robe', hood='cowl'),
    'gaunt': dict(girth=0.62, shoulder=0.92, height=1.08, top='none', bottom='rag'),
    'skeletal': dict(girth=0.5, skin_key='bone', head_kind='skull', top='none', bottom='none'),
    'wrapped': dict(girth=0.92, skin_style='wraps', top='none', bottom='none'),
    'split_pair': dict(girth=0.85, twin=1),
    'crawler': dict(girth=0.9, crawl=1, top='shirt', bottom='none'),
    'maggot': dict(special='maggot'),
    'lump': dict(special='lump'),
    'mound': dict(special='mound'),
    'tree': dict(special='tree'),
    'wraith': dict(top='robe', bottom='robe', hover=0.25, hood='none', tatter=1),
}

ARCHETYPES = {
    'seafarer': ('figure_stout', {}), 'labourer': ('figure_stout', dict(shoulder=1.2)),
    'craftsman': ('figure_stout', {}), 'soldier': ('figure_stout', dict(top='coat', height=1.04)),
    'giant': ('figure_stout', dict(girth=1.35, height=1.15)),
    'felon': ('figure_lean', {}), 'scholar': ('figure_lean', dict(top='coat', hunch=0.12)),
    'performer': ('figure_lean', dict(top='coat')), 'wayfarer': ('figure_lean', dict(top='coat')),
    'charred': ('figure_lean', dict(top='none')), 'buried': ('figure_lean', {}),
    'specimen': ('figure_lean', dict(top='none')),
    'goodwife': ('figure_gown', {}), 'gentry': ('figure_gown', dict(height=1.04)),
    'frozen_maiden': ('figure_gown', dict(girth=0.9)), 'dinner_lady': ('figure_gown', dict(girth=1.4)),
    'child': ('figure_child', {}),
    'cleric': ('robed', {}), 'crone': ('robed', dict(hunch=0.3, height=0.92)),
    'starveling': ('gaunt', {}),
    'skeleton': ('skeletal', {}), 'bone_organ': ('skeletal', dict(hunch=0.25)),
    'wrapped': ('wrapped', {}), 'beast_mummy': ('wrapped', dict(height=1.12)),
    'split_body': ('split_pair', {}), 'crawler': ('crawler', {}), 'infested': ('maggot', {}),
    'assemblage': ('lump', {}), 'grave_mound': ('mound', {}), 'tree': ('tree', {}),
    'banshee': ('wraith', {}),
}

# Per-creature dressing for the built themes: which palette colour is skin and which is cloth,
# read from each record's text.colour line, plus the pose its gait implies.
DRESS = {
    1: dict(skin='body', cloth='#4a4438', top='none', arms='wide'),          # bruised green-white skin
    2: dict(cloth='body', arms='lurch'),                                     # drowned blue-grey habit
    3: dict(skin='body', cloth='#3a3428', arms='hang'),                     # silt-brown skin
    4: dict(skin='body', cloth='#7f93a2', arms='hang'),                     # waxy white skin, sodden smock
    5: dict(cloth='body', skin='#8d9890', arms='behind'),                   # navy gone black-green
    6: dict(cloth='body', skin='#6a4a6a', top='suit', arms='wide'),                     # canvas suit, face drowned purple
    7: dict(skin='body', cloth='#3a3530', top='none', arms='bound'),        # grey-blue flesh
    8: dict(skin='body', cloth='#4e463e', arms='scrub'),                    # lye-grey skin
    9: dict(skin='body', cloth='#5f5226', top='coat_open', arms='wide'),    # peat-brown skin, oilskin
    10: dict(cloth='body', skin='#b8b0a8', arms='folded', hover=0.035, feet=0),     # sodden black habit
    # The Hanged
    11: dict(skin='body', cloth='#3a3226', arms='hang'),
    12: dict(cloth='body', skin='#c8b4ac', arms='folded'),
    13: dict(skin='body', cloth='#4a4036', arms='out'),
    14: dict(skin='#9a7a68', cloth='body', top='none', arms='wide'),
    15: dict(skin='body', cloth='#2a2018', top='none', arms='hang'),
    16: dict(skin='body', cloth='#4a5236', arms='lurch'),
    17: dict(skin='body', cloth='accent', arms='hang'),
    18: dict(skin='body', cloth='#2a2420', arms='wide'),
    19: dict(skin='#a09a90', cloth='#8a2a22', top='coat', arms='hang'),
    20: dict(skin='body', cloth='#5a4a3a', female=1, top='bodice', bottom='skirt'),
    # The Plague-Dead
    21: dict(cloth='body', skin='#7a8a6a', arms='hang'),
    22: dict(skin='body', cloth='#6a5a4a', arms='out'),
    23: dict(skin='#9a8a70', cloth='#5a4a38', arms='lurch', hunch=0.35),
    24: dict(skin='body', cloth='#d8d0b8', arms='hang'),
    25: dict(base='figure_lean', skin='body', cloth='#5a4a6a', top='coat', arms='folded'),
    26: dict(skin='body', cloth='accent', arms='lurch', hunch=0.25),
    27: dict(skin='body', cloth='#8a8270', arms='hang'),
    28: dict(base='figure_lean', skin='body', cloth='#5a4a3a', top='none', bottom='none', arms='hang'),
    29: dict(skin='body', cloth='#2a2a30', arms='hang'),
    30: dict(skin='body', arms='wide'),
    # The Dismembered
    31: dict(skin='body', cloth='#5a4a3a'),
    32: dict(base='figure_gown', skin='body', cloth='accent', arms='wide'),
    33: dict(skin='#a89888', cloth='#5a2a2a', arms='hang'),
    34: dict(base='figure_stout', skin='body', cloth='#4a3a2a', top='none', arms='lurch'),
    35: dict(skin='body'),
    36: dict(skin='body', cloth='#4a4038'),
    37: dict(base='figure_lean', skin='body', cloth='accent', female=1, top='shirt', bottom='none'),
    38: dict(skin='body', cloth='#2a2622', hunch=0.2, arms='lurch'),
    39: dict(skin='body', cloth='#4a3e32', top='none', arms='wide'),
    40: dict(skin='body', cloth='#4a3a3a', arms='hang'),
    # The Buried Alive
    41: dict(skin='body', cloth='#c8c0a8', top='none', bottom='none', arms='reach'),
    42: dict(skin='#9a9a90', cloth='#3a3028', arms='hang'),
    43: dict(skin='body', cloth='#4a3a2a', arms='wide'),
    44: dict(base='figure_gown', skin='body', cloth='#e8e4d8', top='none'),
    45: dict(skin='body', cloth='#4a3e30', arms='lurch'),
    46: dict(skin='body', cloth='#2a2418', female=1, top='none', bottom='rag', arms='hang'),
    47: dict(cloth='body', skin='#b8a088', arms='wide'),
    48: dict(skin='body'),
    49: dict(skin='body', cloth='#b08a90', arms='folded'),
    50: dict(skin='body', arms='wide'),
    # The Burned
    51: dict(skin='body', cloth='#1a1410', bottom='rag'),
    52: dict(base='figure_gown', skin='body', cloth='#3a2a20', top='none', hunch=0.25, arms='behind'),
    53: dict(skin='body', cloth='#3a2a4a', arms='wide'),
    54: dict(skin='body', cloth='#1e1a18', arms='lurch', hunch=0.2),
    55: dict(base='figure_stout', skin='body', cloth='#e0d8c8', belly=0.05, arms='wide'),
    56: dict(skin='body', cloth='#3a3632', top='none', arms='wide'),
    57: dict(skin='body', cloth='#c8c0b0', arms='folded'),
    58: dict(skin='body', cloth='#5a4030', arms='wide'),
    59: dict(skin='body', cloth='#3a3a40', top='coat', arms='hang'),
    60: dict(skin='body', cloth='accent', female=1, top='none', arms='wide'),
    # The Starved
    61: dict(skin='body', cloth='#4a4a38'),
    62: dict(skin='body', cloth='#5a5a52'),
    63: dict(skin='body', cloth='#5a4a3a', arms='hang'),
    64: dict(base='figure_gown', skin='body', cloth='#4a3a2a', top='none', hunch=0.3, arms='lurch'),
    65: dict(skin='body', cloth='#e0d8c8', belly=0.03, arms='wide'),
    66: dict(skin='#d8d0b0', cloth='#8a6a40', arms='folded'),
    67: dict(skin='body', cloth='#1a1a1a', arms_l='fiddle', arms_r='bow'),
    68: dict(skin='body', cloth='#2a4a6a', arms='hang'),
    69: dict(skin='body', cloth='#1a1a20', bottom='trousers', top='coat'),
    70: dict(base='figure_child', skin='body', cloth='#7a5a4a', bottom='trousers'),
    # The Anatomised
    71: dict(skin='body', cloth='#3a3a38', arms='wide'),
    72: dict(cloth='body', skin='#c8b8a8', top='coat', arms='folded'),
    73: dict(skin='body', cloth='#3a2a2a', arms='hang'),
    74: dict(skin='body', cloth='#3a3a3a', top='coat'),
    75: dict(cloth='body', skin='#a89880', arms='lurch', hunch=0.2),
    76: dict(skin='body', cloth='#d8d0c8', female=1, arms='wide'),
    77: dict(base='figure_gown', skin='body', cloth='#e8e0d0', top='none', arms='hang'),
    78: dict(skin='body', cloth='accent', top='shirt'),
    79: dict(base='figure_lean', skin='body', cloth='#4a4038', top='shirt', arms='wide'),
    80: dict(skin='body', cloth='#3a3a38', female=1, arms='wide'),
    # The Frozen
    81: dict(skin='body', cloth='#a02818', top='coat', arms='hang'),
    82: dict(skin='body', cloth='#4a5a70', arms='wide'),
    83: dict(skin='body', cloth='#5a4030', top='coat', arms='hang'),
    84: dict(skin='body', cloth='#8a7a5a', arms='behind', hunch=0.2),
    85: dict(skin='body', cloth='#3a4a7a', arms='folded'),
    86: dict(skin='body', cloth='#4a4a58', bottom='trousers', arms='wide'),
    87: dict(skin='body', cloth='#4a3a2a', arms='wide'),
    88: dict(skin='body', cloth='accent', arms='hang'),
    89: dict(skin='body', cloth='#5a5248', arms='folded'),
    90: dict(skin='body', cloth='#3a2a1e', arms='hang'),
    # The Grand Dead
    91: dict(skin='body'),
    92: dict(skin='body', arms='wide'),
    93: dict(skin='body', cloth='#5a6068', arms='raised'),
    94: dict(skin='body', arms='wide'),
    95: dict(skin='body', cloth='#4a2a14', arms='wide'),
    96: dict(skin='body', arms='spinning'),
    97: dict(base='robed', skin='body', cloth='#8a8070', hover=0.06, feet=0, arms='out', hood='none'),
    98: dict(cloth='body', skin='#b8b090'),
    99: dict(skin='body'),
    100: dict(skin='body', cloth='#3a3026', top='none', arms='hang'),
}

# wrist and elbow offsets from the shoulder (x outward, y forward is -, z) per named pose
ARM_POSES = {
    'hang': ((0.03, 0.005, -0.19), (0.045, -0.04, -0.36)),
    'wide': ((0.07, 0.0, -0.17), (0.11, -0.05, -0.33)),
    'lurch': ((0.035, -0.05, -0.17), (0.04, -0.16, -0.27)),
    'behind': ((0.025, 0.06, -0.18), (-0.06, 0.11, -0.3)),
    'scrub': ((0.03, -0.09, -0.15), (-0.02, -0.22, -0.2)),
    'folded': ((0.03, -0.03, -0.18), (-0.07, -0.12, -0.22)),
    'bound': ((0.02, 0.02, -0.19), (0.03, -0.02, -0.355)),
    'out': ((0.17, -0.04, -0.03), (0.33, -0.09, -0.01)),
    'reach': ((0.05, -0.16, -0.08), (0.04, -0.33, -0.07)),
    'forward': ((0.02, -0.18, -0.02), (0.02, -0.36, -0.02)),
    'raised': ((0.1, -0.05, 0.14), (0.14, -0.1, 0.32)),
    'boxer': ((0.06, -0.07, -0.16), (0.0, -0.2, -0.04)),
    'crossed': ((0.07, -0.06, -0.16), (-0.13, -0.12, -0.11)),
    'offer': ((0.04, -0.1, -0.15), (0.0, -0.27, -0.16)),
    'hand_to_mouth': ((0.05, -0.14, -0.11), (-0.09, -0.11, 0.1)),
    'blessing': ((0.12, -0.04, -0.07), (0.13, -0.1, 0.14)),
    'spinning': ((0.05, -0.09, -0.15), (-0.03, -0.23, -0.11)),
    'carry': ((0.06, 0.02, -0.18), (0.08, -0.12, -0.24)),
    'fiddle': ((0.12, -0.12, -0.08), (0.02, -0.2, 0.08)),
    'bow': ((0.1, -0.02, -0.15), (0.03, -0.22, -0.06)),
}

TORSO = [  # (z, rx, ry, shoulder weight) at height 1.0 and girth 1.0
    (0.44, 0.072, 0.062, 0.0), (0.47, 0.104, 0.080, 0.0), (0.51, 0.111, 0.084, 0.0),
    (0.56, 0.101, 0.077, 0.0), (0.62, 0.109, 0.080, 0.3), (0.68, 0.121, 0.083, 0.7),
    (0.735, 0.131, 0.080, 1.0), (0.775, 0.117, 0.071, 1.0), (0.805, 0.074, 0.056, 0.6),
    (0.83, 0.040, 0.038, 0.0)]


def hexrgb(h):
    h = h.lstrip('#')
    return gb.srgb_to_linear(tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)))


def scale_rgb(c, k):
    return tuple(min(1.0, x * k) for x in c)


# ---------------------------------------------------------------------------- the gross look
# Dead things at night: every palette colour is pushed down in value before it reaches a shader
# (emission is not), and every skin gets the condition of its theme - real vertex displacement
# (it survives into the glb) plus a shader bump, decay mottling and a little subsurface warmth.

DARK = dict(skin=0.42, cloth=0.38, bone=0.55, other=0.45)

# condition -> lump (amp m, freq /m), pores (amp, freq), max outward m, roughness, coat,
#              subsurface weight, decay colour (hex), decay amount, crack (voronoi) strength
CONDITIONS = {
    'bloated': dict(lump=(0.0055, 7.0), pore=(0.0011, 70.0), out=0.0025, rough=0.3, coat=0.25,
                    sss=0.25, decay='#2c3a1c', decay_amt=0.55, bruise='#3a1f33', crack=0.0),
    'charred': dict(lump=(0.0025, 14.0), pore=(0.0008, 90.0), out=0.0, rough=0.85, coat=0.0,
                    sss=0.0, decay='#0b0806', decay_amt=0.7, bruise='#5a0d08', crack=1.0),
    'tight': dict(lump=(0.0035, 16.0), pore=(0.0009, 110.0), out=0.0, rough=0.62, coat=0.05,
                  sss=0.08, decay='#4a4228', decay_amt=0.45, bruise='#2a2a30', crack=0.0),
    'frozen': dict(lump=(0.0025, 10.0), pore=(0.0008, 80.0), out=0.0, rough=0.35, coat=0.4,
                   sss=0.15, decay='#2a3a4a', decay_amt=0.5, bruise='#1e2040', crack=0.3),
    'decay': dict(lump=(0.0035, 10.0), pore=(0.0010, 80.0), out=0.0015, rough=0.5, coat=0.1,
                  sss=0.15, decay='#33361e', decay_amt=0.5, bruise='#3b1c28', crack=0.0),
    'livid': dict(lump=(0.0035, 11.0), pore=(0.0010, 85.0), out=0.0012, rough=0.48, coat=0.12,
                  sss=0.12, decay='#3a2a3e', decay_amt=0.55, bruise='#2a1430', crack=0.0),
    'earth': dict(lump=(0.005, 9.0), pore=(0.0012, 70.0), out=0.0015, rough=0.75, coat=0.05,
                  sss=0.05, decay='#2a2014', decay_amt=0.6, bruise='#2e2a1a', crack=0.25),
}
THEME_CONDITION = {'The Drowned': 'bloated', 'The Burned': 'charred', 'The Starved': 'tight',
                   'The Frozen': 'frozen', 'The Hanged': 'livid', 'The Plague-Dead': 'livid',
                   'The Buried Alive': 'earth'}


def _mix_rgb(nt, fac, a, b):
    """A colour mix that works on 4.x and 5.x (ShaderNodeMix in RGBA mode)."""
    mix = nt.nodes.new('ShaderNodeMix')
    mix.data_type = 'RGBA'
    ins = [s for s in mix.inputs if s.type == 'RGBA']
    out = next(s for s in mix.outputs if s.type == 'RGBA')
    nt.links.new(fac, mix.inputs[0])
    for sock, v in ((ins[0], a), (ins[1], b)):
        if isinstance(v, tuple):
            sock.default_value = (*v, 1)
        else:
            nt.links.new(v, sock)
    return out


def _set(bsdf, key, val):
    if key in bsdf.inputs:
        bsdf.inputs[key].default_value = val


def skin_shader(name, rgb, cond, seed, wrinkle=False):
    """Skin that is never one flat tone: fine mottle, large decay and bruise patches, pores and
    lumps in the bump, voronoi cracks for the charred, subsurface warmth for the fleshy."""
    k = CONDITIONS[cond]
    mat = gb.principled(name, rgb, rough=k['rough'], coat=k['coat'])
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    _set(bsdf, 'Subsurface Weight', k['sss'])
    _set(bsdf, 'Subsurface Radius', (1.0, 0.3, 0.15))
    _set(bsdf, 'Subsurface Scale', 0.012)
    tc = nt.nodes.new('ShaderNodeTexCoord')
    mp = nt.nodes.new('ShaderNodeMapping')
    mp.inputs['Location'].default_value = (seed * 3.17, seed * 1.31, seed * 2.03)
    nt.links.new(tc.outputs['Object'], mp.inputs['Vector'])
    vec = mp.outputs['Vector']

    def noise(scale, detail, rough=0.55):
        n = nt.nodes.new('ShaderNodeTexNoise')
        n.inputs['Scale'].default_value = scale
        n.inputs['Detail'].default_value = detail
        if 'Roughness' in n.inputs:
            n.inputs['Roughness'].default_value = rough
        nt.links.new(vec, n.inputs['Vector'])
        return n.outputs['Fac']

    def ramp(fac, lo, hi):
        r = nt.nodes.new('ShaderNodeValToRGB')
        r.color_ramp.elements[0].position, r.color_ramp.elements[1].position = lo, hi
        nt.links.new(fac, r.inputs['Fac'])
        return r.outputs['Color']

    fine, patch, bruise, pores = noise(22.0, 8.0), noise(2.6, 4.0), noise(4.5, 3.0), noise(160.0, 4.0, 0.7)
    col = _mix_rgb(nt, ramp(fine, 0.3, 0.7), scale_rgb(rgb, 0.55), rgb)
    a = k['decay_amt']
    col = _mix_rgb(nt, ramp(patch, 0.62 - 0.25 * a, 0.72), col, hexrgb(k['decay']))
    col = _mix_rgb(nt, ramp(bruise, 0.6, 0.78), col, hexrgb(k['bruise']))
    height = nt.nodes.new('ShaderNodeMath')
    height.operation = 'MULTIPLY_ADD'
    nt.links.new(pores, height.inputs[0])
    height.inputs[1].default_value = 0.35
    nt.links.new(fine, height.inputs[2])
    height = height.outputs['Value']
    if k['crack']:
        vor = nt.nodes.new('ShaderNodeTexVoronoi')
        vor.feature = 'DISTANCE_TO_EDGE'
        vor.inputs['Scale'].default_value = 28.0
        nt.links.new(vec, vor.inputs['Vector'])
        crack = ramp(vor.outputs['Distance'], 0.0, 0.05 * k['crack'])  # 0 in the crack, 1 on the plate
        col = _mix_rgb(nt, crack, hexrgb('#4a0a06'), col)
        add = nt.nodes.new('ShaderNodeMath')
        add.operation = 'MULTIPLY'
        nt.links.new(height, add.inputs[0])
        nt.links.new(crack, add.inputs[1])
        height = add.outputs['Value']
    nt.links.new(col, bsdf.inputs['Base Color'])
    b = nt.nodes.new('ShaderNodeBump')
    b.inputs['Strength'].default_value = 0.45
    b.inputs['Distance'].default_value = 0.004
    if wrinkle:
        w = nt.nodes.new('ShaderNodeTexWave')
        w.inputs['Scale'].default_value = 26.0
        w.inputs['Distortion'].default_value = 9.0
        nt.links.new(vec, w.inputs['Vector'])
        mul = nt.nodes.new('ShaderNodeMath')
        mul.operation = 'MULTIPLY_ADD'
        nt.links.new(w.outputs['Fac'], mul.inputs[0])
        mul.inputs[1].default_value = 0.6
        nt.links.new(height, mul.inputs[2])
        height = mul.outputs['Value']
    nt.links.new(height, b.inputs['Height'])
    nt.links.new(b.outputs['Normal'], bsdf.inputs['Normal'])
    return mat


# ---------------------------------------------------------------------------- materials

def shader(name, rgb, rough=0.5, metal=0.0, coat=0.0, alpha=1.0, emit=None, strength=0.0,
           mottle=0.0, bump=0.0, scale=30.0, wave=0.0, dark=0.6):
    """Principled material with optional noise mottling (two-stop ramp) and noise or wave bump."""
    mat = gb.principled(name, rgb, emit or (0, 0, 0), strength, alpha, rough, metal, coat)
    nt = mat.node_tree
    if nt is None or not (mottle or bump or wave):
        return mat
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    tc = nt.nodes.new('ShaderNodeTexCoord')
    noise = nt.nodes.new('ShaderNodeTexNoise')
    noise.inputs['Scale'].default_value = scale
    if 'Detail' in noise.inputs:
        noise.inputs['Detail'].default_value = 8.0
    nt.links.new(tc.outputs['Object'], noise.inputs['Vector'])
    if mottle:
        ramp = nt.nodes.new('ShaderNodeValToRGB')
        e0, e1 = ramp.color_ramp.elements[0], ramp.color_ramp.elements[1]
        e0.position, e1.position = 0.5 - 0.25 * mottle, 0.5 + 0.25 * mottle
        e0.color = (*scale_rgb(rgb, dark), 1)
        e1.color = (*rgb, 1)
        nt.links.new(noise.outputs['Fac'], ramp.inputs['Fac'])
        nt.links.new(ramp.outputs['Color'], bsdf.inputs['Base Color'])
    if bump or wave:
        b = nt.nodes.new('ShaderNodeBump')
        b.inputs['Strength'].default_value = max(bump, wave)
        if wave:
            w = nt.nodes.new('ShaderNodeTexWave')
            w.inputs['Scale'].default_value = 26.0
            w.inputs['Distortion'].default_value = 9.0
            nt.links.new(tc.outputs['Object'], w.inputs['Vector'])
            nt.links.new(w.outputs['Fac'], b.inputs['Height'])
        else:
            nt.links.new(noise.outputs['Fac'], b.inputs['Height'])
        nt.links.new(b.outputs['Normal'], bsdf.inputs['Normal'])
    return mat


STYLES = {  # style -> shader kwargs
    'skin': dict(rough=0.45, coat=0.45, mottle=1.0, bump=0.3, scale=18.0, dark=0.48),
    'cloth': dict(rough=0.92, mottle=0.9, bump=0.6, scale=14.0, dark=0.45),
    'bone': dict(rough=0.55, coat=0.15, mottle=0.7, bump=0.35, scale=35.0, dark=0.6),
    'wet': dict(rough=0.15, coat=0.6, mottle=0.4, scale=18.0, dark=0.6),
    'raw': dict(rough=0.15, coat=0.7, mottle=0.9, bump=0.4, scale=40.0, dark=0.4),
    'metal': dict(rough=0.36, metal=0.55, coat=0.3, mottle=0.9, bump=0.15, scale=9.0, dark=0.5),
    'glass': dict(rough=0.04, coat=1.0, alpha=0.32),
    'plant': dict(rough=0.35, coat=0.6, mottle=0.8, bump=0.3, scale=20.0, dark=0.5),
    'void': dict(rough=1.0),
    'matte': dict(rough=0.8, mottle=0.6, bump=0.2, scale=25.0, dark=0.6),
}


def boolean(me, cut_me, solver):
    ob, cut = gb._tmp_object(me), gb._tmp_object(cut_me)
    mod = ob.modifiers.new('cut', 'BOOLEAN')
    mod.operation = 'DIFFERENCE'
    mod.object = cut
    try:
        mod.solver = solver
    except TypeError:  # Blender 5.x renamed FAST to FLOAT
        mod.solver = 'FLOAT'
    out = gb._evaluated(ob)
    bpy.data.objects.remove(ob)
    bpy.data.objects.remove(cut)
    return out


# ---------------------------------------------------------------------------- the creature

class Creature:
    """Everything a part needs: palette, proportions (c.p), meshes by tag, anchors, sites."""

    def __init__(self, rec, steps):
        self.rec = rec
        self.id = rec['id']
        self.name = rec['name']
        self.pal = {k: v for k, v in rec['palette'].items()}
        self.steps = steps  # [(token, part name, kwargs)]
        self.rng = random.Random(self.id * 7919)
        base, over = ARCHETYPES[rec['archetype']]
        dress = DRESS.get(self.id, {})
        if 'base' in dress:  # the record's text overrides the archetype's base family
            base, over = dress['base'], {}
        self.base = base
        self.p = dict(height=1.0, girth=1.0, shoulder=1.0, head=1.0, limb=1.0, belly=0.0, hip=1.0,
                      female=0, hunch=0.0, top='shirt', bottom='trousers', hood='none', head_kind='flesh',
                      head_cover='none', eye='cloudy', no_eye=set(), amputate=set(), hover=0.0,
                      finger_flesh=1.0, legs_together=0, arms='hang', face_forward=0.0, translucent=set(),
                      no_lower_face=0, skin_style=set(), skin_key='skin', twin=0, crawl=0, special=None,
                      coat_len=0.0, tatter=0, beard='none')
        self.p.update(BASES[base])
        self.p.update(over)
        dress = DRESS.get(self.id, {})
        self.p.update({k: v for k, v in dress.items() if k not in ('skin', 'cloth')})
        ss = self.p['skin_style']
        self.p['skin_style'] = {ss} if isinstance(ss, str) else set(ss)  # never share a base's set
        self.skin_hex = self.colour(dress.get('skin', 'body'))
        cloth = dress.get('cloth')
        self.cloth_hex = self.colour(cloth) if cloth else None
        self.meshes = []      # [tag, mesh]
        self.anchors = {}     # name -> (pos, normal)
        self.limbs = {}       # name -> ([points], [radii])
        self.fingers = {}     # 'l'/'r' -> [(points, radii, flesh_end_index)]
        self.sites = {}       # named places parts leave for later parts
        self.layers = []      # outer-surface providers: (zmin, zmax, fn(z, th) -> (x, y))
        self.lights = []      # (pos, rgb, watts)
        self.mats, self.mat_index = [], {}
        self.cond = THEME_CONDITION.get(rec['theme'], 'decay')
        self.skin_slots = set()
        self.skipped, self.applied, self.dead = [], [], set()
        self.phase = 'shape'

    # -- colours and materials
    def rgb(self, v):
        return hexrgb(self.colour(v))

    def colour(self, v):
        if isinstance(v, str) and v in self.pal:
            return self.pal[v]
        if v == 'skin':
            return self.skin_hex
        if v == 'cloth':
            return self.cloth_hex or self.pal['body']
        return v if isinstance(v, str) and v.startswith('#') else self.pal['body']

    def mat(self, key, style=None, **kw):
        """Slot index for a material; key is a role (skin, cloth, bone, fluid, accent, eye, void,
        raw, fat) or a #hex colour / palette key with a style."""
        ident = (key, style, tuple(sorted(kw.items())))
        if ident in self.mat_index:
            return self.mat_index[ident]
        name = f'C{self.id:03d}_{key}_{style or ""}'.replace('#', '')
        if key == 'skin':
            sk = self.p['skin_key']
            if sk == 'bone':
                return self.mat('bone')
            if 'wraps' in self.p['skin_style']:
                args = dict(STYLES['cloth'])
                args.update(kw)
                m = shader(name, scale_rgb(hexrgb(self.skin_hex), DARK['cloth']), **args)
            else:
                m = skin_shader(name, scale_rgb(hexrgb(self.skin_hex), DARK['skin']), self.cond, self.id,
                                wrinkle='wrinkle' in self.p['skin_style'])
                self.skin_slots.add(len(self.mats))
        elif key == 'skin_clear':  # translucent belly skin, lit from inside
            rgb = scale_rgb(hexrgb(self.skin_hex), DARK['skin'])
            m = shader(name, rgb, rough=0.3, coat=0.6, alpha=kw.get('alpha', 0.42),
                       emit=hexrgb(self.pal['accent']), strength=kw.get('glow', 3.5), mottle=0.9, scale=12.0, dark=0.3)
        elif key == 'cloth':
            m = shader(name, scale_rgb(hexrgb(self.colour('cloth')), DARK['cloth']), **STYLES['cloth'])
        elif key == 'bone':
            m = shader(name, scale_rgb(hexrgb(self.pal['bone']), DARK['bone']), **STYLES['bone'])
        elif key == 'fluid':
            m = shader(name, hexrgb(self.pal['fluid']), **dict(STYLES['wet'], **kw))
        elif key == 'eye':  # the eyeball itself: dark, wet, sunk; the light is in the pin
            m = shader(name, (0.03, 0.03, 0.028), rough=0.15, coat=1.0)
        elif key == 'eye_pin':  # the brightest thing in the frame
            if 'eye_rgb' in kw:
                rgb = kw['eye_rgb']
            elif self.p.get('eye_rgb'):
                rgb = self.p['eye_rgb']
            elif self.p['eye'] == 'milky':
                rgb = (0.75, 0.88, 1.0)
            else:
                b = hexrgb(self.pal['bone'])
                rgb = tuple(x / max(b) for x in b)
            m = shader(name, rgb, rough=0.2, emit=rgb, strength=90.0)
        elif key == 'pupil':
            m = shader(name, (0.02, 0.012, 0.01), rough=0.1, coat=1.0)
        elif key == 'void':
            m = shader(name, (0.006, 0.003, 0.003), rough=1.0)
        elif key == 'raw':
            m = shader(name, hexrgb(kw.get('hex', '#7a1418')), **STYLES['raw'])
        elif style == 'flesh':  # skin of another tone (bruise, flush, a stranger's limb): same gross skin
            m = skin_shader(name, scale_rgb(hexrgb(self.colour(key)), DARK['skin']), kw.get('cond', self.cond),
                            self.id + len(self.mats), wrinkle='wrinkle' in self.p['skin_style'])
            self.skin_slots.add(len(self.mats))
        elif key == 'fat':
            m = shader(name, hexrgb('#f2e7b5'), rough=0.25, coat=0.8, mottle=0.7, bump=0.3, scale=60.0, dark=0.8)
        else:
            rgb = hexrgb(self.colour(key))
            args = dict(STYLES[style or 'matte'])
            args.update(kw)
            if style not in ('wet', 'glass') and not kw.get('emit'):
                rgb = scale_rgb(rgb, DARK['skin'] if style == 'skin' else DARK['other'])
            m = shader(name, rgb, **args)
        self.mats.append(m)
        self.mat_index[ident] = len(self.mats) - 1
        return self.mat_index[ident]

    # -- geometry
    def add(self, bm, mat, tag='part', subd=0, smooth=True):
        me = gb.finish(bm, role=mat, subd=subd, smooth=smooth)
        self.meshes.append([tag, me])
        return me

    def add_mesh(self, me, tag='part'):
        self.meshes.append([tag, me])
        return me

    def cut(self, cutter, tags, wall=None):
        """Boolean-subtract the cutter bmesh from every mesh whose tag is in tags; the new walls
        take material `wall` (default void)."""
        wall = self.mat('void') if wall is None else wall
        for f in cutter.faces:
            f.material_index = wall
        cut_me = bpy.data.meshes.new('_cutter')
        cutter.to_mesh(cut_me)
        cutter.free()
        for entry in self.meshes:
            if entry[0] not in tags:
                continue
            me, n0 = entry[1], len(entry[1].polygons)
            out = None
            for solver in ('EXACT', 'FAST'):  # EXACT can discard a self-touching cloth shell whole
                out = boolean(me, cut_me, solver)
                if len(out.polygons) >= 0.6 * n0:
                    break
                bpy.data.meshes.remove(out)
                out = None
            if out is not None:
                bpy.data.meshes.remove(me)
                entry[1] = out
        bpy.data.meshes.remove(cut_me)

    def drop(self, tags):
        for entry in [e for e in self.meshes if e[0] in tags]:
            bpy.data.meshes.remove(entry[1])
            self.meshes.remove(entry)

    def anchor(self, name):
        if name in self.anchors:
            return self.anchors[name]
        return self.anchors.get('chest', (Vector((0, 0, 0.6)), Vector((0, -1, 0))))

    def group(self, name):
        """Anchors for a group name: 'forearms' -> l_forearm, r_forearm."""
        if name in self.anchors:
            return [(name, *self.anchors[name])]
        single = {'forearms': 'forearm', 'shins': 'shin', 'knees': 'knee', 'wrists': 'wrist', 'hands': 'hand',
                  'elbows': 'elbow', 'cheeks': 'cheek', 'eyes': 'eye', 'ears': 'ear', 'feet': 'foot',
                  'shoulders': 'shoulder', 'legs': 'leg', 'arms': 'arm'}.get(name, name)
        return [(f'{s}_{single}', *self.anchors[f'{s}_{single}']) for s in 'lr' if f'{s}_{single}' in self.anchors]

    def outer(self, z, d, off=0.0):
        """Point on the outermost surface (cloth over skin) at height z and angle d from the front
        (positive toward the creature's left, +X), pushed out by off. Returns (point, normal)."""
        th = FRONT + d
        best = None
        for zmin, zmax, fn in self.layers:
            if zmin <= z <= zmax:
                x, y = fn(z, th)
                r = math.hypot(x, y)
                if best is None or r > best[2]:
                    best = (x, y, r)
        if best is None:
            best = (0.05 * math.cos(th), 0.05 * math.sin(th), 0.05)
        x, y, r = best
        n = Vector((math.cos(th), math.sin(th), 0.0))
        return Vector((x, y, z)) + n * off, n

    def limb_frame(self, limb, t):
        """Centre, tangent, radius at parameter t in [0, 1] along a limb polyline."""
        pts, radii = self.limbs[limb]
        f = min(max(t, 0.0), 1.0) * (len(pts) - 1)
        i = min(int(f), len(pts) - 2)
        u = f - i
        c = pts[i].lerp(pts[i + 1], u)
        tan = (pts[i + 1] - pts[i]).normalized()
        return c, tan, radii[i] * (1 - u) + radii[i + 1] * u

    def on_limb(self, limb, t, ang, off=0.0):
        """Surface point on a limb at parameter t and angle ang around it (0 = forward, -Y)."""
        c, tan, r = self.limb_frame(limb, t)
        fwd = Vector((0, -1, 0))
        fwd = (fwd - tan * fwd.dot(tan))
        if fwd.length < 1e-4:
            fwd = Vector((1, 0, 0)) - tan * tan.x
        fwd.normalize()
        side = tan.cross(fwd)
        n = (fwd * math.cos(ang) + side * math.sin(ang)).normalized()
        return c + n * (r + off), n, tan


# ---------------------------------------------------------------------------- the figure base

def lathe_open(rings, segs, point):
    """A revolved surface with no caps (cloth)."""
    return gb.lathe(rings, segs, point)


solidify = P.solidify


class Figure:
    """The humanoid every figure-family base is built from: a lathed torso, a deformed head,
    swept limbs with hands and feet, then garments as offset shells over them."""

    def __init__(self, c):
        self.c = c
        p = c.p
        self.H, self.g, self.s = p['height'], p['girth'], p['shoulder']
        self.lg = self.g * p['limb']

    def z(self, z):
        return z * self.H

    # -- torso
    def prof(self, z):
        c, p = self.c, self.c.p
        rows = TORSO
        zs = [self.z(r[0]) for r in rows]
        if z <= zs[0]:
            i, u = 0, 0.0
        elif z >= zs[-1]:
            i, u = len(rows) - 2, 1.0
        else:
            i = max(k for k in range(len(rows) - 1) if zs[k] <= z)
            u = (z - zs[i]) / (zs[i + 1] - zs[i])
        a, b = rows[i], rows[i + 1]
        rx = (a[1] + (b[1] - a[1]) * u) * self.g
        ry = (a[2] + (b[2] - a[2]) * u) * self.g
        w = a[3] + (b[3] - a[3]) * u
        rx *= 1 + (self.s - 1) * w
        hip_w = gb.gauss((z - self.z(0.5)) / self.z(0.06))
        rx *= 1 + (p['hip'] - 1) * hip_w + (0.13 * hip_w if p['female'] else 0)
        if p['female']:
            ry += 0.012 * gb.gauss((z - self.z(0.69)) / self.z(0.04))
        yo = self.lean(z)
        return rx, ry, yo

    def lean(self, z):
        return -0.12 * self.c.p['hunch'] * gb.clamp((z - self.z(0.55)) / self.z(0.3)) ** 2

    def torso_xy(self, z, th, off=0.0):
        p = self.c.p
        rx, ry, yo = self.prof(z)
        d = gb.front_angle(th)
        belly = p['belly'] * self.g * gb.gauss((z - self.z(0.57)) / self.z(0.085)) * max(0.0, math.cos(d)) ** 1.5
        lump = 0.003 * (math.sin(7 * th + 31 * z) + math.sin(11 * th - 17 * z)) * self.g
        return ((rx + belly + lump + off) * math.cos(th), yo + (ry + belly + lump + off) * math.sin(th))

    def build(self):
        c, p = self.c, self.c.p
        z0, z1 = self.z(0.44), self.z(0.83)
        rings = [(z0 + (z1 - z0) * k / 22, 0.1) for k in range(23)]
        skin = c.mat('skin')

        def pt(i, z, r, th):
            x, y = self.torso_xy(z, th)
            return (x, y, z)
        bm = gb.lathe(rings, 28, pt, top=(0, self.lean(z1), z1 + 0.01), bottom=(0, 0, z0 - 0.012))
        torso = c.add(bm, skin, 'torso', subd=1)
        if p['translucent']:
            clear = c.mat('skin_clear')
            zb = self.z(0.575)
            vals = []
            for poly in torso.polygons:
                q = poly.center
                d = gb.front_angle(math.atan2(q.y, q.x))
                inside = abs(q.z - zb) < self.z(0.085) and abs(d) < 1.05
                vals.append(clear if inside else poly.material_index)
            torso.polygons.foreach_set('material_index', vals)
        c.layers.append((z0, z1, lambda z, th: self.torso_xy(z, th)))
        self.anchors_torso()
        self.neck_head()
        self.arms()
        self.legs()
        self.garments()

    def anchors_torso(self):
        c = self.c
        A = c.anchors
        for name, z, d in (('chest', 0.69, 0.0), ('chest_l', 0.67, 0.45), ('chest_r', 0.67, -0.45),
                           ('belly', 0.565, 0.0), ('waist', 0.56, 0.0), ('hips', 0.47, 0.0),
                           ('back', 0.66, math.pi), ('l_side', 0.6, math.pi / 2), ('r_side', 0.6, -math.pi / 2),
                           ('l_armpit', 0.73, 1.2), ('r_armpit', 0.73, -1.2)):
            pos, n = c.outer(self.z(z), d)
            A[name] = (pos, n)
        A['torso'] = A['chest']
        A['ribs'] = A['chest_l']

    # -- head
    def neck_head(self):
        c, p = self.c, self.c.p
        g, hs = self.g, p['head']
        nz0, nz1 = self.z(0.81), self.z(0.875) + p.get('neck_len', 0.0)
        ff = p['face_forward']
        rn = 0.036 * g * (1.0 + 0.3 * (g > 1.3))
        neck_pts = [Vector((0, self.lean(nz0) + 0.004, nz0)), Vector((0, self.lean(nz1) - 0.004 - ff * 0.5, nz1))]
        c.add(gb.sweep(neck_pts, [rn, rn * 0.92], sides=12), c.mat('skin'), 'neck', subd=1)
        c.limbs['neck'] = (neck_pts, [rn, rn * 0.92])
        c.anchors['neck'] = (neck_pts[0].lerp(neck_pts[1], 0.5) + Vector((0, -rn, 0)), Vector((0, -1, 0)))
        c.anchors['throat'] = (neck_pts[0].lerp(neck_pts[1], 0.45) + Vector((0, -rn * 0.95, 0)), Vector((0, -1, 0)))

        a, b, h = 0.058 * hs, 0.066 * hs, 0.077 * hs
        if g > 1.3:  # a bloated head swells sideways into the jowls
            a *= 1.12
        hc = Vector((0, self.lean(nz1) - 0.006 - ff, nz1 + h * 0.62))
        self.hc, self.hr = hc, (a, b, h)
        c.sites['head'] = (hc, (a, b, h))
        c.anchors['head'] = (hc + Vector((0, 0, h * 0.4)), Vector((0, 0, 1)))
        c.anchors['scalp'] = (hc + Vector((0, 0.01, h * 0.98)), Vector((0, 0.1, 1)).normalized())
        c.anchors['crown'] = c.anchors['scalp']
        c.anchors['above_head'] = (hc + Vector((0, 0, h + 0.25)), Vector((0, 0, 1)))
        c.anchors['face'] = (hc + Vector((0, -b * 0.95, 0)), Vector((0, -1, 0)))
        c.anchors['forehead'] = (hc + Vector((0, -b * 0.84, h * 0.5)), Vector((0, -0.8, 0.6)).normalized())
        for s, sg in (('l', 1), ('r', -1)):
            c.anchors[f'{s}_eye'] = (hc + Vector((sg * 0.024 * hs, -b * 0.83, h * 0.13)), Vector((sg * 0.25, -1, 0)).normalized())
            c.anchors[f'{s}_cheek'] = (hc + Vector((sg * 0.036 * hs, -b * 0.74, -h * 0.2)), Vector((sg * 0.6, -0.8, 0)).normalized())
            c.anchors[f'{s}_ear'] = (hc + Vector((sg * a * 0.98, 0.004, 0.0)), Vector((sg, 0, 0)))
        c.anchors['nose'] = (hc + Vector((0, -b * 1.02, -h * 0.05)), Vector((0, -1, 0)))
        c.anchors['mouth'] = (hc + Vector((0, -b * 0.9, -h * 0.46)), Vector((0, -1, -0.15)).normalized())
        c.anchors['lower_lip'] = (hc + Vector((0, -b * 0.9, -h * 0.55)), Vector((0, -1, -0.2)).normalized())
        c.anchors['chin'] = (hc + Vector((0, -b * 0.76, -h * 0.86)), Vector((0, -0.7, -0.7)).normalized())
        c.anchors['jaw'] = c.anchors['chin']
        c.anchors['lower_face'] = (hc + Vector((0, -b * 0.8, -h * 0.55)), Vector((0, -1, 0)))

        if p['head_kind'] == 'skull':
            self.skull(hc, a, b, h)
        else:
            self.flesh_head(hc, a, b, h)

    def flesh_head(self, hc, a, b, h):
        c, p = self.c, self.c.p
        skin = c.mat('skin')
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=24, v_segments=16, radius=1.0)
        for v in bm.verts:
            x, y, z = v.co
            X, Y, Z = x * a, y * b, z * h
            if z < 0:  # the jaw narrows; drowned jowls sag
                X *= 1 - 0.2 * (-z) ** 1.5
                Y *= 1 - 0.08 * (-z)
            if y < 0:
                Y *= 0.94
                Z -= 0.004 * gb.gauss((x * a) / 0.02) * gb.gauss((z + 0.1) / 0.3)
            if y > 0 and z > -0.2:
                Y *= 1.06
            X *= 1 + 0.08 * gb.gauss((z + 0.15) / 0.18) * gb.gauss((y + 0.6) / 0.35)   # cheekbones
            if y < 0:  # sockets sink into the skull
                for sg in (1, -1):
                    e = gb.gauss((x - sg * 0.42) / 0.2) * gb.gauss((z - 0.15) / 0.17)
                    Y += 0.012 * e
            v.co = hc + Vector((X, Y, Z))
        head = c.add(bm, skin, 'head', subd=1)
        if p['no_lower_face']:
            pass  # the part cuts it away
        brow = [hc + Vector((x * a * 0.62, -b * 0.86, h * 0.33 - 0.01 * abs(x))) for x in (-1, -0.5, 0, 0.5, 1)]
        c.add(gb.sweep(brow, [0.006, 0.009, 0.007, 0.009, 0.006], sides=6), skin, 'head', subd=0)
        ex = 0.024 * p['head']
        for s, sg in (('l', 1), ('r', -1)):
            e, n = c.anchors[f'{s}_eye']
            empty = s in p['no_eye'] or 'both' in p['no_eye']
            sock = P.blob(e + Vector((0, 0.003, 0)), (0.0165 * p['head'], 0.008, 0.0135 * p['head']))
            c.add(sock, c.mat('void'), 'head')
            if not empty:  # the eyeball sits back in the dark; only a pin of light shows
                c.add(P.blob(e + Vector((0, 0.002, -0.001)), (0.0088 * p['head'],) * 3), c.mat('eye'), 'eyes')
                c.add(P.blob(e + Vector((sg * 0.001, -0.0052 * p['head'], -0.001)), (0.0065 * p['head'],) * 3, u=10, v=8),
                      c.mat('eye_pin'), 'eyes')
                lid = P.blob(e + Vector((0, -0.003, 0.0064)), (0.0135 * p['head'], 0.0095, 0.0052))
                c.add(lid, skin, 'head')
            c.add(P.blob(c.anchors[f'{s}_ear'][0], (0.006, 0.013, 0.02), rot=(0, 0, sg * 0.3)), skin, 'head')
        if p['head_cover'] != 'helmet_flat' and not p.get('no_nose'):
            nose, _ = c.anchors['nose']
            c.add(P.blob(nose + Vector((0, 0.008, 0.0)), (0.009 * p['head'], 0.013, 0.017 * p['head']), rot=(0.25, 0, 0)), skin, 'head', subd=1)
        if not p['no_lower_face'] and not p.get('no_lips'):
            m, _ = c.anchors['mouth']
            c.add(P.blob(m, (0.02 * p['head'], 0.006, 0.0045)), c.mat('void'), 'mouth')
            for dz, rr in ((0.006, 0.0042), (-0.0065, 0.005)):
                lip = [m + Vector((x * 0.021 * p['head'], -0.002 - 0.003 * (1 - x * x), dz * (1 - 0.3 * x * x))) for x in (-1, -0.5, 0, 0.5, 1)]
                c.add(gb.sweep(lip, [rr * 0.6, rr, rr, rr, rr * 0.6], sides=6), c.mat('#6a4a4a', 'skin'), 'mouth')
        c.layers.append((hc.z - h, hc.z + h, lambda z, th: (a * 1.0 * math.cos(th) * math.sqrt(max(0.0, 1 - ((z - hc.z) / h) ** 2)),
                                                             hc.y + b * math.sin(th) * math.sqrt(max(0.0, 1 - ((z - hc.z) / h) ** 2)))))

    def skull(self, hc, a, b, h):
        c = self.c
        bone = c.mat('bone')
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=22, v_segments=14, radius=1.0)
        for v in bm.verts:
            x, y, z = v.co
            X, Y, Z = x * a * 0.98, y * b * 1.02, z * h * 0.92
            if z < 0:
                X *= 1 - 0.3 * (-z) ** 1.3
                if y > 0:
                    Y *= 1 - 0.45 * (-z)
            X *= 1 + 0.12 * gb.gauss((z + 0.25) / 0.18) * gb.gauss((y + 0.6) / 0.3)
            X *= 1 - 0.08 * gb.gauss((z - 0.1) / 0.25) * gb.gauss((y + 0.4) / 0.3)
            v.co = hc + Vector((X, Y, Z))
        skull = gb.finish(bm, role=bone, subd=1)
        cut = bmesh.new()
        for s in (1, -1):
            P.blob_into(cut, hc + Vector((s * 0.025 * c.p['head'], -b * 0.9, h * 0.1)), (0.018, 0.03, 0.017))
        P.blob_into(cut, hc + Vector((0, -b * 0.98, -h * 0.18)), (0.008, 0.03, 0.013))
        for f in cut.faces:
            f.material_index = c.mat('void')
        skull = gb.boolean_cut(skull, cut)
        c.add_mesh(skull, 'head')
        for s in (1, -1):
            c.add(P.blob(hc + Vector((s * 0.025 * c.p['head'], -b * 0.72, h * 0.1)), (0.012, 0.01, 0.012)), c.mat('void'), 'head')
            side = 'l' if s > 0 else 'r'
            if side not in c.p['no_eye'] and 'both' not in c.p['no_eye']:
                c.add(P.blob(hc + Vector((s * 0.025 * c.p['head'], -b * 0.8, h * 0.08)), (0.006,) * 3, u=10, v=8),
                      c.mat('eye_pin'), 'eyes')
        for i in range(7):  # upper teeth
            phi = -0.6 + 1.2 * i / 6
            c.add(gb.box(hc + Vector((0.034 * math.sin(phi), -b * 0.82 * math.cos(phi) + 0.004, -h * 0.5)),
                         (0.0042, 0.003, 0.0065), (0.06 * i, 0, phi)), bone, 'teeth', subd=0)
        c.anchors['scalp'] = (hc + Vector((0, 0.01, h * 0.9)), Vector((0, 0.1, 1)).normalized())
        c.layers.append((hc.z - h, hc.z + h, lambda z, th: (a * math.cos(th) * math.sqrt(max(0.0, 1 - ((z - hc.z) / h) ** 2)),
                                                             hc.y + b * math.sin(th) * math.sqrt(max(0.0, 1 - ((z - hc.z) / h) ** 2)))))

    # -- limbs
    def arms(self):
        c, p = self.c, self.c.p
        poses = {s: ARM_POSES[p.get(f'arms_{s}', p['arms'])] for s in 'lr'}
        sz = self.z(0.765)
        for s, sg in (('l', 1), ('r', -1)):
            el_o, wr_o = poses[s]
            k = p.get(f'armlen_{s}', 1.0)  # stretch() lengthens an arm
            rx, _, yo = self.prof(sz)
            sh = Vector((sg * rx * 0.86, yo + 0.004, sz))
            el = sh + Vector((sg * el_o[0] * self.s, el_o[1], el_o[2] * self.H)) * k
            wr = sh + Vector((sg * wr_o[0] * self.s, wr_o[1], wr_o[2] * self.H)) * k
            r0, r1, r2 = 0.033 * self.lg, 0.027 * self.lg, 0.019 * self.lg
            if self.g > 1.4:  # the bloated forearm swells past the elbow
                r1, r2 = r1 * 1.2, r2 * 1.35
            upper = [sh.lerp(el, t / 4) for t in range(5)]
            fore = [el.lerp(wr, t / 5) for t in range(1, 6)]
            rad_u = [r0 * (1.0 + 0.1 * math.sin(math.pi * t / 4)) for t in range(5)]
            rad_f = [r1 + (r2 - r1) * t / 5 + 0.004 * self.lg * math.sin(math.pi * t / 5) for t in range(1, 6)]
            c.limbs[f'{s}_upper'] = (upper, rad_u)
            c.limbs[f'{s}_fore'] = (fore, rad_f)
            c.limbs[f'{s}_arm'] = (upper + fore, rad_u + rad_f)
            c.anchors[f'{s}_shoulder'] = (sh + Vector((0, 0, r0)), Vector((0, 0, 1)))
            c.anchors[f'{s}_elbow'] = (el, (el - sh).normalized())
            c.anchors[f'{s}_wrist'] = (wr, (wr - el).normalized())
            c.anchors[f'{s}_arm'] = (sh.lerp(el, 0.5), Vector((sg, 0, 0)))
            mid, n, _ = c.on_limb(f'{s}_fore', 0.45, sg * 1.2)
            c.anchors[f'{s}_forearm'] = (mid, n)
            amputated = f'{s}_forearm' in p['amputate'] or f'{s}_elbow' in p['amputate']
            if amputated:
                c.add(gb.sweep(upper, rad_u, sides=12), c.mat('skin'), f'{s}_arm', subd=1)
                continue
            c.add(gb.sweep(upper + fore[:-1] + [wr], rad_u + rad_f, sides=12), c.mat('skin'), f'{s}_arm', subd=1)
            self.hand(s, sg, el, wr, r2)

    def hand(self, s, sg, el, wr, r):
        c, p = self.c, self.c.p
        skin = c.mat('skin')
        f = (wr - el).normalized()
        side = Vector((sg, 0, 0)) - f * f.x * sg
        side = side.normalized() if side.length > 1e-4 else Vector((sg, 0, 0))
        palm_n = f.cross(side).normalized() * sg
        k = self.lg ** 0.5 * (1.15 if self.g > 1.4 else 1.0)
        pc = wr + f * 0.026 * k
        rot = Matrix((side, palm_n, f)).transposed()
        c.add(P.blob(pc, (0.021 * k, 0.010 * k, 0.03 * k), rot=rot), skin, f'{s}_hand', subd=1)
        c.anchors[f'{s}_hand'] = (pc, -palm_n)
        tips = []
        c.fingers[s] = []
        for i, off in enumerate((-1.5, -0.5, 0.5, 1.5)):
            base = pc + f * 0.026 * k + side * off * 0.0105 * k
            length = (0.046, 0.052, 0.05, 0.04)[i] * k
            pts, d = [base], f.copy()
            for step in range(1, 5):
                d = (d + palm_n * 0.16).normalized()
                pts.append(pts[-1] + d * length / 4)
            radii = [0.0058 * k, 0.0054 * k, 0.005 * k, 0.0045 * k, 0.0038 * k]
            n_flesh = max(1, round(4 * p['finger_flesh']))
            if i in p.get('finger_cut', {}).get(s, ()):  # a finger gone at the knuckle: a raw stub
                c.fingers.setdefault(s + '_cut', []).append((pts, radii))
                c.add(gb.sweep(pts[:2], radii[:2], sides=6), skin, f'{s}_hand', subd=0)
                c.add(P.blob(pts[1], (radii[1] * 1.05,) * 3, u=8, v=6), c.mat('raw', hex='#7a1418'), 'wound')
                continue
            c.fingers[s].append((pts, radii, n_flesh))
            c.add(gb.sweep(pts[:n_flesh + 1], radii[:n_flesh + 1], sides=6, cap_end=n_flesh >= 4), skin, f'{s}_hand', subd=0)
            tips.append(pts[n_flesh])
        th = [pc + side * -sg * 0.0 + side * -1 * 0.019 * k, pc + side * -0.03 * k + f * 0.02 * k - palm_n * 0.006,
              pc + side * -0.036 * k + f * 0.04 * k - palm_n * 0.01]
        c.add(gb.sweep(th, [0.0065 * k, 0.0058 * k, 0.0045 * k], sides=6), skin, f'{s}_hand', subd=0)
        c.anchors[f'{s}_fingertips'] = (sum(tips, Vector()) / len(tips) if tips else pc + f * 0.04 * k, f)

    def legs(self):
        c, p = self.c, self.c.p
        hx = (0.028 if p['legs_together'] else 0.062) * self.g * (1.1 if p['female'] else 1.0)
        hz, kz, az = self.z(0.47), self.z(0.25), self.z(0.06)
        for s, sg in (('l', 1), ('r', -1)):
            hip = Vector((sg * hx, 0.0, hz))
            knee = Vector((sg * hx * (0.9 if p['legs_together'] else 1.05), -0.012, kz))
            ank = Vector((sg * hx * (0.75 if p['legs_together'] else 1.0), 0.006, az + p['hover']))
            hip.z += p['hover']
            knee.z += p['hover']
            r0, r1, r2 = 0.052 * self.lg, 0.035 * self.lg, 0.024 * self.lg
            pts = [hip.lerp(knee, t / 4) for t in range(5)] + [knee.lerp(ank, t / 5) for t in range(1, 6)]
            radii = [r0 + (r1 - r0) * (t / 4) ** 1.3 for t in range(5)] + \
                    [r1 + (r2 - r1) * t / 5 + 0.006 * self.lg * gb.gauss((t / 5 - 0.3) / 0.25) for t in range(1, 6)]
            c.limbs[f'{s}_leg'] = (pts, radii)
            c.limbs[f'{s}_shinbone'] = (pts[4:], radii[4:])
            c.anchors[f'{s}_leg'] = (knee, Vector((0, -1, 0)))
            c.anchors[f'{s}_thigh'] = (hip.lerp(knee, 0.5) + Vector((0, -r0, 0)), Vector((0, -1, 0)))
            c.anchors[f'{s}_knee'] = (knee + Vector((0, -r1 * 1.05, 0)), Vector((0, -1, 0)))
            c.anchors[f'{s}_shin'] = (knee.lerp(ank, 0.45) + Vector((0, -r1 * 0.9, 0)), Vector((0, -1, 0)))
            c.anchors[f'{s}_ankle'] = (ank, Vector((0, -1, 0)))
            if 'hips' in p['amputate'] or p['crawl']:
                continue
            radii = [r * p.get('leg_girth', 1.0) for r in radii]
            c.limbs[f'{s}_leg'] = (pts, radii)
            if 'knees' in p['amputate'] or f'{s}_knee' in p['amputate']:  # stops at the knee
                c.add(gb.sweep(pts[:5], radii[:5], sides=12), c.mat('skin'), f'{s}_leg', subd=1)
                c.limbs[f'{s}_leg'] = (pts[:5], radii[:5])
                continue
            c.add(gb.sweep(pts, radii, sides=12), c.mat('skin'), f'{s}_leg', subd=1)
            fz = max(ank.z - 0.03, 0.022)
            fk = self.lg * p.get('foot_k', 1.0)
            foot = P.blob(Vector((ank.x, ank.y - 0.03 * fk, fz)), (0.026 * fk, 0.056 * fk, 0.024 * fk), u=16, v=10)
            for v in foot.verts:  # a flat sole, a lower toe; pointed feet hang toe-down
                if p.get('pointed'):
                    v.co.z -= 0.035 * max(0.0, -(v.co.y - ank.y) / 0.08)
                else:
                    v.co.z = max(v.co.z, 0.003 + p['hover']) - 0.008 * max(0.0, -(v.co.y - ank.y) / 0.08)
            booted = p['bottom'] == 'trousers' and p.get('boots', 1)
            if p.get('feet', 1):
                c.add(foot, c.mat('#1d1916', 'matte') if booted else c.mat('skin'), f'{s}_foot', subd=1)
            c.anchors[f'{s}_foot'] = (Vector((ank.x, ank.y - 0.05, 0.02)), Vector((0, -1, 0)))

    # -- garments
    def shell(self, z0, z1, off, tag, mat, opening=0.0, flare=0.0, flare_from=None, segs=30, hem=0.0):
        """A cloth shell over the torso between z0 and z1; below flare_from it flares outward
        (coat skirts). `opening` removes a front gap of that half-angle."""
        c = self.c
        n = max(6, int((z1 - z0) / 0.02))
        rings = [(z0 + (z1 - z0) * k / n, 0.1) for k in range(n + 1)]
        ff = self.z(0.47) if flare_from is None else flare_from
        tz = self.z(0.44)

        def xy(z, th):
            zz = max(z, tz)
            x, y = self.torso_xy(zz, th, off)
            if z < ff:
                k = 1 + flare * (ff - z) / max(ff - z0, 1e-3)
                x, y = x * k, y * k
            return x, y

        def pt(i, z, r, th):
            x, y = xy(z, th)
            dz = hem * math.sin(5 * th + 0.7) if i == 0 else 0.0
            return (x, y, z + dz)
        bm = gb.lathe(rings, segs, pt)
        if opening:
            kill = [f for f in bm.faces if abs(gb.front_angle(math.atan2(f.calc_center_median().y, f.calc_center_median().x))) < opening]
            bmesh.ops.delete(bm, geom=kill, context='FACES')
        me = gb.finish(bm, role=mat, subd=1)
        c.add_mesh(solidify(me, 0.006), tag)
        c.layers.append((z0, z1, xy))
        return xy

    def sleeve(self, s, frac, off, mat, flare=0.0, tag=None):
        c = self.c
        if f'{s}_arm' not in c.limbs:
            return
        pts, radii = c.limbs[f'{s}_arm']
        amputated = f'{s}_forearm' in c.p['amputate'] or f'{s}_elbow' in c.p['amputate']
        if amputated:
            pts, radii = c.limbs[f'{s}_upper']
            frac = 1.0
        n = max(2, int(round(len(pts) * frac)))
        sp, sr = pts[:n], [r + off + flare * (k / max(n - 1, 1)) ** 2 for k, r in enumerate(radii[:n])]
        if amputated:  # the sleeve hangs ragged past the stump
            tip = sp[-1] + (sp[-1] - sp[-2]).normalized() * 0.03
            sp, sr = sp + [tip], sr + [sr[-1] * 1.15]
        bm = gb.sweep(sp, sr, sides=12, cap_start=False, cap_end=False)
        me = gb.finish(bm, role=mat, subd=1)
        c.add_mesh(solidify(me, 0.005), tag or f'{s}_sleeve')

    def trousers(self, mat, ragged=False):
        c = self.c
        self.shell(self.z(0.43), self.z(0.58), 0.008, 'trousers', mat)
        for s in 'lr':
            if f'{s}_leg' not in c.limbs or 'hips' in c.p['amputate']:
                continue
            pts, radii = c.limbs[f'{s}_leg']
            n = len(pts) - (2 if ragged else 1)
            bm = gb.sweep(pts[:n], [r + 0.009 + 0.006 * (k / n) for k, r in enumerate(radii[:n])], sides=14,
                          cap_start=False, cap_end=False)
            c.add_mesh(solidify(gb.finish(bm, role=mat, subd=1), 0.005), f'{s}_trouser')

    def skirt(self, mat, z_top, hem_r, tag='skirt', hover=0.0, tatter=0.0, segs=36):
        c = self.c
        rx0, ry0, _ = self.prof(z_top)
        n = 18
        z_bot = hover + 0.005

        def prof(z):
            t = gb.clamp((z_top - z) / (z_top - z_bot))
            return rx0 + 0.008 + (hem_r - rx0) * t ** 1.4, ry0 / max(rx0, 1e-3)

        def xy(z, th):
            r, k = prof(z)
            t = gb.clamp((z_top - z) / (z_top - z_bot))
            fold = 1 + 0.07 * t * math.sin(9 * th + 0.4) + 0.04 * t * math.sin(5 * th + 1.7)
            return r * fold * math.cos(th), self.lean(z) * 0.3 + r * fold * math.sin(th) * (k * 0.35 + 0.65)

        def pt(i, z, r, th):
            x, y = xy(z, th)
            dz = 0.0
            if i == 0:
                dz = 0.012 * math.sin(7 * th) + (-0.05 * tatter * max(0.0, math.sin(6 * th + 0.5)) ** 3)
            return (x, y, max(z + dz, 0.003))
        rings = [(z_bot + (z_top - z_bot) * k / n, 0.1) for k in range(n + 1)]
        me = gb.finish(gb.lathe(rings, segs, pt), role=mat, subd=1)
        c.add_mesh(solidify(me, 0.007), tag)
        c.layers.append((z_bot, z_top, xy))
        c.anchors['hem'] = (Vector(xy(z_bot + 0.02, FRONT)).to_3d() + Vector((0, 0, z_bot + 0.02)), Vector((0, -1, 0)))
        return xy

    def hood(self, mat):
        c = self.c
        hc = self.hc
        sa, sb, sh = P.hood_shell(c, mat)
        c.anchors['hood_l'] = (hc + Vector((sa * 0.95, -0.01, 0.01)), Vector((1, 0, 0)))
        c.sites['hood'] = (hc, sa, sb, sh)

    def garments(self):
        c, p = self.c, self.c.p
        cl = c.mat('cloth')
        top, bottom = p['top'], p['bottom']
        if top == 'suit':  # a canvas diving suit: full sleeves, the trousers in the same cloth
            self.shell(self.z(0.45), self.z(0.815), 0.01, 'shirt', cl)
            for s in 'lr':
                self.sleeve(s, 0.95, 0.011, cl, flare=0.004)
        elif top in ('shirt',):
            self.shell(self.z(0.47), self.z(0.815), 0.007, 'shirt', cl)
            for s in 'lr':
                self.sleeve(s, 0.55, 0.007, cl)
        elif top in ('coat', 'coat_open'):
            z0 = self.z(0.24) if p['coat_len'] == 0 else self.z(p['coat_len'])
            self.shell(z0, self.z(0.815), 0.012, 'coat', cl, opening=p.get('opening', 0.55) if top == 'coat_open' else 0.0,
                       flare=0.35, hem=0.004)
            for s in 'lr':
                self.sleeve(s, 0.95, 0.011, cl, flare=0.006)
        elif top == 'bodice':
            self.shell(self.z(0.55), self.z(0.815), 0.006, 'bodice', cl)
            for s in 'lr':
                self.sleeve(s, 0.85, 0.006, cl, flare=0.004)
        elif top == 'smock':
            self.shell(self.z(0.42), self.z(0.815), 0.008, 'smock', cl, flare=0.6, flare_from=self.z(0.62), hem=0.006)
            for s in 'lr':
                self.sleeve(s, 0.98, 0.01, cl, flare=0.012)
        elif top == 'robe':
            for s in 'lr':
                self.sleeve(s, 0.98, 0.016, cl, flare=0.03)
            self.shell(self.z(0.6), self.z(0.815), 0.013, 'robe_top', cl)
        if bottom == 'trousers':
            tm = p.get('trousers')
            same = tm == 'cloth' or (tm is None and (top in ('none', 'smock', 'suit') or c.cloth_hex is None))
            self.trousers(cl if same else c.mat(tm or '#2e2a26', 'cloth'))
        elif bottom == 'skirt':
            self.skirt(cl, self.z(0.58), 0.2 * self.g * p['hip'])
        elif bottom == 'robe':
            self.skirt(cl, self.z(0.64), 0.22 * self.g, tag='robe', hover=p['hover'], tatter=p['tatter'] + 0.6)
        elif bottom == 'rag':
            self.shell(self.z(0.38), self.z(0.52), 0.008, 'rag', cl, flare=0.3, hem=0.01)
        if p['hood'] == 'cowl':
            self.hood(cl)
        c.anchors['wounds'] = c.anchors['chest']


# ---------------------------------------------------------------------------- the special bases

def build_special(c):
    """The non-figure families. maggot: a fat segmented grub standing on its tail, the head end
    bowed forward; lump: a raw core for whatever is fused to it; mound: a heaped grave with a face
    and two earth arms; tree: a dead oak trunk with a face in the bark and bare branches. Each
    registers an outer surface (c.layers) and the anchors the parts ask for."""
    kind = c.p['special']
    body = c.mat('skin')
    rng = c.rng
    if kind == 'maggot':
        rings = [(0.0, 0.13), (0.07, 0.22), (0.18, 0.27), (0.32, 0.27), (0.46, 0.24), (0.58, 0.2),
                 (0.68, 0.16), (0.76, 0.12), (0.82, 0.07), (0.85, 0.02)]
        g = c.p['girth']
        seg = c.p.get('segments', 0)

        def r_at(z):
            return gb.interp([(z_, r_ * g) for z_, r_ in rings], z) * (1 + 0.07 * abs(math.sin(z * math.pi * max(seg, 6) / 0.85)))

        def bow(z):  # the head end bows forward
            return -0.12 * gb.clamp((z - 0.45) / 0.4) ** 2

        def xy(z, th):
            r = r_at(z)
            return r * math.cos(th), bow(z) + r * math.sin(th) * 0.9
        c.add(gb.lathe([(k * 0.85 / 34, 0.1) for k in range(35)], 28,
                       lambda i, z, r, th: (*xy(z, th), z), top=(0, bow(0.85), 0.855), bottom=(0, 0, 0.0)),
              body, 'torso', subd=1)
        c.layers.append((0.0, 0.85, xy))
        hc, hr = Vector((0, bow(0.74) - 0.02, 0.74)), (0.12 * g, 0.12 * g, 0.1)
        top = 0.85
    elif kind == 'lump':
        core = Vector((0, 0, 0.3))
        c.add(P.lump(rng, core, (0.12, 0.11, 0.1), amp=0.3, u=20, v=14), c.mat('raw', hex='#7a1418'), 'torso', subd=1)
        c.layers.append((0.2, 0.4, lambda z, th: (0.12 * math.cos(th), 0.11 * math.sin(th))))
        hc, hr = core + Vector((0, -0.05, 0.08)), (0.06, 0.06, 0.05)
        c.sites['core'] = (core, Vector((0, -1, 0)))
        top = 0.42
    elif kind == 'mound':
        H, S = c.p.get('mound_h', 1.0) * 0.5, c.p.get('mound_spread', 1.0) * 0.33

        def r_m(z):
            u = gb.clamp(z / H)
            return S * (1 - u ** 1.7) ** 0.8 + 0.02

        def xy(z, th):
            k = 1 + 0.08 * math.sin(5 * th + 3 * z) + 0.05 * math.sin(11 * th - 7 * z)
            return r_m(z) * k * math.cos(th) * 1.15, r_m(z) * k * math.sin(th)
        bm = gb.lathe([(H * k / 30, 0.1) for k in range(31)], 40, lambda i, z, r, th: (*xy(z, th), z), top=(0, 0, H + 0.01))
        c.add(bm, body, 'torso', subd=1)
        c.layers.append((0.0, H, xy))
        for k in range(26):  # stones and clods worked into the heap
            th, z = rng.uniform(0, TAU), rng.uniform(0.03, H * 0.85)
            x, y = xy(z, th)
            r = rng.uniform(0.02, 0.05)
            c.add(P.lump(rng, Vector((x, y, z)) * 0.99, (r, r * 0.8, r * 0.7), amp=0.35), c.mat('#4a4844', 'matte'), 'stones')
        hz = H * 0.62
        hc, hr = Vector((0, xy(hz, FRONT)[1] * 0.55, hz)), (0.16, 0.16, 0.12)
        for s, sg in (('l', 1), ('r', -1)):  # two earth arms out of the flanks, reaching forward
            sh = Vector((*xy(H * 0.45, FRONT + sg * 1.25), H * 0.45))
            el = sh + Vector((sg * 0.18, -0.1, -0.12))
            wr = el + Vector((sg * 0.04, -0.22, -0.08))
            pts = [sh.lerp(el, t / 4) for t in range(5)] + [el.lerp(wr, t / 4) for t in range(1, 5)]
            rad = [0.07, 0.065, 0.06, 0.055, 0.05, 0.047, 0.044, 0.04, 0.036]
            c.add(gb.sweep(pts, rad, sides=12), body, f'{s}_arm', subd=1)
            c.limbs[f'{s}_arm'] = (pts, rad)
            c.limbs[f'{s}_fore'] = (pts[4:], rad[4:])
            c.anchors[f'{s}_hand'] = (wr, Vector((0, -1, 0)))
            c.anchors[f'{s}_wrist'] = (wr, (wr - el).normalized())
            c.anchors[f'{s}_shoulder'] = (sh + Vector((0, 0, 0.06)), Vector((0, 0, 1)))
            c.anchors[f'{s}_fingertips'] = (wr + (wr - el).normalized() * 0.05, (wr - el).normalized())
            c.anchors[f'{s}_arm'] = (pts[3], Vector((sg, 0, 0)))
        c.anchors['back'] = (Vector((0, xy(H * 0.5, -FRONT)[1], H * 0.5)), Vector((0, 1, 0)))
        top = H
    else:  # tree
        Ht, G = c.p.get('trunk_h', 1.0) * 1.0, c.p.get('trunk_g', 0.5) * 0.36

        def r_t(z):
            u = gb.clamp(z / Ht)
            return G * (1.25 - 0.55 * u + 0.5 * math.exp(-z / 0.08))

        def xy(z, th):
            tw = th + 1.3 * z  # the grain twists up the trunk
            k = 1 + 0.07 * math.sin(9 * tw) + 0.035 * math.sin(23 * tw + 2 * z)
            return r_t(z) * k * math.cos(th), r_t(z) * k * math.sin(th)
        c.add(gb.lathe([(Ht * k / 40, 0.1) for k in range(41)], 32, lambda i, z, r, th: (*xy(z, th), z),
                       top=(0, 0, Ht + 0.01)), body, 'torso', subd=1)
        c.layers.append((0.0, Ht, xy))
        branches = []
        bark = body
        for k in range(8):
            a = TAU * k / 8 + rng.uniform(-0.25, 0.25)
            z0 = Ht * rng.uniform(0.7, 0.96)
            out = Vector((math.cos(a), math.sin(a), 0))
            p0 = Vector((*xy(z0, a), z0)) * 0.9
            p0.z = z0
            L = rng.uniform(0.32, 0.5)
            pts = [p0, p0 + out * L * 0.35 + Z_UP * L * 0.35, p0 + out * L * 0.7 + Z_UP * L * 0.45,
                   p0 + out * L + Z_UP * L * 0.42 + Vector((0, 0, rng.uniform(-0.05, 0.05)))]
            c.add(gb.sweep(pts, [0.05, 0.035, 0.022, 0.008], sides=8), bark, 'branch', subd=1)
            branches.append((pts[2], out))
            tw = pts[2] + out * 0.06
            c.add(gb.sweep([pts[2], tw + Z_UP * 0.08, tw + out * 0.07 + Z_UP * 0.12], [0.014, 0.008, 0.003], sides=6), bark, 'branch')
        c.sites['branches'] = branches
        hz = Ht * 0.62
        hc, hr = Vector((0, xy(hz, FRONT)[1] * 0.7, hz)), (G * 0.9, G * 0.9, 0.12)
        c.anchors['base'] = (Vector((0, 0, 0.02)), Vector((0, -1, 0)))
        top = Ht
    c.sites['head'] = (hc, hr)
    a, b, h = hr
    face = Vector((*c.outer(hc.z, 0.0)[0].xy, hc.z)) if c.layers else hc + Vector((0, -b, 0))
    fy = face.y
    for s, sg in (('l', 1), ('r', -1)):
        e = Vector((sg * a * 0.42, fy + 0.004, hc.z + h * 0.18))
        c.anchors[f'{s}_eye'] = (e, Vector((sg * 0.2, -1, 0)).normalized())
        c.anchors[f'{s}_cheek'] = (e + Vector((sg * 0.02, 0.0, -h * 0.4)), Vector((sg * 0.5, -1, 0)).normalized())
        c.anchors[f'{s}_ear'] = (Vector((sg * a * 0.95, hc.y, hc.z)), Vector((sg, 0, 0)))
        if s not in c.p['no_eye'] and 'both' not in c.p['no_eye'] and kind != 'lump':
            c.add(P.blob(e, (0.022 * a / 0.12 + 0.006, 0.012, 0.018 * a / 0.12 + 0.005)), c.mat('void'), 'eyes')
            c.add(P.blob(e + Vector((0, -0.009, 0)), (0.0085,) * 3, u=10, v=8), c.mat('eye_pin'), 'eyes')
    mouth = Vector((0, fy + 0.006, hc.z - h * 0.45))
    if kind in ('mound', 'tree'):
        c.add(P.lump(rng, mouth, (a * 0.45, 0.02, h * 0.16), amp=0.3), c.mat('void'), 'mouth')
    for name, pos, n in (('face', Vector((0, fy, hc.z)), Vector((0, -1, 0))), ('mouth', mouth, Vector((0, -1, 0))),
                         ('lower_lip', mouth + Vector((0, 0, -0.01)), Vector((0, -1, 0))),
                         ('chin', mouth + Vector((0, 0, -h * 0.4)), Vector((0, -1, -0.5)).normalized()),
                         ('nose', Vector((0, fy - 0.004, hc.z - h * 0.1)), Vector((0, -1, 0))),
                         ('forehead', Vector((0, fy + 0.01, hc.z + h * 0.55)), Vector((0, -1, 0.4)).normalized()),
                         ('head', hc + Vector((0, 0, h)), Vector((0, 0, 1))), ('crown', Vector((0, 0, top)), Vector((0, 0, 1))),
                         ('scalp', Vector((0, 0, top)), Vector((0, 0, 1))), ('above_head', Vector((0, 0, top + 0.25)), Vector((0, 0, 1))),
                         ('neck', Vector((0, fy + 0.02, hc.z - h * 1.2)), Vector((0, -1, 0)))):
        c.anchors.setdefault(name, (pos, n))
    for name, z, d in (('chest', 0.55, 0.0), ('belly', 0.35, 0.0), ('waist', 0.33, 0.0), ('hips', 0.2, 0.0),
                       ('back', 0.55, math.pi), ('body', 0.45, 0.0), ('l_side', 0.45, math.pi / 2),
                       ('r_side', 0.45, -math.pi / 2), ('throat', 0.7, 0.0)):
        if name not in c.anchors:
            if c.layers:
                pos, n = c.outer(top * z, d)
            else:
                pos, n = Vector((0, -0.2, top * z)), Vector((0, -1, 0))
            c.anchors[name] = (pos, n)
    c.anchors['torso'] = c.anchors['chest']
    c.anchors['wounds'] = c.anchors['chest']


Z_UP = Vector((0, 0, 1))


# ---------------------------------------------------------------------------- assembly

def plan(rec, pmap):
    steps = []
    for tok in rec['features']:
        for name, kw in pmap.get(tok, []):
            steps.append((tok, name, kw))
    return steps


def run_parts(c, phase):
    """Run every step's part for this phase ('shape' before the base is meshed, 'build' on the
    meshed base, 'post' once everything is built: poses and cuts that move finished geometry).
    A part missing from the library, one that returns UNBUILT, or one that raises, is recorded
    once in c.skipped and not run again."""
    c.phase = phase
    for k, (tok, name, kw) in enumerate(c.steps):
        label = f"{name}({','.join(f'{a}={v}' for a, v in kw.items())})"
        if k in c.dead:
            continue
        fn = P.PARTS.get(name)
        if fn is None:
            c.dead.add(k)
            c.skipped.append(label)
            continue
        if phase not in fn.phases:
            continue
        try:
            inspect.signature(fn).bind(c, **kw)
        except TypeError:  # a parameter this part does not take: an unbuilt variant
            c.dead.add(k)
            c.skipped.append(label)
            continue
        try:
            result = fn(c, **kw)
        except Exception:
            print(f'PART-ERROR #{c.id} {label} for {tok}')
            traceback.print_exc()
            c.dead.add(k)
            c.skipped.append(label + '!error')
            continue
        if result == P.UNBUILT:
            c.dead.add(k)
            c.skipped.append(label)
        elif phase == fn.phases[-1]:
            c.applied.append(label)


def gross_skin(c, me, fade=0.012):
    """Displace every skin vertex by its theme's condition: big lumps plus pores, mostly inward,
    plus any bulge fields parts left (flesh swelling between net cords). Near any non-skin
    geometry (cloth, cords, eyes, wounds) the offset fades to zero and may only go inward, so
    nothing pokes through what sits on the skin."""
    from mathutils import bvhtree, kdtree, noise
    if not c.skin_slots:
        return 0
    k = CONDITIONS[c.cond]
    (la, lf), (pa, pf) = k['lump'], k['pore']
    polys = me.polygons
    skin_v, other_tris = set(), []
    for p in polys:
        if p.material_index in c.skin_slots:
            skin_v.update(p.vertices)
    verts = [v.co.copy() for v in me.vertices]
    for p in polys:
        if p.material_index not in c.skin_slots:
            other_tris.append(tuple(p.vertices))
    bvh = bvhtree.BVHTree.FromPolygons(verts, other_tris) if other_tris else None
    bulges = c.sites.get('bulges', []) if not (c.p['twin'] or c.p['crawl']) else []
    kd = None
    if bulges:
        kd = kdtree.KDTree(len(bulges))
        for i, (pos, _r, _a) in enumerate(bulges):
            kd.insert(pos, i)
        kd.balance()
    seed = Vector((c.id * 1.7, c.id * 2.9, c.id * 0.6))
    normals = [v.normal.copy() for v in me.vertices]  # cached: moving verts dirties them
    for i in skin_v:
        co, n = verts[i], normals[i]
        q = co * lf + seed
        lump = noise.fractal(q, 1.0, 2.0, 3)               # about -1..1, low frequency
        pore = noise.noise(co * pf + seed)
        d = la * (lump - 0.35) + pa * pore
        if kd is not None:
            for pos, j, dist in kd.find_range(co, 0.05):
                r, a = bulges[j][1], bulges[j][2]
                d += a * math.exp(-(dist / r) ** 2)
        d = min(d, k['out'] + (0.012 if kd is not None else 0.0))
        if bvh is not None:
            hit = bvh.find_nearest(co, fade)
            if hit[0] is not None:
                w = hit[3] / fade
                d = min(d * w, 0.0) if d > 0 else d * w
        me.vertices[i].co = co + n * d
    return len(skin_v)


EXPORT_TRIS = 19000  # Quest budget per creature (the brief's ceiling is 20,000); render meshes keep full detail


# ---------------------------------------------------------------------------- brief 22: colour on Quest

AO_RAYS, AO_DIST, AO_FLOOR = 10, 0.04, 0.4


def crease_darken(c, me):
    """Ray-count occlusion per vertex (craft.occlusion's cosine Fibonacci hemisphere) multiplied
    into the 'Col' corners as max(0.4, ao): creases, armpits, sockets and the seams where parts
    overlap go dark on the headset without a texture. Eyes and voids keep their factor colour."""
    from mathutils import bvhtree
    ca = me.color_attributes.get(P.COL)
    if ca is None:
        return 0.0
    t0 = time.time()
    me.calc_loop_triangles()
    co = [v.co.copy() for v in me.vertices]
    bvh = bvhtree.BVHTree.FromPolygons(co, [tuple(t.vertices) for t in me.loop_triangles])
    g = math.pi * (3 - math.sqrt(5))
    dirs = []
    for k in range(AO_RAYS):
        r = math.sqrt((k + 0.5) / AO_RAYS)
        dirs.append(Vector((r * math.cos(g * k), r * math.sin(g * k), math.sqrt(max(0.0, 1 - r * r)))))
    skip = {i for i in range(len(c.mats)) if P.slot_kind(c, i) in ('glow', 'void')}
    lit_v = set()
    for p in me.polygons:
        if p.material_index not in skip:
            lit_v.update(p.vertices)
    ao = [1.0] * len(co)
    for i in lit_v:
        n = me.vertices[i].normal
        if n.length < 0.5:
            continue
        R = n.to_track_quat('Z', 'Y').to_matrix()
        o = co[i] + n * 0.0008
        occ = 0.0
        for d in dirs:
            hit = bvh.ray_cast(o, R @ d, AO_DIST)
            if hit[0] is not None:
                occ += 1 - hit[3] / AO_DIST
        ao[i] = max(AO_FLOOR, 1 - occ / AO_RAYS)
    n = len(ca.data)
    flat = [0.0] * (n * 4)
    ca.data.foreach_get('color', flat)
    lv = [0] * len(me.loops)
    me.loops.foreach_get('vertex_index', lv)
    for li, vi in enumerate(lv):
        k = ao[vi]
        if k < 1.0:
            flat[4 * li] *= k
            flat[4 * li + 1] *= k
            flat[4 * li + 2] *= k
    ca.data.foreach_set('color', flat)
    return time.time() - t0


def export_material(src, name):
    """glTF material: base colour from the 'Col' layer (COLOR_0, factor white), PBR factors copied."""
    bsdf = next((n for n in src.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None) if src.node_tree else None

    def val(key, default):
        return bsdf.inputs[key].default_value if bsdf is not None and key in bsdf.inputs else default
    m = gb.principled(name, (1, 1, 1), rough=val('Roughness', 0.5), metallic=val('Metallic', 0.0),
                      alpha=val('Alpha', 1.0))
    nt = m.node_tree
    b = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    vc = nt.nodes.new('ShaderNodeVertexColor')
    vc.layer_name = P.COL
    nt.links.new(vc.outputs['Color'], b.inputs['Base Color'])
    return m


def export_glb(c, ob, path):
    """Export with COLOR_0. Lit slots swap to vertex-colour materials under their own names (Unity
    maps roles by name); eye and void slots keep their material, whose factor Unity reads."""
    me = ob.data
    ca = me.color_attributes.get(P.COL)
    if ca is not None:
        me.color_attributes.active_color = ca
        try:
            me.color_attributes.render_color_index = list(me.color_attributes).index(ca)
        except (AttributeError, ValueError):
            pass
    keep = list(me.materials)
    swapped = []
    for i, m in enumerate(keep):
        if P.slot_kind(c, i) in ('glow', 'void'):
            continue
        name = m.name
        m.name = name + '_render'
        me.materials[i] = export_material(m, name)
        swapped.append((i, m, name))
    kw = dict(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=True,
              export_materials='EXPORT')
    try:
        for extra in (dict(export_vertex_color='ACTIVE', export_attributes=False),
                      dict(export_vertex_color='MATERIAL', export_attributes=False),
                      dict(export_vertex_color='MATERIAL'), dict(export_colors=True), {}):
            try:
                bpy.ops.export_scene.gltf(**kw, **extra)
                break
            except TypeError:
                continue
    finally:
        for i, m, name in swapped:
            ex = me.materials[i]
            me.materials[i] = m
            bpy.data.materials.remove(ex)
            m.name = name


def glb_colours(path):
    """COLOR_0 of every primitive in a glb, as linear RGB tuples (None if any primitive lacks it)."""
    import struct
    with open(path, 'rb') as f:
        data = f.read()
    jlen = struct.unpack('<I', data[12:16])[0]
    j = json.loads(data[20:20 + jlen])
    bin_at = 20 + jlen + 8
    out = []
    for mesh in j['meshes']:
        for prim in mesh['primitives']:
            if 'COLOR_0' not in prim['attributes']:
                return None
            acc = j['accessors'][prim['attributes']['COLOR_0']]
            view = j['bufferViews'][acc['bufferView']]
            ncomp = {'VEC3': 3, 'VEC4': 4}[acc['type']]
            fmt, scale = {5126: ('f', 1.0), 5123: ('H', 65535.0), 5121: ('B', 255.0)}[acc['componentType']]
            size = struct.calcsize('<' + fmt)
            stride = view.get('byteStride', size * ncomp)
            base = bin_at + view.get('byteOffset', 0) + acc.get('byteOffset', 0)
            for k in range(acc['count']):
                vals = struct.unpack_from('<' + fmt * 3, data, base + k * stride)
                out.append(tuple(v / scale for v in vals))
    return out


def palette_hits(cols, c):
    """For each palette role the creature uses: how many COLOR_0 entries are that tone times an
    occlusion factor in [0.35, 1] (same hue and chroma, any shade). 'black' counts near-black."""
    def unit(v):
        n = math.sqrt(sum(x * x for x in v))
        return tuple(x / n for x in v) if n > 1e-6 else None
    targets = {'skin ' + c.skin_hex: scale_rgb(hexrgb(c.skin_hex), DARK['skin']),
               'bone ' + c.pal['bone']: scale_rgb(hexrgb(c.pal['bone']), DARK['bone']),
               'bone-rim ' + c.pal['bone']: hexrgb(c.pal['bone'])}
    if c.cloth_hex:
        targets['cloth ' + c.cloth_hex] = scale_rgb(hexrgb(c.cloth_hex), DARK['cloth'])
    hits = {k: 0 for k in targets}
    hits['black'] = 0
    tu = {k: (unit(t), math.sqrt(sum(x * x for x in t))) for k, t in targets.items()}
    for v in cols:
        mag = math.sqrt(sum(x * x for x in v))
        if max(v) < 0.02:
            hits['black'] += 1
            continue
        u = unit(v)
        for k, (t, tm) in tu.items():
            if t is not None and sum(a * b for a, b in zip(u, t)) > 0.9995 and 0.35 * tm <= mag <= 1.02 * tm:
                hits[k] += 1
    return hits


def render_coloured(scene, obs, path):
    """ALL-COLOURED.png: the exported (decimated) meshes in a 10 x 10 grid, Workbench shading the
    'Col' attribute only, so the sheet shows exactly the colour the headset receives."""
    CW, CH = 1.0, 1.35
    for o in list(scene.objects):
        if o.type == 'LIGHT':
            bpy.data.objects.remove(o)
    for ob, c in obs:
        k = c.id - 1
        row, col = k // 10, k % 10
        vs = c.mesh.vertices
        xs, ys, zs = [v.co.x for v in vs], [v.co.y for v in vs], [v.co.z for v in vs]
        w, h = max(xs) - min(xs), max(zs)
        rel = math.sqrt(c.rec['size'] / 2.5) * 0.45 + 0.55
        s = min(CH * 0.86 * rel / h, CW * 0.9 / w)
        x0, z0 = (col - 4.5) * CW, (9 - row) * CH
        ob.scale = (s,) * 3
        ob.location = (x0 - (min(xs) + max(xs)) / 2 * s, -(min(ys) + max(ys)) / 2 * s, z0)
        ob.rotation_euler = (0, 0, 0)
        cu = bpy.data.curves.new(f'Label_{c.id:03d}', 'FONT')
        cu.body = f'#{c.id:03d} {c.name}'
        cu.align_x, cu.align_y = 'CENTER', 'TOP'
        cu.size = 0.06
        lb = bpy.data.objects.new(cu.name, cu)
        lb.location = (x0, -0.5, z0 - 0.01)
        lb.rotation_euler = (math.radians(90), 0, 0)
        lb.color = (0.85, 0.92, 0.88, 1)
        scene.collection.objects.link(lb)
    W, H = 10 * CW + 0.2, 10 * CH + 0.15
    cam_d = bpy.data.cameras.new('SheetCam')
    cam_d.type = 'ORTHO'
    cam_d.sensor_fit = 'VERTICAL'
    cam_d.ortho_scale = H
    cam = bpy.data.objects.new('SheetCam', cam_d)
    cam.location = (0, -20, 10 * CH / 2 - 0.12)
    cam.rotation_euler = (math.radians(90), 0, 0)
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.engine = 'BLENDER_WORKBENCH'
    sh = scene.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'VERTEX'
    sh.show_cavity = False
    sh.background_type = 'VIEWPORT'
    sh.background_color = (0.02, 0.022, 0.026)
    scene.render.resolution_x, scene.render.resolution_y = int(3000 * W / H), 3000
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = path
    t0 = time.time()
    bpy.ops.render.render(write_still=True)
    print(f'SHEET {scene.render.resolution_x}x{scene.render.resolution_y} seconds={time.time() - t0:.1f} -> {path}')


def build_creature(rec, pmap):
    """Build one bestiary record. Returns the Creature with its merged mesh in c.mesh."""
    c = Creature(rec, plan(rec, pmap))
    run_parts(c, 'shape')
    if c.p['special']:
        build_special(c)
    else:
        Figure(c).build()
    run_parts(c, 'build')
    if c.p['twin']:  # the second body, back to back, carries every part the first one has
        for tag, me in list(c.meshes):
            twin = me.copy()
            twin.transform(Matrix.Translation((0, 0.17, 0)) @ Matrix.Rotation(math.pi, 4, 'Z'))
            c.meshes.append([tag + '_twin', twin])
        c.lights += [(Vector((-p.x, 0.17 - p.y, p.z)), rgb, w) for p, rgb, w in c.lights]
    if c.p['crawl']:
        parts_themes.warp(c, Matrix.Translation((0, 0, 0.12)) @ Matrix.Rotation(math.radians(-62), 4, 'X')
                          @ Matrix.Translation((0, 0, -0.45)))
    run_parts(c, 'post')
    parts_themes.run_late(c)
    P.colour_new_meshes(c, {m.as_pointer() for _t, m in c.meshes})  # the base figure, twins, late geometry: any still bare
    me = gb.merge(f'Creature_{c.id:03d}', [m for _t, m in c.meshes], c.mats)
    c.skin_verts = gross_skin(c, me)
    me.update()
    c.crease_seconds = crease_darken(c, me)
    lo = min(min(v.co.z for v in me.vertices), 0.0) - c.p.get('lift', 0.0)  # lift: hangs or hovers clear of the floor
    me.transform(Matrix.Translation((0, 0, -lo)))
    c.lights = [(pos + Vector((0, 0, -lo)), rgb, w) for pos, rgb, w in c.lights]
    c.mesh = me
    return c


def place(c, scene, location=(0, 0, 0), rot_z=0.0):
    """Link the creature as an object (scaled to its size) plus its inner lights."""
    ob = bpy.data.objects.new(f'{c.id:03d}_{c.name}', c.mesh)
    scene.collection.objects.link(ob)
    ob.location = location
    ob.scale = (c.rec['size'],) * 3
    ob.rotation_euler = (0, 0, rot_z)
    bpy.context.view_layer.update()
    for k, (pos, rgb, watts) in enumerate(c.lights):
        ld = bpy.data.lights.new(f'{ob.name}_L{k}', 'POINT')
        ld.color = rgb
        ld.energy = watts * c.rec['size'] ** 2
        ld.shadow_soft_size = 0.02
        lo = bpy.data.objects.new(ld.name, ld)
        lo.location = ob.matrix_world @ pos
        scene.collection.objects.link(lo)
    return ob


def parse_ids(argv):
    if '--ids' not in argv:
        return None
    spec = argv[argv.index('--ids') + 1]
    out = set()
    for part in spec.split(','):
        a, _, b = part.partition('-')
        out.update(range(int(a), int(b or a) + 1))
    return out


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    ids = parse_ids(argv)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    pmap = load_map()
    recs = [r for r in load_bestiary() if ids is None or r['id'] in ids]
    out_dir = os.path.join(REPO, 'unity', 'Assets', 'Art', 'Creatures')
    os.makedirs(out_dir, exist_ok=True)
    t0 = time.time()
    built = stub = 0
    missing = {}
    failed = []
    export = '--no-export' not in argv
    before = 0
    for k in range(1, 101):
        old = os.path.join(out_dir, f'{k:03d}.glb')
        if os.path.exists(old) and glb_colours(old):
            before += 1
    print(f'COLOUR-BEFORE creature glbs with COLOR_0 = {before} of 100')
    coloured, uniform, sheet = 0, [], []
    for rec in recs:
        c = build_creature(rec, pmap)
        ob = place(c, scene)
        full = rec['theme'] in BUILT_THEMES
        for name in c.skipped:
            missing[name] = missing.get(name, 0) + 1
        status = 'BUILT' if full and not c.skipped else 'STUB'
        if full and c.skipped:
            failed.append(f'#{c.id} {c.name} skipped {c.skipped}')
        if full and export and not c.skipped:
            for o in scene.objects:
                o.select_set(o is ob)
            bpy.context.view_layer.objects.active = ob
            tris = gb.triangles(c.mesh)
            if tris > EXPORT_TRIS:
                dec = ob.modifiers.new('budget', 'DECIMATE')
                dec.decimate_type = 'COLLAPSE'
                dec.ratio = EXPORT_TRIS / tris * 0.97
            ev = ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
            out_tris = gb.triangles(ev.to_mesh())
            ev.to_mesh_clear()
            path = os.path.join(out_dir, f'{c.id:03d}.glb')
            export_glb(c, ob, path)
            print(f'EXPORT #{c.id:03d} tris={out_tris} -> {path}')
            cols = glb_colours(path)
            if not cols:
                failed.append(f'#{c.id} exported without COLOR_0')
            else:
                distinct = {tuple(round(x, 3) for x in v) for v in cols}
                if len(distinct) < 3:
                    uniform.append(c.id)
                    failed.append(f'#{c.id} COLOR_0 is uniform ({len(distinct)} distinct)')
                else:
                    coloured += 1
                hits = palette_hits(cols, c)
                print(f'COLOUR #{c.id:03d} {c.name:24s} COLOR_0={len(cols)} distinct={len(distinct)} '
                      f'crease_s={c.crease_seconds:.1f} palette_hits=' +
                      ' '.join(f'[{k}]={v}' for k, v in hits.items()))
                if c.id in (2, 17):
                    def srgb8(x):
                        x = min(max(x, 0.0), 1.0)
                        return round(255 * (1.055 * x ** (1 / 2.4) - 0.055 if x > 0.0031308 else 12.92 * x))
                    step = max(1, len(cols) // 12)
                    srgb = sorted({tuple(srgb8(x) for x in v) for v in cols[::step]})[:12]
                    print(f'SAMPLE #{c.id:03d} {c.name} sRGB(0-255), every {step}th COLOR_0: {srgb}')
            sheet.append((ob, c))
            if out_tris > EXPORT_TRIS:
                failed.append(f'#{c.id} exports {out_tris} triangles, over the {EXPORT_TRIS} budget')
            if tris > EXPORT_TRIS:
                print(f'DECIMATED #{c.id:03d} {tris} -> {out_tris}')
            built += 1
        else:
            stub += 1
        print(f'{status} #{c.id:03d} {c.name:24s} base={c.base:12s} parts={len(c.applied):2d} '
              f'skipped={len(c.skipped):2d} tris={gb.triangles(c.mesh):6d}')
    print(f'CREATURES built={built} stub={stub} seconds={time.time() - t0:.1f}')
    print(f'COLOUR-AFTER creature glbs with non-uniform COLOR_0 = {coloured} of {built} exported '
          f'(before: {before} of 100)')
    if sheet and ids is None:
        render_coloured(scene, sheet, os.path.join(REPO, 'ALL-COLOURED.png'))
    if missing:
        print('UNBUILT-PARTS ' + ' '.join(f'{k}:{v}' for k, v in sorted(missing.items())))
    if failed:
        raise RuntimeError('creatures not fully built:\n  ' + '\n  '.join(failed))


if __name__ == '__main__':
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
