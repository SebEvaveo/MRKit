# Échelle de maquette

Comment fixer la taille des objets d'une maquette de table, **quelle que soit la surface représentée** (1 km² ou
25 km² sur le même plateau). Fiche commune à toutes les DA ; les valeurs de chaque DA sont dans sa Bible (Aquarelle :
`Aquarelle/Documentation~/01_Bible.md`, section « Proportions et échelle »).

Établie le 2026-12-07 par une démo à cinq plateaux de 1,70 × 1,22 m représentant 25 km² (GalloRomaine,
`GalloRomaine_EchelleTerritoire.unity`, plateau B5), validée par l'infographiste comme **base de départ, à adapter
à chaque situation**. Les chiffres ci-dessous sont des valeurs de départ, pas des constantes.

---

## 1. Le principe : la taille ne dépend pas de la surface

Une maison doit se lire depuis le bord de la table, que le plateau montre un quartier ou un territoire. Sa taille
sur la table est donc **fixée par catégorie d'objet**, d'après une scène validée de la DA, et **ne se calcule pas à
partir de la surface représentée**.

La surface ne règle que trois choses :

1. **combien** d'objets on montre (représentants, pas tous les bâtiments réels) ;
2. **la place** des zones denses (vignettes agrandies) ;
3. **le remplissage** du reste (paysage).

> Essayé et rejeté : une loi qui rétrécit les objets avec l'échelle du terrain (taille ∝ D^0,58, puis × un
> coefficient d'environnement). À 25 km² elle donne des maisons de 5 à 7 cm : « trop petit », alors que les scènes
> de la DA à 11–17 cm sont « nickel ». Garder la même loi avec toutes les quantités réelles fait se chevaucher les
> bâtiments (348 maisons dans une ville de 23 × 17 cm).

### Dans la scène : racine à 1, échelle par catégorie

Positions et objets n'ont plus la même échelle (terrain 1:3471, maisons 1:82, personnages 1:63, monuments
comprimés…) : une échelle unique sur la racine ne correspondrait à aucune et forcerait chaque objet à la compenser.
Donc (décision du 2026-12-07) :

- **Racine de la maquette à l'échelle 1** : les positions sont en **mètres de table**, lisibles telles quelles.
- **Modèles à taille réelle** (FBX en mètres réels, inchangé) : l'immersion 1:1 reste possible.
- **Scale de chaque objet = l'échelle de sa catégorie** (maison `0,0122` = 1:82), uniforme. Les valeurs sont
  tenues **à un seul endroit par projet** (profil d'échelle du projet : une valeur par catégorie), pas réglées à la
  main bâtiment par bâtiment — c'est l'homogénéité qui fait la lisibilité.
- **Ajustement par situation = changer la valeur de la catégorie** dans le profil du projet (maison 0,0135 au lieu
  de 0,0122 = +10 % pour toutes les maisons).
- **Exception sur une instance** (un monument mis en valeur, un objet comprimé par la règle 2) : permise, mais
  assumée et notée dans la doc d'échelle du projet.
- Les réglages en unités du monde (densité de lightmap en texels/unité…) sont **déjà en mètres de table** : ils ne
  changent pas. Ceux exprimés sur le modèle (arêtes subdivisées ≤ 1,2 m réels pour le vertex paint) restent en
  mètres réels.

## 2. Les règles

### 1 — Tailles fixes par catégorie

Prises sur la scène de référence de la DA, **en encombrement sur la table** :

| Catégorie | Aquarelle (valeur de départ) |
|---|---|
| Maison | 1:82 — 11 à 17 cm de long, 6 à 9 cm de haut |
| Arbre | ~10 cm (houppier 7 à 10 cm) ; arbre élancé ~15 cm |
| Personnage | 2,7 cm (1:63) |

Une même taille d'encombrement ne se lit pas pareil selon le **volume** : à boîte égale, une maison trapue à gros
toit paraît plus grosse qu'une maison basse et allongée. Règles de masse pour les modèles :

- hauteur ≥ 0,45 × la longueur ;
- toit ≥ la moitié de la hauteur, débord ≈ 15 % des murs ;
- plan compact (largeur ≥ 0,6 × la longueur).

### 2 — Monuments : à l'échelle des maisons, puis compression douce

Un monument est **à la même échelle que les maisons** tant qu'il fait moins de **35 cm** (taille d'une basilique de
la scène de référence). Au-delà, on le comprime pour qu'il tienne sur la table **sans perdre la hiérarchie** :

```
taille sur table = D / 82                     si D ≤ 28,7 m   (≤ 35 cm)
taille sur table = 0,35 m × (D / 28,7 m)^0,25  au-delà
```

(D = plus grande dimension au sol, en mètres réels.) Exemples : temple 34 m → 36 cm ; forum 175 m → 55 cm. Une
compression plus forte (seuil 25 cm) rendait le forum « un peu petit » à côté des maisons.

### 3 — Budget de surface : la ville ne mange pas le plateau

La zone dense (la ville) occupe **au plus la moitié du plateau**, monuments + au moins 6 maisons. Si ça ne tient
pas, **on retire des monuments par ordre de priorité** (fixé par le contenu : forum, temple, …) — on ne les
rétrécit pas. À 25 km² sur 1,70 × 1,22 m : forum et temple restent, théâtre, amphithéâtre, thermes et port sortent.

### 4 — Vignettes et représentants

- Une zone dense (ville, village) est **agrandie en vignette** autour de son centre réel jusqu'à contenir ses
  monuments (50 % d'occupation) et ses maisons. Les positions relatives des zones restent celles du terrain.
- Dans la vignette, on ne pose que des **représentants** : **25 % de surface bâtie**.
- Hors des zones denses, un établissement isolé devient un **petit ensemble** à la taille des maisons (villa =
  ferme de deux maisons + champs), pas un bloc unique agrandi.

### 5 — Le vide se remplit de paysage

Un plateau à moitié vide fait paraître les objets petits. Remplir avec : **forêts serrées** (houppiers jointifs),
**champs** autour des fermes et villages, **haies** le long des routes, **ripisylve** le long des cours d'eau,
bouquets autour des fermes. Repère : ~350 arbres sur un plateau de 1,70 × 1,22 m.

### 6 — Personnages par groupes

Par groupes de 3 à 5, là où la vie se passe (place, entrée de village, cour de ferme), à leur taille fixe.

### 7 — De l'air entre les bâtiments

Au moins **2,5 cm** entre deux bâtiments (et entre un bâtiment et un arbre ou un champ). Sans air, la ville se lit
comme une masse. Un bâtiment peut pivoter d'un quart de tour pour trouver sa place.

## 3. Procédure pour un nouvel environnement

1. Mesurer le plateau (taille de la table) et le territoire à représenter → **échelle du terrain**
   (positions) = largeur du plateau / largeur du territoire.
2. Reprendre les **tailles de la DA** (règle 1) et lister les monuments **par priorité** avec leurs dimensions
   réelles.
3. Construire un **plateau de test** en blocking avec ces règles (modèles de la DA pour maisons, arbres et
   personnages ; monuments en primitives à taille réelle, comprimés par la règle 2).
4. **Le juger au casque**, depuis le bord de la table. Régler les valeurs (tailles, seuil des monuments, budget,
   occupation, air) **pour ce projet** ; noter les valeurs retenues dans la doc d'échelle du projet.
5. Ce qui vaut pour tous les projets remonte dans cette fiche ; ce qui vaut pour une DA remonte dans sa Bible.

## 4. Ce que cette fiche ne règle pas

- La **loupe** (zoom de maquette) et le mode immersion 1:1 : autre sujet, voir la doc d'échelle de chaque projet.
- Le **relief** et la peinture du sol, qui jouent beaucoup dans la perception des tailles : à juger sur le plateau
  de test.
- Les monuments réels de la DA (les essais ont été faits avec des monuments de blocking).
