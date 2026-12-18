"""DA Aquarelle — ciel peint : dome aquarelle (sphere complete, interieur), cuit en skybox Cubemap dans Unity.

Le ciel cuit est un outil du Kit (module Lighting, fiche BakedSky, page Eclairage du Gestionnaire d'XP) : une
reflection probe au centre de ce dome, dans une scene de cuisson, en tire le cubemap ; le dome n'entre jamais dans le
build. Ce script peint le dome dans la DA ; da_aquarelle_sky_ink.py dessine ses traits au crayon.

- Sphere complete de rayon R (unites objet ; triplanar du shader en espace Objet : R regle la taille du grain et du
  pinceau dans le ciel), une maille par degre (360 x 180), faces tournees vers l'interieur.
- UV equirectangulaire : u = azimut / 360 (0 = +Z Unity, 90 = +X Unity), v = (elevation + 90) / 180.
- Vertex paint palette Ciel (canal blanc = papier) : R bleu de ciel ; G gris-mauve, dessous des nuages ;
  B ocre chaud (soleil, bande de l'horizon) ; A lointains (collines bleu-vert). Les nuages sont des reserves de papier.
- Le soleil est lu dans la fiche BakedSky (m_SunAzimuth / m_SunElevation, bouton « Relever le soleil ») ; le script
  ecrit SkyDome_Paint.json a cote du FBX ({"sun": [az, el, rayon]}) : a renseigner dans le champ m_PaintInfo de la
  fiche, le Kit verifie que le soleil peint est sur la lumiere.
- Ecrit <plan.json> (nuages, profil des collines) lu par da_aquarelle_sky_ink.py.

blender -b --factory-startup -P da_aquarelle_sky.py -- <BakedSky.asset> <dome.fbx> <plan.json> [fine|aucune] [fichier.blend]
  fine = fine bande ocre au ras des collines (defaut) ; aucune = bleu jusqu'aux collines.
"""
import sys, math, os, json, random
import bpy, bmesh
from mathutils import Vector, noise

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if len(args) < 3:
    raise SystemExit("usage : -- <BakedSky.asset> <dome.fbx> <plan.json> [fine|aucune] [fichier.blend]")
SKY_ASSET, FBX, PLAN = args[0], args[1], args[2]
BLEND = args[4] if len(args) > 4 else None

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene

R = 1.5
# soleil : relu dans la fiche de ciel cuit (BakedSky du Kit), ou la direction de la lumiere Sun du plateau est relevee
# dans le repere de la maquette (BakedSkies.Survey). Le soleil peint est ecrit dans SkyDome_Paint.json, que le
# controle de build compare a la lumiere : si la lumiere bouge, le build est refuse tant que le dome n'est pas repeint.
PAINT_JSON = os.path.join(os.path.dirname(FBX), "SkyDome_Paint.json")


def read_sun(path):
    vals = {}
    for line in open(path, encoding="utf-8"):
        line = line.strip()
        for key in ("m_SunAzimuth", "m_SunElevation"):
            if line.startswith(key + ":"):
                vals[key] = float(line.split(":", 1)[1])
    return vals["m_SunAzimuth"], vals["m_SunElevation"]


SUN_AZ, SUN_EL = read_sun(SKY_ASSET)
# bande chaude de l'horizon : "aucune" (le bleu descend jusqu'aux collines) ou "fine" (liseré pale au ras des collines)
HORIZON = args[3] if len(args) > 3 else "fine"
SUN_R, SUN_GLOW = 3.4, 8.0                  # rayon du disque ocre et etendue du glow, en degres
NA, NE = 360, 180            # mailles en azimut et en elevation (1 degre)
rnd = random.Random(23)


def unity_dir(az, el):
    a, e = math.radians(az), math.radians(el)
    return Vector((math.sin(a) * math.cos(e), math.sin(e), math.cos(a) * math.cos(e)))


def nz(az, el, f, o):
    d = unity_dir(az, el)
    return noise.noise(Vector((d.x * f + o, d.y * f - o, d.z * f + 0.37 * o)))


def smooth(e0, e1, v):
    t = max(0.0, min(1.0, (v - e0) / (e1 - e0))); return t * t * (3 - 2 * t)


def wrap(d):
    return (d + 180.0) % 360.0 - 180.0


# --- collines lointaines : crete lointaine (continue) et crete proche (par endroits), en degres d'elevation
def ridge_far(az):
    return 2.2 + 2.6 * (0.5 + 0.5 * nz(az, 0, 2.2, 3.1)) + 1.4 * max(0.0, nz(az, 0, 6.0, 8.4))


def ridge_near(az):
    h = 0.4 + 3.6 * max(0.0, nz(az, 0, 3.0, 12.7)) + 0.5 * nz(az, 0, 11.0, 1.9)
    return h if h > 1.2 else None


def sun_dist(az, el):
    return math.degrees(unity_dir(az, el).angle(unity_dir(SUN_AZ, SUN_EL)))


# --- nuages : cumulus en grappes de bulles posees sur une base plate
clouds = []
tries = 0
while len(clouds) < 15 and tries < 4000:
    tries += 1
    base = 7.0 + 36.0 * rnd.random() ** 1.4                 # plus de nuages bas (perspective)
    az0 = rnd.uniform(0, 360)
    width = (8.0 + 16.0 * rnd.random()) * (0.55 + base / 40.0)
    if any(abs(wrap(az0 - c["az"])) * math.cos(math.radians(base)) < (width + c["width"]) * 0.5 + 4
           and abs(base - c["base"]) < 9 for c in clouds):
        continue
    if abs(wrap(az0 - SUN_AZ)) * math.cos(math.radians(SUN_EL)) < width * 0.5 + SUN_GLOW + 3 and abs(base + 4 - SUN_EL) < SUN_GLOW + 9:
        continue                                              # le soleil reste degage
    k = rnd.randint(4, 7)
    puffs = []
    for i in range(k):
        t = (i + 0.5) / k - 0.5                              # -0,5 .. 0,5 le long du nuage
        r = width * (0.13 + 0.10 * rnd.random()) * (1.15 - 0.9 * abs(t))
        x = t * width * 0.82 + rnd.uniform(-0.04, 0.04) * width
        y = base + r * (0.35 + 0.45 * rnd.random()) + width * 0.10 * (0.5 - abs(t))
        puffs.append([x, y, r])
    top = max(y + r for x, y, r in puffs)
    clouds.append({"az": az0, "base": base, "width": width, "top": top, "puffs": puffs})


def cloud_at(az, el):
    """(couverture 0-1 avec bord doux, hauteur relative dans le nuage 0 = base, nuage) du nuage le plus present."""
    best = (0.0, 0.0, None)
    for c in clouds:
        dx = wrap(az - c["az"]) * math.cos(math.radians(el))
        if abs(dx) > c["width"]: continue
        if el < c["base"] - 1.5 or el > c["top"] + 1.5: continue
        s = 0.0
        for x, y, r in c["puffs"]:
            d = math.hypot(dx - x, el - y)
            s = max(s, 1.0 - smooth(r - 1.2, r + 0.8, d))
        s *= smooth(c["base"] - 0.6, c["base"] + 0.5, el)
        if s > best[0]:
            best = (s, (el - c["base"]) / max(0.5, c["top"] - c["base"]), c)
    return best


def band_top(az):
    """haut de la bande ocre de l'horizon (degres), ondule lentement comme un lavis pose a la main ; sans bande : la crete."""
    if HORIZON == "fine":
        return ridge_far(az) + 1.8 + 0.8 * nz(az, 0, 2.6, 15.3) + 0.3 * nz(az, 0, 9.0, 4.1)
    return ridge_far(az) - 0.6


def paint(az, el):
    """Bords nets partout, comme autour des nuages : chaque lavis passe de plein a rien sur ~1,5 degre (le seuil du
    shader en fait un bord franc avec son cerne) et le bleu s'arrete avant la bande ocre (liseré de papier)."""
    hf = ridge_far(az); hn = ridge_near(az); hb = band_top(az)
    # terre : monte sur la crete, juste sous l'ocre (recouvrement d'un demi-degre sous le trait de crete)
    land = smooth(hf + 0.5, hf - 0.6, el)
    d = hf - el
    a = 0.38 + 0.06 * nz(az, el, 9.0, 2.0)
    if hn is not None:                                        # crete proche, un peu plus chargee
        a += 0.10 * smooth(hn + 0.4, hn - 0.6, el) * (1.0 - smooth(hn - 4.0, hn - 9.0, el))
    a *= 1.0 - 0.45 * smooth(3.0, 14.0, d)                    # en dessous : lavis de terre clair
    a = max(a, 0.26 + 0.04 * nz(az, el, 5.0, 7.0)) * land
    # bande ocre : pleine de la crete a son haut, bord franc en haut, finit sous la crete
    ochre = (0.32 if HORIZON == "fine" else 0.0) * (0.85 + 0.25 * nz(az, el, 6.0, 4.4)) * smooth(hb + 0.7, hb - 0.7, el) * smooth(hf - 1.0, hf - 0.1, el)
    # bleu : s'arrete un degre au-dessus de la bande (reserve de papier, comme le liseré autour des nuages)
    big = nz(az, el, 1.6, 0.0)
    blue = (0.34 + 0.34 * smooth(6, 70, el)) * (0.85 + 0.35 * big) * smooth(hb + 0.6, hb + 2.0, el)
    ds = sun_dist(az, el)                                     # soleil : disque ocre, glow qui deborde sur le bleu
    if ds < SUN_GLOW * 1.5:
        if ds <= SUN_R:
            blue, glow = 0.0, 0.46
        else:
            t = smooth(SUN_R, SUN_GLOW, ds)
            blue *= 0.30 + 0.70 * smooth(SUN_R + 1.5, SUN_GLOW + 3.0, ds)   # le bleu touche le glow, s'efface dessous
            glow = 0.30 + 0.12 * (1.0 - t) if t < 0.75 else 0.33 * (1.0 - smooth(0.75, 1.0, t))
        ochre = max(ochre, glow * (0.85 + 0.25 * nz(az, el, 12.0, 6.6)))
    s, t, c = cloud_at(az, el)
    grey = 0.0
    if c is not None:
        blue *= 1.0 - min(1.0, s * 1.25)                     # reserve de papier (un peu plus large que le nuage)
        grey = s * 0.30 * (1.0 - smooth(0.0, 0.35, t)) * (0.8 + 0.3 * nz(az, el, 20.0, 1.1))
        ochre *= 1.0 - s
    return [blue, grey, ochre, a]


# --- maillage : grille complete (colonnes et poles dupliques), fusionnee ensuite (UV et couleurs par coin)
me = bpy.data.meshes.new("SkyDome01")
bm = bmesh.new()
uv = bm.loops.layers.uv.new("UVMap")
grid = []
for i in range(NA + 1):
    az = i * 360.0 / NA
    colv = []
    for j in range(NE + 1):
        el = -90.0 + j * 180.0 / NE
        d = unity_dir(az, el) * R
        colv.append(bm.verts.new((-d.x, -d.z, d.y)))         # Blender = (-x, -z, y) Unity
    grid.append(colv)


def loopdata(f, cells):
    for lp, (i, j) in zip(f.loops, cells):
        az = i * 360.0 / NA; el = -90.0 + j * 180.0 / NE
        uaz = az
        if j in (0, NE): uaz = (i + 0.5) * 360.0 / NA       # pole : u au milieu de la colonne
        lp[uv].uv = (uaz / 360.0, (el + 90.0) / 180.0)


for i in range(NA):
    for j in range(NE):
        if j == 0:
            cells = [(i, 0), (i, 1), (i + 1, 1)]
        elif j == NE - 1:
            cells = [(i, j), (i, NE), (i + 1, j)]
        else:
            cells = [(i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j)]
        f = bm.faces.new([grid[a][b] for a, b in cells])
        loopdata(f, cells)
bm.normal_update()
for f in bm.faces:                                            # vers l'interieur
    if f.normal.dot(f.calc_center_median()) > 0:
        f.normal_flip()
bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-5)
bm.to_mesh(me); bm.free()
for p in me.polygons: p.use_smooth = True
# vertex paint (meme ecriture que gr_ground.py : attribut BYTE_COLOR par coin, export LINEAR)
colattr = me.color_attributes.new("Col", 'BYTE_COLOR', 'CORNER')
cache = {}
for li, lp in enumerate(me.loops):
    vi = lp.vertex_index
    if vi not in cache:
        co = me.vertices[vi].co
        x, y, z = -co.x, co.z, -co.y                          # Unity
        el = math.degrees(math.asin(max(-1.0, min(1.0, y / R))))
        az = math.degrees(math.atan2(x, z)) % 360.0
        cache[vi] = [1.0 - min(0.85, max(0.0, v)) for v in paint(az, el)]
    colattr.data[li].color = cache[vi]
ob = bpy.data.objects.new("SkyDome01", me); sc.collection.objects.link(ob)

os.makedirs(os.path.dirname(FBX), exist_ok=True)
bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
bpy.ops.export_scene.fbx(filepath=FBX, use_selection=True, object_types={'MESH'}, apply_unit_scale=True, global_scale=1.0,
                         apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, axis_forward='-Z', axis_up='Y',
                         use_mesh_modifiers=True, mesh_smooth_type='OFF', use_triangles=False, add_leaf_bones=False,
                         colors_type='LINEAR')
if BLEND:
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)

# plan pour l'encre : nuages + profil des collines (un point par demi-degre)
far = [[a * 0.5, ridge_far(a * 0.5)] for a in range(720)]
near = [[a * 0.5, ridge_near(a * 0.5)] for a in range(720)]
json.dump({"sun": [SUN_AZ, SUN_EL, SUN_R]}, open(PAINT_JSON, "w"))
json.dump({"sun": [SUN_AZ, SUN_EL, SUN_R], "clouds": clouds, "ridge_far": far, "ridge_near": near}, open(PLAN, "w"), indent=1)
tris = sum(len(p.vertices) - 2 for p in me.polygons)
print(f"OK SM_SkyDome_01 : {len(me.vertices)} sommets, {tris} tris, {len(clouds)} nuages -> {FBX}")
