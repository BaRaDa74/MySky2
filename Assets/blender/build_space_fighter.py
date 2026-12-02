"""
Retro low-poly space fighter for MySky2.  v2
Target: wireframe rendering, modern-fighter proportions, full cockpit
(instrument panel + MFD displays, HUD, joystick, throttle), extremely low poly.

Axes: nose = -Y, up = +Z, starboard = +X
        -Y forward maps to Unity +Z forward on glTF import.

Run inside the live Blender session via the BlenderMCP addon socket.
Everything is rebuilt from scratch each run; objects are prefixed "RSF_".
"""

import bpy
import bmesh
import math
import os
from mathutils import Vector, Euler

PROJ = "E:/Projects/MySky2/Assets/blender"
RENDERS = os.path.join(PROJ, "renders")
BLEND_OUT = os.path.join(PROJ, "space_fighter.blend")
os.makedirs(RENDERS, exist_ok=True)

SHIP_PREFIX = "RSF_"


# ----------------------------------------------------------------------------
# cleanup (idempotent rebuild)
# ----------------------------------------------------------------------------
def cleanup():
    for ob in list(bpy.data.objects):
        if ob.name.startswith(SHIP_PREFIX):
            bpy.data.objects.remove(ob, do_unlink=True)
    for c in list(bpy.data.collections):
        if c.name.startswith(SHIP_PREFIX):
            bpy.data.collections.remove(c)


cleanup()
scene = bpy.context.scene
scene_col = scene.collection

COLL_SHIP = bpy.data.collections.new(SHIP_PREFIX + "Ship")
scene_col.children.link(COLL_SHIP)
COLL_HULL = bpy.data.collections.new(SHIP_PREFIX + "Hull")
COLL_COCKPIT = bpy.data.collections.new(SHIP_PREFIX + "Cockpit")
COLL_DETAIL = bpy.data.collections.new(SHIP_PREFIX + "Details")
COLL_AUX = bpy.data.collections.new(SHIP_PREFIX + "Render")
for c in (COLL_HULL, COLL_COCKPIT, COLL_DETAIL, COLL_AUX):
    COLL_SHIP.children.link(c)


# ----------------------------------------------------------------------------
# materials
# ----------------------------------------------------------------------------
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


MAT_HULL    = make_mat("RSF_HullGunmetal", (0.050, 0.058, 0.072), 0.88, 0.38)
MAT_PANEL   = make_mat("RSF_PanelPlate",   (0.090, 0.098, 0.112), 0.78, 0.50)
MAT_TRIM    = make_mat("RSF_DarkTrim",     (0.014, 0.016, 0.020), 0.60, 0.62)
MAT_ACCENT  = make_mat("RSF_AccentAmber",  (0.72, 0.34, 0.045), 0.55, 0.38,
                       emit=(1.0, 0.42, 0.05), emit_strength=1.2)
MAT_SCREEN  = make_mat("RSF_ScreenCyan",   (0.02, 0.10, 0.14), 0.0, 0.30,
                       emit=(0.10, 0.82, 1.0), emit_strength=2.4)
MAT_SCREEN2 = make_mat("RSF_ScreenAmber",  (0.14, 0.07, 0.01), 0.0, 0.30,
                       emit=(1.0, 0.60, 0.10), emit_strength=2.2)
MAT_HUD     = make_mat("RSF_HudGlass",     (0.02, 0.09, 0.05), 0.0, 0.15,
                       emit=(0.20, 1.0, 0.45), emit_strength=1.2, alpha=0.42)
MAT_GLASS   = make_mat("RSF_CanopyGlass",  (0.10, 0.17, 0.26), 0.10, 0.05,
                       alpha=0.16)
MAT_EXHAUST = make_mat("RSF_Exhaust",      (0.10, 0.02, 0.0), 0.0, 0.4,
                       emit=(1.0, 0.30, 0.04), emit_strength=6.0)
MAT_WIRE    = make_mat("RSF_WireVector",   (0.02, 0.10, 0.05), 0.0, 0.6,
                       emit=(0.16, 1.0, 0.42), emit_strength=1.7)


# ----------------------------------------------------------------------------
# mesh helpers
# ----------------------------------------------------------------------------
def build_obj(name, verts, faces, coll, mat=None, solid=False):
    bm = bmesh.new()
    bverts = [bm.verts.new(v) for v in verts]
    bm.verts.index_update()
    for f in faces:
        try:
            bm.faces.new([bverts[i] for i in f])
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
    coll.objects.link(ob)
    if mat is not None:
        me.materials.append(mat)
    for p in me.polygons:
        p.use_smooth = False
    if solid:
        ob["rsf_solid"] = True   # kept out of the wireframe proxy pass
    return ob


def make_box(name, center, size, coll, mat, rot=(0.0, 0.0, 0.0), solid=False):
    cx, cy, cz = center
    hx, hy, hz = size[0] * 0.5, size[1] * 0.5, size[2] * 0.5
    unit = [(-hx, -hy, -hz), (hx, -hy, -hz), (hx, hy, -hz), (-hx, hy, -hz),
            (-hx, -hy, hz), (hx, -hy, hz), (hx, hy, hz), (-hx, hy, hz)]
    faces = [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1),
             (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)]
    e = Euler(rot, 'XYZ')
    verts = []
    for v in unit:
        w = Vector(v)
        w.rotate(e)
        verts.append((cx + w.x, cy + w.y, cz + w.z))
    return build_obj(name, verts, faces, coll, mat, solid=solid)


def make_zcyl(name, center, r0, r1, height, sides, coll, mat):
    cx, cy, cz = center
    verts = []
    for i in range(sides):
        a = 2.0 * math.pi * i / sides
        verts.append((cx + r0 * math.cos(a), cy + r0 * math.sin(a), cz))
    for i in range(sides):
        a = 2.0 * math.pi * i / sides
        verts.append((cx + r1 * math.cos(a), cy + r1 * math.sin(a), cz + height))
    faces = []
    for i in range(sides):
        j = (i + 1) % sides
        faces.append((i, j, sides + j, sides + i))
    faces.append(tuple(range(sides)))
    faces.append(tuple(range(sides, 2 * sides))[::-1])
    return build_obj(name, verts, faces, coll, mat)


def make_tube_y(name, y0, y1, r0, r1, cx, cz, sides, coll, mat, phase=0.0):
    verts = []
    for i in range(sides):
        a = phase + 2.0 * math.pi * i / sides
        verts.append((cx + r0 * math.cos(a), y0, cz + r0 * math.sin(a)))
    for i in range(sides):
        a = phase + 2.0 * math.pi * i / sides
        verts.append((cx + r1 * math.cos(a), y1, cz + r1 * math.sin(a)))
    faces = []
    for i in range(sides):
        j = (i + 1) % sides
        faces.append((i, j, sides + j, sides + i))
    faces.append(tuple(range(sides)))
    faces.append(tuple(range(sides, 2 * sides))[::-1])
    return build_obj(name, verts, faces, coll, mat)


def quad(name, p0, p1, p2, p3, coll, mat, solid=False):
    return build_obj(name, [p0, p1, p2, p3], [(0, 1, 2, 3)], coll, mat,
                     solid=solid)


# ----------------------------------------------------------------------------
# HULL -- fuselage
#    A 6-sided loft. y, half-width, half-height, z-centre
# ----------------------------------------------------------------------------
FUSELAGE = [
    (-6.10, 0.07, 0.07, 0.00),
    (-5.30, 0.28, 0.24, 0.00),
    (-4.10, 0.46, 0.38, 0.02),
    (-2.90, 0.56, 0.48, 0.05),
    (-0.60, 0.60, 0.52, 0.05),
    (1.60, 0.66, 0.50, 0.00),
    (3.60, 0.56, 0.42, -0.02),
    (5.10, 0.36, 0.30, -0.02),
]


def hex_ring(y, w, h, zc):
    prof = [(0.0, 1.0), (1.0, 0.38), (0.86, -0.55), (0.0, -1.0),
            (-0.86, -0.55), (-1.0, 0.38)]
    return [(px * w, y, zc + pz * h) for (px, pz) in prof]


def build_fuselage():
    verts, rings = [], []
    for (y, w, h, zc) in FUSELAGE:
        rings.append(len(verts))
        verts += hex_ring(y, w, h, zc)
    faces = []
    for i in range(len(rings) - 1):
        a, b = rings[i], rings[i + 1]
        for k in range(6):
            kn = (k + 1) % 6
            faces.append((a + k, a + kn, b + kn, b + k))
    tip = len(verts)
    verts.append((0.0, -6.55, 0.0))
    for k in range(6):
        faces.append((tip, rings[0] + (k + 1) % 6, rings[0] + k))
    tail = len(verts)
    verts.append((0.0, 5.35, -0.02))
    last = rings[-1]
    for k in range(6):
        faces.append((tail, last + k, last + (k + 1) % 6))
    return build_obj("RSF_Fuselage", verts, faces, COLL_HULL, MAT_HULL)


build_fuselage()

# dorsal avionics hump behind the canopy
make_box("RSF_Spine", (0.0, 1.20, 0.50), (0.40, 2.10, 0.14), COLL_HULL,
         MAT_PANEL)


# ----------------------------------------------------------------------------
# HULL -- wings
# ----------------------------------------------------------------------------
def wing_plate(stations, side):
    verts, faces = [], []
    for (x, yle, yte, z, t) in stations:
        X = x * side
        verts += [(X, yle, z + t * 0.5), (X, yte, z + t * 0.5),
                  (X, yle, z - t * 0.5), (X, yte, z - t * 0.5)]
    n = len(stations)
    for i in range(n - 1):
        a, b = i * 4, (i + 1) * 4
        faces += [(a + 0, b + 0, b + 1, a + 1),
                  (a + 2, a + 3, b + 3, b + 2),
                  (a + 0, a + 2, b + 2, b + 0),
                  (a + 1, b + 1, b + 3, a + 3)]
    faces.append((0, 1, 3, 2))
    last = (n - 1) * 4
    faces.append((last + 0, last + 2, last + 3, last + 1))
    return verts, faces


WING = [
    # x,    y_leading, y_trailing, z,     thickness
    (0.52, -2.55, 2.35, -0.02, 0.26),
    (1.90, -1.30, 2.50, -0.07, 0.18),
    (3.15, -0.05, 2.42, -0.14, 0.12),
    (4.10, 0.85, 2.18, -0.19, 0.07),
    (4.55, 1.30, 2.08, -0.22, 0.03),
]

for side, sname in ((1, "R"), (-1, "L")):
    v, f = wing_plate(WING, side)
    build_obj("RSF_Wing_%s" % sname, v, f, COLL_HULL, MAT_HULL)
    make_box("RSF_WingTip_%s" % sname, (4.32 * side, 1.45, -0.21),
             (0.07, 0.42, 0.045), COLL_DETAIL, MAT_ACCENT)
    # LERX strake
    sv, sf = wing_plate([(0.48, -3.45, -2.40, 0.0, 0.09),
                         (0.70, -2.50, -1.30, -0.02, 0.13)], side)
    build_obj("RSF_Strake_%s" % sname, sv, sf, COLL_HULL, MAT_PANEL)


# ----------------------------------------------------------------------------
# HULL -- engine nacelles + exhaust
# ----------------------------------------------------------------------------
for side, sname in ((1, "R"), (-1, "L")):
    cx = 1.02 * side
    make_tube_y("RSF_Nacelle_%s" % sname, 1.45, 4.85, 0.52, 0.42, cx, -0.06,
                8, COLL_HULL, MAT_HULL)
    make_tube_y("RSF_Intake_%s" % sname, 1.33, 1.60, 0.56, 0.53, cx, -0.06,
                8, COLL_DETAIL, MAT_TRIM)
    make_tube_y("RSF_IntakeCone_%s" % sname, 1.55, 2.15, 0.28, 0.09, cx, -0.06,
                6, COLL_DETAIL, MAT_TRIM)
    make_tube_y("RSF_Exhaust_%s" % sname, 4.85, 5.10, 0.42, 0.38, cx, -0.06,
                8, COLL_DETAIL, MAT_TRIM)
    make_tube_y("RSF_ExhaustGlow_%s" % sname, 5.08, 5.12, 0.34, 0.34, cx,
                -0.06, 8, COLL_DETAIL, MAT_EXHAUST, phase=math.pi / 8.0)


# ----------------------------------------------------------------------------
# HULL -- twin canted vertical stabilisers
# ----------------------------------------------------------------------------
def fin_plate(outline, side, cant=0.20, x_base=0.80, thick=0.12):
    verts, faces = [], []
    for (y, z) in outline:
        x = (x_base + cant * (z - 0.28)) * side
        verts += [(x, y, z), (x + thick * side, y, z)]
    m = len(outline)
    for i in range(m):
        a, b = 2 * i, 2 * ((i + 1) % m)
        faces.append((a, b, b + 1, a + 1))
    faces.append(tuple(range(0, 2 * m, 2)))
    faces.append(tuple(range(1, 2 * m, 2)))
    return verts, faces


FIN = [(1.95, 0.28), (4.45, 0.24), (4.10, 1.98), (3.00, 2.04)]
for side, sname in ((1, "R"), (-1, "L")):
    v, f = fin_plate(FIN, side)
    build_obj("RSF_Fin_%s" % sname, v, f, COLL_HULL, MAT_HULL)
    make_box("RSF_FinCap_%s" % sname, (1.21 * side, 3.55, 2.06),
             (0.05, 0.80, 0.04), COLL_DETAIL, MAT_ACCENT)


# ----------------------------------------------------------------------------
# HULL -- canopy
#    base z follows the hull top line so the glass sits on the skin
# ----------------------------------------------------------------------------
CANOPY = [
    # y,     half-width, base z, top z
    (-3.55, 0.14, 0.455, 0.520),
    (-3.10, 0.33, 0.508, 0.720),
    (-2.45, 0.44, 0.538, 0.940),
    (-1.75, 0.44, 0.550, 0.980),
    (-1.05, 0.36, 0.562, 0.880),
    (-0.65, 0.17, 0.569, 0.660),
]


def build_canopy():
    verts, rings = [], []
    for (y, w, zb, zt) in CANOPY:
        rings.append(len(verts))
        verts += [(-w, y, zb), (0.0, y, zt), (w, y, zb)]
    faces = []
    for i in range(len(rings) - 1):
        a, b = rings[i], rings[i + 1]
        aL, aT, aR = a, a + 1, a + 2
        bL, bT, bR = b, b + 1, b + 2
        faces.append((aL, aT, bT, bL))
        faces.append((aT, aR, bR, bT))
        faces.append((aL, bL, bR, aR))
    faces.append((rings[0], rings[0] + 1, rings[0] + 2))
    r = rings[-1]
    faces.append((r, r + 2, r + 1))
    return build_obj("RSF_Canopy", verts, faces, COLL_COCKPIT, MAT_GLASS)


build_canopy()


# ----------------------------------------------------------------------------
# COCKPIT -- tub, panel, MFDs, HUD, seat, stick, throttle
#    everything kept below the canopy inner surface
# ----------------------------------------------------------------------------
TUB_Y0, TUB_Y1 = -3.25, -0.95
TUB_X = 0.50
TUB_Z0, TUB_Z1 = 0.10, 0.52
PANEL_TILT = math.radians(-18.0)

quad("RSF_TubFloor",
     (-TUB_X, TUB_Y0, TUB_Z0), (TUB_X, TUB_Y0, TUB_Z0),
     (TUB_X, TUB_Y1, TUB_Z0), (-TUB_X, TUB_Y1, TUB_Z0),
     COLL_COCKPIT, MAT_PANEL)
quad("RSF_TubWallR",
     (TUB_X, TUB_Y0, TUB_Z0), (TUB_X, TUB_Y1, TUB_Z0),
     (TUB_X, TUB_Y1, TUB_Z1), (TUB_X, TUB_Y0, TUB_Z1),
     COLL_COCKPIT, MAT_PANEL)
quad("RSF_TubWallL",
     (-TUB_X, TUB_Y1, TUB_Z0), (-TUB_X, TUB_Y0, TUB_Z0),
     (-TUB_X, TUB_Y0, TUB_Z1), (-TUB_X, TUB_Y1, TUB_Z1),
     COLL_COCKPIT, MAT_PANEL)
quad("RSF_TubFront",
     (-TUB_X, TUB_Y0, TUB_Z0), (-TUB_X, TUB_Y0, TUB_Z1),
     (TUB_X, TUB_Y0, TUB_Z1), (TUB_X, TUB_Y0, TUB_Z0),
     COLL_COCKPIT, MAT_TRIM)
quad("RSF_TubRear",
     (TUB_X, TUB_Y1, TUB_Z0), (TUB_X, TUB_Y1, TUB_Z1),
     (-TUB_X, TUB_Y1, TUB_Z1), (-TUB_X, TUB_Y1, TUB_Z0),
     COLL_COCKPIT, MAT_TRIM)

# instrument panel + glare shield
make_box("RSF_InstrumentPanel", (0.0, -3.02, 0.32), (0.90, 0.09, 0.36),
         COLL_COCKPIT, MAT_TRIM, rot=(PANEL_TILT, 0.0, 0.0))
make_box("RSF_PanelCoaming", (0.0, -2.94, 0.50), (0.94, 0.20, 0.05),
         COLL_COCKPIT, MAT_PANEL, rot=(PANEL_TILT, 0.0, 0.0))

# multi-function displays -- solid + emissive so they glow in the wire pass
make_box("RSF_MFD_Center", (0.0, -2.985, 0.345), (0.28, 0.02, 0.19),
         COLL_COCKPIT, MAT_SCREEN, rot=(PANEL_TILT, 0.0, 0.0), solid=True)
make_box("RSF_MFD_Left", (-0.27, -2.985, 0.330), (0.19, 0.02, 0.15),
         COLL_COCKPIT, MAT_SCREEN, rot=(PANEL_TILT, 0.0, 0.0), solid=True)
make_box("RSF_MFD_Right", (0.27, -2.985, 0.330), (0.19, 0.02, 0.15),
         COLL_COCKPIT, MAT_SCREEN2, rot=(PANEL_TILT, 0.0, 0.0), solid=True)

# HUD -- combiner glass + rails
make_box("RSF_HUDGlass", (0.0, -2.86, 0.525), (0.22, 0.012, 0.10),
         COLL_COCKPIT, MAT_HUD, rot=(math.radians(-8.0), 0.0, 0.0), solid=True)
make_box("RSF_HUDRailL", (-0.12, -2.86, 0.532), (0.022, 0.05, 0.13),
         COLL_COCKPIT, MAT_TRIM, solid=True)
make_box("RSF_HUDRailR", (0.12, -2.86, 0.532), (0.022, 0.05, 0.13),
         COLL_COCKPIT, MAT_TRIM, solid=True)

# side consoles
for side, sname in ((1, "L"), (-1, "R")):
    make_box("RSF_Console_%s" % sname, (0.38 * side, -2.45, 0.28),
             (0.16, 1.10, 0.12), COLL_COCKPIT, MAT_TRIM)

# ejection seat
make_box("RSF_SeatPan", (0.0, -1.40, 0.28), (0.50, 0.50, 0.09),
         COLL_COCKPIT, MAT_PANEL)
make_box("RSF_SeatBack", (0.0, -1.06, 0.51), (0.50, 0.11, 0.44),
         COLL_COCKPIT, MAT_PANEL, rot=(math.radians(12.0), 0.0, 0.0))
make_box("RSF_Headrest", (0.0, -1.02, 0.76), (0.28, 0.09, 0.12),
         COLL_COCKPIT, MAT_TRIM, rot=(math.radians(12.0), 0.0, 0.0))

# joystick -- centre stick
make_zcyl("RSF_StickBoot", (0.0, -2.56, 0.15), 0.082, 0.058, 0.09, 6,
          COLL_COCKPIT, MAT_TRIM)
make_zcyl("RSF_StickShaft", (0.0, -2.56, 0.22), 0.040, 0.038, 0.19, 6,
          COLL_COCKPIT, MAT_PANEL)
make_box("RSF_StickGrip", (0.0, -2.58, 0.475), (0.100, 0.100, 0.15),
         COLL_COCKPIT, MAT_TRIM, rot=(math.radians(-10.0), 0.0, 0.0))
make_box("RSF_StickHat", (0.0, -2.60, 0.560), (0.055, 0.055, 0.032),
         COLL_COCKPIT, MAT_ACCENT)

# throttle -- left side rail + angled grip
make_box("RSF_ThrottleRail", (0.35, -2.52, 0.36), (0.08, 0.62, 0.05),
         COLL_COCKPIT, MAT_TRIM)
make_zcyl("RSF_ThrottlePost", (0.35, -2.44, 0.38), 0.026, 0.024, 0.12, 6,
          COLL_COCKPIT, MAT_PANEL)
make_box("RSF_ThrottleGrip", (0.35, -2.36, 0.550), (0.130, 0.200, 0.110),
         COLL_COCKPIT, MAT_TRIM, rot=(math.radians(-28.0), 0.0, 0.0))
make_box("RSF_ThrottleKnob", (0.35, -2.28, 0.625), (0.080, 0.080, 0.050),
         COLL_COCKPIT, MAT_ACCENT)

# rudder pedals
for side, sname in ((1, "L"), (-1, "R")):
    make_box("RSF_Pedal_%s" % sname, (0.17 * side, -2.86, 0.17),
             (0.11, 0.20, 0.05), COLL_COCKPIT, MAT_TRIM,
             rot=(math.radians(20.0), 0.0, 0.0))


# ----------------------------------------------------------------------------
# DETAILS
# ----------------------------------------------------------------------------
make_tube_y("RSF_Pitot", -6.62, -6.20, 0.017, 0.028, 0.0, 0.0, 4,
            COLL_DETAIL, MAT_TRIM)
for side, sname in ((1, "R"), (-1, "L")):
    make_box("RSF_Pylon_%s" % sname, (2.10 * side, 0.60, -0.30),
             (0.15, 1.05, 0.20), COLL_DETAIL, MAT_PANEL)
    make_box("RSF_Sensor_%s" % sname, (0.58 * side, -4.05, -0.08),
             (0.09, 0.32, 0.11), COLL_DETAIL, MAT_TRIM)
make_box("RSF_ChinSensor", (0.0, -4.25, -0.32), (0.28, 0.48, 0.14),
         COLL_DETAIL, MAT_TRIM)


# ----------------------------------------------------------------------------
# root empty + parenting
# ----------------------------------------------------------------------------
root = bpy.data.objects.new("RSF_Root", None)
root.empty_display_type = 'PLAIN_AXES'
root.empty_display_size = 1.2
COLL_SHIP.objects.link(root)

ship_objs = [o for c in (COLL_HULL, COLL_COCKPIT, COLL_DETAIL)
             for o in c.objects]
for o in ship_objs:
    o.parent = root
    o.matrix_parent_inverse = root.matrix_world.inverted()


# ----------------------------------------------------------------------------
# hide the default startup objects (kept, not deleted)
# ----------------------------------------------------------------------------
orig_coll = bpy.data.collections.get("RSF_Original")
if orig_coll is None:
    orig_coll = bpy.data.collections.new("RSF_Original")
    scene_col.children.link(orig_coll)
    for name in ("Cube", "Light", "Camera"):
        ob = bpy.data.objects.get(name)
        if ob is not None and orig_coll not in ob.users_collection:
            for c in list(ob.users_collection):
                c.objects.unlink(ob)
            orig_coll.objects.link(ob)
orig_coll.hide_render = True
for o in orig_coll.objects:
    o.hide_render = True
    o.hide_viewport = True


# ----------------------------------------------------------------------------
# render setup
# ----------------------------------------------------------------------------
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
    scene.eevee.taa_render_samples = 32
except Exception:
    pass
try:
    scene.view_settings.view_transform = 'Standard'
except Exception:
    pass

world = bpy.data.worlds.get("RSF_World") or bpy.data.worlds.new("RSF_World")
world.use_nodes = True
bg = world.node_tree.nodes.get("Background")
if bg is not None:
    bg.inputs[0].default_value = (0.006, 0.008, 0.014, 1.0)
    bg.inputs[1].default_value = 1.0
scene.world = world

scene.render.resolution_x = 1280
scene.render.resolution_y = 720
scene.render.resolution_percentage = 100
scene.render.film_transparent = False


def make_cam(name, loc, target, lens, ortho=None):
    cd = bpy.data.cameras.new(name)
    if ortho is not None:
        cd.type = 'ORTHO'
        cd.ortho_scale = ortho
    else:
        cd.lens = lens
    ob = bpy.data.objects.new(name, cd)
    COLL_AUX.objects.link(ob)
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
    COLL_AUX.objects.link(ob)
    ob.location = loc
    d = Vector(target) - Vector(loc)
    ob.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    return ob


cam_hero = make_cam("RSF_Cam_Hero", (-16.0, -19.0, 7.0), (0.0, -0.2, 0.35), 55)
cam_side = make_cam("RSF_Cam_Side", (-30.0, 0.0, 0.9), (0.0, 0.0, 0.9), 50,
                    ortho=13.6)
cam_top = make_cam("RSF_Cam_Top", (0.0, 0.0, 30.0), (0.0, 0.0, 0.0), 50,
                   ortho=13.6)
cam_cockpit = make_cam("RSF_Cam_Cockpit", (0.0, -2.05, 0.70),
                       (0.0, -6.0, 0.34), 20)
cam_controls = make_cam("RSF_Cam_Controls", (0.0, -2.05, 0.74),
                        (0.0, -2.86, 0.20), 20)

make_light("RSF_KeyLight", (-8.0, -10.0, 9.0), (0, 0, 0.4), 3200, 10.0,
           (1.0, 0.96, 0.90))
make_light("RSF_FillLight", (9.0, -5.0, 3.0), (0, 0, 0.4), 900, 8.0,
           (0.55, 0.72, 1.0))
make_light("RSF_RimLight", (1.0, 11.0, 6.0), (0, 0, 0.6), 2800, 9.0,
           (0.60, 0.85, 1.0))


# ----------------------------------------------------------------------------
# wireframe proxy pass (vector-display look, non-destructive)
# ----------------------------------------------------------------------------
def build_wire_proxies():
    proxies = []
    for coll in (COLL_HULL, COLL_COCKPIT, COLL_DETAIL):
        for ob in list(coll.objects):
            if ob.type != 'MESH' or ob.get("rsf_solid"):
                continue
            p = ob.copy()
            p.data = ob.data.copy()
            p.name = ob.name + "_WIRE"
            p.parent = None
            p.matrix_world = ob.matrix_world.copy()
            p.modifiers.clear()
            m = p.modifiers.new("VectorWire", 'WIREFRAME')
            m.thickness = 0.009
            m.use_replace = True
            if hasattr(m, "use_even_offset"):
                m.use_even_offset = True
            if hasattr(m, "use_boundary"):
                m.use_boundary = True
            p.data.materials.clear()
            p.data.materials.append(MAT_WIRE)
            p.hide_render = True
            COLL_AUX.objects.link(p)
            proxies.append(p)
    return proxies


proxies = build_wire_proxies()
proxy_sources = set(p.name[:-5] for p in proxies)
originals = [o for o in ship_objs if o.name in proxy_sources]

renders = []


def render_to(filename):
    path = os.path.join(RENDERS, filename).replace("\\", "/")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    renders.append(path)
    return path


def show(originals_hidden, proxies_hidden):
    for o in originals:
        o.hide_render = originals_hidden
    for p in proxies:
        p.hide_render = proxies_hidden


# 1) solid hero 3/4
show(False, True)
scene.camera = cam_hero
render_to("01_hero_solid.png")

# 2) wire hero 3/4
show(True, False)
scene.camera = cam_hero
render_to("02_hero_wire.png")

# 3) wire side elevation (ortho)
scene.camera = cam_side
render_to("03_side_wire.png")

# 4) wire planform (ortho, top)
scene.camera = cam_top
render_to("04_top_wire.png")

# 5) cockpit pilot view -- forward, screens/HUD stay solid and emissive
scene.camera = cam_cockpit
render_to("05_cockpit_wire.png")

# 6) cockpit controls -- looking down at stick / throttle / panel base
scene.camera = cam_controls
render_to("06_controls_wire.png")

# 7) cockpit only -- hull, fins and canopy hidden so the control layout is
#    unambiguous (debug / layout reference view)
cockpit_src = set(o.name for o in COLL_COCKPIT.objects)
for p in proxies:
    src = p.name[:-5]
    p.hide_render = (src not in cockpit_src) or src.startswith("RSF_Canopy")
for o in originals:
    o.hide_render = o.name not in cockpit_src
scene.camera = cam_controls
render_to("07_cockpit_only.png")

# restore
for o in originals:
    o.hide_render = False
for p in proxies:
    bpy.data.objects.remove(p, do_unlink=True)
scene.camera = cam_hero


# ----------------------------------------------------------------------------
# report + save a copy
# ----------------------------------------------------------------------------
tri_total = 0
per_obj = []
for o in ship_objs:
    if o.type != 'MESH':
        continue
    me = o.data
    me.calc_loop_triangles()
    n = len(me.loop_triangles)
    tri_total += n
    per_obj.append((o.name, n))
per_obj.sort(key=lambda t: -t[1])

root["forward_axis"] = "-Y (maps to Unity +Z on glTF import)"
root["up_axis"] = "+Z"
root["tri_count"] = tri_total
root["style"] = "low-poly retro space fighter, wireframe target"
root["cockpit"] = "MFD x3, HUD, centre stick, left throttle, ejection seat"
root["note"] = ("Screens/HUD carry custom prop rsf_solid so tooling can keep "
                "them out of a wireframe pass.")

try:
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT.replace("\\", "/"),
                                copy=True)
    saved = BLEND_OUT.replace("\\", "/")
except Exception as exc:
    saved = "SAVE FAILED: %s" % exc

print("=" * 60)
print("RSF build v2 complete")
print("engine      :", scene.render.engine)
print("objects     :", len(ship_objs))
print("triangles   :", tri_total)
print("largest objs:", per_obj[:6])
print("renders     :", renders)
print("blend copy  :", saved)
print("=" * 60)
