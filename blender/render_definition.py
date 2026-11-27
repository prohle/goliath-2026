# Brief 41: close-up sheet straight from the exported glbs (what the headset receives), Workbench shading
# the vertex colour. Each creature is framed large, like a ghost held at 30-40 cm.
#   tools/blender.sh blender/render_definition.py -- --ids 1,17,40 --out DEFINITION-CLOSEUP.png [--dir <glb dir>]
import math
import os
import sys

import bpy

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def arg(name, default):
    return sys.argv[sys.argv.index(name) + 1] if name in sys.argv else default


def main():
    ids = [int(x) for x in arg('--ids', '1').split(',')]
    gdir = arg('--dir', os.path.join(REPO, 'unity', 'Assets', 'Art', 'Creatures'))
    out = arg('--out', 'DEFINITION-CLOSEUP.png')
    cols = int(arg('--cols', '3'))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    CW, CH = 1.0, 1.15
    rows = (len(ids) + cols - 1) // cols
    for k, cid in enumerate(ids):
        before = set(scene.objects)
        bpy.ops.import_scene.gltf(filepath=os.path.join(gdir, f'{cid:03d}.glb'))
        new = [o for o in scene.objects if o not in before]
        meshes = [o for o in new if o.type == 'MESH']
        root = bpy.data.objects.new(f'root{cid}', None)
        scene.collection.objects.link(root)
        for o in new:
            if o.parent is None:
                o.parent = root
        bpy.context.view_layer.update()
        pts = [o.matrix_world @ v.co for o in meshes for v in o.data.vertices]
        xs, ys, zs = [p.x for p in pts], [p.y for p in pts], [p.z for p in pts]
        w, h = max(xs) - min(xs), max(zs) - min(zs)
        s = min(CH * 0.95 / h, CW * 0.95 / w)
        r, c = divmod(k, cols)
        cx, cy = (xs and (min(xs) + max(xs)) / 2), (min(ys) + max(ys)) / 2
        root.scale = (s, s, s)
        root.location = ((c - (cols - 1) / 2) * CW - cx * s, -cy * s, -(rows - 1 - r) * 0 - r * CH - min(zs) * s)
    cam_d = bpy.data.cameras.new('Cam')
    cam_d.type = 'ORTHO'
    cam_d.ortho_scale = max(cols * CW, rows * CH)
    cam = bpy.data.objects.new('Cam', cam_d)
    cam.location = (0, -20, -(rows - 1) * CH / 2 + CH / 2)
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
    scene.display.render_aa = '8'
    scene.render.resolution_x = int(1000 * cols * CW)
    scene.render.resolution_y = int(1000 * rows * CH)
    cam_d.sensor_fit = 'AUTO'
    scene.render.filepath = os.path.join(REPO, out)
    bpy.ops.render.render(write_still=True)
    print('CLOSEUP', scene.render.filepath)


main()
