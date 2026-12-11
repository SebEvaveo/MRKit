<!-- Copie de référence dans le paquet ; la page du projet hôte (docs/kit/ui.md) renvoie ici. -->
# Kit — UI / UX MR

Statut au 2026-10-26 : **conception, rien n'est implémenté**. Module « UI / Média / Zones » du
[README](README.md), étendu aux verbes multijoueur (montrer, surligner, extraire, zoomer).

## Principes

- **Générique** : un composant = un code pour toutes les XP. Une XP fournit des **données** (`ScriptableObject`)
  et un **thème**, jamais de code d'UI.
- **Prefabs vides, remplis par code** : la structure (coque, zones, boutons) est un prefab éditable, le contenu
  (textes, icônes, entrées) vient des données.
- **Jamais de suivi de tête par défaut** : un panneau est posé sur la table ou ancré à un objet ; option
  « rappeler devant moi ».
- **Jamais de modèle fabriqué par script** : coques et boutons sont des `.fbx` (Blender).
- Valeurs de réglage dans l'Inspector (`MRTheme`, champs sérialisés).

## Deux couches

| Couche | Techno | Pour quoi |
|---|---|---|
| Contenu des panneaux | **UI Toolkit world space** (UXML + USS) | titres, textes, listes, images, réglages |
| Actions en volume | **Prefabs 3D** (poke XRI) | boutons qui s'enfoncent, outils, poignées |

Le contenu UXML s'affiche sur la face avant d'une **coque 3D** ; les actions principales sont de vrais boutons 3D
sur le rebord. **À valider d'abord sur Quest** (Unity 6000.3, XRI 3.5.1) : rayon + doigt sur un `UIDocument` world
space. Repli si fragile : uGUI pour le contenu, même architecture.

## Direction visuelle — retenue : A « galet sable » (2026-10-26)

Base claire neutre, déclinable par XP. **Les couleurs d'une XP se changent dans un seul asset** :

- `MRTheme` (ScriptableObject, un par XP, référencé par l'`XpDefinition`) = **source unique** : base, texte,
  accent, accent foncé (relief), couleurs des joueurs, rayons, durées. Un thème par défaut dans le kit ; une XP
  le duplique et change l'accent, rien d'autre.
- **3D** (coques, boutons, contour) : les composants lisent `MRTheme` et posent les couleurs par
  `MaterialPropertyBlock` → un seul matériau `MR_UI` partagé, aucun matériau par XP.
- **UI Toolkit** : UITK ne permet pas d'écrire une variable USS depuis le code. Un `OnValidate` Editor de
  `MRTheme` régénère un petit fichier de variables (`<Theme>.vars.uss` : `--mr-accent`, `--mr-base`…) que
  `Theme.uss` consomme. On ne touche jamais ce fichier à la main : on change la couleur dans l'Inspector, tout suit.
- Changement à chaud possible (`MRTheme.Apply`) pour comparer deux thèmes dans le casque.

- **Forme** : tout arrondi ; dalle épaisse (~1,5 cm) à grands rayons, boutons en galets bombés. Hiérarchie par la
  profondeur : principal en relief, secondaire à fleur, désactivé en creux. Icône d'abord, texte ensuite.
- **Couleur** : base neutre chaude (sable / blanc cassé mat, texte anthracite) ; **une couleur d'accent par XP** ;
  **une couleur par joueur** (6 teintes vives, distinguables en daltonisme) pour les verbes partagés.
- **États** : survol = halo d'accent ; appui = accent plein + enfoncement ; validé = flash bref.
- **Matière** : matériau unique `MR_UI` (URP, mat, dégradé haut → bas, liseré au survol). Pas de verre flou
  (coûteux sur Quest, illisible sur passthrough).
- **Vie** : apparition « pop » (0,9 → 1, léger dépassement, 150 ms), bouton qui suit le doigt puis rebondit,
  tooltips en fondu ; « toc » sonore + haptique identiques partout.
- **Lisibilité** : cible ≥ 2 cm, texte ≥ 1,5° d'angle visuel.

## Composants

| Prefab | Rôle |
|---|---|
| `PF_Button3D` | poke enfonçable, états survol / appui / désactivé, son + haptique |
| `PF_Panel` | coque + `UIDocument` + `MRPanel` (titre, corps, zone d'actions), posé ou ancré |
| `PF_Tooltip` | nom au survol, en fondu (généralise les noms des pôles Experis) |
| `PF_Menu` | menu principal + menu de poignet, rempli depuis une liste d'entrées |

Assets communs : `MRTheme` (couleurs, rayons, durées), `Theme.uss`, `MR_UI`, set d'icônes, sons.
Scène vitrine `UIKit_Showcase` : chaque composant dans tous ses états. Intégration dans `MRInteractionSetup`.

## Verbes multijoueur — `SharedFocus`

Sur tout objet portant `Focusable` :

- **Montrer** : pointeur visible par tous, couleur du joueur.
- **Surligner** : vrai contour + lueur légère, le reste désaturé et assombri (global `_FocusDim`).
  Survol = contour fin translucide ; sélection = contour épais opaque, pulsation à l'apparition.
- **Extraire** : copie de l'objet au-dessus du plateau, à taille lisible, orientable.
- **Zoomer** : la découpe d'Experis (`ExperisSiteClip`) rendue générique.

Réseau : demande → l'hôte valide → diffusion (`id objet + id joueur`), un focus à la fois, mode « le prof mène ».
Chaque casque applique le visuel en local.

### Contour

État actuel : Experis **n'a pas de contour**, il cache les cadres des autres pôles (`ExperisBoard.ApplyView`).

Choix : **coque inversée** (shader `MR_Outline`, mesh gonflé le long des normales, faces avant masquées) dessinée
par un **Render Objects Renderer Feature** sur le Rendering Layer « Outline » → aucun matériau d'objet modifié,
surligner = ajouter le layer. Stencil pour ne dessiner qu'autour. Épaisseur constante en pixels. Stéréo instanciée.
Normales lissées calculées à l'import dans un canal UV libre (`AssetPostprocessor`) pour les meshes à arêtes dures.
Écarté : contour post-process (Sobel / jump flood), trop cher en plein écran stéréo sur Quest.

## Prototype UI Toolkit world space (2026-10-26)

`Runtime/Core/UI/` (asmdef `Evaveo.MRKit.UI`) — scène `UIKit_Proto.unity` : **rien d'autre** que le rig
`MRInteractionSetup`, l'objet `UI Toolkit XR` et le panneau. Tout est posé dans la scène, aucun script de setup :
- `UI Toolkit XR` : `XRUIToolkitManager` + `PanelInputConfiguration` (redirection : Never).
- EventSystem du rig activé en override de scène, `XRUIInputModule.bypassUIToolkitEvents = false`.
- `PF_MRPanel` : `BoxCollider` (taille du document) + `UIDocument` (`MRPanelSettings` world space, colliders
  « Keep », 1200 × 520 px, échelle 0,0004 → 48 × 21 cm) + `XRSimpleInteractable` + `XRPokeFilter` + `MRPanel`.
- `MRPanel` remplit `MRPanel.uxml` (titre, texte, une action par entrée) ; style `Theme.uss` via `MRRuntimeTheme.tss`.
- `PF_MRControlPanel` (1400 × 900 px → 56 × 36 cm) + `MRControlPanel` : palette d'outils (un actif, aide
  affichée), stepper (pinceau), actions ; événements `ToolSelected` / `StepperChanged` / `ActionClicked`.
- Échelle : **1 px UI Toolkit = 0,01 unité** → transform 0,04 pour ~4 mm / px ; le `BoxCollider` se dimensionne en
  px / 100 (sinon 100 fois trop grand).
- Simulation : environnement `Runtime/Core/UI/Simulation/UIKitSimulationEnvironment.prefab` (copie de TableRoom,
  caméra face à la table), sélectionné dans `XRSimulationPreferences`. Le simulateur décale le monde (caméra
  monde ≈ pose de départ + (0 ; 0,46 ; −0,67)) : la table tombe à z 0,13 → 0,93, plateau ≈ 1,2 m.
- Validé en Play mode (Editor) : rendu, couleurs, texte net, taille. Reste à valider sur Quest : rayon, doigt.

## Plan

0. Cadrage : ce document, planche de maquettes (2-3 styles), choix de Seb. Commit Plastic.
1. Prototypes Quest : UI Toolkit world space (rayon + doigt) ; contour coque inversée + mesure de coût.
2. Thème et assets : `MRTheme`, `Theme.uss`, `MR_UI`, `.fbx` coques / boutons, icônes, sons.
3. Composants : `PF_Button3D`, `PF_Panel`, `PF_Tooltip`, `PF_Menu`, intégration `MRInteractionSetup`, vitrine.
4. `SharedFocus` : `Focusable`, normales lissées, surligner, montrer, extraire, zoomer, réseau + tests logique pure.
5. Migration : Experis, puis BuildYourPlate, puis Glade. Mise à jour CLAUDE.md + journal.

À chaque étape : recompiler, console 0 erreur / 0 warning, commit Plastic.

## Composants ajoutés le 2026-11-10 (UI d'Egypte)

**Règle suivie : pur ajout.** Rien d'existant ne change de comportement : les parties nouvelles d'un layout ne sont lues
que si le layout les contient, les nouveaux composants sont de nouveaux fichiers, le style ne fait qu'ajouter des
classes à `Theme.uss`. Vérifié : tests Kit UI (10), POI (6), Lighting (16) et Experis (26) verts.

| Ajout | Où | Usage |
|---|---|---|
| Parties optionnelles de `MRMediaPanel` | `Scripts/MRMediaPanel.cs` | `SetSubtitle`, `SetHeaderIcon`, `SetFigure(icône, valeur, légende)` ; éléments `subtitle`, `header-icon`, `figure` (+ `figure-icon`, `figure-value`, `figure-caption`). Absents du layout = sans effet (Experis) |
| `MRTabBar` + `PF_MRTabBar` + `Layouts/MRTabBar.uxml` | `Scripts/`, `Prefabs/` | onglets icône + libellé (données : `m_Tabs`), un actif, `TabSelected(int)` ; construits aussi hors Play pour l'aperçu. **Repliable** (2026-11-26, `m_Collapsible`) : un seul bouton façon menu hamburger (`m_ToggleIcon`, `m_ToggleLabel`, classe `mr-tab--toggle`), un appui déplie, un second replie, repli seul après `m_AutoCollapse` s sans appui ; `Expanded`, `SetExpanded`, `ExpandedChanged` ; repliée, le panneau a `mr-tabbar--collapsed`. Les indices de `TabSelected` ne comptent pas le bouton de repli |
| `MRCompass` + `PF_MRCompass` + `Layouts/MRCompass.uxml` | idem | aiguille vers le nord du plateau (nord de `DayNightCycle`, sinon un repère) + bouton jour ↔ nuit (`SunClicked`). L'asmdef UI référence maintenant `Evaveo.MRKit.Lighting` |
| `MRLeaderLine` | `Scripts/` | trait (`LineRenderer`) entre un panneau et ce qu'il décrit |
| Icône de `PoiPoint` | `Runtime/Modules/Poi/PoiPoint.cs` | champ optionnel `m_Icon` (renderer) + `SetIcon(Texture)` ; vide = point inchangé |
| `DayNightCycle.NorthDirection` | `Runtime/Modules/Lighting` | direction du nord en monde (lue par la boussole) |
| Classes de style | `Styles/Theme.uss` (fin du fichier) | `mr-title-row`, `mr-header-icon`, `mr-subtitle`, `mr-figure*`, `mr-tabbar`, `mr-tab*`, `mr-compass*`, `mr-needle`, `mr-sun*` |

Première XP qui s'en sert : Egypte (thème `EgypteGold`, prefabs `Assets/XPs/Egypte/Dev/UI/`).


## Thème, panneaux attachés au monde, retour au Hub (2026-12-07)

- **Thème de l'XP partout** : `XpBootstrap` pose `MRThemes.Current` (feuille de la fiche, prise par chaque `MRButtonPanel`
  à sa création) et `MRThemePalette` (primaire, accent, fond, texte) suivie par les éléments 3D via `IThemePalette`, même
  créés après le démarrage. Un `@import` de thème qui ne se résout pas **bloque le build et la publication** (le casque
  perdait le thème sans un mot).
- **Panneaux attachés** (`MRPanelAnchor`) : un panneau suit une cible (plateau, point) au lieu de la tête. Orienté **une
  fois** à l'attache puis **fixe dans le repère de la cible** ; billboard en option (`m_FaceViewer`). Déplacé à la main,
  il garde sa nouvelle place par rapport à la cible. Options : bas du panneau posé au-dessus de la cible
  (`bottomAligned`), fil vers la cible ou un autre point (`SetTether`).
- **Preset pupitre** : `MRPanelAnchor.AttachToEdge(panel, board, frame, along, margin, height, tilt)` — au bord du plateau
  côté visiteur, incliné comme Experis. `MRBoardFrame.Measure(board, tête)` mesure l'emprise par les **bornes locales**
  des meshes (la boîte monde d'un plateau tourné est gonflée de 40 %) : `Edge`, `Side`, `Along`, `HalfWidth`, `Center`,
  `Bottom`, `HalfSize`, `At(...)`, `EdgeRotation(tilt)`.
- **Retour au Hub** (`XpHub`, `Resources/PF_MRHubButton`) : une XP ouverte depuis la bibliothèque du Hub montre
  « Retour au Hub » en pupitre au coin du plateau ; la scène de l'XP est libérée au retour.
- **`PoiPoint`** : fond d'étiquette teinté par `_BaseColor` (le sprite URP Unlit ignore la couleur des sommets), caméra du
  rig (`XROrigin` : `Camera.main` est nul en casque), billboard en option (`m_FaceCamera`). Game feel : bas au repos
  (`m_IdleHeight`, taille inchangée), monte avec rebond au survol, reste haut et pulse une fois choisi (`Selected`),
  l'étiquette suit le point qui grossit ; zone de touche en capsule du sol au haut de l'étiquette (`m_HitRadius`) ;
  `FullTop` pour poser un panneau au-dessus.

## Placement sur écran plat, par support (2026-12-10)

La place d'un panneau sur un écran plat (PC, navigateur, téléphone) est une **donnée de l'XP**, jamais une décision du
Kit. Le Kit (`DesktopScreenUI`, module Desktop) ne fait que l'appliquer.

- **`MRPanelLayout`** (composant, sur l'objet du `UIDocument`) : pour les panneaux que l'XP pose elle-même (fiche d'étape,
  barre de contrôle, barre d'état, bibliothèque du Hub…).
- **`MRPanelLayoutData`** (champ sérialisé) : pour les panneaux créés par un composant (menu / frise / cartel de
  `Plateau3DVisit`, carte de `DataXpContent`) ; le composant la donne au panneau par `MRPanelLayout.Apply`.
- Chaque donnée a une place **Écran** (PC, navigateur) et, case « propre au téléphone » cochée, une place **Téléphone**
  (le téléphone est **en paysage uniquement** ; sinon il reprend la place de l'écran).
- Une place (`MRScreenPlacement`) : `Slot` = `Left` / `Right` (colonne, `Order`), `Free` (ancre d'écran, pivot, décalage
  en px, plus grande part de l'écran), `Fullscreen` (centré, fond assombri) ou `Hidden` ; `LayoutWidth` = largeur de mise
  en page avant réduction (à monter pour un écran dessiné grand pour le casque).
- Sur téléphone, tout reste dans la **zone sûre** (`Screen.safeArea` : encoche, coins arrondis).
- Fermer / rouvrir un panneau sans toucher à sa place : `MRPanelLayout.SetHidden(panel, bool)`.
- Un panneau **sans** placement va à la place par défaut de `DesktopScreenUI` et un avertissement `[MRKit] Panneau « … »
  sans placement écran` le signale : c'est à l'XP de le donner.
- Le casque garde le placement de son propriétaire (bord du plateau, point d'intérêt…), lui aussi réglé par des champs
  de l'XP.
- Changer ces types change le format sérialisé : **rebuilder les Hubs et republier les XP en données**.

## Piège : `MRKeyLayer` sur une `MRTabBar` (2026-11-24)

`MRKeyLayer` recopie seulement le **texte** des boutons sur ses touches 3D et masque le bouton plat. Les onglets de `MRTabBar` n'ont pas de texte (icône et libellé sont des éléments enfants) : touches vides, onglets invisibles (ovales pleins). **Corrigé le 2026-11-24 : option `MRKeyLayer.m_FlatButtons`.** Les touches restent des cibles invisibles (doigt et pincement au rayon comme d'habitude) et les boutons plats du panneau restent affichés ; survol et appui de la touche arrivent sur le bouton en classes `mr-key-hover` / `mr-key-pressed` (stylées pour `.mr-tab` dans `Theme.uss`). **Ne pas désactiver `MRKeyLayer`** : dans le Kit, le rayon ne clique un panneau QUE par ses touches (`MRPokeClick` ne gère que le doigt). `MRKey.Hovered` est public pour ça.

**Rayons** : le rig du Kit livre ses `NearFarInteractor` avec `enableFarCasting = false` ; une scène sans `XpBootstrap` / `SandboxBootstrap.EnableFarPointing` n'a donc aucun rayon (POI non visables, panneaux au doigt seulement). Egypte `Giza_Cinematic` : activé sur l'instance `VR_Test`.

**`MRCompass.m_FixedToPanel`** (2026-11-24) : aiguille lue dans le repère du panneau (posé près de la table) au lieu du regard ; elle ne tourne plus avec la tête.
