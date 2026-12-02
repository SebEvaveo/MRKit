# Changelog

Format : [Keep a Changelog](https://keepachangelog.com/fr/1.1.0/), versions [SemVer](https://semver.org/lang/fr/).
Une ligne par changement, rangée par module ; une rupture de contrat = version majeure.

## [Unreleased]

## [0.1.1] - 2026-12-02

- Placement.Table, Colocation : assemblies contraintes par `MRKIT_META_OPENXR` (elles utilisent `SandboxRoom` du module Space) ; un projet sans `com.unity.xr.meta-openxr` compile.
- Socle : `com.unity.addressables` 2.9.0 ajouté aux dépendances (pipeline de build de Studio, vidéos de Video360).
- Rig : assets tiers (XRI Starter Assets, Hands Interaction Demo, XR Hands HandVisualizer) livrés dans le paquet.

## [0.1.0] - 2026-12-02

- Socle : modules (`IMRModule`, `ModuleConfig`, `ModuleDescriptor`), fiche `ExperienceDefinition`, démarrage par étapes et sorties choisies par la fiche.
- Socle : fenêtre `MRKit/Paquet` (état du clone, tirer, commit, tag) et commande « Nouveau module ».
- Platform.Meta, Space, Placement.Table, Net, Colocation, Hands.Physics, Lighting, VR : premiers modules.
- Studio, Studio.RemoteBuild : gestionnaire d'XP, build, optimisation, serveur de build distant.
