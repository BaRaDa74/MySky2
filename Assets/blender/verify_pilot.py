"""Sanity-check the built pilot rig inside the live Blender session."""
import bpy

arm = bpy.data.objects.get("PLT_Rig")
report = []

if arm is None:
    report.append("MISSING ARMATURE PLT_Rig")
else:
    bones = arm.data.bones
    report.append("bones: %d" % len(bones))
    roots = [b.name for b in bones if b.parent is None]
    report.append("root bones: %s" % roots)
    deform = [b.name for b in bones if b.use_deform]
    report.append("deform bones: %d" % len(deform))

    for side in ("R", "L"):
        chain = []
        b = bones.get("Hand." + side)
        while b is not None:
            chain.append(b.name)
            b = b.parent
        report.append("%s arm chain: %s" % (side, " <- ".join(chain)))
        fingers = sorted(b.name for b in bones
                         if b.name.endswith("." + side)
                         and b.name.split(".")[0][:-1] in
                         ("Thumb", "Index", "Middle", "Ring", "Pinky"))
        report.append("%s finger bones: %d %s" % (side, len(fingers), fingers))

    # every vertex must be weighted or it will not follow the skeleton
    for name in ("PLT_Body", "PLT_Head"):
        ob = bpy.data.objects.get(name)
        if ob is None:
            report.append("MISSING MESH %s" % name)
            continue
        unweighted = 0
        low = 0
        gnames = {g.index: g.name for g in ob.vertex_groups}
        missing_bone = set()
        for v in ob.data.vertices:
            total = 0.0
            for g in v.groups:
                if g.weight > 0.0:
                    total += g.weight
                    if gnames.get(g.group) not in bones:
                        missing_bone.add(gnames.get(g.group))
            if total <= 0.0001:
                unweighted += 1
            elif abs(total - 1.0) > 0.01:
                low += 1
        mods = [m.type for m in ob.modifiers]
        report.append("%s: verts=%d tris=%d unweighted=%d not-normalised=%d "
                      "mods=%s groups=%d stray_groups=%s"
                      % (name, len(ob.data.vertices),
                         len(ob.data.loop_triangles), unweighted, low,
                         mods, len(ob.vertex_groups), sorted(missing_bone)))

    # bounding box in world space (rest pose)
    xs, ys, zs = [], [], []
    for name in ("PLT_Body", "PLT_Head"):
        ob = bpy.data.objects.get(name)
        if ob is None:
            continue
        for c in ob.bound_box:
            w = ob.matrix_world @ __import__("mathutils").Vector(c)
            xs.append(w.x)
            ys.append(w.y)
            zs.append(w.z)
    report.append("bbox x %.3f..%.3f  y %.3f..%.3f  z %.3f..%.3f"
                  % (min(xs), max(xs), min(ys), max(ys), min(zs), max(zs)))

print("PILOT CHECK")
for line in report:
    print("  ", line)
