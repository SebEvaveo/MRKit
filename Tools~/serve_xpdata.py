"""Sert les XP publiées en données (Builds/XpData) avec les en-têtes CORS : le Hub web (WebGL), servi depuis une autre
adresse, ne peut lire manifeste, catalogues et bundles qu'avec eux (multi-support étape 5, 2026-12-09).

    py serve_xpdata.py <dossier> <port>
"""
import sys
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer


class CorsHandler(SimpleHTTPRequestHandler):
    def end_headers(self):
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Access-Control-Allow-Methods", "GET, HEAD, OPTIONS")
        self.send_header("Access-Control-Allow-Headers", "*")
        # Une publication remplace les fichiers sous le même nom : pas de copie périmée dans le navigateur.
        self.send_header("Cache-Control", "no-cache")
        super().end_headers()

    def do_OPTIONS(self):
        self.send_response(204)
        self.end_headers()


def main():
    root = sys.argv[1] if len(sys.argv) > 1 else "."
    port = int(sys.argv[2]) if len(sys.argv) > 2 else 8091
    server = ThreadingHTTPServer(("0.0.0.0", port), partial(CorsHandler, directory=root))
    print(f"Serveur des XP (CORS) : {root} sur le port {port}", flush=True)
    server.serve_forever()


if __name__ == "__main__":
    main()
