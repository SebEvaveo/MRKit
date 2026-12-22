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

## Ciel (skybox cuite, 2026-12-18 ; exemple : GalloRomaine, ciel de la plongée)

Un dôme peint, cuit en skybox Cubemap par l'outil **Ciel cuit** du Kit (page **Éclairage** du Gestionnaire d'XP,
doc `Documentation~/Lighting.md` du paquet). Le dôme n'entre pas dans le build : seul le cubemap y va.

1. Page Éclairage, section *Ciel de la plongée* : **Créer le ciel…** (fiche `BakedSky_<nom>`, scène de cuisson,
   matériau Skybox/Cubemap ; le soleil est relevé sur la lumière directionnelle du plateau).
2. Peindre le dôme : `blender -b --factory-startup -P Tools~/Blender/da_aquarelle_sky.py -- <BakedSky_<nom>.asset>
   <SM_SkyDome_01.fbx> <plan.json> [fine|aucune]` (sphère 360 × 180, vertex paint palette Ciel, soleil lu dans la
   fiche ; écrit `SkyDome_Paint.json` à côté du FBX). Puis l'encre :
   `python Tools~/Blender/da_aquarelle_sky_ink.py <plan.json> <TX_Sky_Ink.png>` (Pillow ; 8192 × 4096, nuages, soleil,
   crêtes, arbres, oiseaux). FBX et texture directement dans le dossier du ciel.
3. Matériau du dôme : copie de **`M_DA_Aquarelle_Ciel`** (espace Objet, sans hachures = non éclairé, pinceau large
   `_TexScale` 0,7, grain 3 pour éviter la répétition) avec `_LineTex` = l'encre ; palette Ciel : R bleu
   (0,56 0,67 0,78), G gris-mauve, B ocre chaud (0,91 0,64 0,44), A collines bleu-vert. Dôme dans la scène de cuisson
   (champ *Dôme* à la création, ou à la main) ; la fiche reçoit `SkyDome_Paint.json` dans *m_PaintInfo*.
4. **Cuire le ciel**, puis **Brancher sur la plongée**. Le build est refusé si la lumière bouge ou si le dôme change
   sans recuisson.

Rendu visé : bords nets partout comme autour des nuages (pas de dégradé flou), liseré de papier entre les collines et
le ciel, bleu jusqu'au bord du soleil, ocre du soleil qui déborde de son cercle au crayon (le *glow*). Bande ocre à
l'horizon : fine et pâle (`fine`) ou absente (`aucune`).

**Ciel porté par une texture** (équirectangulaire peinte ailleurs, ex. une voie lactée) : pas de dôme à peindre ni à
importer, poser la sphère partagée **`Models/SM_DA_Aquarelle_SkySphere.fbx`** (rayon 1,5 ; UV u = azimut / 360, 0 = +Z)
avec un matériau du projet (Unlit, ou DA_Aquarelle en mode Texture couleur). Le vertex paint, lui, est dans les
sommets : un ciel peint en vertex paint garde son propre maillage. **À l'import d'un dôme : couper « Generate
Lightmap UVs »** (actif par défaut dans le projet) ; sur une sphère dense, ce calcul fige l'Editor.
**Répétition du grain sur un ciel** : le triplanar est en espace Objet ; sur une sphère de rayon 1,5, `_TexScale` 0,7
et grain 3 répètent le motif ~20 fois sur le tour. Sur un ciel : pinceau très large (`_TexScale` 0,07), grain
fin (`_GrainScale` 22, finesse voisine) et nuances larges (`_ColorShiftScale` 0,12) : lavis irréguliers, plus de motif
qui revient (essai SYSTEMESOLAIRE, 2026-12-18 ; à 0,2 / 8 les taches du pinceau revenaient encore).
**Ciel composé (recette retenue, essai SYSTEMESOLAIRE 2026-12-21)** : le bruit du shader seul est uniforme à l'échelle d'un ciel (« générique »). Mode Texture couleur avec **« Texture couleur en triplanar »** (tuile raccordable de lavis doux, sans éclosions, espace Monde, « Casser la répétition » 1) pour la matière, et **« Pigments des sommets par-dessus la texture »** pour la composition : grand lavis bleu nuit, quelques plages claires sous le seuil, taches plus sombres, peints dans Evabox (mode « Pigments sur texture couleur » du profil) sur une sphère dense. Bruit d'eau du mode texture à 0, bords donnés par les pigments (`_EdgeDistortion` ~0,45, `_EdgeStrength` 1). Dans le VP, des rampes douces vers le seuil, jamais de marche entre deux sommets (escaliers).

## Planche de contrôle Blender

`blender -b <blend> -P Tools~/Blender/da_aquarelle_preview.py -- <png>`.
