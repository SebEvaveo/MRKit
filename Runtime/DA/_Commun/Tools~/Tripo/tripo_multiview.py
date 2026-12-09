"""Tripo API v3 — multiview-to-model ou image-to-model : upload, lancement, suivi, telechargement.

Cle : variable d'env TRIPO_API_KEY, sinon %USERPROFILE%\\.tripo\\api_key.txt (une ligne).

Usage :
  python -I tripo_multiview.py balance
  python -I tripo_multiview.py run  <dossier_vues | image.png> <dossier_sortie> [--geometry detailed] [--pbr] ...
  python -I tripo_multiview.py fetch <task_id> <dossier_sortie>
  python -I tripo_multiview.py rigcheck <task_id_generation> <dossier_sortie>
  python -I tripo_multiview.py rig <task_id_generation> <dossier_sortie> [--spec mixamo] [--rig-type biped]
Rig (2026-12-08) : routes /animations/rig-check et /animations/rig (SDK Tripo, apiv3), a partir de l'id de la
generation (pas de nouvel envoi d'image). Versions de rig : v1.0-20240301 (biped), v2.5-20260210, v3.0-20260909
(humanoide). spec : tripo | mixamo | actorcore (toutes versions), unity | unreal | vrm (v2.5 / v3.0).
Dossier : vues cherchees en *_{front,left,back,right}.png, front obligatoire. Fichier : image-to-model.
"""
import argparse
import json
import os
import sys
import time
from pathlib import Path

import requests

API = "https://openapi.tripo3d.ai/v3"


# 2026-12-04 : un des serveurs que renvoie le DNS d'openapi.tripo3d.ai accepte la connexion puis ne repond plus
# (poignee TLS bloquee) ; requests ne bascule pas sur l'adresse suivante. On teste chaque adresse une fois
# (TLS en 4 s) et on ne garde que celles qui repondent.
import socket as _socket, ssl as _ssl
_HOST = "openapi.tripo3d.ai"; _GOOD = {}
_orig_gai = _socket.getaddrinfo


def _alive(ip):
    if ip not in _GOOD:
        try:
            with _socket.create_connection((ip, 443), timeout=4) as s:
                s.settimeout(4)
                with _ssl.create_default_context().wrap_socket(s, server_hostname=_HOST):
                    _GOOD[ip] = True
        except OSError:
            _GOOD[ip] = False
    return _GOOD[ip]


def _gai(host, *a, **k):
    res = _orig_gai(host, *a, **k)
    if host == _HOST:
        ok = [r for r in res if _alive(r[4][0])]
        return ok or res
    return res


_socket.getaddrinfo = _gai
VIEWS = ("front", "left", "back", "right")


def api_key():
    key = os.environ.get("TRIPO_API_KEY")
    if not key:
        f = Path.home() / ".tripo" / "api_key.txt"
        if f.exists():
            key = f.read_text(encoding="utf-8").strip()
    if not key:
        sys.exit("Pas de cle : definir TRIPO_API_KEY ou creer ~/.tripo/api_key.txt")
    return key


_S = requests.Session()     # connexion gardee ouverte : pas de nouvelle poignee TLS (qui cale) a chaque appel


def call(method, path, **kw):
    if method == "POST" and path.startswith(("/generation", "/animations")):
        # la commande est PAYEE meme si la reponse se perd : on la passe sur une connexion chaude, verifiee juste avant
        for i in range(10):
            try:
                _S.get(API + "/account/balance", headers={"Authorization": f"Bearer {api_key()}"}, timeout=(5, 20)); break
            except requests.exceptions.RequestException:
                time.sleep(2)
    r = _S.request(method, API + path, headers={"Authorization": f"Bearer {api_key()}"},
                         timeout=(5, 120), **kw)   # connexion 5 s : un des serveurs du DNS peut etre mort (2026-12-04), on passe au suivant
    try:
        body = r.json()
    except ValueError:
        sys.exit(f"{method} {path} -> HTTP {r.status_code} : {r.text[:500]}")
    if r.status_code != 200 or body.get("code") != 0:
        sys.exit(f"{method} {path} -> HTTP {r.status_code} : {json.dumps(body, ensure_ascii=False)}")
    return body["data"]


def upload(png, tries=4):
    """POST /files bloque parfois sans repondre (2026-12-04, ~1 envoi sur 3) : delai court et reprises."""
    for i in range(tries):
        try:
            with open(png, "rb") as fh:
                r = requests.post(API + "/files", headers={"Authorization": f"Bearer {api_key()}"},
                                  files={"file": (png.name, fh, "image/png")}, timeout=(5, 30))
            body = r.json()
            if r.status_code == 200 and body.get("code") == 0:
                return body["data"]["file_token"]
            sys.exit(f"POST /files -> HTTP {r.status_code} : {json.dumps(body, ensure_ascii=False)}")
        except requests.exceptions.Timeout:
            print(f"  envoi {png.name} : pas de reponse, reprise {i + 1}/{tries - 1}", flush=True)
    sys.exit(f"POST /files : {tries} envois sans reponse")


def wait(task_id, every=5):
    last = None
    while True:
        try:
            t = call("GET", f"/tasks/{task_id}")
        except requests.exceptions.RequestException as e:     # coupure reseau : la tache tourne, on reessaie
            print("  reseau :", type(e).__name__, flush=True); time.sleep(3); continue
        state = (t.get("status"), t.get("progress"))
        if state != last:
            print(f"  {time.strftime('%H:%M:%S')}  {state[0]}  {state[1]}%", flush=True)
            last = state
        if t["status"] in ("success", "failed", "cancelled"):
            return t
        time.sleep(every)


def urls(obj, prefix=""):
    """Toutes les URL de l'output, quelle que soit sa forme (champ plat ou imbrique)."""
    if isinstance(obj, dict):
        for k, v in obj.items():
            yield from urls(v, f"{prefix}{k}.")
    elif isinstance(obj, list):
        for i, v in enumerate(obj):
            yield from urls(v, f"{prefix}{i}.")
    elif isinstance(obj, str) and obj.startswith("http"):
        yield prefix.rstrip("."), obj


def download(task, out):
    out.mkdir(parents=True, exist_ok=True)
    (out / "task.json").write_text(json.dumps(task, indent=2, ensure_ascii=False), encoding="utf-8")
    for name, url in urls(task.get("output") or {}):
        ext = Path(url.split("?")[0]).suffix or ".bin"
        dst = out / f"{name.replace('.', '_')}{ext}"
        with requests.get(url, stream=True, timeout=(5, 300)) as r:
            r.raise_for_status()
            with open(dst, "wb") as fh:
                for chunk in r.iter_content(1 << 20):
                    fh.write(chunk)
        print(f"  -> {dst}  ({dst.stat().st_size / 1e6:.1f} Mo)")


def main():
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    sub.add_parser("balance")
    run = sub.add_parser("run")
    run.add_argument("views", type=Path)
    run.add_argument("out", type=Path)
    # L'API attend les ids dates (la doc ecrit "tripo-v3.1", refuse en 1004 le 2026-10-19) :
    # P1-20260311, P2-20260801, v2.5-20250123, v3.0-20250812, v3.1-20260211
    run.add_argument("--model", default="v3.1-20260211")
    run.add_argument("--geometry", default="detailed", choices=["standard", "detailed"])
    run.add_argument("--texture-quality", default="standard",
                     choices=["fast", "standard", "detailed", "extreme"])
    run.add_argument("--no-texture", action="store_true")
    run.add_argument("--pbr", action="store_true")
    run.add_argument("--face-limit", type=int)
    run.add_argument("--seed", type=int)
    fetch = sub.add_parser("fetch")
    fetch.add_argument("task_id")
    fetch.add_argument("out", type=Path)
    check = sub.add_parser("rigcheck")
    check.add_argument("task_id")
    check.add_argument("out", type=Path)
    rig = sub.add_parser("rig")
    rig.add_argument("task_id")
    rig.add_argument("out", type=Path)
    rig.add_argument("--model", default="v3.0-20260909")
    rig.add_argument("--spec", default="mixamo")
    rig.add_argument("--rig-type", default="biped")
    rig.add_argument("--format", default="glb")
    a = ap.parse_args()

    if a.cmd == "balance":
        print(json.dumps(call("GET", "/account/balance"), indent=2))
        return
    if a.cmd == "fetch":
        download(call("GET", f"/tasks/{a.task_id}"), a.out)
        return

    if a.cmd in ("rigcheck", "rig"):
        before = call("GET", "/account/balance")
        if a.cmd == "rigcheck":
            endpoint, body = "/animations/rig-check", {"original_model_task_id": a.task_id}
        else:
            endpoint = "/animations/rig"
            body = {"original_model_task_id": a.task_id, "model": a.model, "spec": a.spec,
                    "rig_type": a.rig_type, "out_format": a.format}
        print("POST", endpoint, json.dumps(body))
        task_id = call("POST", endpoint, json=body)["task_id"]
        print("task", task_id, flush=True)
        a.out.mkdir(parents=True, exist_ok=True)
        (a.out / f"{a.cmd}_request.json").write_text(json.dumps(dict(body, task_id=task_id), indent=2), encoding="utf-8")
        task = wait(task_id)
        after = call("GET", "/account/balance")
        print("status", task["status"], "| credits", task.get("credits_consumed"), "| solde", before, "->", after)
        print("output", json.dumps(task.get("output"), ensure_ascii=False)[:800])
        if task["status"] != "success":
            (a.out / f"{a.cmd}_task.json").write_text(json.dumps(task, indent=2, ensure_ascii=False), encoding="utf-8")
            sys.exit(1)
        download(task, a.out)
        return

    body = {"model": a.model, "geometry_quality": a.geometry,
            "texture": not a.no_texture, "pbr": a.pbr and not a.no_texture}
    if a.views.is_file():                          # une image -> image-to-model
        print(f"upload image {a.views.name}")
        body["input"] = upload(a.views)
        endpoint = "/generation/image-to-model"
    else:                                          # un dossier de vues -> multiview-to-model
        inputs = []
        for v in VIEWS:
            hits = sorted(a.views.glob(f"*_{v}.png"))
            if hits:
                print(f"upload {v:5s} {hits[0].name}")
                inputs.append({v: {"file_token": upload(hits[0])}})
        if not any("front" in i for i in inputs):
            sys.exit("vue front manquante")
        body["inputs"] = inputs
        endpoint = "/generation/multiview-to-model"
    if not a.no_texture:
        body["texture_quality"] = a.texture_quality
    if a.face_limit:
        body["face_limit"] = a.face_limit
    if a.seed is not None:
        body["texture_seed"] = a.seed
    print("POST", endpoint, json.dumps({k: v for k, v in body.items() if k not in ("inputs", "input")}))
    task_id = call("POST", endpoint, json=body)["task_id"]
    print("task", task_id, flush=True)
    a.out.mkdir(parents=True, exist_ok=True)
    (a.out / "request.json").write_text(json.dumps(body, indent=2), encoding="utf-8")

    task = wait(task_id)
    print("status", task["status"], "| credits", task.get("credits_consumed"))
    if task["status"] != "success":
        (a.out / "task.json").write_text(json.dumps(task, indent=2, ensure_ascii=False), encoding="utf-8")
        sys.exit(1)
    download(task, a.out)


if __name__ == "__main__":
    main()
