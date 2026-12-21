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

## Orbites (2026-12-18)

- **`OrbitClock`** (sur le plateau) : horloge commune. Durée montrée = durée de référence montrée × (durée réelle /
  durée réelle de référence) ^ exposant, séparément pour les orbites (défaut : année terrestre = 20 s) et les rotations
  sur soi (jour terrestre = 4 s) ; exposant 0,5 par défaut (Mercure / Neptune : 684 → 26). L'ordre et le sens restent
  ceux du réel. Temps tiré de l'horloge UTC : tous les casques voient la même position sans échange réseau.
- **`OrbitMotion`** (sur l'ancrage d'un astre) : révolution autour d'un centre du même parent (périodes sidérales en
  jours), rotation sur soi du corps (heures, négatif = rétrograde), rotation synchrone (`m_TidalLock`, la Lune),
  inclinaison de l'axe (fixe dans l'espace pendant l'orbite) ; `m_TiltOnly` : inclinés sans tourner (anneau). Le centre
  peut bouger (Lune autour de la Terre). Un objet qui doit accompagner un astre (satellite) prend le même centre et la
  même durée que lui. Ne bouge qu'en Play.
- **`OrbitFocusPause`** (à côté de l'horloge) : le système s'arrête (ralenti doux, `OrbitClock.Hold`) tant qu'un
  astre est visé par un rayon ou qu'une main s'en approche (`m_HandDistance`), pour pouvoir le toucher ; il repart
  `m_ReleaseDelay` après. Chaque casque pause pour lui : après une pause, les astres ne sont plus synchronisés entre casques.
