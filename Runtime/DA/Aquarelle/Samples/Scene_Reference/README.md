# Sample — Scene_Reference

`DA_Aquarelle_Reference.unity` : ville gallo-romaine peinte sur un carnet posé sur un socle en bois. **C'est la scène
qui juge la DA** : tout nouvel asset s'y contrôle (`Documentation~/04_Validation.md`).

## Composition

Racine `Maquette` à l'échelle 1 (positions en mètres de table), chaque objet à l'échelle de sa catégorie (maisons
0,0122, personnages 0,0159… : Bible, « Proportions et échelle ») ; modèles en mètres réels. Sur la feuille :
2 temples, une basilique, 18 maisons en îlots, cyprès par paires, arbres ronds, bosquets, buissons, un rocher,
silhouettes de personnages en petits groupes sur le forum, 3 `PersoGarcon` (sample `Perso_Garcon`) ; pile de pages
et socle en bois sous la feuille.

| Dossier | |
|---|---|
| `Models/` | `SM_DA_Aquarelle_*` : maisons, basilique, temple, arbres, bosquets, buisson, rocher, silhouettes de personnages, feuille, pages, socle |
| `Textures/` | encres : atlas des bâtiments, temple, sol |
| `Materials/` | matériaux de la scène (copies des modèles du pack + `_Batiment_Neuf` = atlas commun, `_Socle` = URP Lit bois) |
| `DA_Aquarelle_Reference/` | lightmaps et LightingData (Shadowmask) |
| `Source~/` | `DA_Aquarelle_Reference.blend`, `ilots_encre.json` (atlas des bâtiments), `plan_sol.json` (plan exporté pour l'encre du sol) |

Modèles produits par `Tools~/Blender/da_aquarelle_models.py`, encres par `da_aquarelle_ink.py` et
`da_aquarelle_ground_ink.py`. Temple, cyprès, buisson et rocher : assets d'origine du blocking GalloRomaine (copies).

Pour la regarder en casque : rig XR des samples de l'XR Interaction Toolkit. Après toute modification : rebaker.
