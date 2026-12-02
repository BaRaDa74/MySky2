"""Sanity-check the pilot/cockpit fit inside the live Blender session."""
import bpy
from mathutils import Vector

rig = bpy.data.objects.get("PLT_Rig")
report = []

if rig is None:
    report.append("MISSING PLT_Rig")
else:
    def bp(name, tail=False):
        b = rig.data.bones[name]
        return rig.matrix_world @ (b.tail_local if tail else b.head_local)

    hips = bp("Hips")
    head = bp("Head")
    head_top = bp("Head", True)
    toe_r, toe_l = bp("Foot.R", True), bp("Foot.L", True)
    palm_r, palm_l = bp("Hand.R", True), bp("Hand.L", True)
    elbow_r, elbow_l = bp("LowerArm.R"), bp("LowerArm.L")
    stick = Vector(rig["grip_stick"])
    throt = Vector(rig["grip_throttle"])
    report.append("recline: %s deg" % rig.get("recline_deg"))

    pan = bpy.data.objects.get("CPT_SeatPan")
    back = bpy.data.objects.get("CPT_SeatBack")
    if pan is None or back is None:
        report.append("MISSING cockpit (run build_cockpit.py first)")
    else:
        pan_top = max((pan.matrix_world @ Vector(c)).z for c in pan.bound_box)
        report.append("seat pan top z %.3f | hip z %.3f | gap %.3f"
                      % (pan_top, hips.z, hips.z - pan_top))

        glass = bpy.data.objects.get("CPT_CanopyGlass")
        verts = [glass.matrix_world @ v.co for v in glass.data.vertices]
        roof = [v.z for v in verts
                if abs(v.y - head.y) < 0.20 and abs(v.x) < 0.10]
        if roof:
            report.append("canopy over the head z %.3f | head top %.3f | "
                          "clearance %.3f" % (max(roof), head_top.z,
                                              max(roof) - head_top.z))

        report.append("right palm -> stick axis  %.3f m" %
                      (palm_r - stick).length)
        report.append("left palm  -> throttle axis %.3f m" %
                      (palm_l - throt).length)

        for name, toe in (("PedalR", toe_r), ("PedalL", toe_l)):
            ped = bpy.data.objects.get("CPT_" + name)
            if ped is None:
                continue
            c = ped.matrix_world @ Vector(
                (sum(v[0] for v in ped.bound_box) / 8.0,
                 sum(v[1] for v in ped.bound_box) / 8.0,
                 sum(v[2] for v in ped.bound_box) / 8.0))
            report.append("%s centre (%.3f, %.3f, %.3f) | toe (%.3f, %.3f, "
                          "%.3f) | gap y %.3f z %.3f"
                          % (name, c.x, c.y, c.z, toe.x, toe.y, toe.z,
                             toe.y - c.y, toe.z - c.z))

        wall = bpy.data.objects.get("CPT_WallR")
        if wall is not None:
            top = max((wall.matrix_world @ Vector(c)).x for c in wall.bound_box)
            report.append("max elbow x %.3f | wall x %.3f | clearance %.3f"
                          % (max(abs(elbow_r.x), abs(elbow_l.x)), top,
                             top - max(abs(elbow_r.x), abs(elbow_l.x))))

    for ob in (bpy.data.objects.get("PLT_Body"), bpy.data.objects.get("PLT_Head")):
        if ob is not None:
            ob.data.calc_loop_triangles()
            report.append("%s tris %d" % (ob.name, len(ob.data.loop_triangles)))

    cpt = [o for o in bpy.data.objects
           if o.name.startswith("CPT_") and o.type == 'MESH']
    tri = 0
    for o in cpt:
        o.data.calc_loop_triangles()
        tri += len(o.data.loop_triangles)
    report.append("cockpit meshes %d | tris %d" % (len(cpt), tri))

    ctl = bpy.data.objects.get("CPT_Controls")
    if ctl is None:
        report.append("MISSING control rig CPT_Controls")
    else:
        bones = [(b.name, b.parent.name if b.parent else None)
                 for b in ctl.data.bones]
        report.append("control bones %s" % bones)
        skinned = []
        for o in bpy.data.objects:
            if o.type != 'MESH':
                continue
            for m in o.modifiers:
                if m.type == 'ARMATURE' and m.object is ctl:
                    skinned.append((o.name,
                                    [g.name for g in o.vertex_groups]))
        report.append("control meshes %s" % skinned)
        posed = [b.name for b in ctl.pose.bones
                 if any(abs(v) > 1e-5 for v in b.rotation_euler)
                 or any(abs(v) > 1e-5 for v in
                        (b.rotation_quaternion[1],
                         b.rotation_quaternion[2],
                         b.rotation_quaternion[3]))]
        report.append("posed (should be empty) %s" % posed)
        for b in ctl.data.bones:
            report.append("  bone %-12s head %s tail %s" %
                          (b.name,
                           tuple(round(v, 2) for v in b.head_local),
                           tuple(round(v, 2) for v in b.tail_local)))
    report.append("cockpit materials %s"
                  % sorted(m.name for m in bpy.data.materials
                           if m.name.startswith("CPT_")))

print("PILOT / COCKPIT FIT")
for line in report:
    print("  ", line)

print("POSE-TARGET CLIPS")
for name in ("CPT_Controls", "PLT_Rig"):
    ob = bpy.data.objects.get(name)
    ad = ob.animation_data if ob else None
    tracks = list(ad.nla_tracks) if ad else []
    print("   %-13s %d clips" % (name, len(tracks)))
    for tr in tracks:
        for st in tr.strips:
            print("      %-24s frames %d..%d"
                  % (st.action.name, st.frame_start, st.frame_end))
