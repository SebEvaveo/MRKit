# Evaveo MR Kit — documentation

Socle MR/AR (rig, mains, rayon, panneaux UI Toolkit, démarrage par étapes) et modules optionnels, choisis sur la fiche
de chaque expérience (`ExperienceDefinition`).

## Socle

`Core` (modules, contexte, fiche), `Permissions` (`PermissionQueue`), `Rig`, `UI`, `Flow` (point d'entrée `XpBootstrap`,
contenu `IXpContent`). Le socle ne référence aucun module.

## Modules

- [Platform.Meta](Platform.Meta.md)
- [Space](Space.md)
- [Placement.Table](Placement.Table.md)
- [Net](Net.md)
- [Colocation](Colocation.md)
- [Hands.Physics](Hands.Physics.md)
- [Lighting](Lighting.md)
- [VR](VR.md)
- [Studio](Studio.md)
- [Studio.RemoteBuild](Studio.RemoteBuild.md)

## Écrire un module

`Evaveo.MRKit.Editor.XpCli.NewModule("Foo.Bar", "Contenu", "com.exemple.paquet@1.0.0")` ou fenêtre `MRKit/Paquet`
→ « Nouveau module… ». Voir `CLAUDE.md` à la racine du paquet.
