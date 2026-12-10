"""Brings the AssetForge Dvergr Seeking Table into the Unity project, as the model BuildSeekingTablePrefab
builds the piece from.

blender -b --factory-startup --python scripts/blender/import_forge_seeking_table.py -- <published folder> <Unity project>

<published folder> is where AssetForge published the model (GameDev Resources/Custom/Dvergr Seeking Table).
Writes Assets/Custom/Models/DvergrSeekingTable.blend and .fbx with the asset's notices beside them, and the
textures of its two materials into Assets/Custom/Materials/SeekingTable:
DvergrSeekingTable_Body_BaseColor/_Normal/_Emission.png and DvergrSeekingTable_Runes_BaseColor/_Emission.png.
Use absolute paths.

The forge makes one mesh in three LODs, with one painted texture and nothing that glows. This adds:
- core1-4 (material BlackCore) where a Black Core stands in each pillar's cup, AddCore1-4 on them, and
  OrbPoint over the pedestal, level with them - the names the builder looks for;
- Body's glow map, from the pale blue strips the paint put on the pillars and round the pedestal;
- Runes, a ring of glowing glyphs on the upper tier: the concept had it, the paint lost it.
The forge's convex collider is dropped: the builder gives the piece colliders of its own.
"""
import math
import os
import random
import shutil
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector

src, unity = sys.argv[sys.argv.index("--") + 1:][:2]
NAME = "DvergrSeekingTable"
model_dir = os.path.join(unity, "Assets", "Custom", "Models")
tex_dir = os.path.join(unity, "Assets", "Custom", "Materials", "SeekingTable")

bpy.ops.wm.open_mainfile(filepath=os.path.join(src, NAME + ".blend"))
scene = bpy.context.scene
body = bpy.data.objects[NAME + "_LOD0"]
bpy.data.objects.remove(bpy.data.objects[NAME + "_Collider"])
# The icon render shows LOD0 only.
for ob in scene.objects:
    ob.hide_render = ob is not body
body_mat = body.data.materials[0]
body_mat.name = "Body"


def image_material(name, image_path):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    node = nt.nodes.new("ShaderNodeTexImage")
    node.image = bpy.data.images.load(image_path)
    nt.links.new(node.outputs["Color"], nt.nodes["Principled BSDF"].inputs["Base Color"])
    return m


def save_png(pixels, path):
    """pixels: float RGB rows bottom-up, as Blender keeps them."""
    h, w = pixels.shape[:2]
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=False)
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[..., :3] = np.clip(pixels, 0, 1)
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    return path


# ---- Black Cores and the orb -------------------------------------------------------------------------
# Each pillar stands on a diagonal and holds a copper cup out towards the middle, about 1.7-1.9m up, with
# a prong either side rising past it. A Black Core (vanilla's: 0.315m tall) stands in the bowl, its base
# 7cm above the bowl's lowest point. The search window is the space between that pillar and the pedestal.
CORE_HEIGHT = 0.315
verts = [v.co.copy() for v in body.data.vertices]
cores = []
for n, angle in enumerate((45, 135, 225, 315), start=1):
    out = Vector((math.cos(math.radians(angle)), math.sin(math.radians(angle)), 0))
    side = Vector((-out.y, out.x, 0))
    cup = [v for v in verts if 0.55 < v.dot(out) < 0.96 and abs(v.dot(side)) < 0.2 and 1.55 < v.z < 2.15]
    bottom = min(v.z for v in cup)
    bowl = [v for v in cup if v.z < bottom + 0.18]
    radial = (min(v.dot(out) for v in bowl) + max(v.dot(out) for v in bowl)) / 2
    across = (min(v.dot(side) for v in bowl) + max(v.dot(side) for v in bowl)) / 2
    centre = out * radial + side * across + Vector((0, 0, bottom + 0.07 + CORE_HEIGHT / 2))
    cores.append(centre)
    print("SEEK cup%d: %d verts, core centre (%.3f, %.3f, %.3f), %.3f m out" % (n, len(cup), *centre, radial))

core_mat = bpy.data.materials.new("BlackCore")
for n, centre in enumerate(cores, start=1):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=8, radius=0.09)
    mesh = bpy.data.meshes.new("core%d" % n)
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(core_mat)
    marker = bpy.data.objects.new("core%d" % n, mesh)
    marker.location = centre
    scene.collection.objects.link(marker)
    socket = bpy.data.objects.new("AddCore%d" % n, None)
    socket.empty_display_type = 'SPHERE'
    socket.empty_display_size = 0.2
    socket.location = centre
    scene.collection.objects.link(socket)

orb = bpy.data.objects.new("OrbPoint", None)
orb.empty_display_type = 'SPHERE'
orb.empty_display_size = 0.35
orb.location = (0, 0, sum(c.z for c in cores) / len(cores))
scene.collection.objects.link(orb)

# ---- Body: its paint, and its glow ---------------------------------------------------------------------
os.makedirs(tex_dir, exist_ok=True)
shutil.copyfile(os.path.join(src, "Textures", NAME + "_BaseColor.png"), os.path.join(tex_dir, NAME + "_Body_BaseColor.png"))
shutil.copyfile(os.path.join(src, "Textures", NAME + "_Normal.png"), os.path.join(tex_dir, NAME + "_Body_Normal.png"))

base = bpy.data.images.load(os.path.join(src, "Textures", NAME + "_BaseColor.png"))
w, h = base.size
px = np.empty(w * h * 4, dtype=np.float32)
base.pixels.foreach_get(px)
px = px.reshape(h, w, 4)[..., :3]
r, g, b = px[..., 0], px[..., 1], px[..., 2]
# The strips are a pale grey-blue (about 175, 185, 205); the stone's light veins are darker and less blue.
glow = (b > r + 0.06) & (b > 0.5)


def shifted(mask, combine):
    out = mask.copy()
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            out = combine(out, np.roll(np.roll(mask, dy, 0), dx, 1))
    return out


# An opening: drops the odd speck of blue in the stone and keeps the strips, which are several texels wide.
glow = shifted(shifted(glow, np.logical_and), np.logical_or)
print("SEEK body glow: %.2f%% of the texture" % (glow.mean() * 100))
save_png(px * glow[..., None], os.path.join(tex_dir, NAME + "_Body_Emission.png"))

# ---- Runes: the ring on the upper tier --------------------------------------------------------------------
# The tiers are octagons with corners on the axes and diagonals. The ring runs between apothems INNER and
# OUTER, clear of the pedestal (0.45m out) and the tier's edge (0.95m), and follows the stone 5mm above it:
# each vertex is dropped onto the tier from below the cups.
INNER, OUTER = 0.60, 0.78
SIDES, STEPS = 8, 8
CELLS_PER_SIDE = 4
ROWS = (INNER, (INNER + OUTER) / 2, OUTER)


def corner(apothem, k):
    a = math.radians(45 * k)
    radius = apothem / math.cos(math.radians(22.5))
    return Vector((math.cos(a) * radius, math.sin(a) * radius, 0))


def on_tier(p):
    hit, loc, _, _ = body.ray_cast(Vector((p.x, p.y, 0.7)), Vector((0, 0, -1)))
    return Vector((p.x, p.y, (loc.z if hit else 0.45) + 0.005))


bm = bmesh.new()
uv = bm.loops.layers.uv.new("UVMap")
heights = []
for k in range(SIDES):
    grid = []
    for s in range(STEPS + 1):
        f = s / STEPS
        column = []
        for apothem in ROWS:
            p = on_tier(corner(apothem, k).lerp(corner(apothem, k + 1), f))
            heights.append(p.z)
            # Glyphs stand with their tops towards the middle, upright to someone outside the ring.
            column.append((bm.verts.new(p), ((k * STEPS + s) / (SIDES * STEPS), (OUTER - apothem) / (OUTER - INNER))))
        grid.append(column)
    for s in range(STEPS):
        for row in range(len(ROWS) - 1):
            quad = [grid[s][row], grid[s][row + 1], grid[s + 1][row + 1], grid[s + 1][row]]
            face = bm.faces.new([q[0] for q in quad])
            for loop, q in zip(face.loops, quad):
                loop[uv].uv = q[1]
bm.normal_update()
for face in bm.faces:
    if face.normal.z < 0:
        face.normal_flip()
ring_mesh = bpy.data.meshes.new("Runes")
bm.to_mesh(ring_mesh)
bm.free()
print("SEEK rune ring: %d faces, %.3f-%.3f m up" % (len(ring_mesh.polygons), min(heights), max(heights)))

# Glyphs of the elder futhark as strokes in a box 1 high, x to the right and y towards the middle. Every
# side of the ring reads three glyphs and a word-divider.
RUNES = [
    [[(0, 0), (0, 1)], [(0, .5), (.6, .8)], [(0, .75), (.6, 1)]],
    [[(0, 0), (0, 1), (.6, .6), (.6, 0)]],
    [[(0, 0), (0, 1)], [(0, .75), (.5, .5), (0, .25)]],
    [[(0, 0), (0, 1)], [(0, 1), (.55, .7)], [(0, .75), (.55, .45)]],
    [[(0, 0), (0, 1), (.55, .75), (0, .5), (.55, 0)]],
    [[(.5, .85), (0, .5), (.5, .15)]],
    [[(0, 0), (.7, 1)], [(0, 1), (.7, 0)]],
    [[(0, 0), (0, 1), (.5, .75), (0, .5)]],
    [[(0, 0), (0, 1)], [(.6, 0), (.6, 1)], [(0, .65), (.6, .35)]],
    [[(.3, 0), (.3, 1)], [(0, .65), (.6, .35)]],
    [[(0, 0), (0, 1)]],
    [[(.3, .85), (0, .6), (.3, .35)], [(.4, .65), (.7, .4), (.4, .15)]],
    [[(.3, 0), (.3, 1)], [(.3, 1), (.6, .8)], [(.3, 0), (0, .2)]],
    [[(.35, 0), (.35, 1)], [(.35, .5), (0, .9)], [(.35, .5), (.7, .9)]],
    [[(.5, 1), (0, .65), (.5, .35), (0, 0)]],
    [[(.35, 0), (.35, 1)], [(0, .7), (.35, 1), (.7, .7)]],
    [[(0, 0), (0, 1), (.5, .75), (0, .5), (.5, .25), (0, 0)]],
    [[(0, 0), (0, 1), (.35, .65), (.7, 1), (.7, 0)]],
    [[(0, 0), (0, 1)], [(.7, 0), (.7, 1)], [(0, 1), (.7, .55)], [(.7, 1), (0, .55)]],
    [[(0, 0), (0, 1), (.5, .7)]],
    [[(.35, .85), (.7, .5), (.35, .15), (0, .5), (.35, .85)]],
    [[(0, 0), (0, 1), (.8, 0), (.8, 1), (0, 0)]],
    [[(0, 0), (.7, .55), (.35, .9), (0, .55), (.7, 0)]],
]
DIVIDER = [[(0, .3), (0, .3)], [(0, .7), (0, .7)]]

TEX_W, TEX_H = 2048, 128
mid = (INNER + OUTER) / 2
cell_m = 2 * mid * math.tan(math.radians(22.5)) / CELLS_PER_SIDE
band_m = OUTER - INNER
GLYPH_M = 0.11
STROKE_M = 0.0045
u_px_per_m = TEX_W / (SIDES * CELLS_PER_SIDE * cell_m)
v_px_per_m = TEX_H / band_m
xs = (np.arange(TEX_W) + 0.5) / u_px_per_m
ys = (np.arange(TEX_H) + 0.5) / v_px_per_m
X, Y = np.meshgrid(xs, ys)
ink = np.zeros((TEX_H, TEX_W), dtype=np.float32)
rng = random.Random(1144)
order = rng.sample(range(len(RUNES)), len(RUNES)) * 2
for cell in range(SIDES * CELLS_PER_SIDE):
    strokes = DIVIDER if cell % CELLS_PER_SIDE == CELLS_PER_SIDE - 1 else RUNES[order[cell - cell // CELLS_PER_SIDE]]
    points = [p for line in strokes for p in line]
    width = max(p[0] for p in points) - min(p[0] for p in points)
    ox = cell * cell_m + (cell_m - width * GLYPH_M) / 2 - min(p[0] for p in points) * GLYPH_M
    oy = (band_m - GLYPH_M) / 2
    for line in strokes:
        for (x0, y0), (x1, y1) in zip(line, line[1:]):
            a = np.array([ox + x0 * GLYPH_M, oy + y0 * GLYPH_M])
            d = np.array([(x1 - x0) * GLYPH_M, (y1 - y0) * GLYPH_M])
            t = np.clip(((X - a[0]) * d[0] + (Y - a[1]) * d[1]) / max(d @ d, 1e-9), 0, 1)
            dist = np.hypot(X - a[0] - t * d[0], Y - a[1] - t * d[1])
            ink = np.maximum(ink, np.clip((STROKE_M - dist) * v_px_per_m + 0.5, 0, 1))
# Dark inlaid stone with a faint groove along each edge, the glyphs cut into it in pale blue.
stone = np.array([0.09, 0.10, 0.12])
noise = np.random.default_rng(1144).normal(0, 0.012, (TEX_H, TEX_W, 1))
groove = ((np.abs(Y - 0.012) < 0.003) | (np.abs(Y - (band_m - 0.012)) < 0.003))[..., None]
albedo = np.where(groove, stone + 0.10, stone + noise)
albedo = albedo * (1 - ink[..., None]) + np.array([0.62, 0.85, 1.0]) * ink[..., None]
save_png(albedo, os.path.join(tex_dir, NAME + "_Runes_BaseColor.png"))
save_png(np.repeat(ink[..., None], 3, axis=2), os.path.join(tex_dir, NAME + "_Runes_Emission.png"))

ring_mesh.materials.append(image_material("Runes", os.path.join(tex_dir, NAME + "_Runes_BaseColor.png")))
ring = bpy.data.objects.new("Runes", ring_mesh)
scene.collection.objects.link(ring)

# ---- save and export --------------------------------------------------------------------------------------
for name in ("NOTICES.txt", "asset.json"):
    shutil.copyfile(os.path.join(src, name), os.path.join(model_dir, NAME + "." + name))
blend_path = os.path.join(model_dir, NAME + ".blend")
fbx_path = os.path.join(model_dir, NAME + ".fbx")
bpy.ops.wm.save_as_mainfile(filepath=blend_path, compress=True)
bpy.ops.export_scene.fbx(
    filepath=fbx_path, use_selection=False, object_types={'MESH', 'EMPTY'},
    apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
    bake_space_transform=True, mesh_smooth_type='FACE', use_mesh_modifiers=True,
    add_leaf_bones=False, path_mode='STRIP', embed_textures=False)
print("SEEK wrote", blend_path, fbx_path)
