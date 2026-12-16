# 03 — Intégration Unity

## Import

- **FBX** : matériaux non importés (`Material Creation Mode = None`), normales importées, pas d'animation /
  caméra / lumière, **UV2 de lightmap générées**.
- **Encre** (`TX_…_Ink`) : réglages de `TX_DA_Aquarelle_Batiments_Ink` (linéaire, Clamp), taille max 1024–2048.
- **Couleur de base d'un perso** (`TX_…_C`) : sRGB, mipmaps, Clamp, aniso 4, taille max 2048.

## Matériaux

Toujours une **copie** d'un matériau modèle (`Materials/`), jamais le modèle lui-même.

| Famille | Modèle | Mode de peinture | Contour |
|---|---|---|---|
| Bâtiment | `M_DA_Aquarelle_Batiment` | VertexPaletteRGB | Texture (`_LineTex` = atlas d'encre) |
| Sol | `M_DA_Aquarelle_Sol` | VertexPaletteRGB | Texture (encre du sol) |
| Végétation | `M_DA_Aquarelle_Vegetation` | VertexPaletteRGB | Aucun + coque (`_HullExtra`) |
| Tranche des feuilles | `M_DA_Aquarelle_Papier` | Aplat, quantité 0 (papier seul) | Aucun |
| Personnage | `M_DA_Aquarelle_Personnage` | **BaseColor** (`_BaseMap`) | Aucun + coque |

### Mode BaseColor (personnages Tripo)

La texture porte traits ET couleurs. Pixels sombres et peu saturés = **encre** (`_BaseInkLum` 0,30, `_BaseInkSat`
0,45, `_BaseInkSoft`) peinte en `_LineColor` ; le reste est **la teinte du lavis**, que l'aquarelle fait varier autour
(`_BaseWashVariation` 0,6 : dilution, granulation, cerne, nuance). Les pixels presque blancs restent papier
(`_BaseColorGain` règle le seuil). `_BaseMap` suit les UV et le tiling de `_LineTex`.
**Piège** : ne pas reconstruire un « pigment pur » depuis la couleur (comme VertexDirectColor) : tout sature (peau
orange, cheveux noirs).

### Coque de contour

`_OutlineWidth` est en **mètres monde** et son tremblement est tiré par sommet : sur un maillage fin, réglages faibles
(perso : largeur ~0,0001, tremblement 0,12), sinon silhouette épaisse et hérissée. Pas de coque sur un objet à normales
à plat (bâtiments) : elle s'ouvre aux angles.

### Personnages animés : espace Objet + pose de repos

Un maillage skinné en espace **Objet** voit ses textures triplanar (pinceau, grain, hachures) glisser sur le corps :
la position lue est celle d'après le skinning. Cocher **« Pose de repos »** : le shader lit alors la position et la
normale de repos dans **UV2 / UV3** du maillage. Les personnages de Tripo Forge (Evabox ≥ 0.34.4) les ont déjà ;
sinon, les écrire sur le maillage (UV2 = sommets, UV3 = normales, en pose de liaison). `M_DA_Aquarelle_Personnage`
est réglé ainsi.

## Lumière

- Réglages de la scène de référence (`DA_Aquarelle_Reference_Lighting.lighting`) : Progressive GPU, **Shadowmask**,
  non directionnel, AO indirect, soleil **Mixed**, tous les objets de la maquette **static** (Contribute GI) et
  recevant la lightmap.
- La lightmap ne porte que l'ambiance + l'AO : le shader en fait un **lavis de contact** (`_AOWashColor`, sous
  `_AOReference` = luminance de la lightmap à découvert, 0,12 ici ; à recaler si l'ambiance change).
- Passe Meta : rebond coloré par le vertex paint ou la couleur de base.
- Après déplacement / ajout d'objets : **rebaker**.

## Échelle

**Racine de maquette à 1** (positions en mètres de table) ; chaque objet porte l'**échelle de sa catégorie**, tenue
dans le profil d'échelle du projet (fiche `_Commun/Documentation~/Echelle_maquette.md`) : maison 0,0122 (1:82),
arbre ~0,0125, personnage 0,0159 (1:63). Un ajustement par situation change la valeur de la catégorie, pas les
instances une par une.

Perso Tripo (GLB ~0,98 m) : le FBX exporté est ramené à ~1,85 m réels (×1,88), puis prend l'échelle personnage.

La scène de référence suit cette convention (remise à plat le 2026-12-07, positions monde inchangées : lightmap et
vertex paint toujours valides).
