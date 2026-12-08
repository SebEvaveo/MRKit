# Diorama — maquette animée

## À quoi ça sert

Composants génériques d'une maquette vivante (repris d'Experis, 2026-12-07). Aucun code d'XP : on les pose sur le prefab
de la maquette et on règle leurs champs.

| Composant | Rôle |
|---|---|
| `SiteBoard` | Racine du site : copie ses matériaux sur un shader de découpe (`m_ClipShader`, `m_ClipTransparentShader`) pour la fenêtre de `BoardZoomPan`, murs coupés, toits suivis, files transparentes sous les panneaux, LOD en fondu. |
| `SiteZone` | Une zone du site (forme, extensions, toit = `HologramLift` du module Content, point, vidéos 360). |
| `PathMover` | Véhicule en boucle sur une suite de points (Catmull-Rom, profil de vitesse, arrêts). |
| `ForkTruck`, `TrailerHitch` | Fourches qui montent / descendent aux arrêts ; remorque attelée. |
| `DioramaCharacter`, `SeatedIK`, `AnimationRate` | Personnages animés, assis (IK), cadence réduite. |
| `NightLight`, `FaceCamera`, `ViewPointer` | Lumières de nuit, halos tournés vers la caméra, utilitaires caméra / souris. |
| `ScreenFlipbook` | Écran animé en planche d'images. |
| `SeasonController`, `SeasonFoliage` | Saisons de la végétation (feuillage, herbe, haies). |

Les noms des globales shader de `SiteBoard` gardent le préfixe historique `_Experis*` (shaders `ExperisSiteClip`).

## Réglages

Aucun sur la fiche : le module ne fait que rendre ses composants disponibles. Les réglages sont les champs de chaque
composant, sur le prefab de la maquette.

## Étapes de démarrage et sorties

Aucune.

## Services

Aucun.

## Paquets requis

Aucun.
