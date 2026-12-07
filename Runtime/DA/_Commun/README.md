# DA / _Commun — partagé entre toutes les DA

## Documentation (`Documentation~/`)

| Fiche | Rôle |
|---|---|
| `Echelle_maquette.md` | taille des objets sur la table quelle que soit la surface représentée : tailles fixes par catégorie, monuments, budget de surface, vignettes, paysage, air entre bâtiments ; procédure du plateau de test |

## Outils (`Tools~/`)

| Outil | Rôle |
|---|---|
| `Tripo/tripo_image.py` | image-to-image (ChatGPT via Tripo) : concepts 2D. `--model chat_image_2.5_sunburst`, 10 crédits, prompt ≤ 1 800 caractères, **une génération à la fois** (429 sinon). `--task <id>` pour récupérer une génération dont la réponse s'est perdue |
| `Tripo/tripo_multiview.py` | modèles 3D : `run <image ou dossier de vues> <sortie> [--face-limit N] [--texture-quality detailed]`, `fetch <task_id> <sortie>`, `balance` |
| `Blender/tripo_perso_export.py` | GLB de Tripo → `SM_<nom>.fbx` + `TX_<nom>_C.png` : centre, pieds à z = 0, face vers +Y Blender (= −Z Unity) |

Clé Tripo : variable `TRIPO_API_KEY` ou `%USERPROFILE%\.tripo\api_key.txt`. **Jamais dans le dépôt.**

### Pièges Tripo (constatés)

- La doc ment sur `model` : ids datés (`v3.1-20260211`…), pas `tripo-v3.1`.
- Réseau instable : un des serveurs DNS bloque la poignée TLS (les scripts filtrent les adresses mortes). **Le POST
  de génération part même si le suivi échoue** : relever le `task <id>` du journal et faire `fetch`, ne pas relancer.
- image-to-model : GLB ~0,98 m de haut, **décentré**, face vers +X Blender ; texture 4096². Une seule image d'entrée
  (vue de face) suffit pour un perso : Tripo invente le dos et les flancs dans le style du concept.
- Coût : image 10 crédits ; modèle avec `face_limit` 60 crédits ; multivue sans limite 50 crédits.

## À venir

- Import Unity automatique (`Editor/`) : FBX + `_C.png` d'un dossier de sample → réglages d'import, matériau
  copié du modèle de la DA, prefab.
- Assets neutres réutilisables (socle de maquette, pile de feuilles…) quand une deuxième DA en aura besoin.
