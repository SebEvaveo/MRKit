# Changelog

Format : [Keep a Changelog](https://keepachangelog.com/fr/1.1.0/), versions [SemVer](https://semver.org/lang/fr/).
Une ligne par changement, rangée par module ; une rupture de contrat = version majeure.

## [Unreleased]

## [0.2.2] - 2026-12-02

- Rig : assets tiers compatibles avec les exemples XRI / XR Hands importés par le projet hôte : assemblies renommées `Evaveo.MRKit.ThirdParty.*` (types des événements des prefabs suivis), scripts d'auto-import d'exemples (`*SampleProjectValidation`) retirés (ils importaient les exemples Unity en double et cassaient la compilation), menu « Refresh Materials » sous `Assets/MRKit`, `ComponentLocatorUtility` (interne à XRI) remplacé.
- Socle Editor : avertissement au chargement si le générateur de texte avancé de UI Toolkit est coupé, menu `MRKit/Activer le texte avancé (UI Toolkit)`.
- Tests : `ThirdParty_DoesNotCollideWithUnitySamples`.

## [0.2.1] - 2026-12-02

- Localization : vrai module « Langues » (`LocalizationConfig`, `MD_Localization`, page de doc) : langue de départ, tables de l'XP attendues par l'étape `languages` (sortie `skip`) ; l'onglet Langues n'apparaît plus que pour les XP qui ont le module.

## [0.2.0] - 2026-12-02

- Socle : `MRHost.Ensure<T>()` ; Placement.Table, Net, Colocation posent leurs composants par lui (un `Install` rejoué ne duplique plus `SandboxTableDriver`, `NetSessionRunner`, `ColocationRunner`).
- Socle (rupture) : `StartupPipeline` refuse toute règle de sortie qui nomme une sortie non déclarée, même à côté d'une bonne (exception au lieu de `Problems`, retiré).
- Socle : sortie `StepExit.Back` (« back ») gérée par le pipeline : l'étape précédente recommence, la scène n'est plus rechargée.
- Colocation (rupture) : `ColocStep` sans action « back » ; rôle et table lus par `MRContext.Get` (module Net / Placement.Table absent = erreur, plus de repli silencieux sur Solo).
- Flow (rupture) : `WelcomeStep`, `WelcomeProgress` et `XpBootstrap.Flow` retirés ; lire `XpBootstrap.Pipeline`.
- Fichiers asmdef renommés comme leurs assemblies (`Evaveo.MRKit.*.asmdef`), GUID gardés.
- Rig (rupture) : shaders préfixés `MRKit/Rig/…` et `MRKit/ThirdParty/…` (plus de collision avec les samples XRI d'un projet).
- Rig : scènes de démo tierces, lightmaps `.exr` et assets que rien n'utilise retirés (223 fichiers, ~26 Mo).
- Studio : page « Fiche » du Gestionnaire d'XP par rubriques (Identité, Thème, Contenu, Démarrage), sans les réglages des modules (onglet Modules) ni la version (onglet Build) ; boutons « Documentation » retirés.
- Contrôle de secrets : toute IP privée (10/8, 172.16/12, 192.168/16) et le port du serveur de build ; scripts `.ps1` / `.sh` / `.yml` scannés.
- Tests : `PermissionStep`, `NetModule.Install`, règles de sortie, retour arrière, Done après Fail.

## [0.1.1] - 2026-12-02

- Placement.Table, Colocation : assemblies contraintes par `MRKIT_META_OPENXR` (elles utilisent `SandboxRoom` du module Space) ; un projet sans `com.unity.xr.meta-openxr` compile.
- Socle : `com.unity.addressables` 2.9.0 ajouté aux dépendances (pipeline de build de Studio, vidéos de Video360).
- Rig : assets tiers (XRI Starter Assets, Hands Interaction Demo, XR Hands HandVisualizer) livrés dans le paquet.

## [0.1.0] - 2026-12-02

- Socle : modules (`IMRModule`, `ModuleConfig`, `ModuleDescriptor`), fiche `ExperienceDefinition`, démarrage par étapes et sorties choisies par la fiche.
- Socle : fenêtre `MRKit/Paquet` (état du clone, tirer, commit, tag) et commande « Nouveau module ».
- Platform.Meta, Space, Placement.Table, Net, Colocation, Hands.Physics, Lighting, VR : premiers modules.
- Studio, Studio.RemoteBuild : gestionnaire d'XP, build, optimisation, serveur de build distant.
