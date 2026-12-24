# Content

## À quoi ça sert

Socle des **XP en données** (musée, maquette à points d'intérêt) : une XP sans code, décrite par un fichier
`content.json` (entités, composants, scénario). Spec complète : `docs/kit/spec-xp-data.md` du projet hôte.

Pilote (2026-12-04) : étape 1 = chargement, scénario, état ; étape 2 = points (`ContentPoiView`) et fiche + quiz
(`ContentPanelView`, `MRStepPanel`). Les systèmes d'affichage lisent l'état, ils n'ont pas de logique de scénario.

## Mise en place

1. Fiche : ajouter le module `Content` et y mettre le `content.json` (TextAsset).
2. Scène : sur l'objet de l'`XpBootstrap`, le composant `DataXpContent`, référencé comme contenu du bootstrap ;
   y brancher `PF_PoiPoint` (points absents de la maquette), une instance de `PF_MRStepPanel` (cachée) et, au besoin,
   un `MRLeaderLine` pour le trait.
3. Maquette : un objet par entité, nommé `Anchor_<Id en PascalCase>` (`chateau_eau` → `Anchor_ChateauEau`) ou
   désigné par le champ `anchor` de l'entité.

## Le fichier

```jsonc
{
  "schemaVersion": 1,
  "board": "PF_Experis_Site",
  "tags": ["sites"],
  "globals": { "season": "summer" },
  "entities": [
    { "id": "quais", "tags": ["sites"], "poi": { … }, "panel": { … },
      "children": [ { "id": "quais_360", "anchor": "Point Vidéo 360", "media": { "clip": "01_Quais", "kind": "360" } } ] },
    { "id": "roof", "anchor": "LOOK_POI_Roof", "states": { "values": ["closed", "open"] } }
  ],
  "scenario": {
    "start": [ … ],
    "steps": [ { "id": "quais", "entity": "quais", "enter": [ { "do": "focus" }, { "do": "openPanel" } ], "exit": [ … ] } ],
    "rules": [ { "on": "select", "entity": "*", "do": [ { "do": "goToStep", "step": "$entity" } ] } ]
  }
}
```

- **Composants** connus : `poi`, `panel`, `media`, `focus`, `states`, `quiz` (gardés en JSON brut, chaque système lit
  le sien). `states` : `values`, `initial` (sinon la première), `selectToggles`.
- **Déclencheurs** : `start`, `select`, `button`, `stepEnter`, `stepExit`, `mediaEnd`, `stateChanged`,
  `quizAnswered`, `filterChanged`, `roleChanged`. Les autres champs d'une règle filtrent les arguments (`"*"` = tout). Les règles qui s'appliquent sont choisies au
  moment du déclencheur : une règle ne peut pas rendre vraie la condition d'une autre pendant la même passe.
- **Actions** : `goToStep`, `next`, `previous`, `endTour`, `openPanel`, `closePanel`, `playMedia`, `pauseMedia`,
  `stopMedia`, `focus`, `unfocus`, `zoom` (`by`), `setState` (`entity` ou `global`, `value`), `toggleState`, `show`,
  `hide`, `togglePlay`, `resumeMedia`, `setFilter` (`tag`), `openQuiz`, `closeQuiz`, `setMode` (`presentation` / `free`). `script` est réservée
  (refusée tant qu'il n'y a pas d'interpréteur). Sans `entity`, une action vise l'entité du pas ou du déclencheur.
- **Variables** : `$entity`, `$step`, `$focus`, `$panel`.
- **Conditions** (`if`, sur une règle ou une action ; `"!x"` = différent de x, `"!"` = non vide) : égalités sur `step`, `focus`, `panel`, `media`, `playing`, `zoom`, `mode`,
  `filter`, `quiz`, `role` (`presenter` / `guest`), `lead` (`1` / `0`), `state.<entité>`, `global.<nom>`. Vide = « rien ».

## Points, fiche, quiz

- `poi` : `label` (clé), `prefab`, `offset` [x, y, z], `visible` (`always`, `sequence`, ou un objet condition comme
  `{ "focus": "pole1", "media": "" }`), `hideWhenOpen`. Le point déjà posé sous l'ancrage (sans descendre dans
  l'ancrage d'une autre entité) est repris ; sinon `PF_PoiPoint` est posé. Un invité en Présentation ne voit pas les
  points (ils ne feraient rien) ; `show` / `hide` forcent.
- `panel` : `title`, `subtitle`, `body`, `image` et `icon` (adresses Addressables de Texture2D), `figures` [{ `value`, `label`, `icon` }], `noteTitle` / `note` (encadré), `media`, `buttons`
  (ids → déclencheur `button` ; libellés = clés `btn.<id>`, `btn.pause` en lecture). Un invité n'a pas de boutons.
- `quiz` : `question`, `answers`, `right`, `explanation`, `kind` (`choice` / `trueFalse`). Montré quand `xp.quiz` =
  l'entité de la fiche ; la réponse reste sur le casque (déclencheur `quizAnswered`, `right` = `true` / `false`).
  Textes du verdict : `quiz.right`, `quiz.wrong` (repli français).
- Textes : table `texts` du contenu (défaut : l'id de l'XP), clé affichée si absente.

## Zoom

- `focus` : `scale` (zoom du niveau 1), `point` (chemin sous l'ancrage, vide = l'ancrage). Actions `focus` /
  `unfocus` / `zoom` (`by`) ; niveau n = `scale` × `m_ZoomStep`^(n−1).
- Appliqué par le premier `IBoardFocus` de la maquette (`BoardZoomPan` du module Table, à poser et régler sur le
  prefab : fenêtre, contenu qui glisse) ; à défaut par la visite `Plateau3DVisit`, s'il y en a une (2026-12-24). La découpe de ce qui sort de la table est celle de `BoardZoomPan`
  (`_GMBoardClipOn`, `_GMBoardClip` lus par les shaders de la maquette). Sans `IBoardFocus`, pas de zoom (et pas de
  boutons Zoom dans la fiche).

## États

- Composant `states` (`values`, `initial`, `selectToggles`) et états globaux (`globals`). Ce qu'une valeur fait à
  l'écran est réglé dans la maquette avec `StateTarget` : sur l'ancrage de l'entité, ou n'importe où avec son champ
  « Global » pour un état global. Par valeur : `Show`, `Hide`, `RenderOff` (renderers coupés, objet actif), paramètre
  d'`Animator` (booléen ou trigger), teinte (`MaterialPropertyBlock` sur `_BaseColor` / `_Color`, `_EmissionColor` d'un matériau émissif, `_StateTint` du shader aquarelle), `Entered`
  (UnityEvent, pour brancher un effet). Passer à une valeur défait d'abord ce que les autres avaient changé.
- `show` / `hide` ne pilotent que les guides et les points : un objet de la maquette qui doit apparaître / disparaître
  (engin, décor) prend `"guide": {}` (visibilité = ancrage activé, fondu) ou un `StateTarget`.

## Cartes

`card` : `title`, `message`, `detail` (clés), `voice` (adresse AudioClip), `video` (adresse ou fichier), `buttons`
(`dismiss` ferme une carte `local` sur ce casque seulement, `replay` relance voix et vidéo, les autres → `button`),
`primary`. Clé `xp.card`, actions `openCard` / `closeCard`, `resetTour` (fin de visite + séquence remise au premier
point). Une carte rouverte après fermeture se remontre sur tous les casques.

## Effets d'état du Kit

À brancher sur un `StateTarget` (`Entered` d'une valeur → méthode de l'effet), sans code d'XP :

- `RevealSequence` : montre une liste d'objets à tour de rôle — cumulatif (les planètes qui s'installent une à une)
  ou un à la fois (une lueur qui passe d'un objet au suivant) ; délai de départ et écart dans l'Inspector ;
  `Play`, `ShowAll`, `HideAll`.

- `HologramLift` : pièces (`m_Parts`) retirées en hologramme puis remises (`SetRevealed`), repère de la levée et du
  front (`m_Space`), matériau `MRKit/Hologram`, objet montré pièces retirées (ex. l'intérieur sous un toit).
- `HologramAppear` : objet caché jusqu'à `Play()`, puis apparition derrière un front d'hologramme.
- `BoxCutaway` : coupe qui balaie une boîte (`SetOpen`) ; repère = un transform (un enfant tourné / en miroir), le shader
  des pièces (asset de l'XP) suit le contrat `_CutWorldToFrame`, `_CutMin`, `_CutMax`, `_CutOn`, `_CutNormalWS`,
  `_EdgeGlow`, `_Highlight`, `_CapColor`, `_CapPattern`.
- Sélection directe : une entité sans `poi` dont l'ancrage porte un `XRSimpleInteractable` est sélectionnée en le
  touchant (`select` ; avec `selectToggles`, son état bascule) ; le survol allume la `BoxCutaway` de l'ancrage.

## Médias

- `media` : `kind` (`video`, `360`, `audio` = voix seule, sans image : `voice`, ou `clip` lu comme une voix), `clip` (adresse Addressables — ni dossier ni extension —, sinon chemin
  StreamingAssets ou URL), `start` / `end` (secondes, extrait d'un long fichier), `voice` (adresse d'un AudioClip), `caption` (clé de la légende sous le média : source, crédit).
- Vidéo d'étape : dans la fiche ; l'extrait boucle tant que la voix parle, le son de la vidéo reste baissé
  (`m_VideoDuck`) quand il y a une voix ; fin = déclencheur `mediaEnd` (`kind` = `video`).
- Vidéo 360 : lecteur du Kit `MRVideo360Player` branché sur `DataXpContent` ; maquette (`m_HideBoardDuring360`) et
  fiche cachées pendant la vidéo ; fin = `mediaEnd` (`kind` = `360`).
- Chaque casque joue d'après `xp.mstart` / `xp.mpos` sur l'horloge partagée et se recale au-delà de `m_SyncTolerance`.

## Guides parlants

Un personnage qui parle (à taille réelle au bord de la table, ou dans la maquette) : composant `guide`
(`visible` : montré au départ, `false` par défaut). Son ancrage porte un **haut-parleur** (`IContentSpeaker`) ; avec
Evabox, `EvaboxContentSpeaker` à côté de l'`EvaboxSpeaker` du personnage (voix + synchro labiale), une réplique =
le nom d'une piste `EvaboxVisemeTrack` (suffixe `_Visemes` facultatif).

- `say` : `entity` (défaut `$entity`), `line` (une réplique) ou `lines` (« a, b, c » : file, dite dans l'ordre avec
  la pause du haut-parleur). `stopSay` : se tait, file vidée (à mettre dans l'`exit` du pas).
- Fin de chaque réplique : déclencheur `lineEnd` (`entity`, `line`, `last` = `true` pour la dernière de la file).
- Visible quand il parle ; `show` / `hide` l'emportent (caché par `hide` : il se tait). Visibilité = ancrage activé
  ou désactivé.
- Clés `xp.speaker`, `xp.line`, `xp.lineq`, `xp.lstart` (début sur l'horloge partagée : un casque qui arrive en cours
  reprend au bon endroit). Seul le casque qui a la main fait avancer la file.
- Guide sans haut-parleur ou réplique inconnue : signalé, la réplique compte comme dite (le scénario ne reste pas bloqué).

```json
{ "id": "claire", "anchor": "Guide_Claire", "guide": {} }
{ "id": "s01", "enter": [ { "do": "say", "entity": "claire", "lines": "GR_S01_ARC_01, GR_S01_ARC_02" } ],
  "exit": [ { "do": "stopSay" } ] }
```

### Essayer un contenu sans casque

`ContentLocalPreview` (sur un objet de la scène de travail, jamais dans la scène d'une XP) : joue un `content.json` en
Play sans `XpBootstrap`, sur ce poste seul (état en mémoire), avec les guides et les états ; panneau à l'écran :
pas, Précédent / Suivant, Se taire, Fin. Un ancrage absent de la maquette (`m_Board`) est cherché dans toute la scène.

## Séance sans présentateur : déroulé autonome (2026-12-14)

- **Qui mène** : clé `xp.lead`, écrite par l'hôte (ou le casque seul) : « 1 » si l'hôte a **choisi** le rôle de
  présentateur (`XpContext.ChosePresenter`), « 0 » sinon — casque seul, groupe de participants (l'hôte est élu parmi
  eux), fiche réseau en **rôle unique** (`NetConfig.m_SingleRole` : un seul bouton à l'accueil, qui rejoint le groupe).
  Si le présentateur part, l'hôte repris publie « 0 » et le déroulé continue seul ; à son retour il reprend la main.
  Condition `lead` (`"if": { "lead": "0" }`) pour écrire ce qui ne se fait que sans présentateur.
- **Relance** : `"remind": { "after": 30, "if": { "done": "!1" }, "do": [ { "do": "say", "entity": "guide", "line": "…" } ] }` sur un
  pas : après `after` secondes de silence (aucun guide, aucun média) sans geste, les actions sont jouées, puis le compte repart.
  Ne change jamais de pas. Une action peut porter son propre `if` (consigne selon le point en cours).
- **Voix en file** : `say` avec `"queue": "true"` attend la fin de la voix en cours (un point touché pendant qu'un guide parle
  ne le coupe plus). `stopSay` vide la file.
- **Sondage** : quiz `"right": -1` (aucune bonne réponse) ; règle `{ "on": "quizAnswered", "entity": "vote", "answer": "2", … }`
  pour garder le choix (ex. dans un global relu plus tard).
- **Pas autonome** : `"auto": { "points": ["D02", "D03"], "after": "select", "delay": 2, "when": "unled" }` sur un
  pas. Le pas avance **après une interaction** (sans `after` ni `points`, il avance dès le silence) : `after` = un déclencheur pendant le pas (`select` : un point touché,
  `quizAnswered` : une réponse), `points` = chacun de ces points vu (sélectionné) pendant le pas ; puis, quand plus aucun
  guide ne parle et qu'aucun média ne joue, le pas suivant part après `delay` secondes (clé `xp.anext`, horloge partagée ; une nouvelle réplique annule). `when` :
  `unled` (défaut, seulement sans présentateur) ou `always`. `if` (facultatif) : condition de plus, ex. `{ "done": "1" }`. Un présentateur fait toujours avancer à la main.
- **Objets touchés directement** (entité sans `poi`, ancrage avec `XRSimpleInteractable`) : invisible, un objet n'arrête ni le
  rayon ni le doigt. `"touch": { "when": "used" }` : visible, il ne les arrête que si une règle `select` lui répond maintenant
  (décor posé devant d'autres objets à toucher).
- **Gestes des participants** : sans présentateur, toucher un point, un bouton ou une réponse au quiz part en ligne
  `XG|…` vers l'hôte (`ContentGestures`), qui le joue ; ils peuvent aussi changer un état global ou d'entité (curseur
  d'époques). `"participants": "act"` en tête du contenu : pareil même quand un présentateur mène (sinon ils regardent).
  Sans présentateur, chaque casque a le rôle `presenter` pour les conditions et les boutons.
- **États changés d'ailleurs** : un état global ou d'entité écrit hors du scénario (frise Plateau 3D, autre module,
  participant) lève `stateChanged` comme une action (une valeur déjà annoncée n'est pas relancée).
- **Points d'un autre module** : un module qui publie `IPointSelection` (la visite Plateau 3D) fait un `select` de
  l'entité du même id quand on ouvre un point (ex. entité `D01`, sans `poi`, pour réagir au point D01 du pack).
- Les guides se relisent une fois par image (une réplique s'écrit en plusieurs clés).

## Bulle de dialogue des guides (2026-12-17)

- Le guide qui parle a une **bulle fixe au milieu de la table, au-dessus du plateau** (`m_Placement` = `AboveTable`, depuis le 2026-12-23 : en MR,
  un panneau qui suit le regard gêne ; elle choisit un des quatre côtés de la table et sa hauteur, juste au-dessus de la tête du guide, au début de la réplique et n'en bouge plus) (`GuideBubble`, prefab `Resources/PF_GuideBubble`, verre du thème,
  classes `mr-bubble`, `mr-bubble__text`, `mr-bubble__tail`). Son texte = la clé **identifiant de la réplique** (ex.
  `GR_S01_ARC_01`) dans la table de textes du contenu, dans les 5 langues. Pas de texte : pas de bulle.
- Le texte apparaît **au rythme de la voix** (`GuideCaption`, logique pure testée) : pages de 130 caractères au plus,
  coupées en fin de phrase, mots entiers, légère avance sur la voix ; le temps vient du haut-parleur
  (`IContentSpeakerClock`, implémenté par Evabox), sinon d'une durée estimée (14 caractères/s).
- **Réplique écrite mais pas encore enregistrée** : la bulle reste le temps de la lire, puis la suite du scénario part
  (pas de son de remplacement).
- Couper : `"guide": { "bubble": false }` pour un guide, `DataXpContent.m_GuideBubbles` pour l'XP ; une autre bulle :
  `DataXpContent.m_GuideBubble`. Réglages (place, hauteur au-dessus de la table, largeur, page, fondu) sur le prefab.
- Arabe : texte entier d'un coup (pas d'apparition mot à mot), UI Toolkit avec le générateur avancé.

### Répondre dans la bulle (2026-12-23)

Règle : **on répond là où on regarde**. La barre est un secours, pas le chemin normal.

- Bouton du `controlPanel` avec `"bubble": true` (ou `"bubble": { condition }`) : proposé aussi dans la bulle, sous le texte. À mettre
  sur les réponses et sur le geste attendu, pas sur la navigation ni sur une action facultative qui resterait affichée.
- Hauteur (2026-12-24) : dès qu'il y a des réponses, la bulle se centre 5 cm sous les yeux du visiteur (`m_BelowEyes`), même devant un guide,
  jamais à moins de 30 cm du plateau (`m_EyesFloor`) ni sur un quiz ouvert. Yeux mesurés quand la consigne ou les réponses changent, et si le visiteur se lève ou s'assoit
  (20 cm pendant 1,5 s) : elle ne suit pas la tête. Un objet de la maquette la cacherait : elle monte juste au-dessus de lui.
- Consigne (`hints`) : montrée dans la bulle après la voix ; elle s'efface après `DataXpContent.m_BubbleHintSeconds` (10 s), sauf dans un pas avec `remind` (il attend un geste), s'il
  n'y a rien à toucher dans la bulle. Rien pendant un quiz ou une vidéo 360, ni quand le pas enchaîne en moins de 2,5 s.
- Toucher le texte pendant une voix (signe « » ») : la réplique se termine maintenant, le scénario suit son cours (`lineEnd`, file, `auto`).
- Écrire un pas : la voix ou la réponse fait avancer (`auto`), jamais un « Suivant » obligatoire ; après un quiz, `auto.delay` = le temps de lire
  l'explication (environ 1 s + 1 s pour 17 caractères).

## Guides qui désignent, points qui attirent l'œil (2026-12-14)

- `point` : `{ "do": "point", "entity": "sextus", "target": "D04" }` (`target` vide = baisse le bras ; `$entity` = le
  point touché). Clé `p.<guide>`, relâchée à chaque changement de pas. Sur le personnage : `GuidePointer` (sur son
  Animator humanoïde, couche avec IK Pass ; `AC_Figurant` l'a) : corps qui pivote en partie (`m_BodyTurn`,
  `m_MaxBodyTurn`), bras du côté de la cible tendu vers elle (`m_ArmWeight`, `m_Reach`), regard ; sans cible, regard
  vers le visiteur (`m_LookAtViewer`).
- **Attirer l'œil** : les points du pas (`auto.points`) pas encore vus (clé partagée `xp.seen`) et ceux qu'un guide
  désigne ont l'effet `PoiPoint.Attention` (se lève, bat, ondes plus vives) — points du contenu et de la visite
  Plateau 3D (`IPointAttention`).

## Panneau de contrôle

`controlPanel` (une barre) et / ou `controlPanels` (liste, une barre chacun) : `bar` (chemin d'une barre `MRTabBar` dans la maquette, ou `DataXpContent.m_ControlBar`), `buttons` :

`bubble` (aussi dans la bulle, voir plus haut), `id`, `label` (clé, défaut `btn.<id>`), `for` (`presenter` par défaut, ou `actors` = qui peut agir), `when` (condition :
montré), `active` (condition : allumé), `class` (style du thème). Un appui = déclencheur `button`. Barre cachée sans
bouton ; panneaux (barre, fiche) au thème de la fiche. Bouton réservé `mute` : local, coupe / remet le son sur ce
casque (libellés `btn.mute` / `btn.unmute`). Un `PoiPath` posé dans la maquette relie les points des pas visibles.

- `hints` : `[{ "when": {condition}, "text": "clé" }]` — ligne de consigne au-dessus des boutons, la première dont la condition tient (aucune = cachée).
- Ids réservés : `mute` (son de ce casque) et `hub` (retour au Hub, ce casque seul ; montré seulement pour une XP ouverte depuis le Hub, et le panneau « Retour au Hub » séparé n'est alors plus posé).
- Une époque, un chapitre : un bouton par valeur, `active: {"global.<clé>": "<valeur>"}`, et une règle `button` qui fait `goToStep`.

## État

Toute action est une écriture de clés : `xp.step`, `xp.focus`, `xp.zoom`, `xp.panel`, `xp.media`, `xp.mstart` (début
sur l'horloge partagée, ms), `xp.playing`, `xp.filter`, `xp.quiz`, `xp.mode`, `xp.started`, `xp.last` (dernier pas ouvert), `xp.mpos` (position en pause), `s.<entité>`, `g.<nom>`,
`v.<entité>` (`show` / `hide`), `xp.speaker` / `xp.line` / `xp.lineq` / `xp.lstart` (guides). En **Présentation** (défaut), seul le présentateur (hôte ou seul) joue le scénario et
l'hôte refuse toute clé du contenu venant d'un participant ; en **Libre**, chaque casque a sa vue locale
(`ContentStateRouter`), rien ne part sur le réseau, et le retour en Présentation la jette. Les actions de départ ne
sont jouées qu'une fois par session (`xp.started`) : une reprise d'hôte ne les rejoue pas.

## Réglages

`ContentConfig` : `m_Content` (TextAsset). La fiche est invalide si le fichier manque ou a des problèmes.

## Étapes de démarrage et sorties

Aucune : le contenu commence au `Begin` du bootstrap.

## Services

`ContentRuntime` (enregistré par `DataXpContent` à son `Begin`) : `Document`, `State`, `Changed`, `CanAct`,
`Anchor(entité)`, et les gestes `Select`, `Button`, `MediaEnded`, `LineEnded` (ignorés quand ce casque n'a pas la main).

## Assemblies

| Asmdef | Contenu |
|---|---|
| `Evaveo.MRKit.Content` (logique pure, testée) | `ContentDocument`, `ContentLoader`, `ContentVocabulary`, `ContentKeys`, `ContentState` (`IContentState`, `MemoryContentState`, `ContentStateRouter`, `ContentConditions`), `ScenarioRunner`, `ContentAuthority`, `GuideSpec` |
| `Evaveo.MRKit.Content.Unity` | `ContentConfig`, `ContentModule`, `DataXpContent`, `ContentRuntime`, `XpContextContentState`, `ContentGuideView`, `IContentSpeaker`, `ContentLocalPreview` |
| `Evaveo.MRKit.Content.Evabox` (si Evabox, `MRKIT_EVABOX`) | `EvaboxContentSpeaker` |

Tests : `--filter Evaveo.MRKit.Content` (dont `AutonomousTests`).

## Paquets requis

Aucun. `com.evaveo.evabox` (facultatif) : haut-parleur des guides avec synchro labiale.

Version minimale du socle : 0.2.2.

## Import d'un paquet du storyboard

Gestionnaire d'XP, bouton **Importer…** (à côté de « + Nouvelle » ; aussi menu `MRKit/Importer un paquet XP…`, ou CLI `Evaveo.MRKit.Content.Import.XpPackageImporter.Import("<zip>")`, avec
`--detach` pour une XP nouvelle) : paquet `.mrkit.zip` exporté par le Storyboard Plateau 3D (Export › Paquet MRKIT).
Aperçu avant écriture (ajouts, mises à jour, retraits, retouches locales, problèmes du contenu).

- **XP visée** : par l'identifiant storyboard (`xp.uid`, gardé dans `Storyboard/.mrkit-import.json`), sinon par le code
  (`SOL-01` → id `SOL01`). Nouvelle : `XpCatalog.Create`. Existante jamais importée : cocher « Reprendre ».
- **Fichiers** : le paquet tel quel dans `<XP>/Storyboard/` (données, textes, script voix, assets attendus, bible,
  storyboard hors ligne, médias). Un fichier retouché dans Unity depuis le dernier import est copié dans
  `Storyboard/.mrkit-backup/<date>/` avant d'être remplacé ; les fichiers hors paquet ne sont jamais touchés ; un paquet
  sans médias ne retire pas les médias déjà là.
- **Contenu** : `content.generated.json` converti en `Content/content.json` (`StoryboardContent`) : seul le vocabulaire
  du Kit est gardé ; `prefab`, `place`, voix, durées, transitions, médias d'étape restent dans `Storyboard/` ; action ou
  déclencheur inconnu écarté (noté) ; condition hors état (ex. `answer=2`) lue comme filtre sur l'argument du
  déclencheur ; les valeurs de `setState` deviennent les `states` de l'entité ; `texts` = id de l'XP.
- **Retouches** : `Content/content.overrides.json` (créé vide, jamais écrasé) fusionné à chaque import : clé par clé,
  `null` retire, tableaux à `id` élément par élément (`"$remove": true` retire). Ne pas modifier `content.json` à la main.
- **Fiche et scène** : modules Content (`m_Content`) et Localization (langues du paquet, langue source) posés ;
  `DataXpContent` branché à côté de l'`XpBootstrap` (point `PF_PoiPoint`, fiche `PF_MRStepPanel` cachée) s'il manque.
- **Textes** : `texts/<langue>.json` → table de l'XP (hook Localization) ; une cellule vide n'efface rien ; langue
  absente du projet signalée.
- **Extension** : `IXpImportHook` (Studio) — toute classe qui l'implémente est appelée après l'import.

## Voix de l'XP (import du storyboard)

Le paquet contient `voices/voices.json` : une entrée par réplique (clé `VO_SC01_ARI_01`, voix voulue, texte par langue)
et une piste par scène (`VO_SC01` = ses répliques dans l'ordre), plus les cartes (`VO_ACCUEIL`, `VO_FIN`).
À l'import (`XpImportVoices`), dans `<XP>/Art/Audio/Voix/<langue>/` :

- une piste par réplique et par langue `VO_SC01_ARI_01_fr.wav` + son texte `.txt` (synchro labiale Evabox) ;
- une piste par scène `VO_SC01_fr.wav` qui enchaîne ses répliques (0,45 s entre deux), celle que joue `media.voice` ;
- tout est inscrit dans le groupe Addressables `<Id>-Data`.

Le contenu écrit `voice: "VO_SC01"` : le Kit charge `VO_SC01_<langue courante>` s'il existe, sinon `VO_SC01`
(`ContentVoice`, médias et cartes).

**Remplacer une voix** : déposer l'enregistrement (WAV 16 bits, même échantillonnage pour toute la scène) sous le même
nom. Un fichier généré porte une marque dans le dossier caché `.tts/` ; sans marque, le fichier est un enregistrement :
l'import ne l'écrase jamais et la piste de scène l'utilise. Supprimer une marque fige la voix générée telle quelle.

**Moteurs** : `sapi` (Windows, hors ligne, voix « Desktop » installées ; une langue sans voix est signalée, pas
bloquante) ; `aucun`. Un autre moteur (ElevenLabs) s'ajoute en implémentant `IVoiceProvider` (`Id`, `CannotSpeak`,
`Generate`) dans un assembly Editor : il est trouvé par son `Id`, choisi dans la fiche du storyboard (Plateau › Moteur
de voix). La voix de chaque personnage se règle dans le storyboard (« Voix de synthèse » : nom SAPI, ou identifiant de
voix ElevenLabs).

## Chaîne avec le serveur du storyboard

1. Storyboard › Export › **Publier le paquet** : le paquet (avec médias) est déposé sur le serveur.
2. Unity : MRKit › Importer un paquet XP… › **Depuis le storyboard** (adresse du serveur, jeton `sbk_` créé dans
   « Mon compte » du storyboard ; gardés dans les EditorPrefs de la machine) › Lister › Télécharger › Importer.
   CLI : `StoryboardLink.List()`, `StoryboardLink.ImportFromStoryboard("<id du projet ou code de l'XP>")`.
3. Chaque import (et build) renvoie son compte rendu au storyboard : onglet Export › Suivi de production
   (`StoryboardLink.Report`).

**Serveur de build** : une cible qui importe le dernier paquet publié puis construit l'APK, et renvoie l'import et le
build au storyboard. Adresse et jeton en variables d'environnement `STORYBOARD_URL` et `STORYBOARD_TOKEN` (prioritaires
sur les EditorPrefs) sur la machine du serveur de build :

```json
"xp-storyboard": {
  "method": "Evaveo.MRKit.Content.Import.StoryboardLink.ImportThenBuild",
  "args": ["{xp}"],
  "artifacts": "Builds/{xp}"
}
```

Attention : le serveur de build travaille dans un workspace remis à zéro depuis Plastic ; ce que l'import y écrit sert
au build mais n'est pas commité. Le storyboard reste la source : l'import est rejoué à chaque build.

## Thème des panels et placement (import du storyboard)

- **Thème** : les champs « Panel » de la fiche du storyboard (fond + opacité, texte, texte secondaire, accent, texte sur
  l'accent, contour) donnent les 11 jetons `--mr-*` de `Dev/UI/<Id>Theme.uss` (les autres sont dérivés : contour et
  fonds secondaires = texte en transparence, bord d'accent = accent assombri de 25 %). Un `<Id>Theme.uss` fait à la
  main (sans l'en-tête « Généré par l'import du storyboard ») n'est jamais écrasé. La palette de direction artistique
  du storyboard n'est jamais appliquée à l'interface.
- **Placement** : le storyboard ne place plus les ancrages. Une entité sans position est un ancrage placé dans Unity :
  l'import ne le déplace pas ; s'il manque, il est créé au centre de la maquette et signalé « à placer ».
