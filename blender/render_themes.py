# The bestiary sheets: one theme of ten (two rows of five, each on its plaque) on the dark wet
# studio floor, lit in the theme's colour; or --book, all 100 in a 10 x 10 grid with "#id name".
#   blender -b --python blender/render_themes.py -- --theme 2            # tools/out/theme-02-hanged.png + HANGED.png
#   blender -b --python blender/render_themes.py -- --theme 2 --preview  # 2400 px wide, 16 samples
#   blender -b --python blender/render_themes.py -- --book               # ALL-CREATURES.png, 4000 px wide
#   add --width N to drop the resolution (the render budget is ~10 minutes a theme)
import math
import os
import shutil
import sys
import time
import traceback

import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_creatures as bc  # noqa: E402
import ghost_bodies as gb  # noqa: E402
import render_drowned as rd  # noqa: E402

# number, bestiary theme, file slug, repo-root name, floor glow, wall glow, rim, moon
THEMES = [
    (1, 'The Drowned', 'drowned', 'DROWNED', (0.3, 0.85, 0.8), (0.2, 0.6, 0.7), (0.55, 0.8, 1.0), (0.72, 0.82, 1.0)),
    (2, 'The Hanged', 'hanged', 'HANGED', (0.55, 0.45, 0.8), (0.35, 0.3, 0.6), (0.7, 0.6, 1.0), (0.75, 0.72, 0.95)),
    (3, 'The Plague-Dead', 'plague-dead', 'PLAGUE-DEAD', (0.65, 0.8, 0.25), (0.45, 0.55, 0.2), (0.8, 0.95, 0.45), (0.85, 0.9, 0.7)),
    (4, 'The Dismembered', 'dismembered', 'DISMEMBERED', (0.9, 0.18, 0.12), (0.6, 0.1, 0.08), (1.0, 0.45, 0.4), (0.9, 0.78, 0.78)),
    (5, 'The Buried Alive', 'buried-alive', 'BURIED-ALIVE', (0.75, 0.5, 0.22), (0.5, 0.35, 0.18), (0.95, 0.75, 0.45), (0.85, 0.8, 0.7)),
    (6, 'The Burned', 'burned', 'BURNED', (1.0, 0.4, 0.08), (0.7, 0.25, 0.05), (1.0, 0.6, 0.3), (0.95, 0.75, 0.6)),
    (7, 'The Starved', 'starved', 'STARVED', (0.8, 0.75, 0.55), (0.5, 0.48, 0.36), (0.95, 0.9, 0.75), (0.85, 0.85, 0.8)),
    (8, 'The Anatomised', 'anatomised', 'ANATOMISED', (0.45, 0.85, 0.9), (0.3, 0.6, 0.65), (0.75, 0.95, 1.0), (0.85, 0.92, 0.95)),
    (9, 'The Frozen', 'frozen', 'FROZEN', (0.55, 0.8, 1.0), (0.4, 0.6, 0.85), (0.7, 0.88, 1.0), (0.8, 0.9, 1.0)),
    (10, 'The Grand Dead', 'grand-dead', 'GRAND-DEAD', (0.85, 0.65, 0.3), (0.5, 0.35, 0.6), (1.0, 0.85, 0.55), (0.85, 0.8, 0.95)),
]


def build(recs, pmap):
    built = []
    for rec in recs:
        c = bc.build_creature(rec, pmap)
        assert not c.skipped, f'#{c.id} skipped {c.skipped}'
        xs = [v.co.x for v in c.mesh.vertices]
        built.append((c, (min(xs) * rec['size'], max(xs) * rec['size'])))
        print(f'BUILT #{c.id:03d} {c.name:24s} parts={len(c.applied):2d} tris={gb.triangles(c.mesh):6d} mats={len(c.mats)}')
    return built


def render_theme(num, preview, width_px):
    _n, theme, slug, root, floor_glow, wall_glow, rim, moon = THEMES[num - 1]
    scene = bpy.context.scene
    pmap = bc.load_map()
    recs = [r for r in bc.load_bestiary() if r['theme'] == theme]
    assert len(recs) == 10, (theme, len(recs))
    t0 = time.time()
    built = build(recs, pmap)
    print(f'BUILD seconds={time.time() - t0:.1f}')
    label_mat = gb.principled('Plaque', (0, 0, 0), (0.85, 0.92, 0.88), 2.0, rough=1.0)
    rows = [built[:5], built[5:]]
    width = max(sum(hi - lo for _c, (lo, hi) in row) + rd.GAP * (len(row) - 1) for row in rows)
    top = max(max(v.co.z for v in c.mesh.vertices) * c.rec['size'] for c, _ in built)
    rd.stage(scene, width, floor_glow=floor_glow, wall_glow=wall_glow, rim=rim, moon=moon)
    for ob in scene.objects:
        if ob.name.startswith('Rim'):
            ob.location.z = max(2.4, top * 1.15)
        if ob.name == 'Fog':
            ob.scale.z = max(0.7, top * 0.3)
    coords = []
    for xx in (-width / 2 - 0.12, width / 2 + 0.12):
        for yy in (-0.55, 0.35):
            for zz in (-0.16, top + 0.06):
                coords += [xx, yy, zz]
    rd.camera(scene, coords, lens=70)
    aspect = (width + 0.24) / (top + 0.22) * 1.02
    wpx = (2400 if width_px == 6000 else width_px) if preview else width_px
    rd.setup_render(scene, (wpx, int(wpx / aspect)), 16 if preview else 96)
    t1 = time.time()
    outs = []
    tag = 'preview' if preview else 'full'
    for k, row in enumerate(rows):
        objs, _w, _t = rd.lay_row(scene, row, label_mat)
        print(f'SCENE row={k} names={[c.name for c, _ in row]}')
        path = os.path.join(gb.REPO, 'tools', 'out', f'_{slug}-{tag}-row{k}.png')
        scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        outs.append(path)
        for o in objs:
            bpy.data.objects.remove(o)
    name = f'theme-{num:02d}-{slug}' + ('-preview' if preview else '') + '.png'
    out = os.path.join(gb.REPO, 'tools', 'out', name)
    w, h = rd.stitch(outs, out)
    for p in outs:
        os.remove(p)
    print(f'RENDER {w}x{h} rows=2 seconds={time.time() - t1:.1f} bytes={os.path.getsize(out)} -> {out}')
    if not preview:
        dst = os.path.join(gb.REPO, f'{root}.png')
        shutil.copyfile(out, dst)
        print(f'COPIED -> {dst} bytes={os.path.getsize(dst)}')


def render_book(width_px, samples):
    """All 100 on ten shelves of ten, each creature fitted to its cell (height kept relative by
    the square root of its size, so the giants still read as giants), "#id name" under each."""
    scene = bpy.context.scene
    pmap = bc.load_map()
    recs = bc.load_bestiary()
    assert len(recs) == 100
    t0 = time.time()
    CW, CH, LAB = 1.0, 1.35, 0.06
    label_mat = gb.principled('Plaque', (0, 0, 0), (0.85, 0.92, 0.88), 2.5, rough=1.0)
    shelf_mat = rd.caustic_material('Shelf', (0.004, 0.005, 0.006), (0.3, 0.6, 0.7), 0.05, 2.2, 0.35)
    tallest = 0.0
    for rec in recs:
        k = rec['id'] - 1
        row, col = k // 10, k % 10
        c = bc.build_creature(rec, pmap)
        assert not c.skipped, f'#{c.id} skipped {c.skipped}'
        vs = c.mesh.vertices
        xs, ys, zs = [v.co.x for v in vs], [v.co.y for v in vs], [v.co.z for v in vs]
        w, d, h = max(xs) - min(xs), max(ys) - min(ys), max(zs)
        rel = math.sqrt(rec['size'] / 2.5) * 0.45 + 0.55
        s = min(CH * 0.86 * rel / h, CW * 0.9 / w)
        c.rec = dict(rec, size=s)
        x0 = (col - 4.5) * CW
        z0 = (9 - row) * CH
        bc.place(c, scene, location=(x0 - (min(xs) + max(xs)) / 2 * s, -(min(ys) + max(ys)) / 2 * s, z0),
                 rot_z=math.radians(((c.id * 37) % 11 - 5) * 1.5))
        tallest = max(tallest, h * s)
        cu = bpy.data.curves.new(f'Label_{c.id:03d}', 'FONT')
        cu.body = f'#{c.id:03d} {c.name}'
        cu.align_x, cu.align_y = 'CENTER', 'TOP'
        cu.size = LAB
        cu.materials.append(label_mat)
        lb = bpy.data.objects.new(cu.name, cu)
        lb.location = (x0, -0.5, z0 - 0.01)
        lb.rotation_euler = (math.radians(90), 0, 0)
        scene.collection.objects.link(lb)
        print(f'BOOK #{c.id:03d} {c.name:24s} scale={s:.3f}')
    for row in range(10):
        z0 = (9 - row) * CH
        me = bpy.data.meshes.new(f'Shelf{row}')
        me.from_pydata([(-5.1, -0.45, z0), (5.1, -0.45, z0), (5.1, 0.6, z0), (-5.1, 0.6, z0)], [], [(0, 1, 2, 3)])
        me.materials.append(shelf_mat)
        ob = bpy.data.objects.new(me.name, me)
        scene.collection.objects.link(ob)
        try:
            ob.visible_shadow = False
        except AttributeError:
            pass
    print(f'BUILD seconds={time.time() - t0:.1f}')
    world = bpy.data.worlds.new('Night')
    scene.world = world
    world.color = (0.0002, 0.00025, 0.0004)
    wall = bpy.data.meshes.new('Backdrop')
    wall.from_pydata([(-8, 0.7, -2), (8, 0.7, -2), (8, 0.7, 16), (-8, 0.7, 16)], [], [(0, 1, 2, 3)])
    wall.materials.append(rd.caustic_material('Wall', (0.0015, 0.002, 0.0025), (0.2, 0.5, 0.6), 0.01, 1.2, 0.9))
    scene.collection.objects.link(bpy.data.objects.new('Backdrop', wall))
    for name, rot, energy, col in (('Key', (-0.55, -0.6, 1.0), 2.4, (0.75, 0.82, 1.0)), ('RimSun', (0.2, 1.0, 0.5), 3.5, (0.6, 0.8, 1.0))):
        ld = bpy.data.lights.new(name, 'SUN')
        ld.energy = energy
        ld.color = col
        ld.angle = math.radians(1.0)
        ob = bpy.data.objects.new(name, ld)
        ob.rotation_euler = (Vector((0, 0, 0)) - Vector(rot)).to_track_quat('-Z', 'Y').to_euler()
        scene.collection.objects.link(ob)
    fill = rd.area(scene, 'Fill', (0, -12, 7), (0, 0, 6.5), 10.0, 900, (0.45, 0.6, 0.85))
    fill.visible_glossy = False
    cam_d = bpy.data.cameras.new('Camera')
    cam_d.type = 'ORTHO'
    W, H = 10 * CW + 0.2, 10 * CH + 0.15
    cam_d.ortho_scale = max(W, H)
    cam = bpy.data.objects.new('Camera', cam_d)
    cam.location = (0, -20, (10 * CH) / 2 - 0.12)
    cam.rotation_euler = (math.radians(90), 0, 0)
    scene.collection.objects.link(cam)
    scene.camera = cam
    rd.setup_render(scene, (int(width_px * W / H) if W < H else width_px, width_px if W < H else int(width_px * H / W)), samples)
    if W < H:  # the long edge is the height: keep 4000 px across
        scene.render.resolution_x, scene.render.resolution_y = width_px, int(width_px * H / W)
        cam_d.sensor_fit = 'VERTICAL'
        cam_d.ortho_scale = H
    out = os.path.join(gb.REPO, 'tools', 'out', 'all-creatures.png')
    scene.render.filepath = out
    t1 = time.time()
    bpy.ops.render.render(write_still=True)
    print(f'RENDER {scene.render.resolution_x}x{scene.render.resolution_y} seconds={time.time() - t1:.1f} -> {out}')
    dst = os.path.join(gb.REPO, 'ALL-CREATURES.png')
    shutil.copyfile(out, dst)
    print(f'COPIED -> {dst} bytes={os.path.getsize(dst)}')


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    bpy.ops.wm.read_factory_settings(use_empty=True)
    width_px = int(argv[argv.index('--width') + 1]) if '--width' in argv else 6000
    if '--book' in argv:
        render_book(int(argv[argv.index('--width') + 1]) if '--width' in argv else 4000, 16 if '--preview' in argv else 64)
    else:
        render_theme(int(argv[argv.index('--theme') + 1]), '--preview' in argv, width_px)


if __name__ == '__main__':
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
