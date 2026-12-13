"""Bake UVW wireframe coordinates into space_fighterb.blend.

Why: a wireframe shader that finds *quad* edges from UV data needs a border
that is detectable per pixel, without the extra diagonal that triangulation
introduces.  Every face is therefore mapped so that its own border edges sit
exactly on the three lines

    U = 0        V = 0        W = 0   (with W = 1 - U - V)

A shader only has to test those three fields; no extra flag, no extra set.

    triangle  -> (0,0) (1,0) (0,1)
                 three corners of the U+V<=1 triangle: all three edges are
                 on U=0, V=0 and W=0.

    quad      -> (0,0) (1,0) (0.5,0.5) (0,1)      (split along loop 0-2)
                 or (0,1) (0,0.5) (0,0) (1,0)      (split along loop 1-3)
                 One corner is folded onto the diagonal so two quad edges
                 share the W=0 line.  All four edges are covered by the
                 three lines and the triangulation diagonal never lands on
                 one, so no quad gets a diagonal.

    ngon (5+)  -> all corners at the interior point (1/3, 1/3); the rim of a
                 cap is already carried by the quad strip that shares it.

The layout is chosen per quad from Blender's own loop-triangle split, which
is the split the FBX / glTF exporters emit.

Run: python blender_exec.py add_wire_uvs.py
"""
import bpy
import json
import os
from collections import Counter

TARGET = "space_fighterb.blend"
WIRE = "UVW"

TRI_LAYOUT = [(0.0, 0.0), (1.0, 0.0), (0.0, 1.0)]
FOLD_02 = [(0.0, 0.0), (1.0, 0.0), (0.5, 0.5), (0.0, 1.0)]   # diagonal 0-2
FOLD_13 = [(0.0, 1.0), (0.0, 0.5), (0.0, 0.0), (1.0, 0.0)]   # diagonal 1-3
NGON_UV = (1.0 / 3.0, 1.0 / 3.0)
TOL = 1e-4


# ---------------------------------------------------------------- encoding --
def uvw(p):
    return (p[0], p[1], 1.0 - p[0] - p[1])


def on_tested(p, q, tol=TOL):
    """True when both ends sit on one of the three lines the shader tests."""
    for a, b in ((uvw(p)[0], uvw(q)[0]),
                 (uvw(p)[1], uvw(q)[1]),
                 (uvw(p)[2], uvw(q)[2])):
        if abs(a) <= tol and abs(b) <= tol:
            return True
    return False


def targets():
    out = []
    for ob in bpy.context.scene.objects:
        if ob.type != 'MESH' or ob.data.library:
            continue
        if any("Original" in c.name for c in ob.users_collection):
            continue
        out.append(ob)
    return out


# ------------------------------------------------------------------- bake ---
def bake(me):
    uv = me.uv_layers.get(WIRE)
    if uv is None:
        uv = me.uv_layers.new(name=WIRE, do_init=False)
    uv.name = WIRE

    me.calc_loop_triangles()
    by_poly = {}
    for lt in me.loop_triangles:
        by_poly.setdefault(lt.polygon_index, []).append(tuple(lt.loops))

    data = uv.data
    stat = Counter()
    for poly in me.polygons:
        loops = list(poly.loop_indices)
        n = len(loops)
        if n == 3:
            stat["tri"] += 1
            for li, co in zip(loops, TRI_LAYOUT):
                data[li].uv = co
        elif n == 4:
            tt = by_poly.get(poly.index, [])
            shared = set(tt[0]) & set(tt[1]) if len(tt) == 2 else set()
            if shared == {loops[1], loops[3]}:
                layout = FOLD_13
                stat["quad_13"] += 1
            else:
                layout = FOLD_02
                stat["quad_02"] += 1
            for li, co in zip(loops, layout):
                data[li].uv = co
        else:
            stat["ngon"] += 1
            for li in loops:
                data[li].uv = NGON_UV

    for i, layer in enumerate(me.uv_layers):
        if layer.name == WIRE:
            stat["channel"] = i
    try:
        me.uv_layers.active = uv
        uv.active_render = True
    except Exception:
        pass
    me.update()
    return dict(stat)


# ----------------------------------------------------------------- verify ---
def verify(me):
    uv = me.uv_layers[WIRE]
    uvs = [tuple(d.uv) for d in uv.data]
    me.calc_loop_triangles()
    by_poly = {}
    for lt in me.loop_triangles:
        by_poly.setdefault(lt.polygon_index, []).append(tuple(lt.loops))

    bad_border = 0
    bad_diagonal = 0
    bad_ngon = 0
    crossings = 0
    quads = tris = 0
    for poly in me.polygons:
        loops = list(poly.loop_indices)
        n = len(loops)
        if n == 3:
            tris += 1
        elif n == 4:
            quads += 1
        if n > 4:
            for li in loops:
                if min(uvw(uvs[li])) <= 0.05:
                    bad_ngon += 1
            continue
        border = set()
        for k in range(n):
            a, b = loops[k], loops[(k + 1) % n]
            border.add(frozenset((a, b)))
            if not on_tested(uvs[a], uvs[b]):
                bad_border += 1
        for tri in by_poly.get(poly.index, []):
            if len(tri) != 3:
                continue
            # a tested field that changes sign inside the triangle would draw
            # a line across the face instead of along one of its edges
            for ch in range(3):
                vals = [uvw(uvs[li])[ch] for li in tri]
                if min(vals) < -TOL and max(vals) > TOL:
                    crossings += 1
            for k in range(3):
                a, b = tri[k], tri[(k + 1) % 3]
                if frozenset((a, b)) in border:
                    continue
                if on_tested(uvs[a], uvs[b]):
                    bad_diagonal += 1
    return {"tris": tris, "quads": quads,
            "bad_border_edges": bad_border,
            "drawn_diagonals": bad_diagonal,
            "bad_ngon_corners": bad_ngon,
            "field_crossings": crossings}


# ------------------------------------------------------------------- main ---
report = {"file": bpy.data.filepath, "objects": {}, "meshes": {},
          "problems": [], "saved": None}

objs = targets()
done = set()
for ob in objs:
    me = ob.data
    if me.name in done:
        report["objects"][ob.name] = {"mesh": me.name, "shared": True}
        continue
    done.add(me.name)
    stats = bake(me)
    checks = verify(me)
    report["objects"][ob.name] = {"mesh": me.name, "faces": stats}
    report["meshes"][me.name] = checks
    if checks["bad_border_edges"] or checks["drawn_diagonals"] or \
            checks["bad_ngon_corners"] or checks["field_crossings"]:
        report["problems"].append({"mesh": me.name, "checks": checks})

layers = {}
for ob in objs:
    layers.setdefault(ob.data.name, [l.name for l in ob.data.uv_layers])

face_stats = Counter()
for entry in report["objects"].values():
    for k, v in (entry.get("faces") or {}).items():
        face_stats[k] += v

path = bpy.data.filepath
base = os.path.basename(path) if path else ""
if base.lower() == TARGET:
    bpy.ops.wm.save_as_mainfile(filepath=path)
    report["saved"] = path
elif path:
    dest = os.path.join(os.path.dirname(path), TARGET)
    bpy.ops.wm.save_as_mainfile(filepath=dest, copy=True)
    report["saved"] = dest
    report["note"] = "open file was %r, wrote a copy" % base
else:
    report["saved"] = "SKIPPED (unsaved file)"

report["dirty_after_save"] = bool(bpy.data.is_dirty)
report["totals"] = {
    k: sum(m.get(k, 0) for m in report["meshes"].values())
    for k in ("tris", "quads", "bad_border_edges", "drawn_diagonals",
              "bad_ngon_corners", "field_crossings")
}
report["face_stats"] = dict(face_stats)
report["layer_sets"] = sorted({tuple(v) for v in layers.values()})
report["multi_user_meshes"] = sorted(
    n for n in layers if sum(1 for o in objs if o.data.name == n) > 1)
report["object_count"] = len(objs)
report["mesh_count"] = len(report["meshes"])
print("WIREUVBAKE " + json.dumps(report, separators=(",", ":")))
