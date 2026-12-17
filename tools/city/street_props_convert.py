# props-1217: the owner's street-prop GLBs -> what the game's importer (Editor/CityPropKitImport.cs) reads.
# Per prop: <name>.obj (the three levels <name>_LOD0/1/2 only, in the glTF frame: metres, +Y up, front +Z, foot at
# the origin; _COL left out), <name>.mtl, <name>.boxes.json (the _COL node's extras.boxes: [[centre], [full size]]).
# Run with Blender 4.1 headless:
#   blender --background --python tools/city/street_props_convert.py -- <delivery folder> <out folder>
import bpy, json, os, struct, sys

argv = sys.argv[sys.argv.index('--') + 1:]
src, out = argv[0], argv[1]
os.makedirs(out, exist_ok=True)


def glb_json(path):
    b = open(path, 'rb').read()
    n = struct.unpack('<I', b[12:16])[0]
    return json.loads(b[20:20 + n])


for f in sorted(os.listdir(src)):
    if not (f.startswith('SM_') and f.endswith('.glb')):
        continue
    name = f[:-4]
    j = glb_json(os.path.join(src, f))
    boxes = []
    for nd in j.get('nodes', []):
        if nd.get('name', '').endswith('_COL'):
            boxes = (nd.get('extras') or {}).get('boxes', [])
    with open(os.path.join(out, name + '.boxes.json'), 'w') as fh:
        json.dump({'name': name, 'boxes': [{'c': b[0], 's': b[1]} for b in boxes], 'materials': [m.get('name') for m in j.get('materials', [])]}, fh)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(src, f))
    for o in list(bpy.context.scene.objects):
        if o.type != 'MESH' or not any(o.name.endswith(s) for s in ('_LOD0', '_LOD1', '_LOD2')):
            bpy.data.objects.remove(o, do_unlink=True)
    bpy.ops.wm.obj_export(filepath=os.path.join(out, name + '.obj'), export_materials=True, export_selected_objects=False,
                          forward_axis='NEGATIVE_Z', up_axis='Y', export_triangulated_mesh=True, path_mode='STRIP', export_object_groups=True)
    print('PROP %s: %d boxes, objects %s' % (name, len(boxes), [o.name for o in bpy.context.scene.objects]))
