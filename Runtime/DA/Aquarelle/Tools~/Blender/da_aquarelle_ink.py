"""Dessin a l'encre de l'atlas des batiments (scene de reference) (TX_DA_Aquarelle_Batiments_Ink, noir = encre, blanc = papier).

Lit Source~/ilots_encre.json ecrit par da_aquarelle_models.py (ilots en metres locaux u, v + position en px).
python -I da_aquarelle_ink.py <json> <png>
Trait a la main : lignes legerement tremblees, interrompues, epaisseur variable. Rendu en 2x puis reduit.
"""
import sys, json, math, random
from PIL import Image, ImageDraw, ImageFilter

src, out = sys.argv[1], sys.argv[2]
D = json.load(open(src))
A = D["atlas"]; S = D["scale"]
SS = 2                      # sur-echantillonnage
N = A * SS
img = Image.new("L", (N, N), 255)
dr = ImageDraw.Draw(img)
rnd = random.Random(7)
WIDTH = 2.0    # epaisseur globale (lisible a la distance de vue)
DARK = 0.55    # encre plus sombre (0 = noir)

HOUSE, PODIUM, COLUMN, HALL, YARD, STEP, ROOF = 1, 2, 3, 4, 5, 6, 7


def to_px(isl, u, v):
    """metres locaux -> pixels de l'image (y vers le bas)."""
    return ((isl["x"] + u * S) * SS, (A - (isl["y"] + v * S)) * SS)


def stroke(isl, u0, v0, u1, v1, w=1.3, ink=30, wob=0.35, gaps=0.0):
    """Trait tremble entre deux points (metres). w en px finaux, wob en px finaux, gaps = proba de trou."""
    a = to_px(isl, u0, v0); b = to_px(isl, u1, v1)
    L = math.hypot(b[0] - a[0], b[1] - a[1])
    if L < 1: return
    n = max(2, int(L / (6 * SS)))
    nx, ny = -(b[1] - a[1]) / L, (b[0] - a[0]) / L
    ph = rnd.random() * 6.28; fr = rnd.uniform(0.6, 1.4)
    pts = []
    for i in range(n + 1):
        t = i / n
        o = (math.sin(ph + t * fr * L / (40 * SS)) * 0.6 + rnd.uniform(-0.4, 0.4)) * wob * SS
        pts.append((a[0] + (b[0] - a[0]) * t + nx * o, a[1] + (b[1] - a[1]) * t + ny * o))
    for i in range(n):
        if gaps and rnd.random() < gaps: continue
        ww = max(1, round(w * WIDTH * SS * rnd.uniform(0.8, 1.15)))
        dr.line([pts[i], pts[i + 1]], fill=max(0, int(ink * DARK) + rnd.randint(-8, 15)), width=ww)


def fill(isl, u0, v0, u1, v1, ink=60):
    a = to_px(isl, u0, v0); b = to_px(isl, u1, v1)
    x0, x1 = sorted((a[0], b[0])); y0, y1 = sorted((a[1], b[1]))
    dr.rectangle([x0, y0, x1, y1], fill=ink + rnd.randint(-10, 20))


def rect(isl, u0, v0, u1, v1, w=1.2, ink=30):
    for (p, q) in (((u0, v0), (u1, v0)), ((u1, v0), (u1, v1)), ((u1, v1), (u0, v1)), ((u0, v1), (u0, v0))):
        stroke(isl, p[0], p[1], q[0], q[1], w=w, ink=ink, wob=0.2)


inset = 3.5 / S             # trait tremble, rentre dans l ilot
BAND = 8.0                  # px : bande d encre sur l arete (marge entre ilots = 10 px)
for isl in D["islands"]:
    w, h, tag, kind = isl["w"], isl["h"], isl["tag"], isl["kind"]
    if w * S < 2 or h * S < 2: continue
    cu, cv = w / 2, h / 2

    # --- contour de l'ilot ---
    # 1) bande d'encre droite CENTREE sur l'arete : couvre l'arete du modele et deborde dans la marge entre
    #    ilots, pour que le filtrage (bilineaire, mips) ne ramene jamais le blanc de la marge sur une couture.
    band = int(BAND * SS)
    for (u0, v0, u1, v1) in isl["edges"]:
        a = to_px(isl, u0, v0); b = to_px(isl, u1, v1)
        dr.line([a, b], fill=int(12 * DARK), width=band)
        for c in (a, b): dr.ellipse([c[0] - band / 2, c[1] - band / 2, c[0] + band / 2, c[1] + band / 2], fill=int(12 * DARK))
    # 2) trait tremble par-dessus, un peu rentre : bord interieur irregulier, comme a main levee
    for (u0, v0, u1, v1) in isl["edges"]:
        def ins(u, v):
            du, dv = cu - u, cv - v; L = math.hypot(du, dv) or 1
            return u + du / L * inset, v + dv / L * inset
        p, q = ins(u0, v0), ins(u1, v1)
        stroke(isl, p[0], p[1], q[0], q[1], w=2.0, ink=12)

    if kind == "roof":
        # rangs de tuiles : traits dans la pente, tous les 0,45 m ; egout plus appuye
        u = 0.25 + rnd.uniform(0, 0.2)
        while u < w - 0.15:
            stroke(isl, u, 0.08, u + rnd.uniform(-0.05, 0.05), h - 0.08, w=1.0, ink=55, gaps=0.12)
            u += 0.45 * rnd.uniform(0.85, 1.15)
        stroke(isl, 0, 0.22, w, 0.22, w=2.4, ink=15)
        # quelques rangs horizontaux (recouvrement des tuiles)
        v = 1.1
        while v < h - 0.4:
            stroke(isl, 0.1, v, w - 0.1, v, w=0.8, ink=90, gaps=0.45)
            v += rnd.uniform(0.9, 1.4)
        continue

    if kind == "cyl":
        # cannelures de colonne
        u = 0.12
        while u < w:
            stroke(isl, u, 0.25, u, h - 0.3, w=0.9, ink=70, gaps=0.15)
            u += 0.22
        stroke(isl, 0, h - 0.25, w, h - 0.25, w=1.2, ink=40)   # chapiteau
        stroke(isl, 0, 0.2, w, 0.2, w=1.2, ink=40)             # base
        continue

    if kind in ("top", "under"):
        if tag in (PODIUM, STEP) and kind == "top":
            # dallage du podium
            v = 1.2
            while v < h - 0.3:
                stroke(isl, 0.2, v, w - 0.2, v, w=0.8, ink=100, gaps=0.5); v += 1.2
        continue

    # --- murs ---
    if tag in (PODIUM, STEP):
        v = 0.3                                   # assises completes
        while v < h - 0.1:
            stroke(isl, 0.05, v, w - 0.05, v, w=0.9, ink=70, gaps=0.08)
            u = rnd.uniform(0, 0.9)
            while u < w - 0.1:                     # joints verticaux
                stroke(isl, u, v - 0.3, u, v, w=0.7, ink=100); u += rnd.uniform(0.8, 1.3)
            v += 0.3
        continue

    if tag == ROOF:                                # pignon : quelques assises clairsemees
        v = 0.5
        while v < h * 0.6:
            stroke(isl, w * 0.3, v, w * 0.7, v, w=0.7, ink=110, gaps=0.6); v += 0.5
        continue

    # appareil de briques en tirets epars, plus dense au pied
    v = 0.35
    while v < h - 0.2:
        dens = 0.75 if v < 1.0 else 0.35
        u = rnd.uniform(0, 1.5)
        while u < w - 0.4:
            if rnd.random() < dens:
                L = rnd.uniform(0.4, 1.1)
                stroke(isl, u, v, min(u + L, w - 0.2), v, w=0.7, ink=105)
            u += rnd.uniform(1.0, 2.6)
        v += 0.35
    # soubassement
    stroke(isl, 0.1, 0.5, w - 0.1, 0.5, w=1.0, ink=60, gaps=0.2)

    base = isl["zmin"]
    ground = base < 0.05 or (tag == HALL and base < 1.3)
    front = isl["normal"][1] > 0.9
    if tag == YARD:
        continue
    # porte en facade
    if front and ground and w >= 3:
        du = w / 2 + rnd.uniform(-w * 0.15, w * 0.15)
        dw, dh = (1.1, 2.1) if tag == HOUSE else (2.2, 3.6)
        fill(isl, du - dw / 2, 0, du + dw / 2, dh, ink=120)
        rect(isl, du - dw / 2, 0, du + dw / 2, dh, w=1.3, ink=25)
    # fenetres
    rows = []
    if tag == HOUSE:
        if h > 2.6: rows.append((1.6, 2.3))
        if h > 5.0: rows.append((4.3, 5.0))
    elif tag == HALL and h > 4:
        rows.append((h - 1.9, h - 0.9))
    for (v0, v1) in rows:
        step = 3.0 if tag == HOUSE else 2.6
        cnt = int((w - 1.0) // step)
        if cnt < 1: continue
        off = (w - (cnt - 1) * step) / 2
        for i in range(cnt):
            u = off + i * step
            if front and ground and v0 < 2.2 and abs(u - w / 2) < 1.4: continue   # pas sur la porte
            fw = 0.55 if tag == HOUSE else 0.8
            fill(isl, u - fw / 2, v0, u + fw / 2, v1, ink=45)

img = img.filter(ImageFilter.GaussianBlur(0.6)).resize((A, A), Image.LANCZOS)
img.save(out)
print("encre ecrite", out, len(D["islands"]), "ilots")
