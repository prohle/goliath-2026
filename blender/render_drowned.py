# The Drowned (bestiary ids 1-10), built from the parts library and rendered large in one row,
# each named on a plaque, on a dark wet studio floor under water-caustic light (EEVEE).
#   blender -b --python blender/render_drowned.py                # tools/out/theme-01-drowned.png + DROWNED.png
#   blender -b --python blender/render_drowned.py -- --preview   # 1800 px wide, 16 samples
import math
import os
import shutil
import sys
import time
import traceback

import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_creatures as bc  # noqa: E402
import ghost_bodies as gb  # noqa: E402

IDS = range(1, 11)
GAP = 0.30          # metres between neighbours' bounding boxes
LABEL = 0.075       # plaque text height, metres
EL = 7.0            # camera elevation, degrees


def caustic_material(name, base, glow, strength, scale, rough):
    """Floor/backdrop: dark wet stone with a voronoi edge network glowing like light through water."""
    mat = gb.principled(name, base, rough=rough, coat=0.6)
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    tc = nt.nodes.new('ShaderNodeTexCoord')
    mapping = nt.nodes.new('ShaderNodeMapping')
    mapping.inputs['Scale'].default_value = (1.0, 1.6, 1.0)
    nt.links.new(tc.outputs['Object'], mapping.inputs['Vector'])
    warp = nt.nodes.new('ShaderNodeTexNoise')
    warp.inputs['Scale'].default_value = scale * 0.35
    vor = nt.nodes.new('ShaderNodeTexVoronoi')
    vor.feature = 'DISTANCE_TO_EDGE'
    vor.inputs['Scale'].default_value = scale
    add = nt.nodes.new('ShaderNodeVectorMath')
    add.operation = 'ADD'
    nt.links.new(mapping.outputs['Vector'], add.inputs[0])
    nt.links.new(mapping.outputs['Vector'], warp.inputs['Vector'])
    nt.links.new(warp.outputs['Color'], add.inputs[1])
    nt.links.new(add.outputs['Vector'], vor.inputs['Vector'])
    ramp = nt.nodes.new('ShaderNodeValToRGB')
    ramp.color_ramp.elements[0].position = 0.0
    ramp.color_ramp.elements[0].color = (1, 1, 1, 1)
    ramp.color_ramp.elements[1].position = 0.06
    ramp.color_ramp.elements[1].color = (0, 0, 0, 1)
    nt.links.new(vor.outputs['Distance'], ramp.inputs['Fac'])
    patch = nt.nodes.new('ShaderNodeTexNoise')  # light pools: brighter in some places than others
    patch.inputs['Scale'].default_value = 0.6
    nt.links.new(tc.outputs['Object'], patch.inputs['Vector'])
    mul = nt.nodes.new('ShaderNodeMath')
    mul.operation = 'MULTIPLY'
    nt.links.new(ramp.outputs['Color'], mul.inputs[0])
    nt.links.new(patch.outputs['Fac'], mul.inputs[1])
    bsdf.inputs['Emission Color'].default_value = (*glow, 1)
    scale_node = nt.nodes.new('ShaderNodeMath')
    scale_node.operation = 'MULTIPLY'
    scale_node.inputs[1].default_value = strength
    nt.links.new(mul.outputs['Value'], scale_node.inputs[0])
    nt.links.new(scale_node.outputs['Value'], bsdf.inputs['Emission Strength'])
    return mat


def area(scene, name, loc, target, size, energy, color):
    ld = bpy.data.lights.new(name, 'AREA')
    ld.shape = 'DISK'
    ld.size = size
    ld.energy = energy
    ld.color = color
    ob = bpy.data.objects.new(name, ld)
    ob.location = loc
    ob.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    scene.collection.objects.link(ob)
    return ob


def setup_render(scene, res, samples):
    for engine in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT'):
        try:
            scene.render.engine = engine
            break
        except TypeError:
            continue
    scene.render.resolution_x, scene.render.resolution_y = res
    scene.render.resolution_percentage = 100
    for attr, val in (('taa_render_samples', samples), ('use_raytracing', False), ('use_shadows', True),
                      ('shadow_ray_count', 2), ('use_gtao', True), ('volumetric_end', 30.0),
                      ('volumetric_tile_size', '4'), ('use_volumetric_shadows', True), ('shadow_pool_size', '1024')):
        try:
            setattr(scene.eevee, attr, val)
        except (AttributeError, TypeError):
            pass
    try:
        scene.view_settings.look = 'AgX - Medium High Contrast'
    except TypeError:
        pass
    img = scene.render.image_settings
    img.file_format, img.color_mode, img.color_depth = 'PNG', 'RGB', '8'


def stage(scene, width, fog=0.005, floor_glow=(0.3, 0.85, 0.8), wall_glow=(0.2, 0.6, 0.7), rim=(0.55, 0.8, 1.0),
          moon=(0.72, 0.82, 1.0)):
    """Dead things at night: a near-black wet floor and backdrop in thin cold fog, one hard
    moonlight key from above and to the side, a weak cold fill, and strong rims from behind.
    Only the key and rims make specular, so wet skin shines only where light hits."""
    world = bpy.data.worlds.new('Night')
    scene.world = world
    sky = (0.00015, 0.0002, 0.0003)
    world.color = sky
    try:
        world.use_nodes = True
    except (AttributeError, TypeError):
        pass
    nt = world.node_tree
    bg = next((n for n in nt.nodes if n.type == 'BACKGROUND'), None)
    if bg:
        bg.inputs['Color'].default_value = (*sky, 1)
    out = next((n for n in nt.nodes if n.type == 'OUTPUT_WORLD'), None)
    W = width * 2 + 8
    # thin cold ground fog, only behind the row (a world fog lit by the moon washes the frame out)
    fog_me = bpy.data.meshes.new('Fog')
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bm.to_mesh(fog_me)
    bm.free()
    fog_mat = bpy.data.materials.new('Fog')
    fog_mat.use_nodes = True
    fnt = fog_mat.node_tree
    fnt.nodes.clear()
    vol = fnt.nodes.new('ShaderNodeVolumePrincipled')
    vol.inputs['Color'].default_value = (0.55, 0.65, 0.75, 1)
    vol.inputs['Density'].default_value = fog  # 0.05 washed the frame out (gross pass); now a tenth of that
    vol.inputs['Anisotropy'].default_value = 0.4
    fout = fnt.nodes.new('ShaderNodeOutputMaterial')
    fnt.links.new(vol.outputs['Volume'], fout.inputs['Volume'])
    fog_me.materials.append(fog_mat)
    fog = bpy.data.objects.new('Fog', fog_me)
    fog.location = (0, 1.5, 0.35)
    fog.scale = (W, 2.0, 0.7)
    scene.collection.objects.link(fog)
    floor = bpy.data.meshes.new('Floor')
    floor.from_pydata([(-W, -8, 0), (W, -8, 0), (W, 2.6, 0), (-W, 2.6, 0)], [], [(0, 1, 2, 3)])
    fm = caustic_material('FloorCaustic', (0.0008, 0.001, 0.0012), floor_glow, 0.08, 2.2, 0.35)
    fb = next(n for n in fm.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    for key, val in (('Specular IOR Level', 0.0), ('Coat Weight', 0.0)):  # the rims lit the floor white on 5.x
        if key in fb.inputs:
            fb.inputs[key].default_value = val
    floor.materials.append(fm)
    scene.collection.objects.link(bpy.data.objects.new('Floor', floor))
    wall = bpy.data.meshes.new('Backdrop')
    wall.from_pydata([(-W, 2.6, 0), (W, 2.6, 0), (W, 2.6, 9), (-W, 2.6, 9)], [], [(0, 1, 2, 3)])
    wall.materials.append(caustic_material('WallCaustic', (0.0015, 0.002, 0.0025), wall_glow, 0.015, 1.2, 0.9))
    scene.collection.objects.link(bpy.data.objects.new('Backdrop', wall))

    sun_d = bpy.data.lights.new('Moon', 'SUN')
    sun_d.energy = 2.2
    sun_d.color = moon
    sun_d.angle = math.radians(0.6)  # hard-edged shadows
    moon = bpy.data.objects.new('Moon', sun_d)
    moon.rotation_euler = (Vector((0, 0, 0)) - Vector((-0.55, -0.45, 1.0))).to_track_quat('-Z', 'Y').to_euler()
    scene.collection.objects.link(moon)
    fill = area(scene, 'Fill', (width * 0.45, -4.5, 1.2), (0, 0, 0.6), 4.0, 60, (0.45, 0.6, 0.85))
    rims = [area(scene, f'Rim{k}', (xr * width, 1.6, 2.4), (xr * width, 0, 1.0), 0.9, 1400, rim)
            for k, xr in enumerate((-0.4, -0.13, 0.13, 0.4))]
    for ld in [sun_d] + [r.data for r in rims]:  # the moon and the rims never light the fog
        try:
            ld.volume_factor = 0.0
        except AttributeError:
            pass
    for ob, glossy in [(fill, False)] + [(r, True) for r in rims]:
        for attr, val in (('visible_glossy', glossy), ('visible_camera', False)):
            try:
                setattr(ob, attr, val)
            except AttributeError:
                pass


def camera(scene, coords, lens=70):
    cam_d = bpy.data.cameras.new('Camera')
    cam_d.lens = lens
    cam_d.clip_end = 300
    cam = bpy.data.objects.new('Camera', cam_d)
    scene.collection.objects.link(cam)
    scene.camera = cam
    el = math.radians(EL)
    view = Vector((0, math.cos(el), -math.sin(el)))
    cam.rotation_euler = view.to_track_quat('-Z', 'Y').to_euler()
    bpy.context.view_layer.update()
    loc, _ = cam.camera_fit_coords(bpy.context.evaluated_depsgraph_get(), coords)
    cam.location = loc
    return cam


def lay_row(scene, row, label_mat):
    """Place a row of built creatures side by side, centred on x = 0; returns (objects, width, top)."""
    total = sum(hi - lo for _c, (lo, hi) in row) + GAP * (len(row) - 1)
    x = -total / 2
    objs, top = [], 0.0
    for c, (lo, hi) in row:
        n_before = len(scene.objects)
        bc.place(c, scene, location=(x - lo, 0, 0), rot_z=math.radians(((c.id * 37) % 11 - 5) * 1.5))
        top = max(top, max(v.co.z for v in c.mesh.vertices) * c.rec['size'])
        cu = bpy.data.curves.new(f'Label_{c.id:02d}', 'FONT')
        cu.body = c.name
        cu.align_x, cu.align_y = 'CENTER', 'BOTTOM'
        cu.size = LABEL
        cu.materials.append(label_mat)
        lb = bpy.data.objects.new(cu.name, cu)
        lb.location = (x + (hi - lo) / 2, -0.42, 0.004)
        lb.rotation_euler = (math.radians(90 - EL), 0, 0)
        scene.collection.objects.link(lb)
        objs += list(scene.objects)[n_before:]
        x += hi - lo + GAP
    return objs, total, top


def stitch(paths, out):
    """Stack row renders top to bottom into one PNG (numpy over bpy image pixels)."""
    import numpy as np
    arrs = []
    for p in paths:
        im = bpy.data.images.load(p)
        w, h = im.size
        a = np.empty(w * h * 4, dtype=np.float32)
        im.pixels.foreach_get(a)
        arrs.append(a.reshape(h, w, 4))
    stacked = np.concatenate(arrs[::-1], axis=0)  # bpy pixel rows run bottom-up
    h, w = stacked.shape[:2]
    img = bpy.data.images.new('Drowned', w, h, alpha=False)
    img.pixels.foreach_set(stacked.ravel())
    img.filepath_raw = out
    img.file_format = 'PNG'
    img.save()
    return w, h


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    preview = '--preview' in argv
    solo = int(argv[argv.index('--solo') + 1]) if '--solo' in argv else None
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    pmap = bc.load_map()
    ids = [solo] if solo else list(IDS)
    recs = [r for r in bc.load_bestiary() if r['id'] in ids]
    assert solo or (len(recs) == 10 and all(r['theme'] == 'The Drowned' for r in recs))

    t0 = time.time()
    built = []
    for rec in recs:
        c = bc.build_creature(rec, pmap)
        assert not c.skipped, f'#{c.id} skipped {c.skipped}'
        xs = [v.co.x for v in c.mesh.vertices]
        built.append((c, (min(xs) * rec['size'], max(xs) * rec['size'])))
        print(f'BUILT #{c.id:02d} {c.name:18s} parts={len(c.applied):2d} tris={gb.triangles(c.mesh):6d} mats={len(c.mats)}')
    print(f'BUILD seconds={time.time() - t0:.1f}')

    label_mat = gb.principled('Plaque', (0, 0, 0), (0.85, 0.92, 0.88), 2.0, rough=1.0)
    rows = [built] if solo else [built[:5], built[5:]]
    width = max(sum(hi - lo for _c, (lo, hi) in row) + GAP * (len(row) - 1) for row in rows)
    top = max(max(v.co.z for v in c.mesh.vertices) * c.rec['size'] for c, _ in built)
    stage(scene, width)
    coords = []
    for xx in (-width / 2 - 0.12, width / 2 + 0.12):
        for yy in (-0.55, 0.35):
            for zz in (-0.16, top + 0.06):
                coords += [xx, yy, zz]
    camera(scene, coords, lens=90 if solo else 70)
    aspect = (width + 0.24) / (top + 0.22) * 1.02
    if solo:
        res = (int(1400 * min(aspect, 1.6)), 1400)
        samples = 48
    else:
        res = (2400, int(2400 / aspect)) if preview else (6000, int(6000 / aspect))
        samples = 16 if preview else 96
    setup_render(scene, res, samples)

    t1 = time.time()
    outs, n_lab = [], 0
    tag = f'solo-{solo:02d}' if solo else ('preview' if preview else 'full')
    for k, row in enumerate(rows):  # one row in the scene at a time: nothing of the other reflects
        objs, _w, _t = lay_row(scene, row, label_mat)
        n_lab += sum(1 for o in objs if o.type == 'FONT')
        print(f'SCENE row={k} names={[c.name for c, _ in row]}')
        path = os.path.join(gb.REPO, 'tools', 'out', f'_drowned-{tag}-row{k}.png')
        scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        outs.append(path)
        for o in objs:
            bpy.data.objects.remove(o)
    name = (f'drowned-solo-{solo:02d}.png' if solo else
            'theme-01-drowned-preview.png' if preview else 'theme-01-drowned.png')
    out = os.path.join(gb.REPO, 'tools', 'out', name)
    w, h = stitch(outs, out)
    for p in outs:
        os.remove(p)
    print(f'RENDER {w}x{h} rows={len(outs)} seconds={time.time() - t1:.1f} bytes={os.path.getsize(out)} -> {out}')
    if not preview and not solo:
        assert len(built) == 10 and n_lab == 10
        dst = os.path.join(gb.REPO, 'DROWNED.png')
        shutil.copyfile(out, dst)
        print(f'COPIED -> {dst} bytes={os.path.getsize(dst)}')


if __name__ == '__main__':
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
