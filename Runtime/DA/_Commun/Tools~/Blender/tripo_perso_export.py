"""Perso Tripo (image-to-model) -> FBX + couleur de base pour Unity. Commun a toutes les DA.
blender -b --factory-startup -P tripo_perso_export.py -- <model.glb> <nom> <dossier de sortie> <blend>
  <nom> complet, ex. DA_Aquarelle_Perso_Garcon -> SM_<nom>.fbx, TX_<nom>_C.png (materiau Blender M_<nom>).
Le GLB de Tripo sort decentre et face vers +X : centre en X/Y, pieds a z = 0, face vers +Y (= -Z Unity).
"""
import bpy, sys, math
from mathutils import Matrix, Vector
a = sys.argv[sys.argv.index("--") + 1:]; glb, name, outdir, blend = a
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=glb)
o = [o for o in bpy.context.scene.objects if o.type == 'MESH'][0]; me = o.data
for ob in list(bpy.context.scene.objects):                      # noeuds vides du glTF : on garde le mesh seul, transformation appliquee
    if ob != o: bpy.data.objects.remove(ob)
me.transform(o.matrix_world); o.parent = None; o.matrix_world = Matrix.Identity(4)
xs = [v.co for v in me.vertices]
lo = Vector([min(c[i] for c in xs) for i in range(3)]); hi = Vector([max(c[i] for c in xs) for i in range(3)])
# Tripo image-to-model : face vers +X ; on centre en X/Y, pieds au sol, puis face vers +Y
me.transform(Matrix.Rotation(math.radians(90), 4, 'Z') @ Matrix.Translation((-(lo.x + hi.x) / 2, -(lo.y + hi.y) / 2, -lo.z)))
o.name = me.name = "SM_" + name
img = next(n.image for n in me.materials[0].node_tree.nodes if n.type == 'TEX_IMAGE')
img.filepath_raw = f"{outdir}/TX_{name}_C.png"; img.file_format = 'PNG'; img.save()
me.materials.clear(); me.materials.append(bpy.data.materials.new("M_" + name))
bpy.ops.wm.save_as_mainfile(filepath=blend)
o.select_set(True); bpy.context.view_layer.objects.active = o
bpy.ops.export_scene.fbx(filepath=f"{outdir}/SM_{name}.fbx", use_selection=True, object_types={'MESH'}, apply_unit_scale=True,
                         global_scale=1.0, apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, axis_forward='-Z', axis_up='Y',
                         use_mesh_modifiers=True, mesh_smooth_type='FACE', use_triangles=False, add_leaf_bones=False, colors_type='NONE')
print("EXPORT OK", name, len(me.polygons), "faces, hauteur", round(hi.z - lo.z, 3), "largeur", round(hi.x - lo.x, 3), round(hi.y - lo.y, 3))
