"""DA Aquarelle — sphere de ciel generique (Models/SM_DA_Aquarelle_SkySphere.fbx), sans peinture.

Pour un ciel porte par une texture equirectangulaire (materiau Unlit, ou DA_Aquarelle en mode Texture couleur) :
chaque projet ne fournit que sa texture et son materiau, la sphere est partagee (plus d'import de dome par projet).
Un ciel en vertex paint (da_aquarelle_sky.py) garde son propre maillage : la peinture est dans les sommets.

Memes conventions que da_aquarelle_sky.py :
- sphere complete de rayon R = 1,5 (unites objet ; triplanar du shader en espace Objet), une maille par degre
  (360 x 180), faces vers l'interieur, poles en triangles ;
- UV equirectangulaire : u = azimut / 360 (0 = +Z Unity, 90 = +X Unity), v = (elevation + 90) / 180.
A l'import Unity : pas d'UV de lightmap (generateSecondaryUV coupe dans le .meta : sur ce maillage le calcul
fige l'Editor), pas de materiau.

blender -b --factory-startup -P da_aquarelle_skysphere.py -- <fbx> [fichier.blend]
"""
import sys, math
import bpy, bmesh
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if not args:
    raise SystemExit("usage : -- <fbx> [fichier.blend]")
FBX = args[0]
BLEND = args[1] if len(args) > 1 else None
R, NA, NE = 1.5, 360, 180

bpy.ops.wm.read_factory_settings(use_empty=True)


def unity_dir(az, el):
    a, e = math.radians(az), math.radians(el)
    return Vector((math.sin(a) * math.cos(e), math.sin(e), math.cos(a) * math.cos(e)))


me = bpy.data.meshes.new("SM_DA_Aquarelle_SkySphere")
bm = bmesh.new()
uv = bm.loops.layers.uv.new("UVMap")
grid = [[bm.verts.new((lambda d: (-d.x, -d.z, d.y))(unity_dir(i * 360.0 / NA, -90.0 + j * 180.0 / NE) * R))
         for j in range(NE + 1)] for i in range(NA + 1)]
for i in range(NA):
    for j in range(NE):
        if j == 0:
            cells = [(i, 0), (i, 1), (i + 1, 1)]
        elif j == NE - 1:
            cells = [(i, j), (i, NE), (i + 1, j)]
        else:
            cells = [(i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j)]
        f = bm.faces.new([grid[a][b] for a, b in cells])
        for lp, (a, b) in zip(f.loops, cells):
            ua = (a + 0.5) if b in (0, NE) else a          # pole : u au milieu de la colonne
            lp[uv].uv = (ua / NA, b / NE)
bm.normal_update()
for f in bm.faces:                                         # vers l'interieur
    if f.normal.dot(f.calc_center_median()) > 0:
        f.normal_flip()
bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-5)
bm.to_mesh(me); bm.free()
for p in me.polygons:
    p.use_smooth = True
ob = bpy.data.objects.new("SM_DA_Aquarelle_SkySphere", me); bpy.context.scene.collection.objects.link(ob)
bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
bpy.ops.export_scene.fbx(filepath=FBX, use_selection=True, object_types={'MESH'}, apply_unit_scale=True, global_scale=1.0,
                         apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, axis_forward='-Z', axis_up='Y',
                         use_mesh_modifiers=True, mesh_smooth_type='OFF', use_triangles=False, add_leaf_bones=False)
if BLEND:
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
print(f"OK SM_DA_Aquarelle_SkySphere : {len(me.vertices)} sommets, {len(me.polygons)} faces -> {FBX}")
