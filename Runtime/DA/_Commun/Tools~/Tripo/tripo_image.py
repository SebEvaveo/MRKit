"""Tripo API v3 -- image-to-image (modeles chat_image = ChatGPT, seedream, banana).

Cle : TRIPO_API_KEY, sinon %USERPROFILE%\\.tripo\\api_key.txt.
Usage :
  python -I tripo_image.py <image.png> <sortie.png> --prompt-file p.txt [--model chat_image_2.5_flare]
                           [--size 2048x848] [--quality medium] [--ref style.png ...]
"""
import argparse
import json
import sys
import time
from pathlib import Path

import requests

sys.path.insert(0, str(Path(__file__).parent))
from tripo_multiview import call, upload  # noqa: E402


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("image", type=Path)
    ap.add_argument("out", type=Path)
    ap.add_argument("--prompt-file", type=Path, required=True)
    ap.add_argument("--model", default="chat_image_2.5_flare")
    ap.add_argument("--size", default="2048x848")
    ap.add_argument("--quality")
    ap.add_argument("--task", help="reprendre une tache deja lancee (pas de nouvelle generation)")
    ap.add_argument("--ref", type=Path, action="append", default=[],
                    help="images de reference supplementaires (image[2], image[3]... dans le prompt)")
    a = ap.parse_args()

    if a.task:
        return fetch(a.task, a.out)
    body = {"model": a.model, "prompt": a.prompt_file.read_text(encoding="utf-8").strip(),
            "size": a.size, "output_format": "png"}
    if a.ref:
        body["inputs"] = [upload(a.image)] + [upload(r) for r in a.ref]
    else:
        body["input"] = upload(a.image)
    if a.quality:
        body["quality"] = a.quality
    task_id = call("POST", "/generation/image-to-image", json=body)["task_id"]
    print("task", task_id, a.model, a.size, a.quality, flush=True)
    fetch(task_id, a.out)


def fetch(task_id, out):
    """Suivi tolerant aux coupures reseau (2026-12-04) : la generation est deja payee, on ne la perd pas."""
    while True:
        try:
            t = call("GET", f"/tasks/{task_id}")
        except requests.exceptions.RequestException as e:
            print("  reseau :", type(e).__name__, "- on reessaie", flush=True); time.sleep(3); continue
        if t["status"] in ("success", "failed", "cancelled", "banned", "expired"):
            break
        time.sleep(4)
    print("status", t["status"], "| credits", t.get("credits_consumed"))
    if t["status"] != "success":
        print(json.dumps(t, indent=2, ensure_ascii=False))
        sys.exit(1)
    url = t["output"]["generated_image_url"]
    out.parent.mkdir(parents=True, exist_ok=True)
    for i in range(6):
        try:
            out.write_bytes(requests.get(url, timeout=(5, 300)).content); break
        except requests.exceptions.RequestException as e:
            print("  telechargement :", type(e).__name__, flush=True)
    print("->", out)


if __name__ == "__main__":
    main()
