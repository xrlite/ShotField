import hashlib
import json
import os
from mathutils import Vector
import bpy

ROOT = "F:/pico"
OUT = ROOT + "/04_Project/ShotField/Assets/Models/LocalGenerated/living_room_set_v01.glb"
PREVIEW = ROOT + "/05_验证记录/2026-11/20261130_Tripo英雄资产/living_room_set_preview.png"
MANIFEST = ROOT + "/05_验证记录/2026-11/20261130_Tripo英雄资产/living_room_set_manifest.json"
SOURCES = [
    ("Sofa_01", ROOT + "/04_Project/ShotField/Assets/Models/Furniture/Sofa_01/Sofa_01_1k.gltf", (2.20, 1.00, 0.90), (0.00, 0.35, 0.00)),
    ("CoffeeTable", ROOT + "/04_Project/ShotField/Assets/Models/Furniture/modern_coffee_table_01/modern_coffee_table_01_1k.gltf", (1.15, 0.65, 0.42), (0.00, -0.95, 0.00)),
    ("ArmChair", ROOT + "/04_Project/ShotField/Assets/Models/Furniture/modern_arm_chair_01/modern_arm_chair_01_1k.gltf", (0.78, 0.78, 0.82), (-1.45, -0.55, 0.00)),
]

bpy.ops.object.select_all(action="SELECT")
bpy.ops.object.delete(use_global=False)

scene = bpy.context.scene
scene.unit_settings.system = "METRIC"
scene.unit_settings.scale_length = 1.0


def bounds(objects):
    points = []
    for obj in objects:
        if obj.type == "MESH":
            points.extend(obj.matrix_world @ Vector(corner) for corner in obj.bound_box)
    if not points:
        raise RuntimeError("No mesh bounds")
    lo = Vector((min(p.x for p in points), min(p.y for p in points), min(p.z for p in points)))
    hi = Vector((max(p.x for p in points), max(p.y for p in points), max(p.z for p in points)))
    return lo, hi


furniture = []
source_rows = []
for label, path, target_size, location in SOURCES:
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    imported = [obj for obj in bpy.data.objects if obj not in before]
    meshes = [obj for obj in imported if obj.type == "MESH"]
    if not meshes:
        raise RuntimeError("No meshes imported: " + path)

    root = bpy.data.objects.new("ASSET_" + label, None)
    scene.collection.objects.link(root)
    for obj in imported:
        obj.parent = root

    lo, hi = bounds(meshes)
    size = hi - lo
    scale = min(target_size[0] / size.x, target_size[1] / size.y, target_size[2] / size.z)
    root.scale = (scale, scale, scale)
    bpy.context.view_layer.update()
    lo, hi = bounds(meshes)
    center = (lo + hi) * 0.5
    root.location = Vector((location[0], location[1], 0.0)) - Vector((center.x, center.y, lo.z))
    bpy.context.view_layer.update()
    lo, hi = bounds(meshes)
    tris = sum(len(obj.data.loop_triangles) for obj in meshes)
    mats = sorted({mat.name for obj in meshes for mat in obj.data.materials if mat})
    furniture.extend(meshes)
    source_rows.append({
        "name": label,
        "source": path,
        "license": "CC0 1.0",
        "source_url": {
            "Sofa_01": "https://polyhaven.com/a/Sofa_01",
            "CoffeeTable": "https://polyhaven.com/a/modern_coffee_table_01",
            "ArmChair": "https://polyhaven.com/a/modern_arm_chair_01",
        }[label],
        "triangles": tris,
        "materials": mats,
        "world_size_m": [round(hi.x - lo.x, 4), round(hi.y - lo.y, 4), round(hi.z - lo.z, 4)],
        "floor_contact_z": round(lo.z, 6),
    })

# Preview-only stage, excluded from export.
bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0, -0.01))
ground = bpy.context.object
ground.name = "PREVIEW_Ground"
ground_mat = bpy.data.materials.new("MAT_PreviewGround")
ground_mat.diffuse_color = (0.12, 0.10, 0.085, 1.0)
ground.data.materials.append(ground_mat)

bpy.ops.object.light_add(type="AREA", location=(3.5, -4.0, 5.0))
key = bpy.context.object
key.name = "PREVIEW_Key"
key.data.energy = 900
key.data.size = 5.0
key.rotation_euler = (Vector((0, 0, 0.6)) - key.location).to_track_quat("-Z", "Y").to_euler()

bpy.ops.object.light_add(type="AREA", location=(-4.0, 2.0, 3.0))
fill = bpy.context.object
fill.name = "PREVIEW_Fill"
fill.data.energy = 450
fill.data.size = 4.0
fill.rotation_euler = (Vector((0, 0, 0.6)) - fill.location).to_track_quat("-Z", "Y").to_euler()

bpy.ops.object.camera_add(location=(4.2, -5.6, 3.4))
cam = bpy.context.object
cam.name = "PREVIEW_Camera"
cam.rotation_euler = (Vector((0, -0.15, 0.65)) - cam.location).to_track_quat("-Z", "Y").to_euler()
cam.data.lens = 52
scene.camera = cam
scene.render.engine = "CYCLES"
scene.cycles.samples = 32
scene.cycles.use_denoising = True
scene.render.resolution_x = 960
scene.render.resolution_y = 720
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = "PNG"
scene.render.filepath = PREVIEW
scene.world.color = (0.035, 0.03, 0.025)
bpy.ops.render.render(write_still=True)

# Export only furniture meshes, never preview stage/lights/camera.
bpy.ops.object.select_all(action="DESELECT")
for obj in furniture:
    obj.select_set(True)
bpy.context.view_layer.objects.active = furniture[0]

op = bpy.ops.export_scene.gltf
rna = op.get_rna_type()
image_items = [item.identifier for item in rna.properties["export_image_format"].enum_items]
image_format = "AUTO" if "AUTO" in image_items else image_items[0]
material_items = [item.identifier for item in rna.properties["export_materials"].enum_items]
material_mode = "EXPORT" if "EXPORT" in material_items else material_items[0]

kwargs = {
    "filepath": OUT,
    "use_selection": True,
    "export_apply": True,
    "export_materials": material_mode,
    "export_image_format": image_format,
    "export_cameras": False,
    "export_lights": False,
    "export_yup": True,
}
op(**kwargs)

lo, hi = bounds(furniture)
sha = hashlib.sha256(open(OUT, "rb").read()).hexdigest()
report = {
    "output": OUT,
    "bytes": os.path.getsize(OUT),
    "sha256": sha,
    "unit": "meter",
    "up_axis": "Y",
    "objects": len(furniture),
    "triangles": sum(len(obj.data.loop_triangles) for obj in furniture),
    "materials": sorted({mat.name for obj in furniture for mat in obj.data.materials if mat}),
    "world_size_m": [round(hi.x - lo.x, 4), round(hi.y - lo.y, 4), round(hi.z - lo.z, 4)],
    "sources": source_rows,
    "preview": PREVIEW,
    "export_settings": kwargs,
}
with open(MANIFEST, "w", encoding="utf-8") as handle:
    json.dump(report, handle, ensure_ascii=False, indent=2)
print("LIVING_ROOM_SET_RESULT", json.dumps(report, ensure_ascii=False))
