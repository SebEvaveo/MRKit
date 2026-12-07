# 01 — Bible de la DA Aquarelle

## L'intention

Une maquette de musée **dessinée puis aquarellée sur un carnet**, posée sur la table. On doit croire à une
illustration en volume : le papier se voit partout, le trait raconte, la couleur ne fait que toucher.

1. **Le papier d'abord.** Canson crème (`_PaperColor` #E2D3AD) avec son grain en relief. Le blanc du papier fait
   la moitié de l'image : murs presque blancs, marges irrégulières, places à peine lavées.
2. **Le trait porte le détail.** Crayon / encre brun-noir (#2B1C14), tremblé, usé par le grain. Tuiles, briques,
   plis, visages, lacets : dessinés, jamais modélisés.
3. **L'aquarelle touche.** Taches qui ne remplissent pas tout, bord plus chargé (cerne), pigment dans les creux du
   papier, variations de charge. Pas d'aplat uniforme.
4. **La lumière est un lavis.** Ombres en lavis gris-mauve + hachures ; occlusion en lavis sépia au pied des murs
   (lightmap baké). Pas de spéculaire, pas de PBR.

## Valeur avant couleur

La lisibilité vient de la **valeur** (clair / foncé) et du trait, pas de la saturation. Test : capture en niveaux de
gris ; les bâtiments doivent se détacher du sol (écart-type de luminance visé ≈ 60 sur la scène de référence).

## Palettes (matériaux modèles)

| Famille | R | G | B | A |
|---|---|---|---|---|
| Bâtiment | terre cuite #C9583A (toits) | ocre #E2B57C (pieds de murs, podiums) | rose #CF8E7A (enduits) | gris #8E8A86 (dessous, faces à l'ombre, tuile vieillie) |
| Sol | herbe désaturée #A3AB80 | terre ocre #DDA56C | rose #D59A88 | bleu eau #8FA3B5 |
| Végétation | vert #6E874F | olive sombre #6F7A3A (côté ombre) | brun #7A5A48 (troncs) | roux #D9874A (un tiers des houppiers) |
| Personnage | couleurs du concept (mode BaseColor), rejouées en lavis | | | |

Règles de peinture : toits plus chargés à l'égout qu'au faîtage ; lavis qui remonte du sol au pied des murs ; le
sol suit l'occupation (terre autour des bâtiments, herbe sous les arbres) ; ne pas superposer deux pigments qui se
mélangent en couleur parasite (bleu + or = vert).

## Proportions et échelle

- Modèles **à taille réelle** (mètres). Dans la scène : **racine de maquette à 1, scale de chaque objet = échelle
  de sa catégorie** (fiche `_Commun/Documentation~/Echelle_maquette.md`). La scène de référence suit cette règle
  depuis le 2026-12-07 (racine `Maquette` à 1, groupes à 1, scale lu directement sur chaque objet).
- Personnages : figurines à grosse tête (≈ 3 têtes de haut, concept `Samples/Perso_Garcon`), silhouette exagérée
  pour rester lisible à quelques millimètres ; ~1,85 m une fois mis à l'échelle de la maquette (×1,88 du GLB Tripo).
- **Tailles sur la table** (mesurées dans `Samples/Scene_Reference`, validées le 2026-12-07) — valeurs de départ
  de la fiche commune `_Commun/Documentation~/Echelle_maquette.md`, **indépendantes de la surface représentée** :

  | Catégorie | Échelle effective | Sur la table |
  |---|---|---|
  | Maison (`SM_DA_Aquarelle_Maison_*`) | 1:82 | 11 à 17 cm de long, 6 à 9 cm de haut |
  | Basilique / monument | 1:75 jusqu'à 35 cm, puis compression (fiche, règle 2) | 45 cm (basilique) |
  | Arbre / bosquet (`Arbre_*`, `Bosquet_*`) | ~1:80 | 9 à 11 cm ; `Tree_01` élancé 14,5 cm |
  | Personnage (`Personnage_*`) | 1:63 | 2,7 cm |

  Échelle effective = le scale de l'objet (racine à 1) : maisons 0,0122, basilique 0,0134, personnages 0,0159.
- **Proportions VR : à valider en casque** (rapport tête / corps, épaisseur minimale de trait à la distance de
  lecture). À compléter ici une fois validé.

## Budgets (Quest)

| Asset | Géométrie | Texture |
|---|---|---|
| Personnage | ≤ 2 000 tris (Tripo `face_limit` 2000 → ~1 500) | couleur de base 4096 générée, importée en 2048 |
| Bâtiment | low-poly, arêtes subdivisées ≤ 1,2 m (pour le vertex paint) | atlas d'encre 2048 partagé par tous les bâtiments |
| Sol (feuille) | ~9 000 sommets (vertex paint) | encre 2048 |
| Lightmaps | Shadowmask, 2000 texels par mètre de table | à réduire pour le Quest (7 × 2048 aujourd'hui) |
