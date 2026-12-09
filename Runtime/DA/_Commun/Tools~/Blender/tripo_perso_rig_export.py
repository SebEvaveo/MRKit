"""Perso Tripo rigue (tripo_multiview.py rig, spec mixamo) -> FBX skinne + couleur de base pour Unity. Commun a toutes les DA.
blender -b --factory-startup -P tripo_perso_rig_export.py -- <rig.glb> <nom> <dossier de sortie> <blend>
  <nom> complet, ex. Gaulois_01 -> SK_<nom>.fbx, TX_<nom>_C.png (materiau Blender M_<nom>).
Le GLB rigue sort deja centre, pieds a z = 0, face vers +X, squelette Mixamo (65 os « mixamorig:* », constate le
2026-12-08). On ne garde que l'armature et le mesh skinne (le GLB contient aussi une icosphere de travail), on les tourne
face vers +Y (= -Z Unity, comme tripo_perso_export.py) et on applique la rotation. Pas d'animation exportee : les clips
viennent de la bibliotheque du Kit (Assets/Kit/Characters/Animations), joues en Humanoid.
"""
import bpy, sys, math
a = sys.argv[sys.argv.index("--") + 1:]; glb, name, outdir, blend = a
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=glb)
arm = next(o for o in bpy.context.scene.objects if o.type == 'ARMATURE')
body = next(o for o in bpy.context.scene.objects if o.type == 'MESH' and o.parent == arm and len(o.vertex_groups))
for ob in list(bpy.context.scene.objects):
    if ob not in (arm, body): bpy.data.objects.remove(ob)
for act in list(bpy.data.actions): bpy.data.actions.remove(act)

bpy.ops.object.select_all(action='DESELECT')
arm.rotation_mode = 'XYZ'                                        # le glTF importe en quaternion : l'Euler serait ignore
arm.rotation_euler = (0, 0, math.radians(90))                    # face +X -> +Y
for ob in (arm, body): ob.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

arm.name = "Armature"; arm.data.name = "Armature"
body.name = body.data.name = "SK_" + name
img = next(n.image for n in body.data.materials[0].node_tree.nodes if n.type == 'TEX_IMAGE')
img.filepath_raw = f"{outdir}/TX_{name}_C.png"; img.file_format = 'PNG'; img.save()
body.data.materials.clear(); body.data.materials.append(bpy.data.materials.new("M_" + name))
bpy.ops.wm.save_as_mainfile(filepath=blend)

ws = [body.matrix_world @ v.co for v in body.data.vertices]
lo = [min(c[i] for c in ws) for i in range(3)]; hi = [max(c[i] for c in ws) for i in range(3)]
bpy.ops.export_scene.fbx(filepath=f"{outdir}/SK_{name}.fbx", use_selection=True, object_types={'ARMATURE', 'MESH'},
                         apply_unit_scale=True, global_scale=1.0, apply_scale_options='FBX_SCALE_ALL', bake_space_transform=False,
                         axis_forward='-Z', axis_up='Y', use_mesh_modifiers=False, mesh_smooth_type='FACE', use_triangles=False,
                         add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=True,
                         bake_anim=False, colors_type='NONE')
print("EXPORT OK", name, len(body.data.polygons), "faces,", len(arm.data.bones), "os, hauteur", round(hi[2] - lo[2], 3),
      "x", [round(v, 3) for v in lo], [round(v, 3) for v in hi])
