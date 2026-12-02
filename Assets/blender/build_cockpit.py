"""
Retro low-poly COCKPIT interior for MySky2 -- rebuilt from the earlier fighter's
cockpit instructions, but conformed to the PLT_ pilot instead of the old hull.

Layout is derived from the live pilot rig, so nothing is hand-guessed:
  * seat pan top   = hip pivot - 0.06     (the pilot's sitting surface)
  * seat back      = follows the reclined torso
  * centre stick   = rig["grip_stick"], throttle = rig["grip_throttle"]
  * pedals         = just in front of the boot toes
  * floor          = just under the soles
  * canopy         = clears the helmet with room to spare

Axes: nose = -Y, up = +Z, starboard = +X  (same as the pilot and the old ship).
All objects are prefixed CPT_.  The pilot is never touched, so build_pilot.py
can be re-run first and this script re-run after it.

Screens / HUD / canopy glass carry cpt_solid so a wireframe pass leaves them as
solid emissive / glass surfaces, exactly like the old fighter script.
"""

import bpy
import bmesh
import math
import os
from mathutils import Vector, Euler, Matrix

PROJ = "E:/Projects/MySky2/Assets/blender"
RENDERS = os.path.join(PROJ, "renders_cockpit")
GLB_OUT = os.path.join(PROJ, "cockpit.glb")
GLB_COMBO = os.path.join(PROJ, "pilot_cockpit.glb")
BLEND_OUT = os.path.join(PROJ, "pilot_cockpit.blend")
PREFIX = "CPT_"
os.makedirs(RENDERS, exist_ok=True)

rig = bpy.data.objects.get("PLT_Rig")
if rig is None:
    raise RuntimeError("PLT_Rig not found -- run build_pilot.py first")

# ---------------------------------------------------------------------------
# cleanup (idempotent rebuild)
# ---------------------------------------------------------------------------
for ob in list(bpy.data.objects):
    if ob.name.startswith(PREFIX):
        bpy.data.objects.remove(ob, do_unlink=True)
for c in list(bpy.data.collections):
    if c.name.startswith(PREFIX):
        bpy.data.collections.remove(c)
for me in list(bpy.data.meshes):
    if me.name.startswith(PREFIX) and me.users == 0:
        bpy.data.meshes.remove(me)

# PLT_Rig survives a rebuild, so its NLA tracks and the clips from the previous
# run would stack up (and get ".001" names).  Clear them first.
if rig.animation_data:
    for _tr in list(rig.animation_data.nla_tracks):
        rig.animation_data.nla_tracks.remove(_tr)
    rig.animation_data.action = None
for _act in list(bpy.data.actions):
    if _act.name.startswith((PREFIX, "PLT_")):
        bpy.data.actions.remove(_act)

scene = bpy.context.scene
COLL = bpy.data.collections.new(PREFIX + "Cockpit")
COLL_R = bpy.data.collections.new(PREFIX + "Render")
scene.collection.children.link(COLL)
scene.collection.children.link(COLL_R)

PARTS = []


# ---------------------------------------------------------------------------
# materials
# ---------------------------------------------------------------------------
def make_mat(name, base, metallic=0.0, rough=0.5, emit=None, emit_strength=0.0,
             alpha=1.0):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    if bsdf is not None:
        def setv(key, val):
            if key in bsdf.inputs:
                try:
                    bsdf.inputs[key].default_value = val
                except Exception:
                    pass
        setv("Base Color", (base[0], base[1], base[2], 1.0))
        setv("Metallic", metallic)
        setv("Roughness", rough)
        if emit is not None:
            setv("Emission Color", (emit[0], emit[1], emit[2], 1.0))
            setv("Emission Strength", emit_strength)
        if alpha < 1.0:
            setv("Alpha", alpha)
            if hasattr(m, "surface_render_method"):
                m.surface_render_method = 'BLENDED'
            elif hasattr(m, "blend_method"):
                m.blend_method = 'BLEND'
    return m


MAT_HULL = make_mat("CPT_HullGunmetal", (0.050, 0.058, 0.072), 0.80, 0.40)
MAT_PANEL = make_mat("CPT_PanelPlate", (0.085, 0.093, 0.108), 0.70, 0.52)
MAT_TRIM = make_mat("CPT_DarkTrim", (0.014, 0.016, 0.020), 0.55, 0.62)
MAT_ACCENT = make_mat("CPT_AccentAmber", (0.72, 0.34, 0.045), 0.55, 0.38,
                      emit=(1.0, 0.42, 0.05), emit_strength=1.2)
MAT_SCREEN = make_mat("CPT_ScreenCyan", (0.02, 0.10, 0.14), 0.0, 0.30,
                      emit=(0.10, 0.82, 1.0), emit_strength=2.4)
MAT_SCREEN2 = make_mat("CPT_ScreenAmber", (0.14, 0.07, 0.01), 0.0, 0.30,
                       emit=(1.0, 0.60, 0.10), emit_strength=2.2)
MAT_HUD = make_mat("CPT_HudGlass", (0.02, 0.09, 0.05), 0.0, 0.15,
                   emit=(0.20, 1.0, 0.45), emit_strength=1.2, alpha=0.42)
MAT_GLASS = make_mat("CPT_CanopyGlass", (0.10, 0.17, 0.26), 0.10, 0.05,
                     alpha=0.16)
MAT_WIRE = make_mat("CPT_WireVector", (0.02, 0.10, 0.05), 0.0, 0.6,
                    emit=(0.16, 1.0, 0.42), emit_strength=1.7)


# ---------------------------------------------------------------------------
# mesh helpers
# ---------------------------------------------------------------------------
def build_obj(name, verts, faces, mat, solid=False):
    bm = bmesh.new()
    bv = [bm.verts.new(v) for v in verts]
    bm.verts.index_update()
    for f in faces:
        try:
            bm.faces.new([bv[i] for i in f])
        except ValueError:
            pass
    if bm.faces:
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.validate(verbose=False)
    me.update()
    ob = bpy.data.objects.new(name, me)
    COLL.objects.link(ob)
    if mat is not None:
        me.materials.append(mat)
    for p in me.polygons:
        p.use_smooth = False
    ob["cpt_solid"] = bool(solid)
    PARTS.append(ob)
    return ob


def plate_geo(center, ax, ay, hx, hy, thick):
    """Slab centred at `center`, hx along ax, hy along ay, thick along ax x ay."""
    ax = Vector(ax).normalized()
    ay = Vector(ay).normalized()
    nz = ax.cross(ay).normalized()
    c = Vector(center)
    verts = []
    for sz in (-1, 1):
        for (sx, sy) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            verts.append(tuple(c + ax * (hx * sx) + ay * (hy * sy) +
                               nz * (thick * 0.5 * sz)))
    faces = [(3, 2, 1, 0), (4, 5, 6, 7),
             (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    return verts, faces


def plate(name, center, ax, ay, hx, hy, thick, mat, solid=False):
    verts, faces = plate_geo(center, ax, ay, hx, hy, thick)
    return build_obj(name, verts, faces, mat, solid=solid)


def box_geo(center, size, rot=(0.0, 0.0, 0.0)):
    e = Euler(rot, 'XYZ')
    ax = Vector((1.0, 0.0, 0.0))
    ay = Vector((0.0, 1.0, 0.0))
    az = Vector((0.0, 0.0, 1.0))
    ax.rotate(e)
    ay.rotate(e)
    az.rotate(e)
    hx, hy, hz = size[0] * 0.5, size[1] * 0.5, size[2] * 0.5
    verts = []
    for sz in (-1, 1):
        for (sx, sy) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            verts.append(tuple(Vector(center) + ax * (hx * sx) +
                               ay * (hy * sy) + az * (hz * sz)))
    faces = [(3, 2, 1, 0), (4, 5, 6, 7),
             (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    return verts, faces


def make_box(name, center, size, mat, rot=(0.0, 0.0, 0.0), solid=False):
    verts, faces = box_geo(center, size, rot)
    return build_obj(name, verts, faces, mat, solid=solid)


def cyl_geo(c0, c1, r0, r1, sides):
    c0, c1 = Vector(c0), Vector(c1)
    d = c1 - c0
    if d.length < 1e-8:
        return [], []
    d.normalize()
    up = Vector((0.0, 0.0, 1.0))
    if abs(d.dot(up)) > 0.95:
        up = Vector((0.0, 1.0, 0.0))
    u = d.cross(up).normalized()
    v = d.cross(u).normalized()
    verts = []
    for (p, r) in ((c0, r0), (c1, r1)):
        for i in range(sides):
            a = 2.0 * math.pi * i / sides
            verts.append(tuple(p + u * (r * math.cos(a)) +
                               v * (r * math.sin(a))))
    faces = []
    for i in range(sides):
        j = (i + 1) % sides
        faces.append((i, j, sides + j, sides + i))
    faces.append(tuple(range(sides))[::-1])
    faces.append(tuple(range(sides, 2 * sides)))
    return verts, faces


def make_cyl(name, c0, c1, r0, r1, sides, mat):
    verts, faces = cyl_geo(c0, c1, r0, r1, sides)
    if not verts:
        return None
    return build_obj(name, verts, faces, mat)


def quad_grid(name, p00, p10, p11, p01, nu, nv, mat):
    """Subdivided bilinear patch -- keeps the wireframe reading as a grid."""
    p00, p10, p11, p01 = (Vector(p) for p in (p00, p10, p11, p01))
    verts, idx = [], {}
    for iy in range(nv + 1):
        v = iy / float(nv)
        for ix in range(nu + 1):
            u = ix / float(nu)
            p = (p00 * (1 - u) * (1 - v) + p10 * u * (1 - v) +
                 p11 * u * v + p01 * (1 - u) * v)
            idx[(ix, iy)] = len(verts)
            verts.append(tuple(p))
    faces = []
    for iy in range(nv):
        for ix in range(nu):
            faces.append((idx[(ix, iy)], idx[(ix + 1, iy)],
                          idx[(ix + 1, iy + 1)], idx[(ix, iy + 1)]))
    return build_obj(name, verts, faces, mat)


class SkinnedParts:
    """Accumulates rigidly weighted pieces into one skinned mesh."""

    def __init__(self, name, mats):
        self.name = name
        self.mats = mats
        self.verts = []
        self.faces = []
        self.fmat = []
        self.bones = []

    def add(self, geo, mat_index, bone):
        verts, faces = geo
        if not verts:
            return
        base = len(self.verts)
        self.verts.extend(verts)
        for f in faces:
            self.faces.append(tuple(base + i for i in f))
            self.fmat.append(mat_index)
        for _ in verts:
            self.bones.append(bone)

    def build(self, arm):
        me = bpy.data.meshes.new(self.name)
        me.from_pydata([tuple(v) for v in self.verts], [], self.faces)
        me.validate(verbose=False)
        for m in self.mats:
            me.materials.append(m)
        for i, p in enumerate(me.polygons):
            p.use_smooth = False
            if i < len(self.fmat):
                p.material_index = self.fmat[i]
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(me)
        bm.free()
        me.update()
        ob = bpy.data.objects.new(self.name, me)
        COLL.objects.link(ob)
        buckets = {}
        for vi, bone in enumerate(self.bones):
            buckets.setdefault(bone, []).append(vi)
        for bone, idxs in buckets.items():
            vg = ob.vertex_groups.new(name=bone)
            vg.add(idxs, 1.0, 'REPLACE')
        ob.parent = arm
        ob.matrix_parent_inverse = arm.matrix_world.inverted()
        mod = ob.modifiers.new("Armature", 'ARMATURE')
        mod.object = arm
        ob["cpt_solid"] = False
        PARTS.append(ob)
        return ob


# ---------------------------------------------------------------------------
# derive the cockpit from the pilot
# ---------------------------------------------------------------------------
def bpos(name, tail=False):
    b = rig.data.bones[name]
    return rig.matrix_world @ (b.tail_local if tail else b.head_local)


HIP = bpos("Hips")
HEAD_C = bpos("Head")
HEAD_TOP = bpos("Head", True)
TOE_R = bpos("Foot.R", True)
TOE_L = bpos("Foot.L", True)
STICK = Vector(rig["grip_stick"])
THROT = Vector(rig["grip_throttle"])
PALM_R = bpos("Hand.R", True)
PALM_L = bpos("Hand.L", True)
ELBOW_R = bpos("LowerArm.R")
ELBOW_L = bpos("LowerArm.L")

SEAT_TOP = HIP.z - 0.06
FLOOR_Z = min(TOE_R.z, TOE_L.z) - 0.062

SILL_Z = 0.440
TUB_FRONT = -0.950
TUB_REAR = 0.440
X_FLOOR = 0.420
X_SILL = 0.500
TUB_MID_Y = (TUB_FRONT + TUB_REAR) * 0.5
TUB_LEN = TUB_REAR - TUB_FRONT

root = bpy.data.objects.new(PREFIX + "Root", None)
root.empty_display_type = 'PLAIN_AXES'
root.empty_display_size = 0.4
COLL.objects.link(root)
PARTS.append(root)


# ---------------------------------------------------------------------------
# TUB -- floor, side walls, bulkheads, sills
# ---------------------------------------------------------------------------
quad_grid(PREFIX + "Floor",
          (-X_FLOOR, TUB_FRONT, FLOOR_Z), (X_FLOOR, TUB_FRONT, FLOOR_Z),
          (X_FLOOR, TUB_REAR, FLOOR_Z), (-X_FLOOR, TUB_REAR, FLOOR_Z),
          4, 6, MAT_PANEL)

for side, sname in ((1.0, "R"), (-1.0, "L")):
    quad_grid(PREFIX + "Wall" + sname,
              (X_FLOOR * side, TUB_FRONT, FLOOR_Z),
              (X_FLOOR * side, TUB_REAR, FLOOR_Z),
              (X_SILL * side, TUB_REAR, SILL_Z),
              (X_SILL * side, TUB_FRONT, SILL_Z),
              5, 3, MAT_PANEL)
    make_box(PREFIX + "Sill" + sname, (X_SILL * side, TUB_MID_Y, SILL_Z),
             (0.07, TUB_LEN, 0.05), MAT_TRIM)
    # armrest pad on the inside of each sill
    make_box(PREFIX + "Armrest" + sname,
             ((X_SILL - 0.09) * side, -0.02, SILL_Z - 0.06),
             (0.14, 0.46, 0.05), MAT_TRIM)

quad_grid(PREFIX + "BulkheadFront",
          (-0.44, TUB_FRONT, FLOOR_Z), (0.44, TUB_FRONT, FLOOR_Z),
          (0.44, TUB_FRONT, 0.470), (-0.44, TUB_FRONT, 0.470),
          3, 3, MAT_TRIM)
quad_grid(PREFIX + "BulkheadRear",
          (0.44, TUB_REAR, FLOOR_Z), (-0.44, TUB_REAR, FLOOR_Z),
          (-0.44, TUB_REAR, 0.660), (0.44, TUB_REAR, 0.660),
          3, 3, MAT_TRIM)


# ---------------------------------------------------------------------------
# SEAT -- pan, reclined back, headrest, bolsters, rails, pedestal
# ---------------------------------------------------------------------------
make_box(PREFIX + "SeatPan", (0.0, -0.020, SEAT_TOP - 0.040),
         (0.470, 0.470, 0.080), MAT_PANEL)
make_box(PREFIX + "SeatLip", (0.0, -0.268, SEAT_TOP - 0.055),
         (0.430, 0.110, 0.055), MAT_TRIM,
         rot=(math.radians(-14.0), 0.0, 0.0))

BACK_A = Vector((0.0, 0.200, SEAT_TOP + 0.010))
BACK_B = Vector((0.0, 0.330, SEAT_TOP + 0.690))
BACK_D = (BACK_B - BACK_A).normalized()
BACK_LEN = (BACK_B - BACK_A).length
BACK_N = Vector((1.0, 0.0, 0.0)).cross(BACK_D).normalized()   # toward pilot

plate(PREFIX + "SeatBack", (BACK_A + BACK_B) * 0.5, (1.0, 0.0, 0.0), BACK_D,
      0.245, BACK_LEN * 0.5, 0.070, MAT_PANEL)

for side, sname in ((1.0, "R"), (-1.0, "L")):
    plate(PREFIX + "Bolster" + sname,
          (BACK_A + BACK_B) * 0.5 + Vector((0.238 * side, 0.0, 0.0)) +
          BACK_N * 0.045,
          (1.0, 0.0, 0.0), BACK_D, 0.035, BACK_LEN * 0.44, 0.090, MAT_TRIM)

make_box(PREFIX + "Headrest", (0.0, 0.352, 0.700),
         (0.260, 0.100, 0.140), MAT_TRIM,
         rot=(math.radians(-11.0), 0.0, 0.0))
make_box(PREFIX + "HeadrestRail", (0.0, 0.395, 0.560),
         (0.070, 0.050, 0.320), MAT_TRIM,
         rot=(math.radians(-11.0), 0.0, 0.0))

for side, sname in ((1.0, "R"), (-1.0, "L")):
    make_box(PREFIX + "SeatRail" + sname, (0.120 * side, 0.370, 0.290),
             (0.050, 0.060, 0.560), MAT_TRIM)

make_box(PREFIX + "SeatPedestal",
         (0.0, 0.060, (FLOOR_Z + SEAT_TOP - 0.080) * 0.5),
         (0.360, 0.460, SEAT_TOP - 0.080 - FLOOR_Z), MAT_PANEL)


# ---------------------------------------------------------------------------
# INSTRUMENT PANEL -- panel, coaming, MFDs, HUD, switches
# ---------------------------------------------------------------------------
P_BOT = Vector((0.0, -0.660, 0.030))
P_TOP = Vector((0.0, -0.780, 0.400))
P_D = (P_TOP - P_BOT).normalized()
P_LEN = (P_TOP - P_BOT).length
P_C = (P_BOT + P_TOP) * 0.5
P_N = Vector((1.0, 0.0, 0.0)).cross(P_D).normalized()     # toward the pilot

plate(PREFIX + "Panel", P_C, (1.0, 0.0, 0.0), P_D, 0.440, P_LEN * 0.5, 0.070,
      MAT_TRIM)


def mfd(name, u_off, v_off, hx, hy, mat):
    c = P_C + Vector((u_off, 0.0, 0.0)) + P_D * v_off + P_N * 0.048
    return plate(name, c, (1.0, 0.0, 0.0), P_D, hx, hy, 0.020, mat, solid=True)


mfd(PREFIX + "MFD_Center", 0.0, 0.020, 0.130, 0.095, MAT_SCREEN)
mfd(PREFIX + "MFD_Left", -0.270, -0.010, 0.085, 0.070, MAT_SCREEN)
mfd(PREFIX + "MFD_Right", 0.270, -0.010, 0.085, 0.070, MAT_SCREEN2)

# switch rows beneath the displays
for i, u in enumerate((-0.240, -0.120, 0.0, 0.120, 0.240)):
    make_box(PREFIX + "Switch%d" % i,
             tuple(P_C + Vector((u, 0.0, 0.0)) + P_D * -0.135 +
                   P_N * 0.048),
             (0.030, 0.016, 0.026), MAT_ACCENT, solid=False)

make_box(PREFIX + "PanelCoaming", (0.0, -0.775, 0.435),
         (0.900, 0.240, 0.060), MAT_PANEL,
         rot=(math.radians(-12.0), 0.0, 0.0))

plate(PREFIX + "HUDGlass", (0.0, -0.800, 0.505), (1.0, 0.0, 0.0),
      Vector((0.0, -0.25, 0.968)), 0.135, 0.080, 0.012, MAT_HUD, solid=True)
for side, sname in ((1.0, "R"), (-1.0, "L")):
    make_box(PREFIX + "HUDRail" + sname, (0.150 * side, -0.800, 0.505),
             (0.030, 0.055, 0.175), MAT_TRIM,
             rot=(math.radians(-14.0), 0.0, 0.0))
make_box(PREFIX + "HUDPost", (0.0, -0.790, 0.462),
         (0.048, 0.030, 0.060), MAT_TRIM)


# ---------------------------------------------------------------------------
# SIDE CONSOLES + centre pedestal
# ---------------------------------------------------------------------------
CON_L_X = -0.355
CON_R_X = 0.355
make_box(PREFIX + "ConsoleL", (CON_L_X, -0.340, 0.090),
         (0.170, 0.640, 0.140), MAT_TRIM)
make_box(PREFIX + "ConsoleR", (CON_R_X, -0.340, 0.090),
         (0.170, 0.640, 0.140), MAT_TRIM)

# a few guarded switches on the right console
for i, yy in enumerate((-0.500, -0.430, -0.360)):
    make_box(PREFIX + "ConsoleSwitch%d" % i, (CON_R_X, yy, 0.172),
             (0.034, 0.024, 0.024), MAT_ACCENT)

make_box(PREFIX + "StickPedestal", (0.0, -0.360, -0.090),
         (0.150, 0.320, 0.200), MAT_TRIM)


# ---------------------------------------------------------------------------
# CONTROL RIG -- stick and throttle each pivot on their own bone
# ---------------------------------------------------------------------------
T_PIVOT = Vector((-0.300, -0.200, 0.165))
T_AX = (THROT - T_PIVOT).normalized()

ctl_data = bpy.data.armatures.new(PREFIX + "ControlRig")
arm_ctl = bpy.data.objects.new(PREFIX + "Controls", ctl_data)
COLL.objects.link(arm_ctl)
arm_ctl.show_in_front = True
ctl_data.display_type = 'OCTAHEDRAL'
PARTS.append(arm_ctl)

STICK_BASE_Z = -0.155
STICK_GRIP_Z = STICK.z - 0.058
STICK_TOP_Z = STICK.z + 0.090

bpy.context.view_layer.objects.active = arm_ctl
for _ob in list(bpy.context.selected_objects):
    _ob.select_set(False)
arm_ctl.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
eb = ctl_data.edit_bones

b_stick = eb.new("Stick")
b_stick.head = Vector((STICK.x, STICK.y, STICK_BASE_Z))
b_stick.tail = Vector((STICK.x, STICK.y, STICK_GRIP_Z))
b_stick.align_roll(Vector((0.0, -1.0, 0.0)))

b_grip = eb.new("Stick_Grip")
b_grip.head = Vector((STICK.x, STICK.y, STICK_GRIP_Z))
b_grip.tail = Vector((STICK.x, STICK.y, STICK_TOP_Z))
b_grip.parent = b_stick
b_grip.align_roll(Vector((0.0, -1.0, 0.0)))

b_thr = eb.new("Throttle")
b_thr.head = T_PIVOT
b_thr.tail = THROT + T_AX * 0.070
b_thr.align_roll(Vector((0.0, -1.0, 0.0)))

bpy.ops.object.mode_set(mode='OBJECT')

# ---------------------------------------------------------------------------
# CENTRE STICK -- fixed boot, skinned shaft + grip
# ---------------------------------------------------------------------------
make_cyl(PREFIX + "StickBoot", (STICK.x, STICK.y, -0.170),
         (STICK.x, STICK.y, -0.060), 0.050, 0.044, 6, MAT_TRIM)

C_TRIM, C_PANEL, C_ACC = 0, 1, 2
C_MATS = [MAT_TRIM, MAT_PANEL, MAT_ACCENT]

stick = SkinnedParts(PREFIX + "Stick", C_MATS)
stick.add(cyl_geo((STICK.x, STICK.y, -0.070),
                  (STICK.x, STICK.y, STICK.z - 0.050), 0.026, 0.030, 6),
          C_PANEL, "Stick")
stick.add(box_geo((STICK.x, STICK.y, STICK.z - 0.005),
                  (0.064, 0.074, 0.110), rot=(math.radians(-8.0), 0.0, 0.0)),
          C_TRIM, "Stick_Grip")
stick.add(box_geo((STICK.x, STICK.y - 0.012, STICK.z + 0.075),
                  (0.042, 0.042, 0.026)), C_ACC, "Stick_Grip")
stick.add(box_geo((STICK.x - 0.036, STICK.y - 0.030, STICK.z + 0.030),
                  (0.020, 0.040, 0.030)), C_ACC, "Stick_Grip")
stick.build(arm_ctl)


# ---------------------------------------------------------------------------
# LEFT THROTTLE -- fixed quadrant, skinned lever + grip
# ---------------------------------------------------------------------------
make_box(PREFIX + "ThrottleQuadrant",
         (-0.300, -0.275, 0.178), (0.075, 0.300, 0.028), MAT_TRIM)
for i in range(4):
    make_box(PREFIX + "ThrottleDetent%d" % i,
             (-0.300, -0.140 - i * 0.075, 0.200),
             (0.026, 0.016, 0.016), MAT_ACCENT)

make_cyl(PREFIX + "ThrottleBoot", T_PIVOT - T_AX * 0.010,
         T_PIVOT + T_AX * 0.055, 0.048, 0.040, 6, MAT_TRIM)

throttle = SkinnedParts(PREFIX + "Throttle", C_MATS)
throttle.add(cyl_geo(T_PIVOT + T_AX * 0.040, THROT - T_AX * 0.060,
                     0.022, 0.024, 6), C_PANEL, "Throttle")
throttle.add(plate_geo(THROT, (1.0, 0.0, 0.0), T_AX, 0.034, 0.060, 0.070),
             C_TRIM, "Throttle")
throttle.add(box_geo(tuple(THROT - T_AX * 0.078),
                     (0.054, 0.054, 0.040)), C_ACC, "Throttle")
throttle.build(arm_ctl)

arm_ctl["stick"] = "Stick (pitch/roll about the base) + Stick_Grip (twist)"
arm_ctl["throttle"] = "Throttle, rotates about the quadrant pivot"
arm_ctl["local_axes"] = ("Stick: local X = pitch, local Z = roll, "
                          "Stick_Grip local Y = twist")
arm_ctl["travel"] = ("stick +/-18 deg, grip twist +/-30 deg, "
                     "throttle 0..35 deg forward")
arm_ctl["rig"] = "Generic, 3 bones, rigid weights"


# ---------------------------------------------------------------------------
# RUDDER PEDALS
# ---------------------------------------------------------------------------
for toe, sname in ((TOE_R, "R"), (TOE_L, "L")):
    px = toe.x
    py = toe.y - 0.055
    plate(PREFIX + "Pedal" + sname, (px, py, toe.z + 0.030),
          (1.0, 0.0, 0.0), Vector((0.0, -0.34, 0.94)), 0.065, 0.080, 0.030,
          MAT_TRIM)
    make_cyl(PREFIX + "PedalArm" + sname, (px, py + 0.085, FLOOR_Z),
             (px, py + 0.010, toe.z - 0.010), 0.012, 0.012, 5, MAT_TRIM)


# ---------------------------------------------------------------------------
# CANOPY -- glass shell + frame bows
# ---------------------------------------------------------------------------
CANOPY = [
    # y,     half-width, base z, top z
    (-0.860, 0.160, 0.440, 0.520),
    (-0.700, 0.340, 0.440, 0.740),
    (-0.350, 0.460, 0.440, 0.920),
    (0.050, 0.470, 0.440, 0.975),
    (0.350, 0.400, 0.455, 0.860),
    (0.580, 0.220, 0.500, 0.620),
]


def canopy_top_at(y):
    for i in range(len(CANOPY) - 1):
        y0, w0, b0, t0 = CANOPY[i]
        y1, w1, b1, t1 = CANOPY[i + 1]
        if y0 <= y <= y1:
            f = (y - y0) / (y1 - y0)
            return t0 + (t1 - t0) * f
    return CANOPY[-1][3]


def canopy_profile(y, w, zb, zt):
    h = zt - zb
    return [(-w, y, zb),
            (-0.62 * w, y, zb + 0.80 * h),
            (0.0, y, zt),
            (0.62 * w, y, zb + 0.80 * h),
            (w, y, zb)]


def build_canopy_glass():
    n = 5
    verts, rings = [], []
    for (y, w, zb, zt) in CANOPY:
        rings.append(len(verts))
        verts += canopy_profile(y, w, zb, zt)
    faces = []
    for i in range(len(rings) - 1):
        a, b = rings[i], rings[i + 1]
        for k in range(n - 1):
            faces.append((a + k, b + k, b + k + 1, a + k + 1))
    faces.append(tuple(range(rings[0], rings[0] + n)))
    r = rings[-1]
    faces.append(tuple(range(r, r + n))[::-1])
    return build_obj(PREFIX + "CanopyGlass", verts, faces, MAT_GLASS, solid=True)


build_canopy_glass()

for side, sname in ((1.0, "R"), (-1.0, "L")):
    for i in range(len(CANOPY) - 1):
        y0, w0, b0, _ = CANOPY[i]
        y1, w1, b1, _ = CANOPY[i + 1]
        make_cyl(PREFIX + "CanopyRail%s%d" % (sname, i),
                 (w0 * side, y0, b0), (w1 * side, y1, b1),
                 0.014, 0.014, 5, MAT_TRIM)

for name, y, pts in (
        ("CanopyBowFront", CANOPY[0][0],
         [(-0.160, 0.440), (0.0, 0.520), (0.160, 0.440)]),
        ("CanopyBowRear", CANOPY[-1][0],
         [(-0.220, 0.500), (0.0, 0.620), (0.220, 0.500)])):
    for i in range(2):
        make_cyl(PREFIX + name + str(i),
                 (pts[i][0], y, pts[i][1]), (pts[i + 1][0], y, pts[i + 1][1]),
                 0.014, 0.014, 5, MAT_TRIM)

# a seat-back brace so the seat reads as an ejection seat
make_box(PREFIX + "SeatBrace", (0.0, 0.300, 0.060),
         (0.300, 0.060, 0.060), MAT_TRIM)


# ---------------------------------------------------------------------------
# parent everything under CPT_Root + metadata
# ---------------------------------------------------------------------------
for ob in PARTS:
    if ob is root:
        continue
    ob.parent = root
    ob.matrix_parent_inverse = root.matrix_world.inverted()

tri_total = 0
for ob in PARTS:
    if ob.type != 'MESH':
        continue
    ob.data.calc_loop_triangles()
    tri_total += len(ob.data.loop_triangles)

root["style"] = "low-poly retro cockpit interior, wireframe target"
root["controls"] = "centre stick (right hand), throttle left, rudder pedals"
root["fit"] = ("derived from PLT_Rig: seat pan top = hip - 0.06, grips from "
               "rig custom props, pedals from Foot bones")
root["note"] = ("Screens/HUD/canopy glass carry cpt_solid so a wireframe pass "
                "can leave them solid.")
root["tri_count"] = tri_total


# ---------------------------------------------------------------------------
# render setup
# ---------------------------------------------------------------------------
def pick_engine():
    try:
        ids = [i.identifier for i in
               bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items]
    except Exception:
        ids = []
    for cand in ('BLENDER_EEVEE_NEXT', 'BLENDER_EEVEE', 'BLENDER_WORKBENCH'):
        if cand in ids:
            return cand
    return ids[0] if ids else 'BLENDER_EEVEE'


scene.render.engine = pick_engine()
try:
    scene.eevee.taa_render_samples = 24
except Exception:
    pass
try:
    scene.view_settings.view_transform = 'Standard'
except Exception:
    pass

world = (bpy.data.worlds.get(PREFIX + "World") or
         bpy.data.worlds.new(PREFIX + "World"))
world.use_nodes = True
bgn = world.node_tree.nodes.get("Background")
if bgn is not None:
    bgn.inputs[0].default_value = (0.006, 0.008, 0.014, 1.0)
    bgn.inputs[1].default_value = 1.0
scene.world = world

scene.render.resolution_x = 1280
scene.render.resolution_y = 720
scene.render.resolution_percentage = 100
scene.render.film_transparent = False


def make_cam(name, loc, target, lens=None, ortho=None):
    cd = bpy.data.cameras.new(name)
    if ortho is not None:
        cd.type = 'ORTHO'
        cd.ortho_scale = ortho
    else:
        cd.lens = lens
    ob = bpy.data.objects.new(name, cd)
    COLL_R.objects.link(ob)
    ob.location = loc
    d = Vector(target) - Vector(loc)
    ob.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    return ob


def make_light(name, loc, target, energy, size, color):
    ld = bpy.data.lights.new(name, 'AREA')
    ld.energy = energy
    ld.size = size
    ld.color = color
    ob = bpy.data.objects.new(name, ld)
    COLL_R.objects.link(ob)
    ob.location = loc
    d = Vector(target) - Vector(loc)
    ob.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    return ob


cam_fp = make_cam(PREFIX + "Cam_FP", (0.0, 0.100, 0.702),
                  (0.0, -1.250, 0.060), 16)
cam_fp_down = make_cam(PREFIX + "Cam_FPDown", (0.0, 0.095, 0.720),
                       (0.0, -0.480, 0.120), 24)
cam_side = make_cam(PREFIX + "Cam_Side", (-3.00, -0.180, 0.200),
                    (0.0, -0.180, 0.200), ortho=3.05)
cam_3q = make_cam(PREFIX + "Cam_3Q", (-2.050, -2.450, 1.550),
                  (0.0, -0.180, 0.100), 45)
cam_ext = make_cam(PREFIX + "Cam_Ext", (-2.000, -2.700, 1.650),
                   (0.0, -0.150, 0.300), 50)
cam_hand_r = make_cam(PREFIX + "Cam_HandStick", (0.340, -0.660, 0.560),
                      (0.062, -0.320, 0.375), 50)
cam_hand_l = make_cam(PREFIX + "Cam_HandThrottle", (-0.600, -0.660, 0.560),
                      (-0.280, -0.320, 0.375), 50)
cam_top = make_cam(PREFIX + "Cam_Top", (0.0, -0.150, 6.0),
                   (0.0, -0.150, 0.0), ortho=2.00)
cam_controls = make_cam(PREFIX + "Cam_Controls", (-0.450, -2.100, 0.900),
                        (-0.150, -0.320, 0.220), ortho=1.20)

make_light(PREFIX + "Key", (-3.0, -3.4, 4.2), (0.0, -0.4, 0.1), 700, 4.0,
           (1.0, 0.96, 0.90))
make_light(PREFIX + "SideKey", (-2.8, -1.6, 2.0), (0.0, -0.2, 0.3), 420, 3.0,
           (1.0, 0.94, 0.86))
make_light(PREFIX + "Fill", (3.2, -1.8, 1.2), (0.0, -0.2, 0.2), 220, 3.0,
           (0.55, 0.72, 1.0))
make_light(PREFIX + "Rim", (0.6, 2.8, 2.4), (0.0, 0.0, 0.4), 450, 3.0,
           (0.60, 0.85, 1.0))


# ---------------------------------------------------------------------------
# wireframe proxies (cockpit + pilot)
# ---------------------------------------------------------------------------
def wire_proxy(src, thickness, keep_armature=False):
    p = src.copy()
    p.data = src.data.copy()
    p.name = src.name + "_WIRE"
    p.parent = None
    p.matrix_world = src.matrix_world.copy()
    arm_obj = None
    if keep_armature:
        for m in p.modifiers:
            if m.type == 'ARMATURE':
                arm_obj = m.object
    p.modifiers.clear()
    if arm_obj is not None:
        am = p.modifiers.new("Armature", 'ARMATURE')
        am.object = arm_obj
    m = p.modifiers.new("VectorWire", 'WIREFRAME')
    m.thickness = thickness
    m.use_replace = True
    if hasattr(m, "use_even_offset"):
        m.use_even_offset = True
    if hasattr(m, "use_boundary"):
        m.use_boundary = True
    p.data.materials.clear()
    p.data.materials.append(MAT_WIRE)
    COLL_R.objects.link(p)
    return p


SKINNED = {PREFIX + "Stick", PREFIX + "Throttle"}
WIRE = {}
for ob in PARTS:
    if ob.type == 'MESH' and not ob.get("cpt_solid"):
        WIRE[ob.name] = wire_proxy(ob, 0.0026,
                                   keep_armature=ob.name in SKINNED)

PILOT_MESHES = [bpy.data.objects.get("PLT_Body"),
                bpy.data.objects.get("PLT_Head")]
PILOT_MESHES = [o for o in PILOT_MESHES if o is not None]
PILOT_WIRE = {}
for src in PILOT_MESHES:
    PILOT_WIRE[src.name] = wire_proxy(src, 0.0018)

renders = []


def flip_x(path):
    """Mirror a render horizontally.

    Blender's right-handed world with the pilot facing -Y projects the forward
    view with +X on the image left; Unity's left-handed +Z-forward view has +X
    on the right.  The eye-point shots are mirrored so they match what the
    player sees in game (throttle on the left).
    """
    try:
        import numpy as np
        img = bpy.data.images.load(path)
        w, h = img.size
        buf = np.empty(w * h * 4, dtype=np.float32)
        img.pixels.foreach_get(buf)
        buf = buf.reshape(h, w, 4)[:, ::-1, :]
        img.pixels.foreach_set(buf.ravel())
        img.filepath_raw = path
        img.file_format = 'PNG'
        img.save()
        bpy.data.images.remove(img)
    except Exception as exc:
        print("flip failed:", exc)


def shot(filename, cam, unity_view=False):
    path = os.path.join(RENDERS, filename).replace("\\", "/")
    scene.render.filepath = path
    scene.camera = cam
    bpy.ops.render.render(write_still=True)
    if unity_view:
        flip_x(path)
    renders.append(path)


def set_vis(wire=True, pilot_wire=True, pilot=True, head=False, canopy=True,
            glass=True, hide=(), only=None):
    for ob in PARTS:
        nm = ob.name
        vis = (not wire) or bool(ob.get("cpt_solid"))
        if not canopy and nm.startswith("CPT_Canopy"):
            vis = False
        if not glass and nm == "CPT_CanopyGlass":
            vis = False
        if nm in hide:
            vis = False
        if only is not None and nm not in only and nm != PREFIX + "Root":
            vis = False
        ob.hide_render = not vis
    for nm, p in WIRE.items():
        vis = wire
        if not canopy and nm.startswith("CPT_Canopy"):
            vis = False
        if nm in hide or nm == "CPT_CanopyGlass":
            vis = False
        if only is not None and nm not in only:
            vis = False
        p.hide_render = not vis
    for src in PILOT_MESHES:
        vis = (True if src.name == "PLT_Body" else head) and pilot
        src.hide_render = (not vis) or pilot_wire
        proxy = PILOT_WIRE.get(src.name)
        if proxy is not None:              # proxies are gone by export time
            proxy.hide_render = (not vis) or (not pilot_wire)


CANOPY_FRAMES = tuple(o.name for o in PARTS
                      if o.name.startswith("CPT_CanopyRail") or
                      o.name.startswith("CPT_CanopyBow"))

# shell / plumbing that only adds noise from the eye point
CLEAN = ("CPT_Floor", "CPT_BulkheadRear", "CPT_SeatPedestal",
         "CPT_ArmrestL", "CPT_ArmrestR", "CPT_SillL", "CPT_SillR",
         "CPT_SeatBrace", "CPT_HeadrestRail",
         "CPT_CanopyRailR0", "CPT_CanopyRailR1", "CPT_CanopyRailR2",
         "CPT_CanopyRailR3", "CPT_CanopyRailR4",
         "CPT_CanopyRailL0", "CPT_CanopyRailL1", "CPT_CanopyRailL2",
         "CPT_CanopyRailL3", "CPT_CanopyRailL4")

SECTION = ("CPT_WallL", "CPT_SillL", "CPT_ArmrestL")

# 1) what the player actually sees -- wireframe, no head, no canopy glass
set_vis(wire=True, pilot_wire=True, head=False, canopy=True, glass=False,
        hide=CLEAN)
shot("01_fp_wire.png", cam_fp, unity_view=True)

# 2) looking down at the controls from the eye point
shot("02_fp_controls_wire.png", cam_fp_down, unity_view=True)

# 3) side section (ortho): near wall + canopy off, pilot fit readable
set_vis(wire=True, pilot_wire=True, head=True, canopy=False, glass=False,
        hide=SECTION)
shot("03_side_section_wire.png", cam_side)

# 4) same section, solid, to check actual intersections
set_vis(wire=False, pilot_wire=False, head=True, canopy=False, glass=False,
        hide=SECTION)
shot("04_side_section_solid.png", cam_side)

# 5) three-quarter section
set_vis(wire=True, pilot_wire=True, head=True, canopy=False, glass=False,
        hide=SECTION)
shot("05_3q_section_wire.png", cam_3q)

# 6) solid assembly with the canopy on
set_vis(wire=False, pilot_wire=False, head=True, canopy=True, glass=True)
shot("06_solid_canopy.png", cam_ext)

# 7/8) hand checks against the two grips -- solid so contact is unambiguous
set_vis(wire=False, pilot_wire=False, head=False, canopy=False, glass=False,
        only=("CPT_Stick", "CPT_Throttle", "CPT_StickBoot",
              "CPT_ThrottleBoot"))
shot("07_hand_stick.png", cam_hand_r)
shot("08_hand_throttle.png", cam_hand_l)

# 9) plan view of the control layout
set_vis(wire=True, pilot_wire=True, head=True, canopy=False, glass=False,
        hide=SECTION)
shot("09_plan_wire.png", cam_top)


# 10/11) control rig, rest then deflected -- proves the pivots work:
#        stick pulled back and rolled, grip twisted, throttle pushed forward
def pose_controls(stick=(-16.0, 0.0, 10.0), twist=16.0, thr=22.0):
    pb = arm_ctl.pose.bones
    for name, rot in (("Stick", stick),
                      ("Stick_Grip", (0.0, twist, 0.0)),
                      ("Throttle", (thr, 0.0, 0.0))):
        pb[name].rotation_mode = 'XYZ'
        pb[name].rotation_euler = tuple(math.radians(v) for v in rot)
    bpy.context.view_layer.update()


set_vis(wire=True, pilot_wire=False, pilot=False, head=True, canopy=False,
        glass=False,
        only=("CPT_Stick", "CPT_Throttle", "CPT_StickBoot",
              "CPT_ThrottleBoot", "CPT_ThrottleQuadrant",
              "CPT_StickPedestal", "CPT_ConsoleL"))
shot("10_controls_rest.png", cam_controls)
pose_controls()
shot("11_controls_deflected.png", cam_controls)
pose_controls((0.0, 0.0, 0.0), 0.0, 0.0)

# restore + strip proxies before export
set_vis(wire=False, pilot_wire=False, head=True, canopy=True, glass=True)
for p in list(WIRE.values()) + list(PILOT_WIRE.values()):
    bpy.data.objects.remove(p, do_unlink=True)
WIRE.clear()
PILOT_WIRE.clear()
scene.camera = cam_fp


# ---------------------------------------------------------------------------
# POSE-TARGET ANIMATIONS
#
#   One clip per target, each a two-key pair: frame 1 = rest, frame 2 = the
#   extreme.  No in-between is authored, so a Unity layer weight of 0..1 (or
#   two clips combined) reproduces any point of the travel, and pitch + roll
#   on the same Stick bone compose into the diagonal for free.
#
#   Hardware lives on CPT_Controls and the crew on PLT_Rig, so the clips are
#   separate objects with separate actions -- the runtime can drive the
#   controls from input and the body from seat loads independently.
#
#   The character clips also carry their target's arm pose.  It is solved here
#   at build time and baked as ordinary keys, so no IK rig is needed and the
#   hands keep their purchase on the grips through the whole travel.
# ---------------------------------------------------------------------------
scene.frame_start = 1
scene.frame_end = 2

# Blender 5 writes new keys with the user preference; force linear so a clip is
# exactly its two poses and nothing eases between them.
bpy.context.preferences.edit.keyframe_new_interpolation_type = 'LINEAR'

ANIM_REPORT = []


def set_linear(act):
    """Force LINEAR on every key.  Blender 5 moved fcurves into action slots,
    so walk whatever this build exposes instead of assuming act.fcurves."""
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
    for fc in curves:
        for kp in fc.keyframe_points:
            kp.interpolation = 'LINEAR'
    return len(curves)


def _rest_basis(pb):
    """Bone rest orientation in armature space."""
    return pb.bone.matrix_local.to_3x3()


def clear_pose(obj):
    for pb in obj.pose.bones:
        pb.rotation_mode = 'QUATERNION'
        pb.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
        pb.location = (0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)
    bpy.context.view_layer.update()


def apply_spec(obj, spec):
    """spec: {bone: {"rot": (axis, degrees), "loc": (x, y, z) metres}}

    Rotations are given about armature axes and converted into the bone's own
    rest space, so the numbers stay readable on bones that are neither
    vertical nor axis aligned (the throttle lever).
    """
    clear_pose(obj)
    for bone, s in spec.items():
        pb = obj.pose.bones[bone]
        B = _rest_basis(pb)
        if "rot" in s:
            axis, deg = s["rot"]
            R = Matrix.Rotation(math.radians(deg), 3, axis)
            pb.rotation_quaternion = (B.inverted() @ R @ B).to_quaternion()
        if "loc" in s:
            pb.location = B.inverted() @ Vector(s["loc"])
    bpy.context.view_layer.update()


def rot(axis, deg):
    return {"rot": (axis, deg)}


# --- arm follow: solved once and baked --------------------------------------
STICK_PIVOT = Vector((STICK.x, STICK.y, STICK_BASE_Z))
ARMS = ("UpperArm", "LowerArm", "Hand")


def aim_bone(pb, direction):
    """Point a bone's +Y along `direction`, shortest arc (armature space)."""
    parent = pb.parent
    chain = (parent.matrix.to_3x3()
             @ parent.bone.matrix_local.to_3x3().inverted()
             @ pb.bone.matrix_local.to_3x3())
    local = chain.inverted() @ direction.normalized()
    pb.rotation_mode = 'QUATERNION'
    pb.rotation_quaternion = Vector((0.0, 1.0, 0.0)).rotation_difference(
        local.normalized())
    bpy.context.view_layer.update()


def solve_hand(side, pivot, R):
    """Bake one arm onto its grip as the control rotates about `pivot`.

    Two-bone solve in armature space, then the joint rotations are written
    straight onto the FK bones -- the result is ordinary keys, so the runtime
    needs no IK and the hand keeps its purchase through the whole travel.
    """
    bones = rig.data.bones
    hand = bones["Hand." + side]
    rest_wrist = hand.head_local.copy()
    rest_palm = hand.tail_local.copy()
    wrist = pivot + R @ (rest_wrist - pivot)
    palm = pivot + R @ (rest_palm - pivot)

    up_pb = rig.pose.bones["UpperArm." + side]
    lo_pb = rig.pose.bones["LowerArm." + side]
    hand_pb = rig.pose.bones["Hand." + side]

    rest_sh = bones["UpperArm." + side].head_local.copy()
    rest_elbow = bones["LowerArm." + side].head_local.copy()
    L1 = (rest_elbow - rest_sh).length
    L2 = (rest_wrist - rest_elbow).length
    sh = up_pb.head.copy()

    D = wrist - sh
    dist = min(max(D.length, 0.05), L1 + L2 - 0.003)
    dirv = D.normalized()
    a = (L1 * L1 - L2 * L2 + dist * dist) / (2.0 * dist)
    h = math.sqrt(max(0.0, L1 * L1 - a * a))
    pole = rest_elbow - sh
    pole = pole - dirv * pole.dot(dirv)
    if pole.length < 1e-6:
        pole = Vector((0.0, 0.0, -1.0))
    pole.normalize()
    elbow = sh + dirv * a + pole * h

    aim_bone(up_pb, elbow - sh)
    aim_bone(lo_pb, wrist - elbow)
    aim_bone(hand_pb, palm - wrist)


def apply_follow(follow):
    for side, (pivot, R) in follow.items():
        solve_hand(side, pivot, R)


def make_clip(obj, name, spec, probe=None, follow=None):
    """Two-key action (rest -> extreme), pushed to its own NLA track."""
    ad = obj.animation_data or obj.animation_data_create()
    ad.action = None
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    ad.action = act

    keyed = list(spec)
    if follow:
        keyed = keyed + [b + "." + s for b in ARMS for s in ("R", "L")]

    apply_spec(obj, {})
    rest_ref = None
    if probe:
        rest_ref = (obj.matrix_world @ obj.pose.bones[probe].tail).copy()
    for bone in keyed:
        pb = obj.pose.bones[bone]
        pb.keyframe_insert("rotation_quaternion", frame=1, group=bone)
        if "loc" in spec.get(bone, {}):
            pb.keyframe_insert("location", frame=1, group=bone)

    apply_spec(obj, spec)
    if follow:
        apply_follow(follow)
    moved = None
    if probe:
        moved = (obj.matrix_world @ obj.pose.bones[probe].tail).copy() - rest_ref
    for bone in keyed:
        pb = obj.pose.bones[bone]
        pb.keyframe_insert("rotation_quaternion", frame=2, group=bone)
        if "loc" in spec.get(bone, {}):
            pb.keyframe_insert("location", frame=2, group=bone)

    set_linear(act)

    ad.action = None
    track = ad.nla_tracks.new()
    track.name = name
    try:
        strip = track.strips.new(name, 1, act)
    except TypeError:
        strip = track.strips.new(name, 1.0, act)
    strip.name = name
    clear_pose(obj)
    ANIM_REPORT.append((obj.name, name, len(keyed), moved))
    return act


# --- the six targets --------------------------------------------------------
STICK_PITCH = 18.0      # deg about X: + = stick pushed forward (nose down)
STICK_ROLL = 14.0      # deg about Y: + = stick tipped to starboard
THROTTLE_IDLE = -10.0      # deg about X: lever pulled back
THROTTLE_MAX = 24.0      # deg about X: lever pushed forward

CTL_TARGET = {
    "NoseDown":      ("Stick", "X", STICK_PITCH),
    "NoseUp":        ("Stick", "X", -STICK_PITCH),
    "RollPort":      ("Stick", "Y", -STICK_ROLL),
    "RollStarboard": ("Stick", "Y", STICK_ROLL),
    "Idle":          ("Throttle", "X", THROTTLE_IDLE),
    "Max":           ("Throttle", "X", THROTTLE_MAX),
}
# torso load per target: (axis, degrees);  head: (rot share, world offset)
#   Deliberately tiny -- the whole chain adds up at the helmet, and the head is
#   where the camera sits.  ~1 deg of spine gives ~20 mm of head travel, which
#   reads as the seat shifting under the player, not a lean out of it.
BODY_LOAD = {
    "NoseDown":      (("X", 1.0), (0.0, -0.004, 0.0)),
    "NoseUp":        (("X", -1.0), (0.0, 0.004, 0.0)),
    "RollPort":      (("Y", -0.9), (-0.004, 0.0, 0.0)),
    "RollStarboard": (("Y", 0.9), (0.004, 0.0, 0.0)),
    "Idle":          (("X", 0.9), (0.0, -0.004, 0.0)),
    "Max":           (("X", -0.9), (0.0, 0.004, 0.0)),
}
TARGET_SPECS = {t: {c: rot(a, d)} for t, (c, a, d) in CTL_TARGET.items()}


def body_spec(target):
    (axis, deg), head_loc = BODY_LOAD[target]
    return {
        "Spine": {"rot": (axis, deg)},
        "Chest": {"rot": (axis, deg * 0.55)},
        "Neck": {"rot": (axis, deg * 0.35)},
        "Head": {"rot": (axis, deg * 0.35), "loc": head_loc},
    }


def follow_for(target):
    ctl, axis, deg = CTL_TARGET[target]
    I = Matrix.Rotation(0.0, 3, 'X')
    R = Matrix.Rotation(math.radians(deg), 3, axis)
    return {"R": (STICK_PIVOT, R if ctl == "Stick" else I),
            "L": (T_PIVOT, R if ctl == "Throttle" else I)}


def pose_target(target):
    apply_spec(arm_ctl, TARGET_SPECS[target])
    apply_spec(rig, body_spec(target))
    apply_follow(follow_for(target))


# hardware: one bone per clip, nothing else moves
for _t, _s in TARGET_SPECS.items():
    _ctl = CTL_TARGET[_t][0]
    make_clip(arm_ctl, "CPT_%s_%s" % (_ctl, _t), _s, probe=_ctl)

# crew: seat load, plus the arms baked onto the same two grips
for _t in CTL_TARGET:
    make_clip(rig, "PLT_Body_" + _t, body_spec(_t), probe="Head",
              follow=follow_for(_t))

arm_ctl["animation"] = (
    "6 clips x 2 keys: frame 1 rest, frame 2 extreme. Stick NoseDown/NoseUp "
    "(+/-18 deg about X), RollPort/RollStarboard (+/-14 deg about Y), "
    "Throttle Idle/Max (-10/+24 deg about X). Blend a 0..1 weight per clip.")
rig["animation"] = (
    "6 clips x 2 keys matching the control targets (PLT_Body_*): spine/chest/"
    "neck lean plus a small head offset, and the arms baked onto the grips. "
    "Separate from CPT_* so the body can be blended independently.")

# 12) corner case at full travel -- both hands must still sit on the grips
for _ad in (arm_ctl.animation_data, rig.animation_data):
    for _tr in _ad.nla_tracks:
        _tr.mute = True
set_vis(wire=False, pilot_wire=False, head=False, canopy=False, glass=False,
        only=("CPT_Stick", "CPT_Throttle", "CPT_StickBoot",
              "CPT_ThrottleBoot", "CPT_ThrottleQuadrant",
              "CPT_StickPedestal", "CPT_ConsoleL"))
pose_target("NoseUp")
apply_spec(arm_ctl, {"Stick": rot("X", -STICK_PITCH),
                     "Throttle": rot("X", THROTTLE_MAX)})
apply_follow({"R": (STICK_PIVOT,
                    Matrix.Rotation(math.radians(-STICK_PITCH), 3, 'X')),
              "L": (T_PIVOT,
                    Matrix.Rotation(math.radians(THROTTLE_MAX), 3, 'X'))})
shot("12_travel_corner.png", cam_controls)
clear_pose(arm_ctl)
clear_pose(rig)
for _ad in (arm_ctl.animation_data, rig.animation_data):
    for _tr in _ad.nla_tracks:
        _tr.mute = False
scene.frame_set(1)
set_vis(wire=False, pilot_wire=False, head=True, canopy=True, glass=True)


# ---------------------------------------------------------------------------
# exports
# ---------------------------------------------------------------------------
def export_glb(path, objs):
    for ob in bpy.context.selected_objects:
        ob.select_set(False)
    for ob in objs:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    available = set(bpy.ops.export_scene.gltf.get_rna_type().properties.keys())
    desired = dict(filepath=path.replace("\\", "/"),
                   export_format='GLB',
                   use_selection=True,
                   export_apply=False,
                   export_skins=True,
                   export_animations=True,
                   export_animation_mode='NLA_TRACKS',
                   export_nla_strips=True,
                   export_optimize_animation_size=False,
                   export_optimize_animation_keep_anim_armature=True,
                   export_anim_slide_to_zero=True,
                   export_frame_range=False)
    kwargs = {k: v for k, v in desired.items() if k in available}
    try:
        bpy.ops.export_scene.gltf(**kwargs)
    except TypeError:
        bpy.ops.export_scene.gltf(filepath=path.replace("\\", "/"),
                                  export_format='GLB',
                                  use_selection=True)


cockpit_objs = [o for o in PARTS]
exported = []
try:
    export_glb(GLB_OUT, cockpit_objs)
    exported.append(GLB_OUT)
except Exception as exc:
    exported.append("COCKPIT GLB FAILED: %s" % exc)

combo = cockpit_objs + [rig, bpy.data.objects.get("PLT_Body"),
                        bpy.data.objects.get("PLT_Head")]
combo = [o for o in combo if o is not None]
try:
    export_glb(GLB_COMBO, combo)
    exported.append(GLB_COMBO)
except Exception as exc:
    exported.append("COMBO GLB FAILED: %s" % exc)

try:
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT.replace("\\", "/"),
                                copy=True)
    saved = BLEND_OUT.replace("\\", "/")
except Exception as exc:
    saved = "SAVE FAILED: %s" % exc


# ---------------------------------------------------------------------------
# fit report
# ---------------------------------------------------------------------------
def canopy_top_at_y(y):
    top = canopy_top_at(y)
    return top


seat_gap = HIP.z - SEAT_TOP
head_gap = canopy_top_at_y(HEAD_C.y) - HEAD_TOP.z
stick_gap = (PALM_R - STICK).length
throttle_gap = (PALM_L - THROT).length
elbow_clear = X_SILL - max(abs(ELBOW_R.x), abs(ELBOW_L.x))

print("=" * 66)
print("CPT cockpit build complete (conformed to PLT_ pilot)")
print("engine        :", scene.render.engine)
print("objects       :", len([o for o in PARTS if o.type == 'MESH']))
print("triangles     :", tri_total)
print("hip z         : %.3f" % HIP.z)
print("seat top z    : %.3f   (gap under the hips %.3f)" % (SEAT_TOP, seat_gap))
print("head clearance: %.3f m to the canopy glass" % head_gap)
print("right palm    : %.3f m from the stick axis" % stick_gap)
print("left palm     : %.3f m from the throttle axis" % throttle_gap)
print("elbow to wall : %.3f m" % elbow_clear)
print("floor z       : %.3f" % FLOOR_Z)
print("renders       :", len(renders))
print("animations    :", len(ANIM_REPORT), "clips (2 keys each)")
for _obj, _clip, _bones, _moved in ANIM_REPORT:
    if _moved is None:
        print("   %-26s %-12s %d bone(s)" % (_clip, _obj, _bones))
    else:
        print("   %-26s %-12s %d bone(s)  tip moves %.3f m"
              % (_clip, _obj, _bones, _moved.length))
for e in exported:
    print("export        :", e)
print("blend copy    :", saved)
print("=" * 66)
