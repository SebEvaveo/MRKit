# Studio

## À quoi ça sert

Outils d'éditeur : gestionnaire d'XP (fiche, modules, build, optimisation), versions et budgets de l'APK.

## Réglages

`m_ProductName`, `m_PackageId`, `m_Icon`, `m_AppVersion`, `m_VersionCode`, `m_AutoIncrement`, budgets (`m_BudgetRenderers`, `m_BudgetTriangles`, `m_BudgetTextureMB`, `m_TargetFps`).

## Étapes de démarrage et sorties

Aucune (éditeur seulement).

## Services

`XpCatalog`, `XpBuild`, `XpCli` (retours « OK … » / « ERREUR … »), `IXpBuildCheck`.

## XP en données pour le Hub (APK unique)

- `XpDataPublisher.Publish(id)` publie les bundles d'une XP pour la bibliothèque du Hub, `XpBuild.BuildDefault("Hub")`
  builde l'APK unique. Garde-fous : dépendances manquantes, catalogue qui chargerait depuis l'APK, thème cassé
  (`BrokenStyles` : `@import` introuvable) → refus.
- **Hub avec des XP déjà dedans** (variante, 2026-12-23) : `XpBuild.BuildHubWith("Hub", XrHeadset.Pico, "Egypte,Rome")` →
  `Builds/Hub/Hub-Pico-Embarque-<version>.apk`, même paquet que le Hub (il le remplace sur le casque). Le build prend les
  XP **telles que publiées** sur le serveur de la fiche (`DataUrl`) : publier d'abord, builder ensuite. Refus si une XP n'est
  pas publiée, incomplète ou incompatible avec le code. Au lancement, elles sont « Incluses dans le Hub » (rien à
  télécharger, pas de suppression) ; les autres XP se téléchargent, et une publication plus récente d'une XP embarquée
  aussi (hors ligne, la version embarquée reste jouable). Taille de l'APK : Hub + données (≈ 300 Mo + chaque XP).
  Serveur éteint : dernier paramètre `local` à `true` = XP publiées sur ce PC (`Builds/XpData`) ; leur numéro doit dépasser
  celui du serveur (`XpDataPublisher.Publish(id, numéro)`), sinon le Hub en ligne préfère celle du serveur.
  Serveur de build : projet du Hub, `method` = `Evaveo.MRKit.Editor.XpBuild.BuildHubWith`, `args` = `["Hub","Pico","Id1,Id2"]`.
- **Textes** : les tables de langues de l'XP (sous son dossier) partent dans son groupe de données à la publication ; changer un texte = republier l'XP, pas le Hub. Les locales (langues disponibles) restent dans le Hub.
- **Compatibilité avec les Hub plus récents** : la publication écrit le contrat de ses données (`XpDataEntry.layout`,
  `TypeLayouts.ForScene` : types sérialisés et leurs champs), le Hub embarque celui de son code
  (`Resources/MRKitTypeLayouts`, `TypeLayouts.ForProject`). Compatible tant que chaque type et champ demandé existe à
  l'identique (`XpData.Missing`) : un Hub plus récent reste compatible, une XP qui utilise un type nouveau demande un
  Hub rebuildé. Publications anciennes : empreinte de code comme avant.

## Plusieurs supports : casque, PC, navigateur

Une même XP (même scène) se joue sur trois supports : **casque** (APK Android), **PC** (exe Windows, souris / clavier)
et **web** (WebGL). PC et web passent par le shell bureau du Kit (`Runtime/Modules/Desktop`, `DesktopShell` : caméra
orbite, panneaux à plat, rig XR coupé), qui reste chargé quand le Hub charge une XP.

- **Supports visés** : champ `BuildConfig.m_Platforms` de la fiche (casque par défaut), case par support dans la page
  Builds du Gestionnaire, ou `XpCli.SetPlatforms(id, "Headset, Desktop, Web")`.
- **Ce qu'un module demande** : `ModuleDescriptor` déclare les capacités exigées (`Requires`, sinon injouable) et celles
  qu'il sait remplacer (`Degrades` + `FallbackNote`, ex. `Net` → solo). Le PC a le réseau local et des fichiers, le web
  rien de tout ça, le casque tout (`PlatformSupport.Provides`). `XpCli.Doctor(id)` affiche « supports : » et compte
  comme problème un module injouable sur un support visé ; publication et build refusent ce support.
- **Pipeline de rendu** : publiée avec celui de sa fiche (module `Lighting`), sinon ses variantes de shader manquent au casque.
- **Publication** : `XpDataPublisher.Publish(id)` publie pour la cible **active** (`Builds/XpData/<BuildTarget>/`, un
  `xps.json` par support) ; `PublishEverywhere(id)` publie sur chaque support visé, même numéro de version, en basculant
  la cible entre deux et en revenant à la fin. **File** `XpDataPublishQueue` (survit aux rechargements ; `Status` /
  `Cancel`) : `BeginJobs(titre, travaux)` prend des publications et des rebuilds de Hub (`JobKind.Publish` /
  `Build`, XP, support), les regroupe par cible (l'active d'abord, les données avant les Hubs) et revient à la cible
  de départ.
- **Builds** : `XpBuild.Build…` (APK), `XpBuild.BuildDesktop(id)` (`Builds/<Id>/Windows-<version>/<Produit>.exe`),
  `XpBuild.BuildWebGL(id)` (`Builds/<Id>/WebGL-<version>`). Sur une fiche « APK unique » ils produisent le **Hub** de ce
  support (même préparation que l'APK : empreintes, code des XP en données). PC et web basculent la cible le temps du
  build (Addressables ne construit que pour la cible active) et ne consomment pas de version.
- **Hub web** : pas de fichiers locaux synchrones dans le navigateur ; la bibliothèque garde ses fichiers en mémoire
  (`IXpDataCache` : `FileXpDataCache` casque / PC, `MemoryXpDataCache` web) et lit les catalogues par URL : en ligne
  seulement. Le serveur des données doit répondre avec les en-têtes CORS du site qui sert le Hub web.
- **Gestionnaire d'XP** (2026-12-09) : deux espaces en haut de la fenêtre.
  - **Expériences** : la liste des XP et, pour celle choisie, Fiche, Modules, **Builds**, Optimisation et les pages
    des modules (Langues, Éclairage…). Builds : le mode de livraison, puis un tableau, une ligne par support (visé,
    jouable / dégradé / injouable, données publiées avec « Publier », dernier build avec « Builder », puis installer /
    tester sur écran / ouvrir / dossier ; le casque a une ligne par marque, Quest et PICO, chacune son APK, `XpBuild.BuildFor`) ; en dessous, le détail de l'APK casque (options, casques branchés,
    vérifications, historique).
  - **Hubs et publication** (tout le projet) : chaque Hub et son dernier build par support (« Rebuild » par case,
    « Rebuild partout ») ; chaque XP en données et sa publication par support (✔ à jour, ⚠ à republier, — jamais), clic
    pour publier une case, « Publier tout ce qui n'est pas à jour », « Tout mettre à jour (données + Hubs) » ; la file
    en cours ; le serveur de données local. Lecture : `XpSupports`.
- **Pièges** : Meta OpenXR n'existe que pour Android et l'Editor ; tout code qui l'utilise est sous
  `#if UNITY_ANDROID || UNITY_EDITOR` (pas `!UNITY_WEBGL` : le build PC ne compilerait pas). Changer de cible réimporte
  tout le projet (long, gourmand en mémoire) ; revenir sur Android avant un build casque.

## Paquets requis

Aucun.
