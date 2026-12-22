"""Convert an Onshape GLB or the original undertow.zip into a lighter Unity FBX.

Run via Blender in background mode with --python-exit-code 1 --python
Tools/optimize_undertow.py -- <archive> <output.fbx>.
"""

from collections import defaultdict
from pathlib import Path
import math
import shutil
import sys
import tempfile
import zipfile

import bpy
from mathutils import Vector


def triangle_count(mesh):
    return sum(len(face.vertices) - 2 for face in mesh.polygons)


def bounds(objects):
    low = Vector((math.inf,) * 3)
    high = Vector((-math.inf,) * 3)
    for obj in objects:
        for corner in obj.bound_box:
            point = obj.matrix_world @ Vector(corner)
            for axis in range(3):
                low[axis] = min(low[axis], point[axis])
                high[axis] = max(high[axis], point[axis])
    return tuple(round(value, 5) for value in high - low)


def main(archive_path, output_path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if Path(archive_path).suffix.lower() == ".glb":
        bpy.ops.import_scene.gltf(filepath=str(Path(archive_path).resolve()), merge_vertices=True)
    else:
        with tempfile.TemporaryDirectory(prefix="undertow-cad-") as scratch:
            source = Path(scratch) / "Undertow.glb"
            with zipfile.ZipFile(archive_path) as archive:
                with archive.open("V4 Top Level.glb") as original, source.open("wb") as copy:
                    shutil.copyfileobj(original, copy)
            bpy.ops.import_scene.gltf(filepath=str(source), merge_vertices=True)

    objects = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
    if not objects:
        raise RuntimeError("The CAD import produced no meshes")
    groups = defaultdict(list)
    for obj in objects:
        groups[obj.data].append(obj)

    bpy.context.view_layer.update()
    before_bounds = bounds(objects)
    before = sum(triangle_count(mesh) * len(instances) for mesh, instances in groups.items())
    print(f"Imported {before:,} triangles, {len(groups)} unique meshes, bounds {before_bounds} m", flush=True)

    # Preserve all objects and transforms. Work once per shared mesh so repeated
    # fasteners, rollers and other parts can still share geometry in the FBX.
    bpy.ops.object.select_all(action="DESELECT")
    removed = 0
    for index, (original, instances) in enumerate(groups.items(), 1):
        obj = instances[0]
        # The team numbers are modeled into the bumper fabric surfaces.
        if any(instance.name.split(".")[0] in {"Fabric Left", "Fabric Right"} or
               (instance.parent and instance.parent.name.startswith("Overboard Decal"))
               for instance in instances):
            continue
        count = triangle_count(original)
        # Larger visible parts receive more triangles. Small repeated parts
        # get a lower cap to limit their contribution to the complete robot.
        extent = max(max(instance.dimensions) for instance in instances)
        budget = round(min(2600, max(64, 8000 * extent)) / math.sqrt(len(instances)))
        budget = max(48, budget)
        if count <= budget:
            continue
        obj.data = original.copy()
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
        dissolve = obj.modifiers.new("Simplify flat surfaces", "DECIMATE")
        dissolve.decimate_type = "DISSOLVE"
        dissolve.angle_limit = math.radians(2)
        dissolve.delimit = {"MATERIAL"}
        bpy.ops.object.modifier_apply(modifier=dissolve.name)
        count = triangle_count(obj.data)
        if count > budget:
            collapse = obj.modifiers.new("Reduce triangles", "DECIMATE")
            collapse.ratio = budget / count
            collapse.use_collapse_triangulate = True
            bpy.ops.object.modifier_apply(modifier=collapse.name)
        if not obj.data.polygons:
            obj.data = original
        else:
            for instance in instances[1:]:
                instance.data = obj.data
            bpy.data.meshes.remove(original)
            removed += 1
        obj.select_set(False)
        if index % 25 == 0:
            print(f"Processed {index}/{len(groups)} mesh groups", flush=True)

    bpy.context.view_layer.update()
    after = sum(triangle_count(obj.data) for obj in objects)
    print(f"Output {after:,} triangles across {len(objects)} mesh objects "
          f"({removed} mesh groups simplified), bounds {bounds(objects)} m", flush=True)
    output = Path(output_path)
    output.parent.mkdir(parents=True, exist_ok=True)
    staging = output.with_name(output.stem + ".tmp.fbx")
    result = bpy.ops.export_scene.fbx(
        filepath=str(staging), object_types={"EMPTY", "MESH"}, axis_forward="-Z",
        axis_up="Y", apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        use_mesh_modifiers=False, bake_anim=False,
    )
    if "FINISHED" not in result:
        raise RuntimeError(f"FBX export failed: {result}")
    staging.replace(output)


if __name__ == "__main__":
    main(*sys.argv[sys.argv.index("--") + 1:])
