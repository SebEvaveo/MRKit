# Evaveo MR Kit — documentation

Socle MR/AR (rig, mains, rayon, panneaux UI Toolkit, démarrage par étapes) et modules optionnels, choisis sur la fiche
de chaque expérience (`ExperienceDefinition`).

## Socle

`Core` (modules, contexte, fiche), `Permissions` (`PermissionQueue`), `Rig`, `UI`, `Flow` (point d'entrée `XpBootstrap`,
contenu `IXpContent`). Le socle ne référence aucun module ; les découplages passent par ses interfaces
(`ILightmapKeySource`, `ILightmapPreview`, `IBoardFocus`, `IThemePalette`…).

- [UI](UI.md) : panneaux, touches 3D, thèmes, ancrage au plateau.
- [Bibliothèques](Bibliotheques.md) : briques du socle (`Geometry2D`, `PrefabInstancer`, `SnapshotHistory<T>`) et code
  hors fiche (Behaviour, Poi, Table, Hands, Media, Video360, Occlusion, Desktop).

## Modules de la fiche

- Plateforme : [Platform.Meta](Platform.Meta.md), [Platform.Pico](Platform.Pico.md), [VR](VR.md), [Phone](Phone.md) (téléphone Android, ARCore)
- Espace et table : [Space](Space.md), [Placement.Table](Placement.Table.md), [Colocation](Colocation.md)
- Réseau : [Net](Net.md)
- Mains : [Hands.Physics](Hands.Physics.md)
- Contenu : [Content](Content.md), [Localization](Localization.md), [Diorama](Diorama.md), [Showcase](Showcase.md)
- Rendu : [Lighting](Lighting.md)
- Production : [Studio](Studio.md) (versions, builds, Hub et XP en données), [Studio.RemoteBuild](Studio.RemoteBuild.md)

## Catalogues

- [Plateau3D](Plateau3D.md) : maquettes à époques, points d'intérêt, visite.

## XP sans code et Hub

Une XP = une fiche + des prefabs + des données ; publiée en données, le Hub la télécharge sans être rebuildé
(voir [Studio](Studio.md)). `XpCli.Doctor(id)` signale le code hors du Kit (attention : il ne regarde que la scène
principale de l'XP). Tout changement du Kit demande de rebuilder le Hub.

## Écrire un module

`Evaveo.MRKit.Editor.XpCli.NewModule("Foo.Bar", "Contenu", "com.exemple.paquet@1.0.0")` ou fenêtre `MRKit/Paquet`
→ « Nouveau module… ». Voir `CLAUDE.md` à la racine du paquet.
