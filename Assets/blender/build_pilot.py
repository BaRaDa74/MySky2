"""
Retro low-poly PILOT for MySky2 -- fully rigged, seated, wireframe target.

Faces -Y, up +Z, starboard +X  (same convention as the fighter, so glTF
import into Unity gives forward = +Z with no fix-up).

Local origin = hip pivot, sitting surface about 0.06 below it, so placing the
rig's hip at the seat pan top drops the pilot straight into a cockpit.

Rig:  Root > Hips > Spine > Chest > Neck > Head
      Chest > Shoulder.[LR] > UpperArm > LowerArm > Hand
      Hand  > { Thumb,Index,Middle,Ring,Pinky }{1,2,3}
      Hips  > Thigh > Shin > Foot

Every finger is three bones (thumb three as well), rigid-skinned per segment
with blended weights on the torso -- exactly the right deal for a low-poly
wireframe character, and it survives a round trip through glTF into Unity.

Rebuilt from scratch each run; everything is prefixed PLT_.
"""

import bpy
import bmesh
import math
import os
from mathutils import Vector, Euler

PROJ = "E:/Projects/MySky2/Assets/blender"
RENDERS = os.path.join(PROJ, "renders_pilot")
BLEND_OUT = os.path.join(PROJ, "pilot.blend")
GLB_OUT = os.path.join(PROJ, "pilot.glb")
PREFIX = "PLT_"
os.makedirs(RENDERS, exist_ok=True)

# The pilot sits a little reclined in the ejection seat.  Everything above the
# hip rotates back by this angle; the legs stay planted and the arms are
# re-solved afterwards so the hands land on the flight controls.
RECLINE = math.radians(14.0)
RPIVOT = Vector((0.0, 0.010, 0.0))
_RC, _RS = math.cos(RECLINE), math.sin(RECLINE)


def recl(p):
    """Rotate a point back about the hip pivot (lean-back about +X)."""
    d = Vector(p) - RPIVOT
    return RPIVOT + Vector((d.x,
                            d.y * _RC + d.z * _RS,
                            -d.y * _RS + d.z * _RC))

# ---------------------------------------------------------------------------
# cleanup (idempotent)
# ---------------------------------------------------------------------------
for ob in list(bpy.data.objects):
    if ob.name.startswith(PREFIX):
        bpy.data.objects.remove(ob, do_unlink=True)
for c in list(bpy.data.collections):
    if c.name.startswith(PREFIX):
        bpy.data.collections.remove(c)
for a in list(bpy.data.armatures):
    if a.name.startswith(PREFIX):
        bpy.data.armatures.remove(a)
# orphaned mesh datablocks keep their names alive and would give the next build
# a ".001" suffix, so drop them too
for me in list(bpy.data.meshes):
    if me.name.startswith(PREFIX) and me.users == 0:
        bpy.data.meshes.remove(me)

scene = bpy.context.scene
scene_col = scene.collection

COLL_PILOT = bpy.data.collections.new(PREFIX + "Pilot")
COLL_RENDER = bpy.data.collections.new(PREFIX + "Render")
scene_col.children.link(COLL_PILOT)
scene_col.children.link(COLL_RENDER)

# Park whatever was already in the scene (default cube / light / camera from a
# fresh reset) in a hidden collection instead of deleting it.
COLL_ORIG = bpy.data.collections.new(PREFIX + "Original")
scene_col.children.link(COLL_ORIG)
for ob in list(bpy.data.objects):
    if ob.name.startswith(PREFIX) or ob.type not in {'MESH', 'LIGHT',
                                                     'CAMERA', 'EMPTY'}:
        continue
    for c in list(ob.users_collection):
        c.objects.unlink(ob)
    COLL_ORIG.objects.link(ob)
COLL_ORIG.hide_render = True
COLL_ORIG.hide_viewport = True
for ob in COLL_ORIG.objects:
    ob.hide_render = True
    ob.hide_viewport = True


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


MAT_SUIT = make_mat("PLT_FlightSuit", (0.030, 0.036, 0.048), 0.15, 0.62)
MAT_TRIM = make_mat("PLT_SuitTrim", (0.070, 0.080, 0.100), 0.45, 0.48)
MAT_ACC = make_mat("PLT_SuitAccent", (0.60, 0.26, 0.035), 0.35, 0.45,
                   emit=(1.0, 0.42, 0.05), emit_strength=0.9)
MAT_VISOR = make_mat("PLT_Visor", (0.02, 0.10, 0.14), 0.0, 0.20,
                     emit=(0.10, 0.82, 1.0), emit_strength=2.2)
MAT_WIRE = make_mat("PLT_WireVector", (0.02, 0.10, 0.05), 0.0, 0.6,
                    emit=(0.16, 1.0, 0.42), emit_strength=1.7)

MATS = [MAT_SUIT, MAT_TRIM, MAT_ACC, MAT_VISOR]
M_SUIT, M_TRIM, M_ACC, M_VISOR = 0, 1, 2, 3


# ---------------------------------------------------------------------------
# geometry helpers -- all return (verts, faces)
# ---------------------------------------------------------------------------
U8 = [(0.0, 1.0), (0.71, 0.71), (1.0, 0.0), (0.71, -0.71),
      (0.0, -1.0), (-0.71, -0.71), (-1.0, 0.0), (-0.71, 0.71)]


def loft_z(stations, sides=8):
    """stations: (z, half_width, half_depth, y_centre)."""
    verts, rings = [], []
    for (z, hw, hd, cy) in stations:
        rings.append(len(verts))
        if sides == 8:
            prof = U8
        else:
            prof = [(math.cos(2 * math.pi * i / sides),
                     math.sin(2 * math.pi * i / sides)) for i in range(sides)]
        for (px, py) in prof:
            verts.append((px * hw, cy + py * hd, z))
    faces = []
    for k in range(len(rings) - 1):
        a, b = rings[k], rings[k + 1]
        for i in range(len(prof)):
            j = (i + 1) % len(prof)
            faces.append((a + i, a + j, b + j, b + i))
    faces.append(tuple(range(rings[0], rings[0] + len(prof)))[::-1])
    faces.append(tuple(range(rings[-1], rings[-1] + len(prof))))
    return verts, faces


def tube(p0, p1, r0, r1, sides=6, phase=0.0):
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    if d.length < 1e-8:
        return [], []
    d.normalize()
    up = Vector((0.0, 0.0, 1.0))
    if abs(d.dot(up)) > 0.94:
        up = Vector((0.0, 1.0, 0.0))
    u = d.cross(up).normalized()
    v = d.cross(u).normalized()
    verts = []
    for (p, r) in ((p0, r0), (p1, r1)):
        for i in range(sides):
            a = phase + 2.0 * math.pi * i / sides
            verts.append(tuple(p + u * (r * math.cos(a)) + v * (r * math.sin(a))))
    faces = []
    for i in range(sides):
        j = (i + 1) % sides
        faces.append((i, j, sides + j, sides + i))
    faces.append(tuple(range(sides))[::-1])
    faces.append(tuple(range(sides, 2 * sides)))
    return verts, faces


def oriented_box(p0, p1, hu, hv, u_hint=None):
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    if d.length < 1e-8:
        return [], []
    d.normalize()
    if u_hint is None:
        up = Vector((0.0, 0.0, 1.0))
        if abs(d.dot(up)) > 0.94:
            up = Vector((0.0, 1.0, 0.0))
        u = d.cross(up).normalized()
    else:
        u = Vector(u_hint) - d * Vector(u_hint).dot(d)
        u.normalize()
    v = d.cross(u).normalized()
    verts = []
    for p in (p0, p1):
        for (su, sv) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            verts.append(tuple(p + u * (hu * su) + v * (hv * sv)))
    faces = [(3, 2, 1, 0), (4, 5, 6, 7),
             (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    return verts, faces


def uvsphere(c, r, segs=6, rings=4, scale=(1.0, 1.0, 1.0)):
    c = Vector(c)
    verts, faces = [], []
    for i in range(1, rings):
        phi = math.pi * i / rings
        z = math.cos(phi)
        rad = math.sin(phi)
        for j in range(segs):
            a = 2.0 * math.pi * j / segs
            verts.append((c.x + rad * math.cos(a) * r * scale[0],
                          c.y + rad * math.sin(a) * r * scale[1],
                          c.z + z * r * scale[2]))
    top = len(verts)
    verts.append((c.x, c.y, c.z + r * scale[2]))
    bot = len(verts)
    verts.append((c.x, c.y, c.z - r * scale[2]))
    for i in range(rings - 2):
        for j in range(segs):
            a = i * segs + j
            b = i * segs + (j + 1) % segs
            c2 = (i + 1) * segs + j
            d2 = (i + 1) * segs + (j + 1) % segs
            faces.append((a, b, d2, c2))
    for j in range(segs):
        faces.append((top, j, (j + 1) % segs))
        base = (rings - 2) * segs
        faces.append((bot, base + (j + 1) % segs, base + j))
    return verts, faces


class Acc:
    """Accumulates geometry plus per-vertex bone weights into one mesh."""

    def __init__(self, name):
        self.name = name
        self.verts = []
        self.faces = []
        self.face_mat = []
        self.weights = []

    def add(self, geo, mat=M_SUIT, bone=None, weights=None):
        verts, faces = geo
        if not verts:
            return
        base = len(self.verts)
        self.verts.extend(verts)
        for f in faces:
            self.faces.append(tuple(base + i for i in f))
            self.face_mat.append(mat)
        for i in range(len(verts)):
            if weights is not None:
                self.weights.append(dict(weights[i]))
            else:
                self.weights.append({bone: 1.0})

    def build(self, coll, arm_obj):
        me = bpy.data.meshes.new(self.name)
        me.from_pydata([tuple(v) for v in self.verts], [], self.faces)
        me.validate(verbose=False)
        for m in MATS:
            me.materials.append(m)
        for i, p in enumerate(me.polygons):
            p.use_smooth = False
            if i < len(self.face_mat):
                p.material_index = self.face_mat[i]

        # consistent outward normals per island
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(me)
        bm.free()
        me.update()

        ob = bpy.data.objects.new(self.name, me)
        coll.objects.link(ob)
        for p in me.polygons:
            p.use_smooth = False

        buckets = {}
        for vi, w in enumerate(self.weights):
            for b, val in w.items():
                if val <= 0.0001:
                    continue
                buckets.setdefault(b, []).append((vi, val))
        for b, items in buckets.items():
            vg = ob.vertex_groups.new(name=b)
            for vi, val in items:
                vg.add([vi], val, 'REPLACE')

        ob.parent = arm_obj
        ob.matrix_parent_inverse = arm_obj.matrix_world.inverted()
        mod = ob.modifiers.new("Armature", 'ARMATURE')
        mod.object = arm_obj
        return ob


# ---------------------------------------------------------------------------
# skeleton definition
# ---------------------------------------------------------------------------
J = {
    "hip_c":     Vector((0.000, 0.010, 0.000)),
    "spine":     Vector((0.000, 0.010, 0.110)),
    "chest":     Vector((0.000, 0.015, 0.300)),
    "neck":      Vector((0.000, 0.020, 0.505)),
    "head":      Vector((0.000, 0.010, 0.600)),
    "head_top":  Vector((0.000, 0.000, 0.845)),
}
JOINTS = {
    "shoulder": Vector((0.045, 0.020, 0.470)),
    "upperarm": Vector((0.185, 0.040, 0.500)),
    "elbow":    Vector((0.250, -0.130, 0.250)),
    "wrist":    Vector((0.190, -0.415, 0.310)),
    "palm":     Vector((0.190, -0.500, 0.318)),
    "hip":      Vector((0.100, 0.000, -0.020)),
    "knee":     Vector((0.115, -0.400, -0.030)),
    "ankle":    Vector((0.110, -0.455, -0.395)),
    "toe":      Vector((0.110, -0.640, -0.440)),
}

# --- recline the upper body -------------------------------------------------
for _k in ("spine", "chest", "neck", "head", "head_top"):
    J[_k] = recl(J[_k])
for _k in ("shoulder", "upperarm"):
    JOINTS[_k] = recl(JOINTS[_k])

# limb lengths are pose independent -- grab them before the arms are re-solved
_ARM_L1 = (JOINTS["elbow"] - JOINTS["upperarm"]).length
_ARM_L2 = (JOINTS["wrist"] - JOINTS["elbow"]).length


def mir(v):
    return Vector((-v.x, v.y, v.z))


# per-side joint overrides (the arms are not mirror images once they hold the
# centre stick and the left-hand throttle)
SIDE_J = {"R": {}, "L": {}}


def j(name, side):
    override = SIDE_J[side].get(name)
    if override is not None:
        return override
    v = JOINTS[name]
    return v if side == 'R' else mir(v)


BONES = []


def bone(name, head, tail, parent):
    BONES.append((name, Vector(head), Vector(tail), parent))


bone("Root", (0.0, 0.01, 0.0), (0.0, 0.01, -0.12), None)
bone("Hips", J["hip_c"], J["spine"], "Root")
bone("Spine", J["spine"], J["chest"], "Hips")
bone("Chest", J["chest"], J["neck"], "Spine")
bone("Neck", J["neck"], J["head"], "Chest")
bone("Head", J["head"], J["head_top"], "Neck")

FINGERS = ["Thumb", "Index", "Middle", "Ring", "Pinky"]

# per-finger: (lengths, radii, cumulative curl degrees)
FINGER_LEN = {
    "Index":  ((0.040, 0.026, 0.021), (0.0095, 0.0087, 0.0076), (42, 84, 114)),
    "Middle": ((0.043, 0.028, 0.022), (0.0097, 0.0089, 0.0078), (42, 84, 114)),
    "Ring":   ((0.039, 0.026, 0.021), (0.0092, 0.0084, 0.0073), (44, 86, 116)),
    "Pinky":  ((0.032, 0.021, 0.018), (0.0084, 0.0076, 0.0066), (46, 88, 118)),
    "Thumb":  ((0.036, 0.027, 0.022), (0.0115, 0.0102, 0.0088), (12, 30, 50)),
}

# lateral offset of each knuckle across the palm (along the palm's u axis)
SPREAD = {"Index": 0.036, "Middle": 0.012, "Ring": -0.012, "Pinky": -0.036}


def chain_points(root, d, inward, curls_deg, lengths):
    pts = [Vector(root)]
    p = Vector(root)
    for L, c in zip(lengths, curls_deg):
        a = math.radians(c)
        p = p + d * (L * math.cos(a)) + inward * (L * math.sin(a))
        pts.append(p.copy())
    return pts


def hand_frame(side):
    s = 1.0 if side == 'R' else -1.0
    wrist = j("wrist", side)
    palm = j("palm", side)
    d = (palm - wrist).normalized()
    n = Vector((-s, 0.0, 0.0))          # palm faces inward, toward the grip
    u = d.cross(n).normalized()          # across the palm; flips side to side
    up = u * (-s)                        # same world direction on both hands
    return wrist, palm, d, n, u, up


# --- conform the arms to the flight controls -------------------------------
# The cockpit is built to these two points (they are stored on the rig so the
# cockpit script cannot drift from the pilot).
STICK_GRIP = Vector((0.0, -0.315, 0.375))
THROTTLE_GRIP = Vector((-0.260, -0.315, 0.375))
PALM_OUT = 0.052          # palm centre outboard of the grip axis
HAND_LEN = 0.088          # wrist -> palm
PALM_BACK = 0.010         # palm sits this far behind the grip axis


def solve_arm(side, grip, pole):
    """Two-bone IK: put the palm beside `grip`, elbow toward `pole`."""
    s = 1.0 if side == 'R' else -1.0
    sh = j("upperarm", side)
    palm = Vector((grip.x + s * PALM_OUT, grip.y - PALM_BACK, grip.z))
    wrist = palm + Vector((0.0, HAND_LEN, 0.0))

    L1, L2 = _ARM_L1, _ARM_L2
    D = wrist - sh
    dist = min(max(D.length, 0.08), L1 + L2 - 0.004)
    dirv = D.normalized()
    a = (L1 * L1 - L2 * L2 + dist * dist) / (2.0 * dist)
    h = math.sqrt(max(0.0, L1 * L1 - a * a))

    pv = Vector(pole) - sh
    pv = pv - dirv * pv.dot(dirv)
    if pv.length < 1e-6:
        pv = Vector((s, 0.0, -1.0))
    pv.normalize()

    SIDE_J[side]["upperarm"] = sh
    SIDE_J[side]["elbow"] = sh + dirv * a + pv * h
    SIDE_J[side]["wrist"] = wrist
    SIDE_J[side]["palm"] = palm


solve_arm('R', STICK_GRIP, (0.62, -0.05, -0.32))
solve_arm('L', THROTTLE_GRIP, (-0.62, -0.05, -0.32))


for side in ('R', 'L'):
    sfx = "." + side
    bone("Shoulder" + sfx, j("shoulder", side), j("upperarm", side), "Chest")
    bone("UpperArm" + sfx, j("upperarm", side), j("elbow", side), "Shoulder" + sfx)
    bone("LowerArm" + sfx, j("elbow", side), j("wrist", side), "UpperArm" + sfx)
    bone("Hand" + sfx, j("wrist", side), j("palm", side), "LowerArm" + sfx)

    wrist, palm, d, n, u, up = hand_frame(side)
    for fname in ("Index", "Middle", "Ring", "Pinky"):
        root = palm + up * SPREAD[fname] + d * 0.008
        lengths, radii, curls = FINGER_LEN[fname]
        pts = chain_points(root, d, n, curls, lengths)
        for k in range(3):
            bn = "%s%d%s" % (fname, k + 1, sfx)
            parent = "Hand" + sfx if k == 0 else "%s%d%s" % (fname, k, sfx)
            bone(bn, pts[k], pts[k + 1], parent)

    # thumb: sits high and inboard, wraps down over the grip
    troot = wrist + d * 0.040 + n * 0.016 + up * 0.026
    tdir = (d * 0.45 + n * 0.26 + up * 0.86).normalized()
    lengths, radii, curls = FINGER_LEN["Thumb"]
    tpts = chain_points(troot, tdir, n, curls, lengths)
    for k in range(3):
        bn = "Thumb%d%s" % (k + 1, sfx)
        parent = "Hand" + sfx if k == 0 else "Thumb%d%s" % (k, sfx)
        bone(bn, tpts[k], tpts[k + 1], parent)

    bone("Thigh" + sfx, j("hip", side), j("knee", side), "Hips")
    bone("Shin" + sfx, j("knee", side), j("ankle", side), "Thigh" + sfx)
    bone("Foot" + sfx, j("ankle", side), j("toe", side), "Shin" + sfx)


# ---------------------------------------------------------------------------
# armature object
# ---------------------------------------------------------------------------
arm_data = bpy.data.armatures.new(PREFIX + "Armature")
arm_obj = bpy.data.objects.new(PREFIX + "Rig", arm_data)
COLL_PILOT.objects.link(arm_obj)
arm_obj.show_in_front = True
arm_data.display_type = 'OCTAHEDRAL'

bpy.context.view_layer.objects.active = arm_obj
bpy.ops.object.mode_set(mode='EDIT')
eb = arm_data.edit_bones
for (name, head, tail, parent) in BONES:
    b = eb.new(name)
    b.head = head
    b.tail = tail
    b.use_deform = (name != "Root")
    if parent is not None:
        b.parent = eb[parent]
        b.use_connect = False
bpy.ops.object.mode_set(mode='OBJECT')


# ---------------------------------------------------------------------------
# body mesh
# ---------------------------------------------------------------------------
body = Acc(PREFIX + "Body")

TORSO = [
    (-0.090, 0.145, 0.100, 0.020),
    (0.020, 0.162, 0.116, 0.020),
    (0.140, 0.150, 0.106, 0.016),
    (0.240, 0.146, 0.106, 0.016),
    (0.340, 0.166, 0.116, 0.020),
    (0.440, 0.180, 0.120, 0.025),
    (0.500, 0.148, 0.104, 0.024),
]


def torso_weights(v):
    z = v[2]
    def smooth(t):
        t = max(0.0, min(1.0, t))
        return t * t * (3.0 - 2.0 * t)
    if z <= 0.02:
        return {"Hips": 1.0}
    if z < 0.20:
        t = smooth((z - 0.02) / 0.18)
        return {"Hips": 1.0 - t, "Spine": t}
    if z < 0.38:
        t = smooth((z - 0.20) / 0.18)
        return {"Spine": 1.0 - t, "Chest": t}
    return {"Chest": 1.0}


tv, tf = loft_z(TORSO, 8)
tw = [torso_weights(v) for v in tv]
body.add(([recl(v) for v in tv], tf), M_SUIT, weights=tw)

# waist belt -- extra wireframe read across the midriff
bv, bf = loft_z([(0.136, 0.156, 0.112, 0.016),
                 (0.172, 0.155, 0.111, 0.016)], 8)
body.add(([recl(v) for v in bv], bf), M_ACC,
         weights=[{"Spine": 1.0} for _ in bv])

# chest plate
cv, cf = oriented_box((0.0, -0.094, 0.320), (0.0, -0.090, 0.458),
                      hu=0.092, hv=0.008, u_hint=(1.0, 0.0, 0.0))
cw = [torso_weights(v) for v in cv]
body.add(([recl(v) for v in cv], cf), M_TRIM, weights=cw)

# neck
nv, nf = tube((0.0, 0.020, 0.478), (0.0, 0.012, 0.600), 0.064, 0.055, 6)
nw = []
for v in nv:
    t = max(0.0, min(1.0, (v[2] - 0.478) / 0.122))
    nw.append({"Chest": 1.0 - t, "Neck": t} if t < 1.0 else {"Neck": 1.0})
body.add(([recl(v) for v in nv], nf), M_SUIT, weights=nw)

# ---- arms & hands -------------------------------------------------------
for side in ('R', 'L'):
    sfx = "." + side
    sh, ua = j("shoulder", side), j("upperarm", side)
    el, wr = j("elbow", side), j("wrist", side)
    wrist, palm, d, n, u, up = hand_frame(side)

    body.add(uvsphere(sh, 0.054, 6, 4, scale=(1.0, 1.0, 1.05)), M_SUIT,
             bone="Shoulder" + sfx)
    body.add(tube(ua, el, 0.054, 0.041, 6), M_SUIT, bone="UpperArm" + sfx)
    body.add(uvsphere(el, 0.043, 6, 4), M_TRIM, bone="LowerArm" + sfx)
    body.add(tube(el, wr, 0.043, 0.031, 6), M_SUIT, bone="LowerArm" + sfx)
    # forearm cuff
    body.add(tube(wr + (el - wr).normalized() * 0.055, wr, 0.035, 0.032, 6),
             M_TRIM, bone="LowerArm" + sfx)

    # palm
    body.add(oriented_box(wrist + d * 0.004, palm, hu=0.046, hv=0.020, u_hint=u),
             M_SUIT, bone="Hand" + sfx)
    # knuckle ridge
    body.add(tube(palm - up * 0.040 + d * 0.006, palm + up * 0.040 + d * 0.006,
                  0.0095, 0.0088, 4),
             M_TRIM, bone="Hand" + sfx)

    for fname in ("Index", "Middle", "Ring", "Pinky"):
        root = palm + up * SPREAD[fname] + d * 0.008
        lengths, radii, curls = FINGER_LEN[fname]
        pts = chain_points(root, d, n, curls, lengths)
        for k in range(3):
            bn = "%s%d%s" % (fname, k + 1, sfx)
            body.add(tube(pts[k], pts[k + 1], radii[k], radii[k] * 0.88, 4),
                     M_SUIT if k else M_TRIM, bone=bn)

    troot = wrist + d * 0.040 + n * 0.016 + up * 0.026
    tdir = (d * 0.45 + n * 0.26 + up * 0.86).normalized()
    lengths, radii, curls = FINGER_LEN["Thumb"]
    tpts = chain_points(troot, tdir, n, curls, lengths)
    for k in range(3):
        bn = "Thumb%d%s" % (k + 1, sfx)
        body.add(tube(tpts[k], tpts[k + 1], radii[k], radii[k] * 0.88, 4),
                 M_TRIM if k == 0 else M_SUIT, bone=bn)

# ---- legs ---------------------------------------------------------------
for side in ('R', 'L'):
    sfx = "." + side
    hp, kn = j("hip", side), j("knee", side)
    an, to = j("ankle", side), j("toe", side)

    body.add(uvsphere(hp, 0.066, 6, 4), M_SUIT, bone="Thigh" + sfx)
    body.add(tube(hp, kn, 0.078, 0.058, 6), M_SUIT, bone="Thigh" + sfx)
    body.add(uvsphere(kn, 0.059, 6, 4), M_TRIM, bone="Shin" + sfx)
    body.add(tube(kn, an, 0.056, 0.042, 6), M_SUIT, bone="Shin" + sfx)
    body.add(tube(an + (kn - an).normalized() * 0.10, an, 0.048, 0.044, 6),
             M_TRIM, bone="Shin" + sfx)
    # boot
    body.add(oriented_box(an + Vector((0.0, 0.0, -0.010)), to,
                          hu=0.047, hv=0.040), M_TRIM, bone="Foot" + sfx)

body_obj = body.build(COLL_PILOT, arm_obj)


# ---------------------------------------------------------------------------
# head (separate object so a first-person camera can just hide it)
# ---------------------------------------------------------------------------
head = Acc(PREFIX + "Head")
hc = Vector((0.0, 0.008, 0.704))
head.add(uvsphere(hc, 0.101, 8, 5, scale=(0.92, 1.00, 1.06)), M_SUIT,
         bone="Head")
head.add(uvsphere(hc + Vector((0.0, -0.030, 0.010)), 0.094, 8, 3,
                  scale=(0.94, 0.86, 0.76)), M_TRIM, bone="Head")
# visor
head.add(oriented_box((0.0, -0.098, 0.690), (0.0, -0.086, 0.735),
                      hu=0.062, hv=0.012, u_hint=(1.0, 0.0, 0.0)),
         M_VISOR, bone="Head")
# helmet crest / accent
head.add(oriented_box((0.0, 0.012, 0.800), (0.0, -0.070, 0.788),
                      hu=0.016, hv=0.012, u_hint=(1.0, 0.0, 0.0)),
         M_ACC, bone="Head")
head.verts = [recl(v) for v in head.verts]
head_obj = head.build(COLL_PILOT, arm_obj)
head_obj["hide_in_first_person"] = True


# ---------------------------------------------------------------------------
# metadata
# ---------------------------------------------------------------------------
tri_total = 0
for ob in (body_obj, head_obj):
    ob.data.calc_loop_triangles()
    tri_total += len(ob.data.loop_triangles)

arm_obj["forward_axis"] = "-Y (maps to Unity +Z on glTF import)"
arm_obj["up_axis"] = "+Z"
arm_obj["origin"] = "hip pivot; sitting surface ~0.06 below it"
arm_obj["pilot_height"] = 1.75
arm_obj["tri_count"] = tri_total
arm_obj["bones"] = len(arm_data.bones)
arm_obj["style"] = "low-poly wireframe pilot, rigid-skinned segments"
arm_obj["first_person"] = "hide PLT_Head; body/arms/legs remain"
arm_obj["hands"] = "5 fingers x 3 bones per hand, fully articulated"
arm_obj["recline_deg"] = round(math.degrees(RECLINE), 2)
arm_obj["grip_stick"] = [STICK_GRIP.x, STICK_GRIP.y, STICK_GRIP.z]
arm_obj["grip_throttle"] = [THROTTLE_GRIP.x, THROTTLE_GRIP.y, THROTTLE_GRIP.z]
arm_obj["controls"] = "centre stick (right hand), throttle on the left"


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

world = bpy.data.worlds.get(PREFIX + "World") or bpy.data.worlds.new(PREFIX + "World")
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


def make_cam(name, loc, target, lens):
    cd = bpy.data.cameras.new(name)
    cd.lens = lens
    ob = bpy.data.objects.new(name, cd)
    COLL_RENDER.objects.link(ob)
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
    COLL_RENDER.objects.link(ob)
    ob.location = loc
    d = Vector(target) - Vector(loc)
    ob.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    return ob


cam_front = make_cam(PREFIX + "Cam_Front", (-0.10, -3.2, 0.30), (0.0, 0.0, 0.19), 50)
cam_side = make_cam(PREFIX + "Cam_Side", (-3.6, -0.20, 0.30), (0.0, -0.22, 0.19), 50)
cam_3q = make_cam(PREFIX + "Cam_3Q", (-2.05, -2.35, 1.05), (0.0, -0.12, 0.22), 50)
cam_eye = make_cam(PREFIX + "Cam_Eye", (0.0, 0.100, 0.700), (0.0, -1.00, -0.20), 18)
cam_down = make_cam(PREFIX + "Cam_Down", (0.0, 0.095, 0.715),
                    (0.0, -0.72, 0.05), 26)
cam_hands = make_cam(PREFIX + "Cam_Hands", (0.0, -1.15, 0.62),
                     (0.0, -0.315, 0.375), 55)
cam_hand_r = make_cam(PREFIX + "Cam_HandR", (0.34, -0.66, 0.56),
                      (0.052, -0.320, 0.375), 55)
cam_hand_l = make_cam(PREFIX + "Cam_HandL", (-0.60, -0.66, 0.56),
                      (-0.312, -0.320, 0.375), 55)

make_light(PREFIX + "Key", (-3.0, -3.4, 4.2), (0.0, -0.2, 0.3), 900, 4.0,
           (1.0, 0.96, 0.90))
make_light(PREFIX + "Fill", (3.2, -1.8, 1.2), (0.0, -0.2, 0.3), 260, 3.0,
           (0.55, 0.72, 1.0))
make_light(PREFIX + "Rim", (0.6, 2.8, 2.4), (0.0, 0.0, 0.4), 600, 3.0,
           (0.60, 0.85, 1.0))


# ---------------------------------------------------------------------------
# wireframe proxies
# ---------------------------------------------------------------------------
def wire_proxy(src):
    p = src.copy()
    p.data = src.data.copy()
    p.name = src.name + "_WIRE"
    p.parent = None
    p.matrix_world = src.matrix_world.copy()
    p.modifiers.clear()
    m = p.modifiers.new("VectorWire", 'WIREFRAME')
    m.thickness = 0.0022
    m.use_replace = True
    if hasattr(m, "use_even_offset"):
        m.use_even_offset = True
    if hasattr(m, "use_boundary"):
        m.use_boundary = True
    p.data.materials.clear()
    p.data.materials.append(MAT_WIRE)
    COLL_RENDER.objects.link(p)
    return p


wire_body = wire_proxy(body_obj)
wire_head = wire_proxy(head_obj)

renders = []


def render_to(filename):
    path = os.path.join(RENDERS, filename).replace("\\", "/")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    renders.append(path)
    return path


def show(hide_body, hide_head, wire_on):
    body_obj.hide_render = hide_body
    head_obj.hide_render = hide_head
    wire_body.hide_render = not wire_on
    wire_head.hide_render = (not wire_on) or hide_head


# solid reference
show(False, False, False)
scene.camera = cam_3q
render_to("01_solid_3q.png")

# wirefront / side / three-quarter
show(True, False, True)
scene.camera = cam_front
render_to("02_wire_front.png")
scene.camera = cam_side
render_to("03_wire_side.png")
scene.camera = cam_3q
render_to("04_wire_3q.png")

# first person -- head hidden, exactly what the player sees
show(True, True, True)
scene.camera = cam_eye
render_to("05_fp_eye.png")
scene.camera = cam_down
render_to("06_fp_down.png")
scene.camera = cam_hands
render_to("07_fp_hands.png")
scene.camera = cam_hand_r
render_to("08_hand_r.png")
scene.camera = cam_hand_l
render_to("09_hand_l.png")

# restore viewport state
show(False, False, False)
for p in (wire_body, wire_head):
    bpy.data.objects.remove(p, do_unlink=True)
scene.camera = cam_3q


# ---------------------------------------------------------------------------
# export
# ---------------------------------------------------------------------------
exported = "n/a"
try:
    for ob in bpy.context.selected_objects:
        ob.select_set(False)
    for ob in (arm_obj, body_obj, head_obj):
        ob.select_set(True)
    bpy.context.view_layer.objects.active = arm_obj
    kwargs = dict(filepath=GLB_OUT.replace("\\", "/"),
                  export_format='GLB',
                  use_selection=True,
                  export_apply=False,
                  export_animations=False,
                  export_skins=True)
    try:
        bpy.ops.export_scene.gltf(**kwargs)
    except TypeError:
        bpy.ops.export_scene.gltf(filepath=GLB_OUT.replace("\\", "/"),
                                  export_format='GLB',
                                  use_selection=True)
    exported = GLB_OUT.replace("\\", "/")
except Exception as exc:
    exported = "GLB EXPORT FAILED: %s" % exc

try:
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT.replace("\\", "/"),
                                copy=True)
    saved = BLEND_OUT.replace("\\", "/")
except Exception as exc:
    saved = "SAVE FAILED: %s" % exc

print("=" * 62)
print("PLT pilot build complete")
print("engine      :", scene.render.engine)
print("bones       :", len(arm_data.bones))
print("triangles   :", tri_total)
print("mesh verts  :", len(body_obj.data.vertices), "+ head",
      len(head_obj.data.vertices))
print("renders     :", len(renders))
print("glb         :", exported)
print("blend copy  :", saved)
print("=" * 62)
