# Bibliothèques du Kit

Code du Kit qui n'est **pas** un module de la fiche : rien à cocher, on pose les composants sur les prefabs ou on les
appelle depuis le code d'un module. Une XP sans code les utilise par ses prefabs et ses données.

## Briques du socle (`Runtime/Core`, asmdef `Evaveo.MRKit.Core`)

Tirées des XP le 2026-12-08 (Glade), sans dépendance.

| Brique | Rôle |
|---|---|
| `Geometry2D` | Tracés et polygones dans un plan : rééchantillonnage, lissage de Chaikin, simplification (Douglas-Peucker), `CleanStroke`, intersections de segments, point dans un polygone, triangulation (oreilles), abscisse curviligne, tangente, hachage déterministe. |
| `PrefabInstancer` | Dessine un prefab de nombreuses fois en GPU instancing (chaque `MeshRenderer` du prefab, ses matériaux et son décalage). `Add` remplit un `Batches`, `Draw` chaque frame. Matériau de remplacement possible (fantôme). Rien n'est fabriqué : le prefab est lu tel quel. |
| `SnapshotHistory<T>` | Annuler / refaire par instantanés JSON d'un état (`JsonUtility`) : `Commit` pour un changement, `Begin` / `Live` / `End` pour un geste (une seule étape), `Cancel`, `Undo`, `Redo`. Un changement sans effet ne crée pas d'étape. |

## UI (`Runtime/Core/UI`, asmdef `Evaveo.MRKit.UI`)

Panneaux, touches 3D, thèmes : voir [UI](UI.md). Ajouts du 2026-12-08, tirés d'Egypte :

- `MRRigReset` : bouton « Ma place » (onglet d'un `MRTabBar` et boutons de manette, B / Y par défaut) qui ramène la
  tête à sa place autour de la table (cap + position à plat, jamais la hauteur). Place = `m_Spot`, sinon la pose du rig
  au démarrage.
- `MRUiLayer` : garde toute la hiérarchie de l'objet sur son calque, y compris ce qui est créé au runtime (touches 3D).

## Behaviour (`Runtime/Modules/Behaviour`)

- **Unités** : `BehaviourProfile` (liste d'étapes partagée par un type d'unité), `BehaviourRunner`, `UnitContext`,
  `UnitMover` (logique pure, testée) ; étapes `GoTo`, `Wander`, `Patrol`, `Follow`, `Flee`, `Wait`, `PlayAnim`, `Loop`,
  `IfHas`, `RandomBranch`, `Work`, `Transport`, `Stop`. Le jeu fournit le monde (`IUnitWorld`) et les chemins
  (`IPathProvider`). Le Kit n'a pas encore le moteur de foule ni le NavMesh du plateau (ils sont dans Classroom).
- **Oiseaux** : `BirdFlocks` (volées en cercles au-dessus d'une maquette, espace local, prefab placé et répété ; aussi
  montrées hors Play, objets non enregistrés, jamais cuits) + `BirdOrbit` (logique pure, testée). Battement d'ailes dans
  le shader (option « Battement d'ailes » de la DA Aquarelle, phase `_Phase` par oiseau).
- **Bateaux** : `BoatRock`, roulis et tangage sur place autour de la rotation posée (testé).

## Poi (`Runtime/Modules/Poi`)

`PoiPoint` (prefab `Prefabs/PF_PoiPoint`) : point lumineux face caméra, halo, ondes, tige, étiquette ; zone de touche sur
toute la hauteur ; couleur du thème (`MRThemePalette`) ou de `SetColor`. Ses matériaux sont **blancs** : la couleur ne
vient que de la teinte (2026-12-08). `PoiSequence` (quels points d'une visite sont montrés), `PoiPath` (pointillés entre
deux points).
`PoiRoute` (2026-12-14) : trajet fixe en tirets entre des points donnés, montré tant que son objet est actif (trajet de l'eau, d'une marchandise).

## Table (`Runtime/Modules/Table`)

Plateau posé sur la vraie table et colocalisation par la table (module de fiche : [Placement.Table](Placement.Table.md)).
Bibliothèque : `TablePlacement`, `TableFit` (table scannée mesurée selon les axes du plateau), `TableLock`,
`TableCorners` (cap donné par deux coins pincés), `TouchSurface` (dessus de table appris au doigt), `TableEdgeDock`
(barres au bord de la table), `TableTopColliders`, `BoardZoom` / `BoardZoomPan` (zoom et déplacement dans la fenêtre de
la table), `BoardZoneMask`, `IRoomSource` (scan hors AR Foundation, ex. PICO).

## Hands (`Runtime/Modules/Hands`)

Mains physiques : module de fiche [Hands.Physics](Hands.Physics.md). Filtres utilisables seuls : `PoseFilter` (One
Euro), `JumpFilter` (2026-12-08, tiré de Glade : gèle un point suivi lors d'un saut de tracking et ne le reprend qu'après
quelques images stables).

## Media, Video360

- `MediaScreen` (vidéo dans une `RenderTexture`), `Narration` (voix off), `StoryCard` / `MRStoryCard` (accueil, fin
  d'une visite).
- `MRVideo360Player` : vidéo 360 en immersion (le passthrough est couvert) ; `Video360State` pour la partager entre
  casques.

## Occlusion

`EnvironmentDepthOcclusion` : la profondeur d'environnement (AR Foundation la publie en globals shader) est écrite dans le
depth buffer par une passe plein écran ; toute géométrie opaque est alors cachée par les objets réels (mains, bras).

## Desktop

Variante navigateur (WebGL) : `DesktopShell` (scène Kit `DesktopShell.unity` + scène de l'XP), `DesktopOrbitRig`
(caméra souris autour du plateau), `DesktopScreenUI` (panneaux du Kit posés à plat à l'écran selon leur `MRPanelLayout`, voir UI.md),
`DesktopStartupHooks`.

## Plateau3D

Maquettes à époques du catalogue Plateau 3D : voir [Plateau3D](Plateau3D.md).
