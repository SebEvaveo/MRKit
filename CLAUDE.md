# Evaveo MR Kit — règles pour les agents IA

Paquet UPM `com.evaveo.mrkit`, namespaces `Evaveo.MRKit.*`. Unity 6, URP, OpenXR + AR Foundation.

## Architecture

- **Socle** (`Runtime/Core`, `Editor/Core`) : `Core`, `Permissions`, `Rig`, `UI`, `Flow`. Il ne référence **aucun** module.
  Un module peut référencer le socle ; deux modules ne se voient que si le graphe le déclare (`ModuleGraph`, tests
  d'architecture). Les découplages passent par des interfaces du socle (`ITextSource`, `ILineLink`, `ISharedSession`,
  `IRoleChoice`, `ICornerTarget`, `IThemePalette`, `ILightmapKeySource`, `IBoardFocus`…).
- **Module** (`Runtime/Modules/<Id>`) : `IMRModule` (`Id`, `Install(MRContext, ICollection<IStartupStep>)`) +
  `ModuleConfig` sérialisé sur la fiche + `ModuleDescriptor` (catalogue) + page `Documentation~/<Id>.md`.
  `Install` enregistre des services et des étapes ; un composant ne se pose que par `MRHost.Ensure<T>()` (idempotent), jamais `AddComponent`.
- **Étapes de démarrage** : chaque sortie possible d'une étape est **choisie par la fiche** (règles de sortie), jamais
  codée en dur.
- **Nouveau module** : `Evaveo.MRKit.Editor.XpCli.NewModule(id, catégorie, paquet)` ou fenêtre `MRKit/Paquet`.
  Jamais à la main.
- **Paquet Unity tiers** : asmdef avec `versionDefines` + `defineConstraints` (`MRKIT_<ID>`), dans **chaque** asmdef du
  module. Le socle ne dépend que des paquets de `package.json`.

## Règles

- **Jamais de modèle 3D fabriqué par script** : tout visuel est un asset (prefab, modèle, matériau) éditable à la main ;
  le code place, oriente, répète ou étire. Pas de `Mesh` construit au runtime.
- Réglages = champs sérialisés visibles dans l'Inspector ; changement de format = `ModuleConfig.CurrentVersion` + `Upgrade`.
- Autorisations Android : uniquement par `PermissionQueue` (une demande à la fois).
- Jamais `Assets/Plugins/Android/AndroidManifest.xml` : post-processeur `IPostGenerateGradleAndroidProject`.
- Stack : `com.unity.xr.meta-openxr` + AR Foundation ; **jamais** OVR (`OVRManager`, `OVRSpatialAnchor`) ni MRUK.
- Texte TextMeshPro : passer par `ArabicShaper.ForTmp` (module Localization) ; panneaux en UI Toolkit.
- Aucun secret, hôte, jeton ni chemin de poste dans le paquet ; `Tools~/Check-Secrets.ps1` tourne avant chaque push.
- Aucun chemin d'un projet hôte (`Assets/...`) dans le code du paquet : `MRKitPaths.Root` pour le paquet.

## Travailler

- `git pull` avant ; une ligne de `CHANGELOG.md` par changement ; commit + push du paquet (distant GitHub `SebEvaveo/MRKit`, `main` ; `Tools~/Check-Secrets.ps1 -RepoPath <paquet>` d'abord), puis commit du projet hôte.
- Panneaux d'une XP : attachés au plateau (`MRPanelAnchor.AttachToEdge`), jamais à la tête ; billboard seulement en option.
- Commandes : `unity command eval '<C#>'` ; tout ce qui recompile : `unity command eval --detach '…'`, puis attendre.
- Tests : `unity command run_tests --mode EditMode --filter Evaveo.MRKit` ; console à 0 erreur / 0 warning.
- Version : `package.json` et tag `vX.Y.Z` identiques (fenêtre `MRKit/Paquet` → Taguer).
