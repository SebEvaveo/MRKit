# Platform.Pico

## À quoi ça sert

Casque PICO 4 / 4 Ultra en réalité mixte. Le scan de pièce PICO (« Scene Capture », fait par l'app système
Room Capture) donne des tables, canapés, chaises en **boîtes 3D étiquetées** et des murs en rectangles, mais le SDK
PICO OpenXR ne les passe **pas** à AR Foundation (seules les ancres y sont). `PicoRoomSource` les lit par l'API
native (`PXR_MixedReality`) et les donne au Kit Table sous ses formes plates (`ScannedTable`, `WallSegment`) :
placement sur la table, mesure, colliders et colocalisation par la table marchent sans changement.

## Réglages

Aucun sur la fiche. Sur `PicoRoomSource` (posé sous la racine du Kit) :

- `Convert Boxes To Unity` (coché) : les boîtes 3D du SDK sont en repère OpenXR, z inversé vers Unity. À décocher
  si les tables apparaissent en miroir.
- `Wall Offset Is Corner` (coché) : le décalage d'un mur est le coin du rectangle (convention `XrRect2Df`). À
  décocher si les murs sont décalés d'une demi-longueur.

Ces deux conventions viennent de la lecture du SDK 1.4.1, **pas encore vérifiées au casque**.

## Étapes de démarrage et sorties

Pas d'étape propre : `com.picovr.permission.SPATIAL_DATA` est ajoutée à `RequiredPermissions` (étape `permissions`,
`PermissionQueue`). `RoomScan` la redemande et lance Room Capture (`StartSceneCaptureAsync`) au lieu du Space Setup.

## Services

`PicoRoomSource` : `IRoomSource` enregistrée dans `RoomSources` (Kit Table), active seulement quand l'extension
`XR_PICO_scene_capture` est là (`PICOSceneCapture.isEnable`) ; ailleurs le Kit reste sur AR Foundation (Meta).

## Paquets requis

`com.unity.xr.openxr.picoxr` ≥ 1.4.0 (SDK PICO OpenXR, symbole `MRKIT_PLATFORM_PICO`). Dans les features OpenXR
Android : PICO Support et Scene Capture.
Dans le projet GodMode : URL Git `https://github.com/Pico-Developer/PICO-Unity-OpenXR-SDK.git#release_1.4.0`, toutes ses
features **décochées** (le projet reste en Quest) ; c'est le build d'une fiche PICO qui les coche le temps du build.

## Build

Un APK par casque (un seul chargeur OpenXR par APK). Sur la fiche, module Studio, champ **Casque** = Pico
(`XpBuild.SetHeadset(id, "Pico")`) : le build décoche les features Meta, coche PICO Support, OpenXR Extensions
(session AR), OpenXR Passthrough (caméra AR), Scene Capture, ancres et manettes PICO 4 / 4 Ultra, puis remet les
réglages. APK `Builds/<Id>/<Id>-Pico-<version>.apk`. `XpBuild.Install(id)` donne à chaque casque branché le dernier APK
de sa marque (fabricant lu par adb). Refusé sans le paquet PICO ou sans ce module sur la fiche.
La validation PICO n'accepte que ses profils de manettes : tous les autres profils d'interaction (mains, regard,
manettes Meta) sont décochés le temps du build. Le SDK PICO lit `Assets/Resources/PXR_PlatformSetting.asset` à chaque
build (`appID` vide accepté) ; il plante si ce fichier manque, le garder dans le projet.

## Limites connues

- Les poses des ancres de scène sont celles de la dernière requête (cache du SDK) ; elle est refaite au réveil et à
  chaque mise à jour du scan.
- Meubles lus : Table, Sofa, Chair (le reste des étiquettes PICO n'a pas de boîte).
- Les modules Space et Table dépendent encore du paquet Meta OpenXR pour compiler : il reste installé dans un projet PICO.

Version minimale du socle : 0.2.2.

## Pincement (2026-12-23)

`PicoAimHands` + `PinchLatch` (logique pure, testée). Le système **ou** la distance pouce-index suffit : pince à
`m_PinchPress` (4,2 cm), lâche à `m_PinchRelease` (5,5 cm), jamais au-delà de `m_PinchOpen` (6,5 cm). Main perdue pendant le
geste : tenu `m_LostHold` (0,2 s). Les liaisons directes aux mains du système (pincement brut, prise à pleine main) sont coupées sur
les actions du rig : une main refermée pour viser tenait « Select » et le pincement suivant ne comptait pas.
