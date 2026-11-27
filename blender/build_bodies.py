# Build the 9 GOLIATH body templates and export each as unity/Assets/Art/<body>.glb
# (selected object only, Y-up, meters, named materials).
#   blender -b --python blender/build_bodies.py                  # export
#   blender -b --python blender/build_bodies.py -- --preview     # also render tools/out/bodies-preview.png
import os
import sys
import traceback

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ghost_bodies as gb  # noqa: E402
import bake_definition  # noqa: E402


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    meshes = gb.build_all()
    for body, me in meshes.items():  # brief 41: AO + cavity + top-light into 'Col' (slots 1 eye, 2 void keep white)
        print(f'BAKE {body} {bake_definition.bake(me, (1, 2)):.1f}s')
    art = os.path.join(gb.REPO, 'unity', 'Assets', 'Art')
    os.makedirs(art, exist_ok=True)

    objects = {}
    for body, me in meshes.items():
        ob = bpy.data.objects.new(body, me)
        scene.collection.objects.link(ob)
        objects[body] = ob
    bpy.context.view_layer.update()

    total = 0
    for body, ob in objects.items():
        for o in objects.values():
            o.select_set(o is ob)
        bpy.context.view_layer.objects.active = ob
        path = os.path.join(art, f'{body}.glb')
        kw = dict(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=True,
                  export_materials='EXPORT')
        try:
            bpy.ops.export_scene.gltf(**kw, export_vertex_color='ACTIVE', export_attributes=False)
        except TypeError:
            bpy.ops.export_scene.gltf(**kw)
        tris = gb.triangles(ob.data)
        total += tris
        dims = ob.dimensions
        print(f'BODY {body:8s} tris={tris:5d} size_m={dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f} -> {path}')
    print(f'BODIES {len(objects)} total_tris={total}')
    print(f"CRAWLER planted hands at mesh y={gb.CRAWL_HAND_Y['drag']:.3f} (Unity z={-gb.CRAWL_HAND_Y['drag']:.3f})")

    if '--preview' in argv:
        for i, ob in enumerate(objects.values()):
            ob.location = ((i - (len(objects) - 1) / 2) * 1.0, 0, 0)
        coords = [(x, y, z) for x in (-4.5, 4.5) for y in (-0.5, 0.5) for z in (0.0, 1.6)]
        gb.studio(scene, coords, az_deg=20, el_deg=12, lens=70, res=(2400, 700), samples=24)
        scene.render.filepath = os.path.join(gb.REPO, 'tools', 'out', 'bodies-preview.png')
        bpy.ops.render.render(write_still=True)
        print('PREVIEW', scene.render.filepath)


if __name__ == '__main__':
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
