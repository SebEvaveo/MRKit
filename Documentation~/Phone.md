# Phone — variante téléphone (Android, ARCore)

Une XP (ou le Hub) tourne sur un **téléphone Android** en réalité augmentée : la caméra du téléphone voit la pièce,
l'utilisateur pose la maquette sur une vraie table, au doigt. Un **APK à part** de celui du casque (`<Id>-Phone-<version>.apk`).
Android seulement pour l'instant (pas d'iOS).

## Comment ça marche

- **Support** `XpPlatform.Phone` : capacités `PlaneDetection`, `LanNet`, `LocalFiles` (pas de rig XR, de scan de pièce,
  de mains ni de profondeur). `XpCli.Doctor(id)` dit « téléphone : jouable / non jouable ». Une XP qui exige les mains
  (Hands.Physics) n'est pas jouable au téléphone.
- **Shell** `Runtime/Modules/Phone/PhoneShell.unity` (scène 0 du build) : session AR, origine et caméra AR du téléphone
  (`ARCameraManager` + `ARCameraBackground`, pose par `HandheldARInputDevice`), plans **horizontaux**
  (`ARPlaneManager`, prefab `PF_PhonePlane`), `ARRaycastManager`, `ARAnchorManager`. Il charge la scène de l'XP (index 1)
  et coupe son rig XR et sa session AR. Panneaux de l'XP à plat sur l'écran (`DesktopScreenUI`, `DesktopMode.FlatScreen`).
- **`PhoneMode`** (socle) : allumé par le shell ; porte la pose choisie (`TablePose`, `TableScale`), `Validated`,
  `BoardHidden`. `TableStep` attend `Validated` (pas de délai, pas de « devant moi ») ; `TablePlacementDriver` pose
  le plateau sur cette pose (ancre AR) et l'échelle. `RoomScan` et l'occlusion ne tournent pas au téléphone.

## Accompagnement de la détection de table

`PhoneTableGuide` (logique pure, testée) + `PhoneTablePlacer` (session AR, plans, gestes) + `PhoneGuideUI` (carte en
bas de l'écran, UI Toolkit) :

| État | Message | Boutons |
|---|---|---|
| Caméra refusée | explication | Ouvrir les réglages |
| Balayer | « Pointe le téléphone vers la table… » + pictogramme animé | Recommencer (après 20 s) |
| Table trouvée | contours surlignés, « Touche-la pour poser la maquette » | — |
| Ajuster | aperçu de la maquette ; pincer = échelle, deux doigts = rotation | Valider, Recommencer |
| Posée | rien (l'XP démarre) ; contours cachés | — |
| Suivi perdu | maquette cachée, « vise à nouveau la table » | Recommencer |

Conseils automatiques (état ARCore / distance) : trop sombre, trop rapide, surface trop unie, trop près, trop loin,
démarrage ; après 20 s sans table, conseil renforcé. Textes : clés `phone.*` de la table « Kit », 5 langues.
**Jamais de plateau deviné** : rien n'est posé sans un toucher, et une perte de suivi cache la maquette.

Réglages (Inspector, objet `XR Origin (Phone)` du shell) : délai avant les conseils renforcés, distances trop près /
trop loin, échelle min / max, tolérance du toucher.

## Build

- `XpBuild.BuildPhone(id)` (cible active Android, paquet `com.unity.xr.arcore` installé) : le temps du build, le
  chargeur XR Android passe d'OpenXR à **ARCore** et « Meta Quest Support » est décochée (rien de Quest dans le
  manifeste), puis tout est remis. Ne consomme pas de version.
- **Hub téléphone** : fiche du Hub avec le support téléphone coché → « Rebuild » dans « Hubs et publication ». Il lit les
  XP publiées pour **Android** : mêmes données que le casque, une seule publication pour les deux.
- `XpBuild.PlayPhone(id)` : shell téléphone en Play dans l'Editor (pas de caméra AR sur PC : contrôle du câblage seulement).

## Limites connues (V1)

- Points d'intérêt : pas encore de toucher direct sur la maquette (les panneaux à plat marchent).
- La bibliothèque du Hub téléphone liste toutes les XP publiées pour Android, y compris celles réservées au casque.
- Pas de colocalisation téléphone ↔ casque.
