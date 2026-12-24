<!-- Copie de référence dans le paquet ; la page du projet hôte (docs/kit/plateau3d.md) renvoie ici. -->
# Kit Plateau3D — maquettes à époques du catalogue Plateau 3D

module `Plateau3D` du paquet `com.evaveo.mrkit` (`Runtime/Modules/Plateau3D`, 2026-12-01). But : **industrialiser les XP du catalogue Plateau 3D** (une maquette sur table, un
curseur d'époques, des packs de points d'intérêt). Une nouvelle XP de ce type = **des données** (la carte du kit
Plateau 3D) **+ des prefabs** nommés selon la convention ; aucun code propre à l'XP pour les époques.
Première XP : `Assets/XPs/GalloRomaine`.

## La chaîne

```
kit Plateau 3D (hors projet, Python)          XP Unity
  carte.json, faits.json, packs/*.json  ──►  Assets/XPs/<Id>/Content/   (copie, sens unique)
                                             maquette (prefab) + CarteBoard → lit carte.json
                                             Anchor_<Id> → PF_<Id>_01 (ou PF_BLK_<Id>) découpé en pièces
```

## Assemblies

| Asmdef | Contenu |
|---|---|
| `Evaveo.MRKit.Plateau3D` (logique pure, testée) | `MiniJson` (lecteur JSON, objets à clés libres), `Pack` (points, déroulé, quiz de fin), `Facts` (statut et relecture ; `AllReady` → « Version de travail »), `Carte` (époques, ancrages, états, facteurs, échelle ; `Problems` = ce qui manque), `AnchorStates` (6 états, règles d'état → `StateLook`, pièce d'après le suffixe), `AnchorNames` (conventions de noms) |
| `Evaveo.MRKit.Plateau3D.Unity` | `CarteBoard`, `AnchorView`, `EpochFilter`, `Plateau3DDesktopPreview`, `AnchorStatePreview`, `OrbitCameraPreview` |
| `Evaveo.MRKit.Plateau3D.Editor` | `Plateau3DTools.Setup` / `Check` (CLI, « OK … » / « ERREUR … ») |
| `Evaveo.MRKit.Plateau3D.Tests.EditMode` | 16 tests (`--filter Evaveo.MRKit.Plateau3D`) |

## Conventions (ce que l'infographie et les données doivent respecter)

- **Ancrage** `forum` → objet `Anchor_Forum` dans la maquette (position, rotation, **facteur** de la carte en échelle
  locale) ; prefab final `PF_Forum_01`, blocking `PF_BLK_Forum`. Identifiant → PascalCase (`chateau_eau` → `ChateauEau`).
- **Pièces** : objets du prefab suffixés `_Fondations`, `_Murs`, `_Toit`, `_Decor`, `_Extra`. Tout ce qui est sous une
  pièce lui appartient. Un objet sans suffixe est visible dès que l'ancrage n'est pas absent.
- **Règles d'état** (`AnchorStates.Look`) :

  | État | Pièces | En plus |
  |---|---|---|
  | `absent` | aucune | |
  | `chantier` | Fondations, Murs (hauteur × `m_ChantierHeight`, 0,5) | échafaudages (`m_ScaffoldPrefab`, facultatif) |
  | `actif` | Fondations, Murs, Toit, Decor | |
  | `transforme` | Fondations, Murs, Toit, Extra | |
  | `abandonne` | Fondations, Murs | teinte `m_DirtyTint` |
  | `vestige` | Fondations | teinte `m_RuinTint` |

  La teinte passe par un `MaterialPropertyBlock` sur `_BaseColor` (ou `_Color`) : rien n'est modifié dans les matériaux.
- **Éléments non ancrés** (tissu urbain, routes, foule) : `EpochFilter` avec la liste des époques où ils se voient.

## Composants

- **`CarteBoard`** (racine de la maquette) : `m_Carte` (TextAsset `carte.json`), `m_StartEpoch`, `m_StateKey`
  (`p3d.epoch`), réglages d'état. `ShowEpoch(id)` montre ici ; `RequestEpoch(id)` passe par l'état partagé si un contexte
  est lié ; `Step(±1)` ; `Bind(XpContext)` (relit l'époque déjà choisie : un casque qui arrive se cale) ; `Epochs`, `Epoch`,
  `EpochChanged`, `Missing` (ancrages de la carte absents de la maquette). Les problèmes de la carte partent en warning.
- **`AnchorView`** : ajouté au besoin sur chaque `Anchor_<Id>` ; `Collect()` à rappeler si le prefab dessous a changé.
- **Côté XP** (exemple `GalloRomaineContent`) : `ctx.Board.GetComponentInChildren<CarteBoard>()`, `Bind(ctx)`, un
  `MRButtonPanel` dont les boutons sont les époques de la carte.

## Visite au casque : `Plateau3DVisit` (2026-12-07)

Interface de visite du produit (casque et PC), posée par le contenu de l'XP (`m_Visit.Begin(board, ctx)`). Trois
panneaux du Kit (`PF_MRButtonPanel`) avec les écrans de `Runtime/Modules/Plateau3D/UI` : **menu** (titre, question fil
rouge, parcours), **frise** des époques, **cartel** du point ouvert. Aucun texte visiteur dans Unity : tout vient de la
carte, des packs et des faits. Tous les réglages sont des champs de l'Inspector.

- **Menu et frise** : preset Kit `MRPanelAnchor.AttachToEdge` — en pupitre au bord de la maquette côté visiteur
  (`m_EdgeMargin`, `m_MenuAlong`, `m_MenuHeight`, `m_TimelineHeight`, `m_MenuTilt` 20°, `m_TimelineTilt` 25° comme
  Experis), attachés à la **racine** du plateau : fixes dans son repère, ils ne suivent ni la tête ni le zoom.
  Billboard en option (`m_PanelsFaceViewer`, décoché par défaut).
- **Un seul cartel** pour tous les points : même place, croix, fil vers le point. Texte propre à une époque : `m_EpochTexts`
  (point, époque, clés de texte) + `m_EpochTextTable` ; jamais une seconde fiche à côté. Une page au-delà de
  `m_CartelMaxChars` caractères seulement (600 = pas de page en pratique).
- **Cartel** : attaché à la racine du point ouvert (immobile), son bas `m_CartelHeight` au-dessus du haut de l'étiquette ;
  un fil le relie au point (`m_TetherMaterial`, vide = matériau de la tige ; `m_TetherWidth`). Fermé (croix) : panneau,
  fil, poignée et colliders disparaissent.
- **Zoom sur le point ouvert** : la maquette (enfant de la racine) grossit autour du point (`m_FocusZoom`, `m_FocusToCenter`,
  `m_FocusSharpness`) ; ou le zoom de la table s'il existe (`IBoardFocus`). Pendant le zoom, la maquette est **coupée à
  son emprise au repos** (globals `_GMBoardClipOn` / `_GMBoardClip`, lus par les shaders du Kit : DA Aquarelle) et les
  points hors emprise sont cachés (`m_FocusClip`, `m_FocusClipMargin`, `m_FocusClipBottom`). La croix ramène à la vue
  d'ensemble, ou au zoom demandé par le scénario (action `focus` du module Content). La maquette grossit depuis son bas.
  Une plongée (`BoardDive`) la remet d'abord au repos (`BoardRest`).
- **Points** : `PoiPoint` du Kit (thème de la fiche, game feel, zone de touche sur toute la hauteur : voir `UI.md`),
  taille constante en monde (`m_PoiSize`), visibles aux seules époques du point.
  Posés par défaut au-dessus de ce que l'ancrage montre ; `m_PoiOnAnchor` coché : sur l'ancrage lui-même, au sol
  (2026-12-08) ; `m_PoiRaised` (ancrage, hauteur) : au sol mais tige allongée pour dépasser d'un modèle qui le cache,
  jamais plus haut que ce que l'époque montre + `m_PoiRaisedMargin` (2026-12-14). Leurs matériaux sont blancs : la couleur ne vient que du thème (ou de `m_PoiColor`).
- Parcours partagé (`m_PackKey`) ; cartel propre à chaque casque. Sur PC (`DesktopMode`) : panneaux rangés à l'écran.

## Lumière cuite par époque (2026-12-07)

Aperçu hors Play (2026-12-08) : le panneau « Époques » de la vue Scene montre aussi la lumière cuite de l'époque choisie,
par l'interface du socle `ILightmapPreview` (implémentée par `LightmapVariantDriver` du module Lighting), sans que
Plateau3D dépende de Lighting.


La maquette porte `PrefabLightmaps` (variantes nommées par id d'époque, cuites par `LightmapVariantCapture`) et le
composant générique du Kit Lighting **`LightmapVariantDriver`** : `CarteBoard` est une `ILightmapKeySource` (clé =
époque, ordre de la carte), donc chaque époque montre sa cuisson ; une époque non cuite reprend la dernière cuite avant
elle (repli réglable, alias possibles). Doc : `Documentation~/Lighting.md` du paquet. Plateau3D ne dépend pas de Lighting.

**Aperçu des époques avec leur lumière cuite** (repris de la branche art, 2026-12-08) : hors Play, le panneau
« Époques » (`EpochPreview`) applique aussi la variante que `LightmapVariantDriver` choisirait en jeu
(`PrefabLightmaps.Apply` / `UseVariant`) ; tout ce que ça touche (lightmaps des renderers, projection d'ombre,
`LightmapSettings`, état cuit des lumières) est remis à la remise de l'aperçu, donc jamais enregistré.
`EpochPreview.Show(board, id, false)` montre l'époque sans lightmaps (cuisson). Une lumière vide dans `PrefabLightmaps`
= le soleil de la scène (un prefab ne peut pas référencer une lumière de scène) ; le canal shadowmask de chaque lumière
est gardé (`OcclusionMaskChannel`), sinon les ombres cuites disparaissent au changement d'époque.

- **Sol par époque** : un objet sol par époque (même maillage), chacun avec son vertex paint, son matériau et son
  encre, et un `EpochFilter` ; chaque sol n'est cuit que dans ses époques.
- **Piège** : tout plan de blocking posé sur le sol le cache **et** l'ombre à la cuisson.

## Tester sans casque : `Plateau3DDesktopPreview`

Banc d'essai pour juger le concept en Play dans l'Editor, sans VR (IMGUI, aucun asset d'interface). À poser dans une
scène de travail avec la maquette, la carte et une caméra : champs `m_Board`, `m_Packs` (packs du kit), `m_Facts`,
`m_Camera`. Tout le contenu vient des fichiers du kit.

- **Caméra** : clic droit glissé = tourner, molette = zoom, clic molette ou Alt + clic gauche = déplacer ; ouvrir un
  point recentre sur son ancrage.
- **Panneau de gauche** : époques (← → au clavier), choix du pack, mention « Version de travail » si un fait cité n'est
  pas relu, question fil rouge ; **Visite libre** (points visibles à l'époque) ou **Déroulé médiateur** (avant, étapes
  minutées qui posent l'époque et mettent leurs points en avant, après, prolongement, objectifs).
- **Épingles** au-dessus des ancrages pour les points du pack visibles à l'époque.
- **Fenêtre du point** : chiffre clé, texte, voix off (texte et durée estimée), média (type, durée, description : à
  produire), questions pour l'accompagnant, quiz avec explication, pour aller plus loin, sources et leur statut.
- **Quiz de fin** avec score.

Banc d'essai seulement : l'interface du produit est `Plateau3DVisit` (ci-dessus).

## Banc de test du pipeline 3D : `AnchorStatePreview` + `OrbitCameraPreview`

- **`AnchorStatePreview`** : posé sur un objet qui porte une instance de prefab, fige un état (`m_State`) ou prend celui
  de la carte (`m_Carte` + `m_AnchorId` + `m_Epoch`) ; `m_Epoch` pilote aussi les `EpochFilter` du prefab. Appliqué en
  Play (`Start`) ou par `Apply()` (captures).
- **`OrbitCameraPreview`** : caméra de banc (IMGUI, sans Input System), touches 1-9 = points de vue, F = départ.
- **Échafaudages** : `m_ScaffoldPrefab` authoré autour d'un cube de 1 m, pivot au centre de la base ; `AnchorView` l'étire
  à l'emprise de l'ancrage (+10 %) et à la hauteur des murs en chantier (`LocalBounds`, tous meshes, actifs ou non).
- **Variante par époque dans un prefab** : `EpochFilter` sur un objet **dans** une pièce, jamais sur l'objet de pièce.
- Exemple complet : `Assets/XPs/GalloRomaine/Art/Scenes/GalloRomaine_PipelineTest.unity` et
  `Assets/XPs/GalloRomaine/Art/Documentation/Workflow3D.md`.

## Outils Editor (CLI)

```
unity command eval 'return Evaveo.MRKit.Plateau3D.Editor.Plateau3DTools.Setup("<Id>", "<chemin du prefab de maquette>");'
unity command eval 'return Evaveo.MRKit.Plateau3D.Editor.Plateau3DTools.Check("<Id>");'
```

`Check` = **suivi de production 3D** : par ancrage, prefab final / blocking / rien, présence dans la maquette, facteur
posé ≠ facteur de la carte ; problèmes de la carte ; `Anchor_*` inconnus de la carte.

## Pas encore fait

- Quiz, voix off, médias et déroulé médiateur **au casque** (le cartel, le choix de parcours et le zoom existent : `Plateau3DVisit`).
- Shader de montée pour le chantier (aujourd'hui : murs écrasés en hauteur), kit d'échafaudages, décalques de végétation.
- Fondu entre époques (aujourd'hui : bascule immédiate).
- Variantes de forme par état quand une règle ne suffit pas (port « avant Rome » = simple berge) : à concevoir
  (`_Extra` par époque, ou prefab de variante désigné par la carte).
- Facteur « par élément » pour un ancrage étalé (nécropole) : la carte n'a qu'un facteur uniforme.
- Gabarit `XpCatalog.Create` pour une XP Plateau 3D (dossier `Content/`, maquette avec `CarteBoard`, contenu câblé).
