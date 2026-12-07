"""Planche de controle des modeles de la DA (rendu Workbench). blender -b <blend> -P da_aquarelle_preview.py -- <png>"""
import sys, math, bpy
from mathutils import Vector
out = sys.argv[sys.argv.index("--") + 1]
sc = bpy.context.scene
names = ["SM_DA_Aquarelle_Maison_01", "SM_DA_Aquarelle_Maison_02", "SM_DA_Aquarelle_Maison_03", "SM_DA_Aquarelle_Maison_04", "SM_DA_Aquarelle_Basilique_01",
         "SM_DA_Aquarelle_Arbre_01", "SM_DA_Aquarelle_Arbre_02", "SM_DA_Aquarelle_Personnage_01", "SM_DA_Aquarelle_Personnage_02"]
x = 0
for o in bpy.data.objects:
    if o.name not in names: o.hide_render = True
for n in names:
    o = bpy.data.objects[n]
    w = o.dimensions.x
    o.location = (x + w / 2, 0, 0); x += w + 4
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam)
cam.data.type = 'ORTHO'; cam.data.ortho_scale = x * 1.02
cam.location = (x / 2, -60, 40); cam.rotation_euler = (math.radians(58), 0, 0)
sc.camera = cam
sc.render.engine = 'BLENDER_WORKBENCH'
sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'SINGLE'
sc.display.shading.show_cavity = True; sc.display.shading.show_shadows = True
sc.display.shading.show_object_outline = True
sc.render.resolution_x, sc.render.resolution_y = 1800, 600
sc.render.filepath = out
bpy.ops.render.render(write_still=True)
print("rendu", out)
