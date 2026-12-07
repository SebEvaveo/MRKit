"""DA Aquarelle — modeles de la maquette (remplacent le blocking bricole de la scene de reference).

Taille reelle, en metres. Pivot au sol, au centre de l'emprise. Facade principale vers +Y Blender
(= -Z Unity, vers la camera de la scene de reference). Un objet = un FBX.

Batiments (encre dessinee en UV, atlas commun TX_DA_Aquarelle_Batiments_Ink) :
  SM_DA_Aquarelle_Maison_01..04, SM_DA_Aquarelle_Basilique_01
  - geometrie subdivisee (aretes <= 1,2 m) pour porter le vertex paint ;
  - UV0 = depliage planaire par pan (un ilot par mur / pan de toit, axes alignes : u horizontal,
    v vers le haut ou vers le faitage), meme densite partout, empaquete dans un atlas ;
  - les ilots sont ecrits en JSON pour da_aquarelle_ink.py, qui dessine l'encre (contours, tuiles,
    assises, portes, fenetres).
Autres (sans encre) : SM_DA_Aquarelle_Arbre_01/02, SM_DA_Aquarelle_Personnage_01/02, SM_DA_Aquarelle_Feuille_01,
  SM_DA_Aquarelle_Pages_01, SM_DA_Aquarelle_Socle_01 (les trois derniers : origine = dessus de la feuille).
UV1 (lightmap) : generee a l'import par Unity.

Lancement : blender -b -P da_aquarelle_models.py -- <blend> <dossier FBX> <json ilots>
"""
import sys, math, json, random
import bpy, bmesh
from mathutils import Vector, noise

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
BLEND = args[0] if len(args) > 0 else r"E:\00_Workspaces\GodMode-GodMode\Assets\Kit\DA\Aquarelle\Samples\Scene_Reference\Source~\DA_Aquarelle_Reference.blend"
FBX_DIR = args[1] if len(args) > 1 else r"E:\00_Workspaces\GodMode-GodMode\Assets\Kit\DA\Aquarelle\Samples\Scene_Reference\Models"
JSON_PATH = args[2] if len(args) > 2 else r"E:\00_Workspaces\GodMode-GodMode\Assets\Kit\DA\Aquarelle\Samples\Scene_Reference\Source~\ilots_encre.json"

ATLAS = 2048          # pixels
PAD = 10              # pixels entre ilots
MAXLEN = 1.2          # longueur max d'arete des batiments (vertex paint)

# tags de piece (couche entiere "tag" sur les faces)
HOUSE, PODIUM, COLUMN, HALL, YARD, STEP, ROOF = 1, 2, 3, 4, 5, 6, 7

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.unit_settings.system = 'METRIC'
sc.unit_settings.scale_length = 1.0
random.seed(1957)

MATS = {}
def material(name):
    if name not in MATS:
        MATS[name] = bpy.data.materials.new(name)
    return MATS[name]


# ----------------------------------------------------------------- primitives bmesh
class Builder:
    def __init__(self):
        self.bm = bmesh.new()
        self.tag = self.bm.faces.layers.int.new("tag")
        self.drop = []          # faces a supprimer (cachees)

    def _faces(self, verts, quads, tag):
        fs = []
        for q in quads:
            f = self.bm.faces.new([verts[i] for i in q])
            f[self.tag] = tag
            fs.append(f)
        bmesh.ops.recalc_face_normals(self.bm, faces=fs)
        return fs

    def box(self, cx, cy, z0, sx, sy, sz, tag, top=True, bottom=False):
        x0, x1, y0, y1, z1 = cx - sx / 2, cx + sx / 2, cy - sy / 2, cy + sy / 2, z0 + sz
        P = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
        v = [self.bm.verts.new(p) for p in P]
        fs = self._faces(v, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], tag)
        if not bottom: self.drop.append(fs[0])
        if not top: self.drop.append(fs[1])
        return fs

    def prism(self, cx, cy, z0, sx, sy, rise, axis, tag=ROOF, under=True):
        """Toit a deux pans, faitage le long de axis ('x' ou 'y'). Bas du toit a z0."""
        x0, x1, y0, y1, zr = cx - sx / 2, cx + sx / 2, cy - sy / 2, cy + sy / 2, z0 + rise
        if axis == 'x':
            P = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, cy, zr), (x1, cy, zr)]
            Q = [(0, 1, 2, 3), (0, 1, 5, 4), (2, 3, 4, 5), (0, 4, 3), (1, 2, 5)]
        else:
            P = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (cx, y0, zr), (cx, y1, zr)]
            Q = [(0, 1, 2, 3), (1, 2, 5, 4), (3, 0, 4, 5), (0, 1, 4), (2, 3, 5)]
        v = [self.bm.verts.new(p) for p in P]
        fs = self._faces(v, Q, tag)
        if not under: self.drop.append(fs[0])
        return fs

    def lean(self, xa, xb, y_in, y_out, z_in, z_out, thick, tag=ROOF):
        """Appentis : dalle inclinee du mur (y_in, z_in) vers l'exterieur (y_out, z_out)."""
        P = [(xa, y_in, z_in), (xb, y_in, z_in), (xb, y_out, z_out), (xa, y_out, z_out)]
        P += [(x, y, z - thick) for (x, y, z) in P]
        v = [self.bm.verts.new(p) for p in P]
        return self._faces(v, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], tag)

    def cyl(self, cx, cy, z0, h, r0, r1, seg, tag, caps=True):
        bot = [self.bm.verts.new((cx + r0 * math.cos(2 * math.pi * i / seg), cy + r0 * math.sin(2 * math.pi * i / seg), z0)) for i in range(seg)]
        top = [self.bm.verts.new((cx + r1 * math.cos(2 * math.pi * i / seg), cy + r1 * math.sin(2 * math.pi * i / seg), z0 + h)) for i in range(seg)]
        fs = []
        for i in range(seg):
            j = (i + 1) % seg
            f = self.bm.faces.new([bot[i], bot[j], top[j], top[i]]); f[self.tag] = tag; fs.append(f)
        if caps:
            for ring in (bot, top):
                f = self.bm.faces.new(ring); f[self.tag] = tag; fs.append(f)
        bmesh.ops.recalc_face_normals(self.bm, faces=fs)
        return fs

    def finish(self, name, mat, maxlen=None):
        for f in set(self.drop):
            if f.is_valid: self.bm.faces.remove(f)
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=0.001)
        if maxlen:
            for _ in range(8):
                long = [e for e in self.bm.edges if e.calc_length() > maxlen]
                if not long: break
                bmesh.ops.subdivide_edges(self.bm, edges=long, cuts=1, use_grid_fill=True)
        me = bpy.data.meshes.new(name)
        self.bm.to_mesh(me)
        self.bm.free()
        ob = bpy.data.objects.new(name, me)
        sc.collection.objects.link(ob)
        me.materials.append(material(mat))
        for p in me.polygons: p.use_smooth = False
        return ob


# ----------------------------------------------------------------- batiments
def house(b, cx, cy, sx, sy, h, rise, axis, over=0.45, tag=HOUSE):
    b.box(cx, cy, 0, sx, sy, h, tag, top=False)
    if axis == 'x': b.prism(cx, cy, h, sx + 2 * over, sy + 2 * over, rise, 'x')
    else: b.prism(cx, cy, h, sx + 2 * over, sy + 2 * over, rise, 'y')

BUILDINGS = []

b = Builder()                                  # Maison 1 : simple, faitage parallele a la facade
house(b, 0, 0, 8, 6, 3.2, 1.9, 'x')
BUILDINGS.append(b.finish("SM_DA_Aquarelle_Maison_01", "M_DA_Aquarelle_Batiment", MAXLEN))

b = Builder()                                  # Maison 2 : en L, annexe basse en pignon
house(b, 0, 0, 9, 6, 3.4, 2.0, 'x')
house(b, 6.25, -1.0, 3.5, 4.5, 2.6, 1.5, 'y', over=0.35)
BUILDINGS.append(b.finish("SM_DA_Aquarelle_Maison_02", "M_DA_Aquarelle_Batiment", MAXLEN))

b = Builder()                                  # Maison 3 : a etage, porche en appentis
house(b, 0, -0.8, 6, 6, 5.2, 2.0, 'y')
b.lean(-2.6, 2.6, 2.2, 4.4, 3.0, 2.45, 0.18)
for x in (-2.3, 2.3): b.cyl(x, 4.1, 0, 2.5, 0.16, 0.14, 8, COLUMN)
BUILDINGS.append(b.finish("SM_DA_Aquarelle_Maison_03", "M_DA_Aquarelle_Batiment", MAXLEN))

b = Builder()                                  # Maison 4 : longere + cour fermee a l'arriere
house(b, 0, 1.5, 13, 5.5, 3.0, 1.8, 'x')
for (cx, cy, sx, sy) in ((0, -5.75, 9, 0.45), (-4.3, -3.0, 0.45, 5.5), (4.3, -3.0, 0.45, 5.5)):
    b.box(cx, cy, 0, sx, sy, 1.7, YARD)
BUILDINGS.append(b.finish("SM_DA_Aquarelle_Maison_04", "M_DA_Aquarelle_Batiment", MAXLEN))

b = Builder()                                  # Basilique : podium, salle, portique a colonnes, emmarchement
b.box(0, 0.5, 0, 34, 19, 1.2, PODIUM)
b.box(0, -2.5, 1.2, 30, 12, 6.5, HALL, top=False)
b.prism(0, -2.5, 7.7, 31.4, 13.4, 2.6, 'x')
b.lean(-15.6, 15.6, 3.5, 8.2, 6.3, 5.5, 0.25)
for i in range(9): b.cyl(-14 + i * 3.5, 7.6, 1.2, 4.3, 0.36, 0.30, 12, COLUMN)
b.box(0, 10.225, 0, 9, 0.45, 0.8, STEP)
b.box(0, 10.675, 0, 9, 0.45, 0.4, STEP)
BUILDINGS.append(b.finish("SM_DA_Aquarelle_Basilique_01", "M_DA_Aquarelle_Batiment", MAXLEN))


# ----------------------------------------------------------------- UV des batiments : ilots planaires + atlas
UP = Vector((0, 0, 1))

def island_basis(n):
    if abs(n.z) > 0.995:
        return Vector((1, 0, 0)), Vector((0, 1 if n.z > 0 else -1, 0))
    u = UP.cross(n).normalized()
    return u, n.cross(u).normalized()

islands = []    # dict : obj, faces(idx), kind, tag, uv[(loop)->(u,v)], w, h, ...
for ob in BUILDINGS:
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
    tag = bm.faces.layers.int.get("tag")
    seen = set()
    loop_of = {}
    for f in bm.faces:
        ls = me.polygons[f.index].loop_start
        for k, l in enumerate(f.loops): loop_of[l] = ls + k
    for f0 in bm.faces:
        if f0.index in seen: continue
        cyl = f0[tag] == COLUMN and abs(f0.normal.z) < 0.5
        group, stack = [], [f0]; seen.add(f0.index)
        while stack:
            f = stack.pop(); group.append(f)
            for e in f.edges:
                for g in e.link_faces:
                    if g.index in seen or g[tag] != f0[tag]: continue
                    if cyl:
                        ok = abs(g.normal.z) < 0.5
                    else:
                        ok = g.normal.dot(f0.normal) > 0.999
                    if ok: seen.add(g.index); stack.append(g)
        n = f0.normal.copy()
        uvs = {}
        if cyl:
            c = sum((f.calc_center_median() for f in group), Vector()) / len(group)
            r = sum(((v.co.xy - c.xy).length for f in group for v in f.verts)) / sum(len(f.verts) for f in group)
            for f in group:
                fc = f.calc_center_median()
                a0 = math.atan2(fc.y - c.y, fc.x - c.x)
                for l in f.loops:
                    a = math.atan2(l.vert.co.y - c.y, l.vert.co.x - c.x)
                    while a - a0 > math.pi: a -= 2 * math.pi
                    while a - a0 < -math.pi: a += 2 * math.pi
                    uvs[loop_of[l]] = (-a * r, l.vert.co.z)
            kind = "cyl"
        else:
            bu, bv = island_basis(n)
            for f in group:
                for l in f.loops: uvs[loop_of[l]] = (l.vert.co.dot(bu), l.vert.co.dot(bv))
            kind = ("roof" if (f0[tag] == ROOF and n.z > 0.2) else "top" if n.z > 0.98 else
                    "under" if n.z < -0.2 else "wall" if abs(n.z) < 0.2 else "roof")
        us = [p[0] for p in uvs.values()]; vs = [p[1] for p in uvs.values()]
        umin, vmin = min(us), min(vs)
        zs = [v.co.z for f in group for v in f.verts]
        # aretes de bord de l'ilot (en coordonnees locales u, v)
        inset = set(f.index for f in group)
        edges = []
        for f in group:
            for l in f.loops:
                e = l.edge
                if sum(1 for g in e.link_faces if g.index in inset) == 1:
                    a = uvs[loop_of[l]]; b2 = uvs[loop_of[l.link_loop_next]]
                    edges.append([a[0] - umin, a[1] - vmin, b2[0] - umin, b2[1] - vmin])
        islands.append(dict(obj=ob.name, tag=int(f0[tag]), kind=kind, normal=[n.x, n.y, n.z],
                            w=max(us) - umin, h=max(vs) - vmin, umin=umin, vmin=vmin,
                            zmin=min(zs), zmax=max(zs), loops={k: (p[0] - umin, p[1] - vmin) for k, p in uvs.items()},
                            edges=edges))
    bm.free()

# empaquetage en etageres, densite uniforme
def pack(scale):
    order = sorted(range(len(islands)), key=lambda i: -islands[i]["h"])
    x = y = shelf = 0
    pos = {}
    for i in order:
        w = islands[i]["w"] * scale + PAD; h = islands[i]["h"] * scale + PAD
        if w > ATLAS: return None
        if x + w > ATLAS: x = 0; y += shelf; shelf = 0
        if y + h > ATLAS: return None
        pos[i] = (x + PAD / 2, y + PAD / 2); x += w; shelf = max(shelf, h)
    return pos

area = sum(i["w"] * i["h"] for i in islands)
scale = math.sqrt(ATLAS * ATLAS * 0.80 / area)
pos = pack(scale)
while pos is None:
    scale *= 0.97; pos = pack(scale)
print("atlas : %d ilots, %.1f px/m" % (len(islands), scale))

for ob in BUILDINGS:
    me = ob.data
    uv = me.uv_layers.new(name="UVMap")
    for i, isl in enumerate(islands):
        if isl["obj"] != ob.name: continue
        px, py = pos[i]
        for li, (u, v) in isl["loops"].items():
            uv.data[li].uv = ((px + u * scale) / ATLAS, (py + v * scale) / ATLAS)

out = dict(atlas=ATLAS, scale=scale, islands=[])
for i, isl in enumerate(islands):
    px, py = pos[i]
    d = {k: isl[k] for k in ("obj", "tag", "kind", "normal", "w", "h", "zmin", "zmax", "edges")}
    d["x"], d["y"] = px, py
    out["islands"].append(d)
with open(JSON_PATH, "w", encoding="utf-8") as fh:
    json.dump(out, fh)


# ----------------------------------------------------------------- vegetation, personnages
def box_uv(ob):
    """UV0 simple (projection sur l'axe dominant) : ces objets n'ont pas d'encre."""
    me = ob.data; uv = me.uv_layers.new(name="UVMap")
    for p in me.polygons:
        n = p.normal; ax = max(range(3), key=lambda k: abs(n[k]))
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            a, b2 = [(1, 2), (0, 2), (0, 1)][ax]
            uv.data[li].uv = (co[a] * 0.1, co[b2] * 0.1)

def add_tree(b, x, y, trunk_h, crown_r, crown_sz, lump, seed):
    """Un arbre rond (tronc + houppier bossele) pose en (x, y) dans le Builder b."""
    b.cyl(x, y, 0, trunk_h + crown_r * 0.4, 0.32, 0.18, 8, 0)
    ret = bmesh.ops.create_icosphere(b.bm, subdivisions=3, radius=crown_r)
    cz = trunk_h + crown_r * crown_sz * 0.85
    for v in ret["verts"]:
        p = v.co.copy()
        d = noise.noise(p * 0.55 + Vector((seed, 0, 0))) * lump + noise.noise(p * 1.3 + Vector((0, seed, 0))) * lump * 0.35
        v.co = p.normalized() * (crown_r + d)
        v.co.z = v.co.z * crown_sz + cz
        v.co.x += x; v.co.y += y

def tree(name, trunk_h, crown_r, crown_sz, lump, seed):
    b = Builder()
    add_tree(b, 0, 0, trunk_h, crown_r, crown_sz, lump, seed)
    ob = b.finish(name, "M_DA_Aquarelle_Vegetation")
    for p in ob.data.polygons: p.use_smooth = True
    box_uv(ob); return ob

def grove(name, trees):
    """Bosquet : plusieurs houppiers serres et de tailles differentes, un seul objet."""
    b = Builder()
    for t in trees: add_tree(b, *t)
    ob = b.finish(name, "M_DA_Aquarelle_Vegetation")
    for p in ob.data.polygons: p.use_smooth = True
    box_uv(ob); return ob

OTHERS = []
OTHERS.append(tree("SM_DA_Aquarelle_Arbre_01", 2.4, 2.7, 0.85, 0.75, 3.1))
OTHERS.append(tree("SM_DA_Aquarelle_Arbre_02", 3.0, 2.1, 1.45, 0.55, 8.7))
# bosquets (x, y, tronc, rayon, etirement, bosses, graine) : un grand au centre, des petits autour
OTHERS.append(grove("SM_DA_Aquarelle_Bosquet_01", [(0, 0, 2.6, 2.9, 0.9, 0.8, 1.3), (3.6, 1.2, 2.0, 2.1, 1.0, 0.6, 4.4),
    (-2.9, 2.2, 1.8, 1.9, 1.1, 0.55, 7.2), (1.2, -3.2, 1.6, 1.7, 0.95, 0.5, 9.9)]))
OTHERS.append(grove("SM_DA_Aquarelle_Bosquet_02", [(0, 0, 3.0, 2.3, 1.35, 0.6, 2.2), (2.8, -0.6, 2.2, 2.6, 0.9, 0.75, 5.6),
    (-2.4, -1.4, 1.7, 1.8, 1.2, 0.5, 6.1)]))
OTHERS.append(grove("SM_DA_Aquarelle_Bosquet_03", [(0, 0, 2.4, 2.4, 1.0, 0.7, 3.3), (3.9, 0.4, 2.8, 2.7, 1.1, 0.7, 8.1),
    (7.4, -0.9, 2.0, 2.0, 1.0, 0.55, 1.9), (2.0, 3.0, 1.6, 1.6, 1.05, 0.5, 4.7), (5.6, 3.1, 1.9, 1.9, 0.9, 0.5, 6.6)]))

def lathe(b, prof, seg=12, sx=1.0, sy=0.72, shift=None, cap_bottom=True, cx=0.0, cy=0.0):
    """Corps tourne : profil [(rayon, z)], section elliptique (epaules plus larges que profondes).
    shift(z) -> (dx, dy) : drape asymetrique, penche."""
    rings = []
    for (r, z) in prof:
        dx, dy = shift(z) if shift else (0.0, 0.0)
        if r < 1e-4:
            rings.append([b.bm.verts.new((cx + dx, cy + dy, z))]); continue
        rings.append([b.bm.verts.new((cx + dx + r * sx * math.cos(2 * math.pi * i / seg),
                                      cy + dy + r * sy * math.sin(2 * math.pi * i / seg), z)) for i in range(seg)])
    fs = []
    for k in range(len(rings) - 1):
        r0, r1 = rings[k], rings[k + 1]
        for i in range(seg):
            j = (i + 1) % seg
            if len(r1) == 1: f = b.bm.faces.new([r0[i], r0[j], r1[0]])
            elif len(r0) == 1: f = b.bm.faces.new([r0[0], r1[j], r1[i]])
            else: f = b.bm.faces.new([r0[i], r0[j], r1[j], r1[i]])
            f[b.tag] = 0; fs.append(f)
    if cap_bottom and len(rings[0]) > 1:
        f = b.bm.faces.new(list(reversed(rings[0]))); f[b.tag] = 0; fs.append(f)
    bmesh.ops.recalc_face_normals(b.bm, faces=fs)

def head(b, z, r=0.125, x=0.0, y=0.0):
    ret = bmesh.ops.create_uvsphere(b.bm, u_segments=10, v_segments=7, radius=r)
    for v in ret["verts"]: v.co.z += z; v.co.x += x; v.co.y += y

def leg(b, x, y, z1, lean=0.0):
    b.cyl(x, y, 0, z1, 0.075, 0.085, 6, 0)

def person(name, kind):
    """Silhouettes de maquette (~6 tetes), lisibles a 7 mm : on exagere le drape et l'evasement."""
    b = Builder()
    if kind == "tunique":        # homme en tunique courte, jambes visibles
        leg(b, -0.09, 0, 0.62); leg(b, 0.09, 0, 0.62)
        lathe(b, [(0.27, 0.55), (0.25, 0.75), (0.21, 1.0), (0.25, 1.28), (0.27, 1.36), (0.12, 1.44), (0.0, 1.47)])
        head(b, 1.6)
    elif kind == "stola":        # femme en robe longue, palla sur la tete
        lathe(b, [(0.33, 0.0), (0.31, 0.08), (0.24, 0.55), (0.19, 0.95), (0.23, 1.25), (0.22, 1.36),
                  (0.15, 1.46), (0.16, 1.58), (0.13, 1.7), (0.0, 1.76)],
              shift=lambda z: (0.0, -0.03 * max(0.0, z - 1.3)))
    elif kind == "toge":         # homme en toge : pan drape sur une epaule, silhouette asymetrique
        lathe(b, [(0.31, 0.0), (0.29, 0.1), (0.25, 0.6), (0.24, 1.0), (0.29, 1.3), (0.24, 1.42), (0.11, 1.48), (0.0, 1.5)],
              sx=1.05, shift=lambda z: (0.05 * math.sin(min(z, 1.4) / 1.4 * math.pi), 0.0))
        head(b, 1.63)
    elif kind == "manteau":      # voyageur en cape a capuche, un peu voute
        lathe(b, [(0.36, 0.0), (0.33, 0.1), (0.27, 0.6), (0.27, 1.05), (0.28, 1.25), (0.2, 1.42), (0.17, 1.58),
                  (0.12, 1.68), (0.0, 1.72)], sy=0.8, shift=lambda z: (0.0, 0.06 * (z / 1.7) ** 2))
    elif kind == "enfant":       # enfant en tunique, tete plus grosse
        leg(b, -0.07, 0, 0.42); leg(b, 0.07, 0, 0.42)
        lathe(b, [(0.2, 0.38), (0.18, 0.55), (0.15, 0.72), (0.18, 0.88), (0.19, 0.94), (0.09, 1.0), (0.0, 1.02)])
        head(b, 1.13, r=0.12)
    ob = b.finish(name, "M_DA_Aquarelle_Vegetation")
    for p in ob.data.polygons: p.use_smooth = True
    box_uv(ob); return ob

for i, k in enumerate(["tunique", "stola", "toge", "manteau", "enfant"]):
    OTHERS.append(person("SM_DA_Aquarelle_Personnage_0%d" % (i + 1), k))


# ----------------------------------------------------------------- support : feuille, pages, socle
W, D = 112.0, 78.0
bm = bmesh.new()
bmesh.ops.create_grid(bm, x_segments=80, y_segments=56, size=0.5)
for v in bm.verts:
    x, y = v.co.x * W, v.co.y * D
    z = noise.noise(Vector((x * 0.05, y * 0.05, 0.3))) * 0.18
    for (cx, cy, rad, lift) in ((-W / 2, D / 2, 16, 2.6), (W / 2, -D / 2, 10, 1.1)):   # coins qui se soulevent
        d = math.hypot(x - cx, y - cy)
        if d < rad: z += ((1 - d / rad) ** 2) * lift
    v.co = Vector((x, y, z))
me = bpy.data.meshes.new("SM_DA_Aquarelle_Feuille_01"); bm.to_mesh(me); bm.free()
sheet = bpy.data.objects.new("SM_DA_Aquarelle_Feuille_01", me); sc.collection.objects.link(sheet)
me.materials.append(material("M_DA_Aquarelle_Sol"))
for p in me.polygons: p.use_smooth = True
mod = sheet.modifiers.new("epaisseur", 'SOLIDIFY'); mod.thickness = 0.1; mod.offset = -1
bpy.context.view_layer.objects.active = sheet; sheet.select_set(True)
bpy.ops.object.modifier_apply(modifier=mod.name)
sheet.select_set(False)
# UV unique de la feuille (0-1 sur 112 x 78 m) : porte l'encre du sol (TX_DA_Aquarelle_Sol_Ink, dessinee d'apres le plan)
uvl = sheet.data.uv_layers.new(name="UVMap")
for poly in sheet.data.polygons:
    for li in poly.loop_indices:
        co = sheet.data.vertices[sheet.data.loops[li].vertex_index].co
        uvl.data[li].uv = (co.x / W + 0.5, co.y / D + 0.5)
OTHERS.append(sheet)

b = Builder()
for i in range(6):                                 # pages : contours irreguliers, decalees
    ztop = -0.1 - i * 0.36; grow = 0.5 + i * 0.35
    hw, hd = W / 2 + grow, D / 2 + grow
    pts = []
    for side in range(4):
        n_pts = int((W if side % 2 == 0 else D) / 3)
        for k in range(n_pts):
            t = k / n_pts
            if side == 0: x, y, nx, ny = -hw + 2 * hw * t, -hd, 0, -1
            elif side == 1: x, y, nx, ny = hw, -hd + 2 * hd * t, 1, 0
            elif side == 2: x, y, nx, ny = hw - 2 * hw * t, hd, 0, 1
            else: x, y, nx, ny = -hw, hd - 2 * hd * t, -1, 0
            j = (noise.noise(Vector((x * 0.08, y * 0.08, i * 3.1))) * 0.9) + random.uniform(-0.12, 0.12)
            pts.append((x + nx * j + (i % 2) * 0.6 - 0.3, y + ny * j + (i % 3) * 0.4 - 0.4))
    top = [b.bm.verts.new((x, y, ztop)) for (x, y) in pts]
    bot = [b.bm.verts.new((x, y, ztop - 0.32)) for (x, y) in pts]
    fs = [b.bm.faces.new(top), b.bm.faces.new(bot[::-1])]
    for k in range(len(pts)):
        k2 = (k + 1) % len(pts)
        fs.append(b.bm.faces.new([top[k], top[k2], bot[k2], bot[k]]))
    for f in fs: f[b.tag] = 0
    bmesh.ops.recalc_face_normals(b.bm, faces=fs)
    bmesh.ops.triangulate(b.bm, faces=fs[:2])
pages = b.finish("SM_DA_Aquarelle_Pages_01", "M_DA_Aquarelle_Papier"); box_uv(pages); OTHERS.append(pages)

b = Builder()                                      # socle : corniche, fut, plinthe
b.box(0, 0, -4.75, 129, 95, 2.5, 0, top=True, bottom=True)
b.box(0, 0, -5.75, 126, 92, 1.0, 0, top=False, bottom=False)
b.box(0, 0, -56, 124, 90, 50.25, 0, top=False, bottom=False)
b.box(0, 0, -60, 129, 95, 4, 0, top=True, bottom=False)
socle = b.finish("SM_DA_Aquarelle_Socle_01", "M_DA_Aquarelle_Socle"); box_uv(socle); OTHERS.append(socle)


# ----------------------------------------------------------------- sauvegarde + export
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
for ob in BUILDINGS + OTHERS:
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(
        filepath=FBX_DIR + "\\" + ob.name + ".fbx", use_selection=True, object_types={'MESH'},
        apply_unit_scale=True, global_scale=1.0, apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=True, axis_forward='-Z', axis_up='Y',
        use_mesh_modifiers=True, mesh_smooth_type='FACE', use_triangles=False, add_leaf_bones=False)
    print("OK", ob.name, len(ob.data.vertices), "sommets")
print("FIN")
