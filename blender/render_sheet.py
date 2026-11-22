# The GOLIATH contact sheet: all 100 registry ghosts in a 10x10 grid, each labelled with its
# name, rendered with EEVEE to tools/out/ghost-sheet.png (4096x4096).
#   blender -b --python blender/render_sheet.py                 # full render
#   blender -b --python blender/render_sheet.py -- --preview    # 1024 px, 16 samples
#   blender -b --python blender/render_sheet.py -- --crawler-only   # just tools/out/crawler-preview.png
# Every run also renders tools/out/crawler-preview.png (the crawler mid-drag and reaching).
import math
import os
import sys
import time
import traceback

import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ghost_bodies as gb  # noqa: E402

SX, SY = 2.0, 2.4  # column and row spacing, meters
BOSS_CELLS = [(3, 4), (4, 3), (4, 4), (4, 5), (5, 4)]  # a plus around the centre cell (row, col)
AZ, EL = 15.0, 58.0
LABEL = 0.22


def layout(ghosts):
    bosses = [g for g in ghosts if g['hp'] == 5]
    assert len(bosses) == 5, f'expected 5 hp-5 mini-bosses, found {len(bosses)}'
    cells = {cell: g for cell, g in zip(BOSS_CELLS, bosses)}
    free = [(r, c) for r in range(10) for c in range(10) if (r, c) not in cells]
    for cell, g in zip(free, [g for g in ghosts if g['hp'] != 5]):
        cells[cell] = g
    return cells


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    preview = '--preview' in argv
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    ghosts = gb.load_registry()
    templates = gb.build_all()
    cells = layout(ghosts)

    label_mat = gb.principled('Label', (0.0, 0.0, 0.0), (0.92, 0.9, 0.85), 2.2, rough=1.0)
    boss_label_mat = gb.principled('LabelBoss', (0.0, 0.0, 0.0), gb.srgb_to_linear((1.0, 0.8, 0.35)), 3.0, rough=1.0)

    placed, labels = [], []
    for (r, c), g in sorted(cells.items()):
        boss = g['hp'] == 5
        x, y = (c - 4.5) * SX, (4.5 - r) * SY
        base, glow, eye = gb.ghost_colors(g['hue'], g['emissive'])
        body_mat = gb.principled(f"G{g['id']:03d}_Body", base, glow, g['emissive'] * 1.6,
                                 alpha=g['opacity'], rough=0.45, coat=0.3)
        eye_mat = gb.principled(f"G{g['id']:03d}_Eye", eye, eye, 5.0 + 6.0 * g['emissive'], rough=0.2)
        ob = bpy.data.objects.new(f"Ghost_{g['id']:03d}_{g['name']}", templates[g['body']])
        scene.collection.objects.link(ob)
        for slot, mat in ((0, body_mat), (1, eye_mat)):
            ob.material_slots[slot].link = 'OBJECT'
            ob.material_slots[slot].material = mat
        hover = 0.0 if g['body'] in ('blob', 'squat', 'crawler') else 0.05 * g['size']
        ob.location = (x, y, hover)
        ob.scale = (g['size'],) * 3
        jitter = math.radians(((g['id'] * 37) % 13 - 6))
        ob.rotation_euler = (0, 0, -math.radians(AZ) * 0.6 if boss else jitter)
        placed.append(ob)

        cu = bpy.data.curves.new(f"Label_{g['id']:03d}", 'FONT')
        cu.body = g['name']
        cu.align_x, cu.align_y = 'CENTER', 'CENTER'
        cu.size = LABEL * (1.2 if boss else 1.0)
        cu.materials.append(boss_label_mat if boss else label_mat)
        lb = bpy.data.objects.new(cu.name, cu)
        if boss:  # bosses are large enough to hide a floor label; float theirs over the head
            lb.location = (x, y, hover + max(v.co.z for v in templates[g['body']].vertices) * g['size'] + 0.3)
        else:
            lb.location = (x, y - 0.40 * SY, 0.25)
        scene.collection.objects.link(lb)
        labels.append(lb)

    coords = [(x, y, z) for x in (-4.5 * SX - 1.4, 4.5 * SX + 1.4)
              for y in (-4.5 * SY - 1.8, 4.5 * SY + 1.0) for z in (0.0, 2.6)]
    res = (1024, 1024) if preview else (4096, 4096)
    cam = gb.studio(scene, coords, az_deg=AZ, el_deg=EL, lens=85, res=res, samples=16 if preview else 64)
    for lb in labels:  # billboards parallel to the image plane
        lb.rotation_euler = cam.rotation_euler

    img = scene.render.image_settings
    img.file_format = 'PNG'
    img.color_mode = 'RGB'
    img.color_depth = '8'
    name = 'ghost-sheet-preview.png' if preview else 'ghost-sheet.png'
    scene.render.filepath = os.path.join(gb.REPO, 'tools', 'out', name)

    n_ghosts = sum(1 for o in scene.objects if o.name.startswith('Ghost_'))
    n_labels = sum(1 for o in scene.objects if o.type == 'FONT')
    print(f'SCENE ghosts={n_ghosts} labels={n_labels} bosses={[cells[c]["name"] for c in BOSS_CELLS]}')
    assert n_ghosts == 100 and n_labels == 100

    t0 = time.time()
    bpy.ops.render.render(write_still=True)
    dt = time.time() - t0
    size = os.path.getsize(scene.render.filepath)
    print(f'RENDER engine={scene.render.engine} {res[0]}x{res[1]} seconds={dt:.1f} bytes={size} -> {scene.render.filepath}')


def crawler_preview():
    """tools/out/crawler-preview.png: the crawler alone and large, mid-drag (left) and reaching (right),
    on the bodies-preview studio."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    mats = gb.template_materials('crawler')
    for x, pose in ((-0.75, 'drag'), (0.75, 'reach')):
        me = gb.merge(f'crawler_{pose}', gb.body_crawler(pose), mats)
        ob = bpy.data.objects.new(me.name, me)
        scene.collection.objects.link(ob)
        ob.location = (x, 0, 0)
        ob.rotation_euler = (0, 0, math.radians(-62))  # three-quarter side: the drag reads along the floor
        print(f'CRAWLER {pose:5s} tris={gb.triangles(me)} size_m={ob.dimensions.x:.2f}x{ob.dimensions.y:.2f}x{ob.dimensions.z:.2f}')
    coords = [(x, y, z) for x in (-1.35, 1.35) for y in (-0.6, 0.6) for z in (0.0, 0.6)]
    gb.studio(scene, coords, az_deg=22, el_deg=22, lens=70, res=(2400, 1200), samples=32)
    scene.render.filepath = os.path.join(gb.REPO, 'tools', 'out', 'crawler-preview.png')
    bpy.ops.render.render(write_still=True)
    print('PREVIEW', scene.render.filepath)


if __name__ == '__main__':
    try:
        if '--crawler-only' not in sys.argv:
            main()
        crawler_preview()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
