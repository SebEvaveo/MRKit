# Sample — Perso_Garcon (personnage Tripo, mode BaseColor)

Garçon gallo-romain : tunique bleue à galon d'or, chemise crème, ceinture et sacoche en cuir, bottes lacées.
**Méthode de référence pour tous les personnages de la DA.**

| Fichier | |
|---|---|
| `SM_DA_Aquarelle_Perso_Garcon.fbx` | 1 536 tris, 0,98 m, centré, pieds au sol, face −Z |
| `TX_DA_Aquarelle_Perso_Garcon_C.png` | couleur de base Tripo 4096 (importée en 2048) : traits + couleurs |
| `M_DA_Aquarelle_Perso_Garcon.mat` | copie de `M_DA_Aquarelle_Personnage`, `_BaseMap` = la texture |
| `Source~/concept.png` | concept de l'utilisateur (trait crayon + aplats) |
| `Source~/concept_envoye_tripo.png` | le même nettoyé (nuancier, hachures du sol, papier gris retirés), carré 1280 |
| `Source~/tripo_requete.json`, `tripo_model.glb` | requête et sortie brute de Tripo |
| `Source~/apercu_texture_tripo.png` | rendu 4 vues de la texture brute |
| `Source~/capture_unity.png` | captures Unity (face, 3/4, dos, plan moyen) |

## Commandes

```
python _Commun/Tools~/Tripo/tripo_multiview.py run Source~/concept_envoye_tripo.png <sortie> --geometry detailed --texture-quality detailed --face-limit 2000
blender -b --factory-startup -P _Commun/Tools~/Blender/tripo_perso_export.py -- <sortie>/model_url.glb DA_Aquarelle_Perso_Garcon <ce dossier> <blend>
```

Coût : 60 crédits Tripo (tâche `6a93df3a-1ea6-4034-bd5f-67ab62e420aa`, 2026-12-04). Dans la scène de référence :
`Maquette/Personnages/PersoGarcon_01..03`, échelle 1,88, static.

## Défauts connus

- Un peu de hachure brune peinte par Tripo à l'arrière des jambes.
- Peau un peu terne dans la scène (papier + ombre + occlusion se cumulent).
- Proportions VR pas encore validées en casque.
