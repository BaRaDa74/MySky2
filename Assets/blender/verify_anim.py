"""Check the pose-target clips in the live session: grip contact + head sway."""
import bpy
import json
import math
from mathutils import Vector, Matrix

rig = bpy.data.objects["PLT_Rig"]
ctl = bpy.data.objects["CPT_Controls"]

STICK_GRIP = Vector(rig["grip_stick"])
THROT_GRIP = Vector(rig["grip_throttle"])
STICK_PIVOT = Vector((STICK_GRIP.x, STICK_GRIP.y, -0.155))
THROT_PIVOT = Vector((-0.300, -0.200, 0.165))

TARGETS = {
    "NoseDown":      ("Stick", "X", 18.0),
    "NoseUp":        ("Stick", "X", -18.0),
    "RollPort":      ("Stick", "Y", -14.0),
    "RollStarboard": ("Stick", "Y", 14.0),
    "Idle":          ("Throttle", "X", -10.0),
    "Max":           ("Throttle", "X", 24.0),
}

report = {"actions": sorted(a.name for a in bpy.data.actions),
          "tracks": {}, "clips": {}}
for ob in (rig, ctl):
    ad = ob.animation_data
    report["tracks"][ob.name] = [t.name for t in ad.nla_tracks] if ad else []


def pose_at(action_name, frame):
    for ob in (rig, ctl):
        ad = ob.animation_data
        if ad:
            ad.action = bpy.data.actions.get(action_name)
    bpy.context.scene.frame_set(frame)
    bpy.context.view_layer.update()


def clear():
    for ob in (rig, ctl):
        ad = ob.animation_data
        if ad:
            ad.action = None
    bpy.context.scene.frame_set(1)
    bpy.context.view_layer.update()


clear()
head0 = (rig.matrix_world @ rig.pose.bones["Head"].tail).copy()
palm_r0 = (rig.matrix_world @ rig.pose.bones["Hand.R"].tail).copy()
palm_l0 = (rig.matrix_world @ rig.pose.bones["Hand.L"].tail).copy()
report["rest"] = {
    "palmR_to_stick": round((palm_r0 - STICK_GRIP).length, 4),
    "palmL_to_throttle": round((palm_l0 - THROT_GRIP).length, 4),
}

for target, (bone_owner, axis, deg) in TARGETS.items():
    R = Matrix.Rotation(math.radians(deg), 3, axis)
    grip = STICK_GRIP if bone_owner == "Stick" else THROT_GRIP
    pivot = STICK_PIVOT if bone_owner == "Stick" else THROT_PIVOT
    grip_now = pivot + R @ (grip - pivot)

    pose_at("CPT_%s_%s" % (bone_owner, target), 2)
    palm_r = (rig.matrix_world @ rig.pose.bones["Hand.R"].tail).copy()
    palm_l = (rig.matrix_world @ rig.pose.bones["Hand.L"].tail).copy()
    head2 = (rig.matrix_world @ rig.pose.bones["Head"].tail).copy()
    report["clips"]["CPT_%s_%s" % (bone_owner, target)] = {
        "travel_m": round((grip_now - grip).length, 4),
    }
    pose_at("PLT_Body_" + target, 2)
    palm_r = (rig.matrix_world @ rig.pose.bones["Hand.R"].tail).copy()
    palm_l = (rig.matrix_world @ rig.pose.bones["Hand.L"].tail).copy()
    head2 = (rig.matrix_world @ rig.pose.bones["Head"].tail).copy()
    report["clips"]["PLT_Body_" + target] = {
        "head_mm": [round(v * 1000.0, 1) for v in (head2 - head0)],
        "head_sway_mm": round((head2 - head0).length * 1000.0, 1),
        "palmR_to_grip_mm": round((palm_r - grip_now).length * 1000.0, 1),
        "palmL_to_grip_mm": round((palm_l - grip_now).length * 1000.0, 1),
    }

# key counts per clip (Blender 5 slotted actions)
keys = {}
for act in bpy.data.actions:
    curves = []
    try:
        curves = list(act.fcurves)
    except (AttributeError, TypeError):
        curves = []
    if not curves:
        for layer in getattr(act, "layers", []):
            for strip in getattr(layer, "strips", []):
                for bag in getattr(strip, "channelbags", []):
                    curves.extend(bag.fcurves)
    frames = sorted({round(kp.co[0]) for fc in curves for kp in fc.keyframe_points})
    keys[act.name] = {"curves": len(curves), "frames": frames}
report["keys"] = keys

clear()
print("ANIMCHECK " + json.dumps(report))
