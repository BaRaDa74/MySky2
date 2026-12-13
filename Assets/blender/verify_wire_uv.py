"""Re-read the baked UVW layer and check every face against the shader rule.

Read-only: proves the stored data, per quad/tri, lines up with
U=0 / V=0 / W=0 (W = 1-U-V) so a border test draws exactly the face edges
and never a triangulation diagonal.

Run: python blender_exec.py verify_wire_uv.py
"""
import bpy
import json
from collections import Counter

WIRE = "UVW"
TOL = 1e-4


def uvw(p):
    return (p[0], p[1], 1.0 - p[0] - p[1])


def matched_lines(p, q, tol=TOL):
    hits = []
    a, b = uvw(p), uvw(q)
    for ch in range(3):
        if abs(a[ch]) <= tol and abs(b[ch]) <= tol:
            hits.append(ch)
    return hits


res = {"file": bpy.data.filepath, "layers": set(), "quads": 0, "tris": 0,
       "ngons": 0, "edge_misses": 0, "edge_double": 0, "diag_hits": 0,
       "out_of_range": 0, "crossings": 0, "line_mix": {}, "samples": {},
       "missing_layer": [], "objects": 0}

for ob in bpy.context.scene.objects:
    if ob.type != 'MESH' or ob.data.library:
        continue
    if any("Original" in c.name for c in ob.users_collection):
        continue
    me = ob.data
    res["objects"] += 1
    layer = me.uv_layers.get(WIRE)
    if layer is None:
        res["missing_layer"].append(ob.name)
        continue
    res["layers"].add(tuple(l.name for l in me.uv_layers))
    uvs = [tuple(d.uv) for d in layer.data]
    for co in uvs:
        if not all(0.0 - TOL <= c <= 1.0 + TOL for c in co):
            res["out_of_range"] += 1

    me.calc_loop_triangles()
    by_poly = {}
    for lt in me.loop_triangles:
        by_poly.setdefault(lt.polygon_index, []).append(tuple(lt.loops))

    for poly in me.polygons:
        loops = list(poly.loop_indices)
        n = len(loops)
        if n > 4:
            res["ngons"] += 1
            continue
        res["quads" if n == 4 else "tris"] += 1
        border = set()
        mix = Counter()
        for k in range(n):
            a, b = loops[k], loops[(k + 1) % n]
            border.add(frozenset((a, b)))
            hits = matched_lines(uvs[a], uvs[b])
            if not hits:
                res["edge_misses"] += 1
            elif len(hits) > 1:
                res["edge_double"] += 1
                mix[hits[0]] += 1
            else:
                mix[hits[0]] += 1
        key = "%dgon" % n
        res["line_mix"].setdefault(key, Counter()).update(mix)
        for tri in by_poly.get(poly.index, []):
            for k in range(3):
                a, b = tri[k], tri[(k + 1) % 3]
                if frozenset((a, b)) in border:
                    continue
                if matched_lines(uvs[a], uvs[b]):
                    res["diag_hits"] += 1
            for ch in range(3):
                vals = [uvw(uvs[li])[ch] for li in tri]
                if min(vals) < -TOL and max(vals) > TOL:
                    res["crossings"] += 1
        if ob.name not in res["samples"] and n in (3, 4):
            if n == 4 or "tri_sample" not in res["samples"]:
                res["samples"].setdefault(
                    "quad" if n == 4 else "tri", {
                        "object": ob.name,
                        "poly": poly.index,
                        "loops": [[round(c, 4) for c in uvs[li]] for li in loops],
                        "lines": [matched_lines(uvs[loops[k]],
                                                uvs[loops[(k + 1) % n]])
                                  for k in range(n)],
                    })

res["layers"] = sorted(res["layers"])
res["line_mix"] = {k: dict(v) for k, v in res["line_mix"].items()}
print("WIREUVCHECK " + json.dumps(res, separators=(",", ":")))
