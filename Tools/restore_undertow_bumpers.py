"""Restore Onshape's original bumper fabric geometry in the reduced FBX."""

import json
from pathlib import Path
import shutil
import struct
import sys
import tempfile
import zipfile

import bpy


def is_fabric(name):
    return name.split(".")[0] in {"Fabric Left", "Fabric Right"}


def main(archive_path, model_path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    model = Path(model_path)
    bpy.ops.import_scene.fbx(filepath=str(model))
    original_objects = set(bpy.context.scene.objects)
    targets = {obj.name: obj for obj in original_objects if obj.type == "MESH" and is_fabric(obj.name)}

    with tempfile.TemporaryDirectory(prefix="undertow-bumpers-") as directory:
        source = Path(directory) / "fabric.glb"
        with zipfile.ZipFile(archive_path) as archive, archive.open("V4 Top Level.glb") as stream:
            magic, version, _ = struct.unpack("<4sII", stream.read(12))
            json_size, json_type = struct.unpack("<I4s", stream.read(8))
            document = json.loads(stream.read(json_size))
            bin_size, bin_type = struct.unpack("<I4s", stream.read(8))
            for node in document["nodes"]:
                if not is_fabric(node.get("name", "")):
                    node.pop("mesh", None)
            metadata = json.dumps(document, separators=(",", ":")).encode()
            metadata += b" " * (-len(metadata) % 4)
            with source.open("wb") as output:
                output.write(struct.pack("<4sII", magic, version, 28 + len(metadata) + bin_size))
                output.write(struct.pack("<I4s", len(metadata), json_type))
                output.write(metadata)
                output.write(struct.pack("<I4s", bin_size, bin_type))
                shutil.copyfileobj(stream, output)
        bpy.ops.import_scene.gltf(filepath=str(source), merge_vertices=True)

    imported_objects = set(bpy.context.scene.objects) - original_objects
    fabric = {obj.name.rsplit(".", 1)[0]: obj for obj in imported_objects
              if obj.type == "MESH" and is_fabric(obj.name)}
    if set(fabric) != set(targets) or len(targets) != 2:
        raise RuntimeError(f"Expected two matching fabric shells: {list(fabric)}, {list(targets)}")
    bpy.context.view_layer.update()
    for name, target in targets.items():
        source = fabric[name]
        mesh = source.data.copy()
        mesh.transform(target.matrix_world.inverted() @ source.matrix_world)
        target.data = mesh
        print(f"Restored {name}: {sum(len(face.vertices) - 2 for face in mesh.polygons):,} triangles")

    for obj in imported_objects:
        bpy.data.objects.remove(obj, do_unlink=True)

    stage = model.with_name(model.stem + ".restore.fbx")
    result = bpy.ops.export_scene.fbx(
        filepath=str(stage), object_types={"EMPTY", "MESH"}, axis_forward="-Z",
        axis_up="Y", apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        use_mesh_modifiers=False, bake_anim=False,
    )
    if "FINISHED" not in result:
        raise RuntimeError(f"FBX export failed: {result}")
    stage.replace(model)


if __name__ == "__main__":
    main(*sys.argv[sys.argv.index("--") + 1:])
