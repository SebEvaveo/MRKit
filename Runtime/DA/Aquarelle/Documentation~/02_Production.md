# 02 — Production des assets (recettes)

Chaque recette : **entrée → outil → sortie → contrôle**. Ouvrir le sample cité avant de commencer.

## Personnage (sample : `Samples/Perso_Garcon`)

1. **Concept 2D** (humain ou IA, gabarit `Prompts/concept_personnage.md`) : vue de face, A-pose, fond blanc, trait
   crayon brun + couleurs en aplats, sans ombre portée, sans nuancier, cadrage plein pied. C'est **le concept qui fixe
   la DA du perso** : Tripo le respecte et dessine le dos et les flancs dans le même style.
2. **Nettoyage** : retirer nuancier, hachures du sol et papier gris autour du perso (tout ce qui touche la silhouette
   devient du modèle) ; carré blanc 1280 (sample : `Source~/concept_envoye_tripo.png`).
3. **Tripo** (60 crédits) :
   `python _Commun/Tools~/Tripo/tripo_multiview.py run <concept_carre.png> <dossier> --geometry detailed --texture-quality detailed --face-limit 2000`
4. **Contrôle de la texture** avant Unity : rendu 4 vues (face, 3/4, profil, dos). Refuser : ombres peintes fortes,
   dos incohérent, visage déformé.
5. **Export** : `blender -b --factory-startup -P _Commun/Tools~/Blender/tripo_perso_export.py -- <glb> DA_Aquarelle_Perso_<Nom> <dossier Samples/Perso_<Nom>> <blend>`
   → `SM_…fbx` (centré, pieds au sol, face −Z Unity) + `TX_…_C.png`.
6. **Unity** : voir `03_Integration.md` (matériau copié de `M_DA_Aquarelle_Personnage`, `_BaseMap` = la texture).

## Bâtiment (sample : `Samples/Scene_Reference`, modèles `SM_DA_Aquarelle_Maison_*`, `_Basilique_01`)

**Peu de détail, des volumes pleins** (retour de l'infographiste, 2026-12-04) : on lit le bâtiment à quelques
centimètres sur la table. Volumes simples et trapus (règles de masse de `_Commun/Documentation~/Echelle_maquette.md` :
hauteur ≥ 0,45 × longueur, gros toit qui déborde, plan compact). Avant d'ajouter une arête, se demander si l'encre
ou une **arête adoucie (soften : normales lissées)** suffit — pas de chanfrein ni de géométrie pour un détail que le
trait peut porter.

1. `Tools~/Blender/da_aquarelle_models.py` : modèle à taille réelle, pivot au sol, façade (porte) vers −Z Unity ;
   arêtes subdivisées ≤ 1,2 m ; UV en **îlots plans** (un par face plane + étiquette toit / mur / podium / colonne)
   dans un atlas 2048 commun, écrit `ilots_encre.json`.
2. `Tools~/Blender/da_aquarelle_ink.py <ilots_encre.json> <TX_…_Ink.png>` : encre de l'atlas (contours, rangs de tuiles,
   briques en tirets, portes, fenêtres, cannelures, dallage). Bande d'encre **centrée sur l'arête** (sinon la couture
   d'UV tombe sur du blanc) ; textures en Clamp. `WIDTH` / `DARK` en tête du script règlent l'épaisseur.
3. Couleur : vertex paint 4 pigments (palette Bâtiment de la Bible), à la main avec l'outil Vertex Paint d'Evabox
   (profil `VP_DA_Aquarelle`) ou par script. Repeindre ne demande pas de rebake.
   **Par script : canal blanc = papier vierge**, pigment = 1 − valeur. Écrire l'intensité
   telle quelle met les 4 pigments partout (tout vire au brun rouille). Exemple : GalloRomaine `gr_houses.py`.

## Végétation (arbres, bosquets, buissons)

Même modèle que les bâtiments (`da_aquarelle_models.py`), contour **coque** (`_HullExtra`, normales lissées), pas
d'encre texture ; vert + olive côté ombre, un tiers en roux.

## Oiseau en vol (2026-12-08, exemple : `GalloRomaine/Art/Characters/NPC/Bird`)

- Modèle low-poly sans squelette, **avant = +Z, ailes le long de X**, envergure 1 m, trois segments par aile (le
  battement plie l'aile selon |x|). Normales **lissées** : la coque d'encre suit la silhouette sans se fendre.
- Vertex paint en VertexPaletteRGB (masque = 1 − couleur) : dos et ailes en pigment R, ventre en pigment G. Pas d'UV
  utile.
- Matériau : copie de `M_DA_Aquarelle_Vegetation`, contour **Coque** (silhouette à l'encre, ~0,6 mm), case
  **Battement d'ailes** cochée (`_BodyHalf` = demi-largeur du corps, `_WingHalfSpan` = demi-envergure, en unités du
  modèle). Mobile : jamais cuit, ombre temps réel.

## Sol (feuille du carnet)

`SM_DA_Aquarelle_Feuille_01` (feuille qui ondule, UV 0-1) + encre `da_aquarelle_ground_ink.py <plan_sol.json> <png>`,
dessinée d'après le plan de la scène (emprises des bâtiments et arbres exportées de Unity) : bordure, dallage, rues,
cailloux, herbes. **Si la composition change : réexporter le plan, relancer le script.**

## Planche de contrôle Blender

`blender -b <blend> -P Tools~/Blender/da_aquarelle_preview.py -- <png>`.
