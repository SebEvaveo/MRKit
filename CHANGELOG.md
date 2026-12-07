# Changelog

Format : [Keep a Changelog](https://keepachangelog.com/fr/1.1.0/), versions [SemVer](https://semver.org/lang/fr/).
Une ligne par changement, rangée par module ; une rupture de contrat = version majeure.

## [Unreleased]
- Studio : le build du Hub écrit de nouveau son contrat (`MRKitTypeLayouts`) ; sans lui, une XP passée en livraison « Bibliothèque » après le build (Egypte, Rome) était déclarée incompatible (repli sur les empreintes).
- Docs : Studio (XP en données, contrat de compatibilité), CLAUDE.md (distant GitHub, panneaux attachés au plateau, interfaces du socle).
- Lighting : **lumière cuite pilotée de façon générique** — `LightmapVariantDriver` (ex-`EpochLightmaps` de Plateau3D, même GUID : les prefabs migrent seuls) choisit la variante de `PrefabLightmaps` d'après une clé : source `ILightmapKeySource` (socle) ou code de l'XP (`Show`), alias, repli réglable (précédente/suivante/défaut/aucun) ; un seul jeu = `PrefabLightmaps` seul. `CarteBoard` est une source (clé = époque) ; Plateau3D ne dépend plus de Lighting. `PrefabLightmaps.DefaultVariant`. Doc : `Documentation~/Lighting.md`.
- Lighting / Plateau3D (fusion /main/Art/Experis cs:769-773, pt.ravel) : variantes de lightmaps par époque (`PrefabLightmaps` variantes, `EpochLightmaps` sur le plateau, `LightmapVariantCapture` en Editor, tests) ; namespaces passés en `Evaveo.MRKit.*`, Plateau3D.Unity → Lighting (asmdef + `ModuleGraph`).
- Plateau3D : cartel fermé = plus de fil, de poignée ni de colliders dans le monde.
- UI : `MRPanelAnchor` orienté une fois puis **fixe dans le repère de la cible** (ne suit plus le visiteur qui tourne autour) ; billboard en option (`m_FaceViewer`) ; preset **`AttachToEdge`** (pupitre au bord du plateau, incliné, comme Experis) ; `MRBoardFrame.EdgeRotation`, `Bottom`, `HalfSize` ; fil vers un autre point que la cible ; bornes des colliders synchronisées (le bas du panneau se mesurait à l'origine). `XpHub` : bouton en pupitre.
- Poi : zone de touche en capsule sur toute la hauteur (`m_HitRadius`) ; l'étiquette suit le point qui grossit (position dans le repère de la racine) ; billboard en option (`m_FaceCamera`) ; `FullTop`.
- Plateau3D : menu et frise en pupitre au bord (`m_MenuTilt`, `m_TimelineTilt`, billboard `m_PanelsFaceViewer`) ; cartel posé sur la racine du point (plus de tremblement), au-dessus de l'étiquette ; zoom **coupé à l'emprise** (`_GMBoardClip`, shaders DA Aquarelle) et points hors emprise cachés ; `IBoardFocus` « faux nul » de l'Editor écarté.
- DA / Plateau3D (fusion /main/Art/Experis cs:756-766, pt.ravel) : fiche commune « échelle de maquette » (`DA/_Commun/Documentation~/Echelle_maquette.md`), tailles de la DA Aquarelle dans la Bible, scène de référence à racine 1 ; `Plateau3DTools.Check` lit le facteur effectif (échelle dans le prefab × dénominateur), valable pour une racine à 1 comme à 1:dénominateur.
- UI : `MRBoardFrame` mesure par les bornes locales des meshes (la boîte monde d'un plateau tourné, gonflée de 40 %, envoyait les panneaux autour du visiteur) ; `MRPanelAnchor` : bas du panneau posé au-dessus de la cible (`bottomAligned`) et fil jusqu'à elle (`SetTether`).
- Poi : fond de l'étiquette teinté par `_BaseColor` (le sprite URP Unlit ignorait sa couleur : étiquette blanche en casque) ; caméra du rig (XROrigin) pour tourner étiquette et point ; game feel : point bas au repos (`m_IdleHeight`, taille inchangée), monte avec rebond au survol, reste haut et pulse une fois quand il est choisi (`Selected`).
- Plateau3D : cartel au-dessus du point ouvert sans le recouvrir, relié par un fil ; zoom sur le point ouvert (`m_FocusZoom`, `m_FocusToCenter`, ou `IBoardFocus` de la table) et retour à la vue d'ensemble par la croix ; menu et frise attachés à la racine du plateau (immobiles pendant le zoom).
- Flow : **XP en données compatibles avec les Hub plus récents** : la publication écrit le contrat de ses données (`XpDataEntry.layout` : types sérialisés et leurs champs, `TypeLayouts.ForScene`), le Hub embarque celui de son code (`MRKitTypeLayouts`, `TypeLayouts.ForProject`) ; compatible tant que chaque type et champ demandé existe à l'identique (`XpData.Missing`), le reste du code peut changer. Publications anciennes : empreinte comme avant. La bibliothèque montre ce qui manque.
- UI : **thème de l'XP sur tout le Kit** : `MRThemes.Current` (posé par `XpBootstrap`) pris par chaque `MRButtonPanel` à sa création ; palette de la fiche (`MRThemePalette`, `IThemePalette` : primaire, accent, fond) suivie par les éléments 3D, même créés après le démarrage — `PoiPoint` : point, étiquette et puce aux couleurs de l'XP.
- UI : **panneaux attachés au monde** (`MRPanelAnchor`, `MRBoardFrame`, `MRPanelPlacement.Anchored`) : un panneau suit une cible (plateau, point) au lieu de la tête, debout, tourné vers le visiteur, déplaçable. Plateau3D : menu et frise au bord de la maquette côté visiteur, cartel au-dessus du point ouvert (réglages dans l'Inspector).
- Flow : **retour au Hub** (`XpHub`, prefab `Resources/PF_MRHubButton`) : une XP ouverte depuis la bibliothèque montre « Retour au Hub » au coin du plateau ; la scène de l'XP est libérée au retour.
- Studio : **thème cassé refusé au build et à la publication** (`XpDataPublisher.BrokenStyles` / `BrokenStyleImports`) : un `@import url(...)` d'une .uss / .tss vue par la scène ou le thème de la fiche qui ne mène à aucun fichier bloque `XpBuild.Build`, `PublishData` et `Check` (le casque perdait le thème sans un mot).
- Plateau3D : visite (`Plateau3DVisit`, `CartelText`, écrans UXML), `EpochPreview` ; bibliothèque de DA Aquarelle (`Runtime/DA`), depuis la branche Art/Experis.
- Localization : **langues en données** — les langues du projet sont ses locales (métadonnée `KitLanguage` : nom, droite à gauche, polices), ajout / retrait par l'onglet Langues ou `XpLang.AddLanguage` / `RemoveLanguage` (tables de toutes les collections, colonne du Sheet créée à la poussée) ; fiche v2 (`m_Languages`, `m_AuthoredLanguage`, `m_Mode` Choice / Forced / System, `m_Fallback`, `m_Fonts`) ; **chaîne de repli explicite** courante → repli → langue d'écriture → source → clé (fin du repli sur « n'importe quelle langue ») ; rapport des textes manquants (onglet, `XpLang.MissingKeys`, `Doctor` via `IModuleDiagnostic`) au lieu d'un avertissement par clé ; `LocTmp`, `LanguagePicker` limité aux langues de l'XP.

## [0.3.0] - 2026-12-07
- Core : **modules de plateforme selon le casque** (`PlatformModules` : `Register(id, isCurrent, create)`) : une XP en données lancée par le hub prend le module de la plateforme qui tourne (Meta ou PICO, détecté par `OpenXRRuntime.name`), avec les réglages de sa fiche s'il y en a.
- Platform.Pico : **mains** (`PicoAimHands` : rayon et pincement du système, Hand Interaction Profile, repli sur les articulations ; pose du système retenue seulement près du poignet suivi ; état renvoyé après une remise à zéro des périphériques), **sol** (`PicoFloorOrigin`), autorisation `HAND_TRACKING` par la file, réglages PICO du build (suivi des mains, haute fréquence, MR safeguard) ; table du scan lue comme l'exemple de la doc PICO (boîte enfant de l'ancre, rotation de l'ancre), hauteurs recalées sur l'ancre du sol.
- Rig : **les mains suivies passent avant les manettes** (`HandsFirstModality`, à côté du `XRInputModalityManager`) : des manettes posées et suivies ne coupent plus les mains ni ne tirent leurs lasers.
- Rig : rayon lointain allumé par `HandAimRayGuard` à chaque image (visée valide et pas de cible à portée de main, `FarSuppressed` posé par `MRHandProximity`) ; `XpBootstrap` allume le pointage lointain pour toutes les XP (le hub n'avait pas toujours de laser). Laser visible dans le passthrough (`MRKitRayLine`, alpha écrit).
- UI : **bibliothèque de taille fixe** (`MRLibraryPanel` : hauteur = largeur × `m_HeightRatio`, posée au placement ; état sur une ligne, liste et détail qui défilent, progression et boutons fixes en bas) : plus de redimensionnement pendant un téléchargement.
- Localization : texte cherché dans la langue, puis l'anglais, puis toute autre langue chargée qui l'a ; table vide en anglais = ses autres langues chargées (Experis, écrite en français, était vide sur un casque en anglais ou en chinois).
- Table : journal de la hauteur du bas visible du plateau par rapport à son pivot.
- Table : **coupe à la forme d'une zone** (`BoardZoneMask`, shader `Hidden/MRKit/ZoneMask`) : `IBoardFocus.Focus(target, zoom, shape, extensions)`, `BoardZoomPan` cadre la zone dans la fenêtre (`m_ZoneFill`), publie `_GMZoneMaskOn` / `_GMZoneMask` / `_GMZoneWorldToMask` et coupe les murs (`_WallCut`) au-dessus de `m_ZoneWallTop`. Content : `focus.shape` / `focus.extend` (chemins sous l'ancre ou la maquette).
- Flow : **un seul panneau au démarrage** : les sorties de l'étape (Continuer seul, Réessayer…) sont sur le panneau d'accueil thémé ; `MRStatusBar.Muted` tant qu'il est affiché (la barre blanche en double disparaît).
- Studio : l'installation ignore un casque d'une autre marque que l'APK (APK Quest jamais installé sur un PICO, ni l'inverse).
- Platform.Pico : **passthrough allumé par le Kit** (`PicoPassthrough`, posé par le module) au démarrage et au retour au premier plan, sauf en VR complète ; le hub PICO tournait sans voir la pièce.
- Studio : **serveur des XP en données** : menu `MRKit/Données/Lancer le serveur des XP` (`XpDataServer`, fenêtre PowerShell, arrêt par le menu voisin) et script `Tools~/Serve-XpData.ps1` (`-Root`, `-Port` 8091) : sert `Builds/XpData` au hub sur le réseau local.
- Content : effets d'état du Kit, repris des XP (décision 3 de la spec) : `HologramLift` (pièces retirées en hologramme, ex. toit), `HologramAppear` (apparition derrière un front d'hologramme), `BoxCutaway` (coupe balayée d'une boîte, pilote le contrat de propriétés du shader des pièces) ; shader `MRKit/Hologram` (matrice `_HoloSpace` par matériau) ; sélection directe d'un objet de la maquette (`ContentTouchView` : interactable de l'ancrage → `select`, survol → surbrillance de la coupe).
- Content : parcours en pointillés (`PoiPath` de la maquette, entre les points des pas visibles) ; bouton local `mute` des barres (son coupé sur ce casque seulement). Experis en données : bouton Muet sur la barre d'étape.
- Content : cartes (composant `card`, `ContentCardView` sur `MRStoryCard` : titre, message, détail, voix, vidéo, boutons ; `local` = chaque casque la ferme par `dismiss`), clé `xp.card`, actions `openCard` / `closeCard` / `resetTour`, condition `card`. Experis en données : cartes d'accueil et de fin, « Fin du parcours » / « Nouveau parcours ». Shaders de coupe d'Experis : coupe aussi à la fenêtre de `BoardZoomPan` (`_GMBoardClip`).
- Content : **vidéo d'étape figée sur sa première image** corrigée (`ContentMediaView`) : le recalage relançait un saut à chaque image avant que le précédent aboutisse ; il attend maintenant 1,5 s et la première image décodée.
- Content : plusieurs barres de contrôle (`controlPanels`), condition `zoom` ; une barre se reconstruit aussi quand un libellé change (Lecture / Pause). Experis en données : barre d'étape sur le plateau, fiche sans boutons, comme la version livrée.
- Content : fiche avec `subtitle`, `image`, `icon` et icône par chiffre clé (adresses Addressables, `ContentAssets`), légende de média `caption` ; `MRStepPanel` : en-tête icône + titre + sous-titre ; outil Editor `ContentAddressables.Register` (groupe local non compressé créé au besoin).
- UI : **panneaux rétablis** : la police imposée le 2026-12-03 (`Inter-Regular UITK` sur `:root` de `Theme.uss` et police par défaut de `MRPanelTextSettings`) est retirée ; les panneaux reprennent la police par défaut et les thèmes des XP (Experis : verre cyan) s'appliquent de nouveau. À revoir autrement : les textes vides des XP en données dans le Hub, que cette police corrigeait.
- UI : `MRTabBar` : un onglet sans icône porte son libellé sur `Button.text` (les touches 3D de `MRKeyLayer` n'affichaient plus rien).
- Content (étape 6 du pilote) : panneau de contrôle déclaré (`controlPanel` : barre `MRTabBar` de la maquette, boutons `for` presenter / actors, `when`, `active`, `ContentControlView`) ; fiche au thème de la fiche, posée au-dessus du centre du plateau quand une zone est zoomée (sans trait) ; ancrage « . » = la maquette elle-même.
- Content (étape 5 du pilote) : système States (`ContentStateView`) et composant de maquette `StateTarget` (par valeur : objets montrés / cachés, renderers coupés, paramètre d'Animator, teinte par MaterialPropertyBlock, UnityEvent ; état d'entité sur l'ancrage, ou état global nommé).
- Content (étape 4 du pilote) : système Focus (`ContentFocusView`, `FocusSpec`) : `xp.focus` / `xp.zoom` appliqués au zoom de la maquette par l'interface du socle `IBoardFocus` ; `BoardZoomPan` (Table) l'implémente (`Focus(objet, zoom)`, `ResetFocus`).
- Content (étape 3 du pilote) : système Media (`ContentMediaView`) : vidéo d'étape dans la fiche (extrait `start` → `end`, boucle tant que la voix off parle, son baissé, `NarrationMix`), vidéo 360 au lecteur du Kit (maquette et fiche cachées pendant la vidéo), calage sur l'horloge partagée avec tolérance, fin signalée au scénario ; `MediaSpec` (adresses Addressables ou fichiers).
- Content (étape 2 du pilote) : systèmes Poi (`ContentPoiView` : point de la maquette repris ou `PF_PoiPoint` posé, visibilité `PoiVisibility` : séquence, fiche ouverte, thème, invité, condition) et Panel + Quiz (`ContentPanelView`, fiche accrochée au point, réponse locale) ; `PoiSpec` / `PanelSpec` / `QuizSpec` ; table de textes `texts` ; clés `xp.last`, `xp.mpos` ; actions `togglePlay`, `resumeMedia` (pause à la même position sur tous les casques) ; conditions `playing` et négation `!` ; règles choisies au moment du déclencheur.
- UI : `MRStepPanel` (+ `MRStepPanel.uxml`, `PF_MRStepPanel`, styles `mr-step-*`), fiche d'étape générique reprise d'Experis.
- Json : `MiniJsonWriter` (export JSON indenté).
- Content : nouveau module, socle des XP en données (spec `docs/kit/spec-xp-data.md` du projet hôte) : `ContentLoader` (`content.json` → entités, composants, scénario, liste des problèmes), `ScenarioRunner` (déclencheurs → actions, toute action = écriture de clés `xp.*` / `s.*` / `g.*` / `v.*`), `ContentStateRouter` (mode Présentation / Libre), `ContentAuthority`, point d'entrée `DataXpContent` et service `ContentRuntime`.
- Socle : `MiniJson` sort de Plateau3D vers l'assembly `Evaveo.MRKit.Json` (namespace `Evaveo.MRKit.Json`).
- Platform.Pico : nouveau module (PICO 4 / 4 Ultra) : autorisation `SPATIAL_DATA`, scan Scene Capture lu par l'API native du SDK PICO OpenXR (`PicoRoomSource` : tables, canapés, chaises en boîtes 3D, murs) ; Room Capture lancé par `RoomScan`. Conventions de repère à vérifier au casque.
- Studio : casque visé sur la fiche (`BuildConfig.Headset` : Quest ou Pico, `XpBuild.SetHeadset`) ; un APK par casque (`<Id>-Pico-<version>.apk`), `XrHeadsetSwitch` coche les features OpenXR Android du casque le temps du build puis les remet ; build PICO refusé sans SDK PICO ou sans module Platform.Pico ; `Install` donne à chaque casque branché le dernier APK de sa marque.
- Platform.Meta : manifeste `BOUNDARYLESS_APP` seulement quand « Meta Quest Support » est active (pas dans un APK PICO).
- Placement.Table : `IRoomSource` / `RoomSources`, source de pièce hors AR Foundation ; `PlateRoomScan`, `RoomScan` et `TablePlacement` la lisent quand elle est active (sinon AR Foundation, inchangé).
- Studio : livraison par XP sur le module Studio (`XpDelivery` : Standalone, Data = bibliothèque du Hub, Host = APK unique avec `DataUrl`), menu « Livraison » dans l'onglet Build et étiquette APK / HUB / APK UNIQUE dans la liste du Gestionnaire.
- Studio : `XpBuild.PublishData(id)` publie UNE XP pour le Hub (groupe `<Id>-Data` + ses autres groupes `<Id>-…`, son propre catalogue dans `Builds/XpData/<plateforme>/<Id>/`, son entrée dans `xps.json`), `XpDataPublisher.PublishAll` ; garde-fou `XpDataPublisher.Check` / `CheckDependencies` avant toute publication (assets, groupes ou `AssetReference` d'une autre XP, groupe exclu des builds, script sans classe).
- Studio : `XpBuild.CreateSingleApk(id, url)` crée le Hub (XP du Kit, placement sur table, contenu `XpLibraryContent`) ; son build écrit les empreintes du code des XP en données, un `link.xml` qui garde leur code, autorise le HTTP en clair pour une adresse `http://`.
- Socle : fiche `ExperienceDefinition` + `Description` et `Thumbnail` (montrées par la bibliothèque) ; une fiche Host n'exige pas de plateau.
- Flow : `XpLibraryContent` (bibliothèque posée au bord de la table scannée : un catalogue par XP, état, taille, version, Télécharger / Ouvrir / Supprimer, Actualiser, contrôle d'empreinte et des dépendances avant ouverture, hors ligne) et `XpData`.
- UI : `MRLibraryPanel` + `PF_MRLibraryPanel` (touches 3D `MRKeyLayer`, responsive : largeur réglable `Width`, hauteur qui suit le contenu, liste au-dessus du détail en dessous de `m_NarrowBelow`, textes et boutons qui passent à la ligne, liste défilante).

## [0.2.2] - 2026-12-02

- Rig : assets tiers compatibles avec les exemples XRI / XR Hands importés par le projet hôte : assemblies renommées `Evaveo.MRKit.ThirdParty.*` (types des événements des prefabs suivis), scripts d'auto-import d'exemples (`*SampleProjectValidation`) retirés (ils importaient les exemples Unity en double et cassaient la compilation), menu « Refresh Materials » sous `Assets/MRKit`, `ComponentLocatorUtility` (interne à XRI) remplacé.
- Socle Editor : avertissement au chargement si le générateur de texte avancé de UI Toolkit est coupé, menu `MRKit/Activer le texte avancé (UI Toolkit)`.
- Tests : `ThirdParty_DoesNotCollideWithUnitySamples`.

## [0.2.1] - 2026-12-02

- Localization : vrai module « Langues » (`LocalizationConfig`, `MD_Localization`, page de doc) : langue de départ, tables de l'XP attendues par l'étape `languages` (sortie `skip`) ; l'onglet Langues n'apparaît plus que pour les XP qui ont le module.

## [0.2.0] - 2026-12-02

- Socle : `MRHost.Ensure<T>()` ; Placement.Table, Net, Colocation posent leurs composants par lui (un `Install` rejoué ne duplique plus `TablePlacementDriver`, `NetSessionRunner`, `ColocationRunner`).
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

- Placement.Table, Colocation : assemblies contraintes par `MRKIT_META_OPENXR` (elles utilisent `RoomScan` du module Space) ; un projet sans `com.unity.xr.meta-openxr` compile.
- Socle : `com.unity.addressables` 2.9.0 ajouté aux dépendances (pipeline de build de Studio, vidéos de Video360).
- Rig : assets tiers (XRI Starter Assets, Hands Interaction Demo, XR Hands HandVisualizer) livrés dans le paquet.

## [0.1.0] - 2026-12-02

- Socle : modules (`IMRModule`, `ModuleConfig`, `ModuleDescriptor`), fiche `ExperienceDefinition`, démarrage par étapes et sorties choisies par la fiche.
- Socle : fenêtre `MRKit/Paquet` (état du clone, tirer, commit, tag) et commande « Nouveau module ».
- Platform.Meta, Space, Placement.Table, Net, Colocation, Hands.Physics, Lighting, VR : premiers modules.
- Studio, Studio.RemoteBuild : gestionnaire d'XP, build, optimisation, serveur de build distant.
