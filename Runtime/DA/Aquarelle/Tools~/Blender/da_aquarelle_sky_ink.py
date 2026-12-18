"""DA Aquarelle — traits au crayon du ciel peint (texture d'encre : noir = trait, blanc = papier).

Lit <plan.json> ecrit par da_aquarelle_sky.py (nuages, cretes, soleil) : les traits tombent sur les reserves de papier
du vertex paint. Image equirectangulaire (u = azimut, v = elevation), UV0 du dome, champ _LineTex du materiau.
La texture ne sert qu'a la cuisson du cubemap : elle n'entre pas dans le build.

python da_aquarelle_sky_ink.py <plan.json> <TX_Sky_Ink.png>      (Python avec Pillow)
"""
import sys, os, json, math, random
from PIL import Image, ImageDraw, ImageFilter

if len(sys.argv) < 3:
    raise SystemExit("usage : da_aquarelle_sky_ink.py <plan.json> <TX_Sky_Ink.png>")
PLAN, OUT = sys.argv[1], sys.argv[2]
plan = json.load(open(PLAN))

W, H = 8192, 4096; SS = 2; WS, HS = W * SS, H * SS
PXD = WS / 360.0                          # pixels (sur-echantillonnes) par degre
img = Image.new("L", (WS, HS), 255); dr = ImageDraw.Draw(img)
rnd = random.Random(5)
WIDTH = 0.085                             # epaisseur du trait, en degres
DARK = 0.85                               # 1 = noir franc


def wrap(d):
    return (d + 180.0) % 360.0 - 180.0


def px(az, el):
    return (az % 360.0) * PXD, (90.0 - el) * PXD


def vnoise(seed):
    """bruit 1D lisse (somme de sinus a phases aleatoires) pour le tremble et la pression."""
    r = random.Random(seed)
    w = [(r.uniform(0.7, 1.3) * f, r.uniform(0, 6.28)) for f in (1.0, 2.3, 5.1)]
    return lambda t: sum(math.sin(t * a + p) / (i + 1) for i, (a, p) in enumerate(w)) / 1.8


def stroke(pts, w=1.0, ink=1.0, wob=0.06, gaps=0.12):
    """pts en (azimut, elevation) ; trait de crayon : tremble, pression variable, courtes interruptions."""
    if len(pts) < 2: return
    seed = rnd.random() * 1000
    wn, pn = vnoise(seed), vnoise(seed + 7)
    dense = []
    for (a0, e0), (a1, e1) in zip(pts, pts[1:]):
        da = wrap(a1 - a0)
        L = math.hypot(da * math.cos(math.radians((e0 + e1) / 2)), e1 - e0)
        n = max(1, int(L / 0.05))
        for i in range(n):
            t = i / n
            dense.append((a0 + da * t, e0 + (e1 - e0) * t))
    dense.append(pts[-1])
    s = 0.0
    gap_until = -1.0
    prev = None
    for k, (a, e) in enumerate(dense):
        if prev is not None:
            s += math.hypot(wrap(a - prev[0]) * math.cos(math.radians(e)), e - prev[1])
        prev = (a, e)
        off = wob * wn(s * 1.7)
        ee = e + off
        if gaps > 0 and s > gap_until and rnd.random() < gaps * 0.02:
            gap_until = s + rnd.uniform(0.15, 0.6)
        if s < gap_until: continue
        p = 0.55 + 0.45 * (0.5 + 0.5 * pn(s * 0.9))           # pression
        ends = min(1.0, s / 0.4, 1.0)                           # attaque douce
        val = int(255 * (1.0 - DARK * ink * p * ends))
        r = max(1.0, WIDTH * w * PXD * (0.75 + 0.35 * p) / 2)
        x, y = px(a, ee)
        sx = r / max(0.25, math.cos(math.radians(ee)))          # etirement equirectangulaire
        for dxw in (0.0, -WS, WS):
            xx = x + dxw
            if -sx * 2 <= xx <= WS + sx * 2:
                dr.ellipse([xx - sx, y - r, xx + sx, y + r], fill=min(val, img.getpixel((int(min(WS - 1, max(0, xx))), int(min(HS - 1, max(0, y)))))))


# --- nuages
for c in plan["clouds"]:
    base, puffs = c["base"], c["puffs"]
    cosb = math.cos(math.radians(base))

    def inside_other(x, y, skip):
        return any(math.hypot(x - px_, y - py_) < pr - 0.12 for j, (px_, py_, pr) in enumerate(puffs) if j != skip)

    xs = []
    for i, (x0, y0, r0) in enumerate(puffs):
        arc = []
        n = max(24, int(r0 * 14))
        start = rnd.uniform(0, 6.28)
        for k in range(n + 1):
            th = start + 6.2832 * k / n
            x = x0 + r0 * math.cos(th); y = y0 + r0 * math.sin(th)
            ok = y > base + 0.15 and not inside_other(x, y, i)
            if ok:
                arc.append((x, y)); xs.append(x)
            elif len(arc) > 1:
                stroke([(c["az"] + ax / math.cos(math.radians(ay)), ay) for ax, ay in arc], w=1.0, ink=0.95); arc = []
            else:
                arc = []
        if len(arc) > 1:
            stroke([(c["az"] + ax / math.cos(math.radians(ay)), ay) for ax, ay in arc], w=1.0, ink=0.95)
    if not xs: continue
    x0, x1 = min(xs), max(xs)
    # base plate, en deux ou trois traits qui se chevauchent un peu
    n = rnd.randint(2, 3); cut = sorted(rnd.uniform(x0, x1) for _ in range(n - 1))
    bounds = [x0 - 0.2] + cut + [x1 + 0.2]
    for a, b in zip(bounds, bounds[1:]):
        m = max(2, int((b - a) / 0.6))
        pts = [(c["az"] + (a - 0.3 + (b - a + 0.6) * t / m) / cosb, base + 0.06 * math.sin(t * 1.7 + a)) for t in range(m + 1)]
        stroke(pts, w=1.1, ink=1.0, gaps=0.0)
    # hachures sous le nuage : traits courts obliques, legers
    hb = 0.18 * (c["top"] - base)
    for k in range(int((x1 - x0) / 0.55)):
        x = x0 + (x1 - x0) * (k + rnd.random() * 0.5) / max(1, int((x1 - x0) / 0.55))
        if rnd.random() < 0.35: continue
        y0 = base + 0.25; L = hb * rnd.uniform(0.4, 1.0)
        stroke([(c["az"] + x / cosb, y0), (c["az"] + (x + L * 0.6) / cosb, y0 + L)], w=0.7, ink=0.45, wob=0.02, gaps=0)

# --- soleil : cercle au crayon en deux traits qui se chevauchent, quelques rayons courts
if "sun" in plan:
    saz, sel, sr = plan["sun"]
    def sun_pt(r, th):
        el = sel + r * math.sin(th)
        return (saz + r * math.cos(th) / math.cos(math.radians(el)), el)
    for k in range(2):
        th0 = rnd.uniform(0, 6.28); span = rnd.uniform(3.6, 4.4)
        rr = sr * (1.0 + 0.03 * k)
        stroke([sun_pt(rr, th0 + span * i / 48) for i in range(49)], w=1.1, ink=0.9, wob=0.03, gaps=0)
    for i in range(12):
        if rnd.random() < 0.3: continue
        th = 6.2832 * (i + rnd.uniform(-0.15, 0.15)) / 12
        r0 = sr + rnd.uniform(1.0, 1.6); r1 = r0 + rnd.uniform(1.2, 2.4)
        stroke([sun_pt(r0, th), sun_pt(r1, th)], w=0.8, ink=0.6, wob=0.02, gaps=0)

# --- collines
far = plan["ridge_far"]; near = plan["ridge_near"]


def run(points, step=6):
    """coupe une crete en traits de longueur variable (le crayon se releve)."""
    i = 0
    while i < len(points) - 1:
        L = rnd.randint(step * 4, step * 14)
        seg = points[i:i + L + 1]
        if len(seg) > 1: yield seg
        i += L + (rnd.randint(1, 4) if rnd.random() < 0.6 else 0)


for seg in run([(a, h) for a, h in far] + [(360.0, far[0][1])]):
    stroke(seg, w=1.0, ink=0.75, wob=0.03)
segs, cur = [], []
for a, h in near:
    if h is None:
        if len(cur) > 1: segs.append(cur)
        cur = []
    else:
        cur.append((a, h))
if len(cur) > 1: segs.append(cur)
for sg in segs:
    for seg in run(sg):
        stroke(seg, w=1.1, ink=0.9, wob=0.03)
    # hachures de pente sous la crete proche
    for a, h in sg[::3]:
        if rnd.random() < 0.5: continue
        L = rnd.uniform(0.4, 1.1)
        stroke([(a, h - 0.15), (a + L * 0.5, h - 0.15 - L)], w=0.6, ink=0.4, wob=0.01, gaps=0)
# bouquets d'arbres sur les cretes : petites boucles
for k in range(46):
    src = far if rnd.random() < 0.55 else [p for p in near if p[1] is not None]
    a, h = src[rnd.randrange(len(src))]
    s = rnd.uniform(0.25, 0.55) * (0.7 if src is far else 1.0)
    for j in range(rnd.randint(1, 3)):
        cx = a + j * s * 0.9
        pts = [(cx + s * 0.5 * math.cos(t / 10 * 6.28 + 3.14), h + s * 0.55 + s * 0.55 * math.sin(t / 10 * 6.28 + 3.14)) for t in range(11)]
        stroke(pts, w=0.8, ink=0.7, wob=0.015, gaps=0)
    stroke([(a + s * 0.45, h + 0.05), (a + s * 0.45, h + s * 0.3)], w=0.7, ink=0.6, wob=0.0, gaps=0)

# --- trainees pres de l'horizon
for k in range(22):
    a = rnd.uniform(0, 360); e = rnd.uniform(4.5, 10.0); L = rnd.uniform(3.0, 11.0) * (1.0 - (e - 4) / 12)
    stroke([(a + L * t / 8, e + 0.08 * math.sin(t)) for t in range(9)], w=0.8, ink=0.4, wob=0.04)

# --- oiseaux
for g in range(6):
    a0 = rnd.uniform(0, 360); e0 = rnd.uniform(14, 30)
    for b in range(rnd.randint(2, 5)):
        a = a0 + rnd.uniform(-2.5, 2.5); e = e0 + rnd.uniform(-1.2, 1.2); s = rnd.uniform(0.35, 0.6)
        stroke([(a - s, e + s * 0.35), (a - s * 0.45, e + s * 0.12), (a, e)], w=0.8, ink=0.8, wob=0.01, gaps=0)
        stroke([(a, e), (a + s * 0.45, e + s * 0.14), (a + s, e + s * 0.4)], w=0.8, ink=0.8, wob=0.01, gaps=0)

out = img.resize((W, H), Image.LANCZOS).filter(ImageFilter.GaussianBlur(0.4))
out.save(OUT, optimize=True)
out.resize((2048, 1024), Image.LANCZOS).save(os.path.splitext(PLAN)[0] + "_ink_apercu.png")
print("OK", OUT)
