"""Encre du sol de la maquette (scene de reference) (TX_DA_Aquarelle_Sol_Ink : noir = encre, blanc = papier).

Dessinee d'apres le plan de la scene (Source~/plan_sol.json, exporte depuis Unity : emprises des batiments, vegetaux),
sur l'UV unique de la feuille (112 x 78 m). Le trait est plus clair que celui des batiments : le sol reste un fond.
python -I da_aquarelle_ground_ink.py <plan.json> <png>
Les rues et le forum sont dans ce script (STREETS, FORUM) : a modifier si la composition change.
"""
import sys, json, math, random
from PIL import Image, ImageDraw, ImageFilter

plan = json.load(open(sys.argv[1])); out = sys.argv[2]
W, D = 112.0, 78.0
N = 2048; SS = 2; NS = N * SS
img = Image.new("L", (NS, NS), 255); dr = ImageDraw.Draw(img)
rnd = random.Random(11)
WIDTH = 2.2     # epaisseur globale (texture vue ~2x reduite a l'ecran)
DARK = 0.8      # 1 = valeurs d'encre telles quelles
BLD = [(a - 0.4, b - 0.4, c + 0.4, d + 0.4) for (a, b, c, d) in plan["buildings"]]
TREES = [(x, z, n) for (x, z, n) in plan["trees"]]

FORUM = (-12.0, -9.0, 15.0, 8.0)                       # x0, z0, x1, z1
STREETS = [                                           # axes des rues (metres maquette), demi-largeur
    ([(-13, -7.5), (-30, -7.8), (-49, -7.2)], 1.7),
    ([(2.3, -9.5), (2.2, -18), (2.6, -27), (1.8, -38)], 1.5),
    ([(-20, -16.5), (-8, -16.2), (12, -16.6), (26, -16.0)], 1.4),
    ([(17.5, -18), (17.3, -4), (17.8, 9)], 1.3),
    ([(-14, 0.5), (-22, 1.5), (-30, 3.0)], 1.0),
]


def px(x, z):
    return ((x / W + 0.5) * NS, (0.5 + z / D) * NS)


def inside(x, z):
    if abs(x) > W / 2 - 4.5 or abs(z) > D / 2 - 4.0: return True      # marge blanche de la feuille
    return any(a <= x <= c and b <= z <= d for (a, b, c, d) in BLD)


def stroke(pts_m, w=1.0, ink=80, wob=0.06, gaps=0.0):
    """Polyligne tremblee en metres ; les morceaux sous un batiment sont sautes."""
    for (x0, z0), (x1, z1) in zip(pts_m, pts_m[1:]):
        L = math.hypot(x1 - x0, z1 - z0); n = max(1, int(L / 0.6))
        prev = None
        for i in range(n + 1):
            t = i / n; x = x0 + (x1 - x0) * t + rnd.uniform(-wob, wob); z = z0 + (z1 - z0) * t + rnd.uniform(-wob, wob)
            cur = (x, z)
            if prev and not (gaps and rnd.random() < gaps) and not inside((prev[0] + x) / 2, (prev[1] + z) / 2):
                dr.line([px(*prev), px(*cur)], fill=int((ink + rnd.randint(-10, 20)) * DARK), width=max(1, round(w * WIDTH * SS * rnd.uniform(0.8, 1.2))))
            prev = cur


def dashes(a, b, dash=(0.7, 1.6), gap=(0.4, 1.1), **kw):
    (x0, z0), (x1, z1) = a, b; L = math.hypot(x1 - x0, z1 - z0)
    if L < 1e-3: return
    ux, uz = (x1 - x0) / L, (z1 - z0) / L; s = rnd.uniform(0, 1)
    while s < L:
        e = min(L, s + rnd.uniform(*dash))
        stroke([(x0 + ux * s, z0 + uz * s), (x0 + ux * e, z0 + uz * e)], **kw)
        s = e + rnd.uniform(*gap)


def pebble(x, z, r, ink=95):
    if inside(x, z): return
    cx, cy = px(x, z); r *= 1.4; rx = r / W * NS; ry = r * rnd.uniform(0.55, 0.85) / D * NS
    dr.ellipse([cx - rx, cy - ry, cx + rx, cy + ry], outline=int((ink + rnd.randint(-10, 20)) * DARK), width=max(1, round(0.9 * WIDTH * SS)))


def offset_line(pts, d):
    res = []
    for i, (x, z) in enumerate(pts):
        a = pts[max(0, i - 1)]; b = pts[min(len(pts) - 1, i + 1)]
        tx, tz = b[0] - a[0], b[1] - a[1]; L = math.hypot(tx, tz) or 1
        res.append((x - tz / L * d, z + tx / L * d))
    return res


# --- forum : double bordure a main levee + dallage clairseme ---
x0, z0, x1, z1 = FORUM
for inset, ink in ((0.0, 70), (0.9, 95)):
    a, b, c, d = x0 + inset, z0 + inset, x1 - inset, z1 - inset
    stroke([(a, b), (c, b), (c, d), (a, d), (a, b)], w=1.3, ink=ink, wob=0.08)
x = x0 + 3.0
while x < x1 - 1:
    dashes((x, z0 + 1.2), (x + rnd.uniform(-0.2, 0.2), z1 - 1.2), dash=(0.8, 2.2), gap=(0.8, 2.5), w=0.8, ink=125)
    x += 3.0
z = z0 + 3.0
while z < z1 - 1:
    dashes((x0 + 1.2, z), (x1 - 1.2, z + rnd.uniform(-0.2, 0.2)), dash=(0.8, 2.2), gap=(0.8, 2.5), w=0.8, ink=125)
    z += 3.0

# --- rues : deux bords en tirets, quelques cailloux sur la chaussee ---
for pts, hw in STREETS:
    for side in (-1, 1):
        e = offset_line(pts, side * hw)
        for a, b in zip(e, e[1:]): dashes(a, b, w=1.0, ink=85)
    for a, b in zip(pts, pts[1:]):
        L = math.hypot(b[0] - a[0], b[1] - a[1])
        for _ in range(int(L * 0.7)):
            t = rnd.random(); o = rnd.uniform(-hw * 0.8, hw * 0.8)
            tx, tz = (b[0] - a[0]) / L, (b[1] - a[1]) / L
            pebble(a[0] + (b[0] - a[0]) * t - tz * o, a[1] + (b[1] - a[1]) * t + tx * o, rnd.uniform(0.12, 0.3))

# --- cailloux et petits traits au pied des batiments ---
for (a, b, c, d) in BLD:
    if (c - a) * (d - b) < 6: continue          # petites pieces (colonnes, marches)
    per = 2 * ((c - a) + (d - b))
    for _ in range(int(per * 0.25)):
        side = rnd.randrange(4); t = rnd.random(); off = rnd.uniform(0.6, 3.5)
        x, z = [(a + (c - a) * t, b - off), (a + (c - a) * t, d + off), (a - off, b + (d - b) * t), (c + off, b + (d - b) * t)][side]
        if rnd.random() < 0.6: pebble(x, z, rnd.uniform(0.15, 0.4))
        else:
            ang = rnd.uniform(0, math.pi); L = rnd.uniform(0.4, 1.0)
            stroke([(x, z), (x + math.cos(ang) * L, z + math.sin(ang) * L)], w=0.8, ink=110)

# --- touches d'herbe pres des vegetaux : petits V et traits montants ---
for (tx, tz, name) in TREES:
    rad = 9.0 if name.startswith("Bosquet") else 5.0
    for _ in range(int(rad * 3)):
        ang = rnd.uniform(0, 2 * math.pi); r = rnd.uniform(1.5, rad)
        x, z = tx + math.cos(ang) * r, tz + math.sin(ang) * r
        if inside(x, z): continue
        h = rnd.uniform(0.35, 0.7)
        stroke([(x - 0.25, z + h * 0.4), (x, z), (x + 0.2, z + h)], w=0.8, ink=105, wob=0.02)

img = img.filter(ImageFilter.GaussianBlur(0.6)).resize((N, N), Image.LANCZOS)
img.save(out)
print("encre du sol ecrite", out)
