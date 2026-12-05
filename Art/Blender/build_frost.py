import bpy, sys, os, mathutils, math

args = sys.argv[sys.argv.index("--") + 1:]
helmet_path, frost_dir, export_dir, raw_dir = args
os.makedirs(export_dir, exist_ok=True)
os.makedirs(raw_dir, exist_ok=True)

SWORD_PARTS = {
    0: ("Grip", "Skora"),
    1: ("Guard", "Rekojesc_1"),
    2: ("Hilt", "Rekojesc_2"),
    3: ("SkullBack", "Czacha_2_LP"),
    4: ("SkullFront", "Czacha_1_LP"),
    5: ("BladeUpper", "Miecz_2"),
    6: ("BladeLower", "Miecz_3"),
    7: ("BladeRunes", "Miecz_1"),
}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def world_bounds(objects):
    bpy.context.view_layer.update()
    mn = mathutils.Vector((1e9, 1e9, 1e9))
    mx = -mn
    for o in objects:
        mw = o.matrix_world
        for v in o.data.vertices:
            w = mw @ v.co
            mn = mathutils.Vector(map(min, mn, w))
            mx = mathutils.Vector(map(max, mx, w))
    return mn, mx


def bake(o):
    bpy.context.view_layer.update()
    o.data.transform(o.matrix_world.copy())
    o.parent = None
    o.matrix_world = mathutils.Matrix.Identity(4)


def export(objects, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH", "EMPTY"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=False,
                             mesh_smooth_type="FACE", use_tspace=True, add_leaf_bones=False, bake_anim=False,
                             path_mode="STRIP", embed_textures=False)


def build_helmet():
    reset()
    bpy.ops.import_scene.fbx(filepath=helmet_path)
    mesh = [o for o in bpy.data.objects if o.type == "MESH"][0]
    bake(mesh)
    for o in [o for o in bpy.data.objects if o != mesh]:
        bpy.data.objects.remove(o)
    mn, mx = world_bounds([mesh])
    height = mx.z - mn.z
    center = (mn + mx) / 2
    m = mathutils.Matrix.Scale(1.0 / height, 4) @ mathutils.Matrix.Translation(-center)
    mesh.data.transform(m)
    mesh.name = "Helmet"
    mesh.data.name = "Helmet"
    mat = mesh.data.materials[0]
    for img in bpy.data.images:
        if img.packed_file is None:
            continue
        kind = "baseColor" if "baseColor" in img.name else "normal" if "normal" in img.name else "metallicRoughness"
        img.filepath_raw = os.path.join(raw_dir, "helmet_" + kind + ".png")
        img.file_format = "PNG"
        img.save()
    mat.name = "Helmet"
    mn, mx = world_bounds([mesh])
    print("HELMET", len(mesh.data.polygons), tuple(round(v, 3) for v in mn), tuple(round(v, 3) for v in mx))
    export([mesh], os.path.join(export_dir, "kingfrost_helmet.fbx"))


def build_sword():
    reset()
    parts = []
    for i, (name, tex) in SWORD_PARTS.items():
        bpy.ops.wm.obj_import(filepath=os.path.join(frost_dir, "model_%d.obj" % i))
        o = bpy.context.selected_objects[0]
        bake(o)
        o.name = name
        o.data.name = name
        o.data.materials.clear()
        mat = bpy.data.materials.new("Frost_" + tex)
        o.data.materials.append(mat)
        parts.append(o)
    grip = parts[0]
    gmn, gmx = world_bounds([grip])
    pivot = mathutils.Vector((0.0, (gmn.y + gmx.y) / 2, 0.0))
    mn, mx = world_bounds(parts)
    length = mx.y - mn.y
    m = mathutils.Matrix.Rotation(math.radians(-90), 4, "X") @ mathutils.Matrix.Scale(1.0 / length, 4) @ mathutils.Matrix.Translation(-pivot)
    for o in parts:
        o.data.transform(m)
    root = bpy.data.objects.new("Frostmourne", None)
    bpy.context.scene.collection.objects.link(root)
    for o in parts:
        o.parent = root
    mn, mx = world_bounds(parts)
    print("SWORD", sum(len(o.data.polygons) for o in parts), tuple(round(v, 3) for v in mn), tuple(round(v, 3) for v in mx))
    export([root] + parts, os.path.join(export_dir, "kingfrost_sword.fbx"))


build_helmet()
build_sword()
