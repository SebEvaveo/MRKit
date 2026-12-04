# Content

## À quoi ça sert

Socle des **XP en données** (musée, maquette à points d'intérêt) : une XP sans code, décrite par un fichier
`content.json` (entités, composants, scénario). Spec complète : `docs/kit/spec-xp-data.md` du projet hôte.

Étape 1 du pilote (2026-12-04) : le chargement, le scénario et l'état. Les systèmes d'affichage (points, fiches,
médias, zoom, états visuels) viendront ensuite ; ils lisent l'état, ils n'ont pas de logique de scénario.

## Mise en place

1. Fiche : ajouter le module `Content` et y mettre le `content.json` (TextAsset).
2. Scène : sur l'objet de l'`XpBootstrap`, le composant `DataXpContent`, référencé comme contenu du bootstrap.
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
  `quizAnswered`, `filterChanged`, `roleChanged`. Les autres champs d'une règle filtrent les arguments (`"*"` = tout).
- **Actions** : `goToStep`, `next`, `previous`, `endTour`, `openPanel`, `closePanel`, `playMedia`, `pauseMedia`,
  `stopMedia`, `focus`, `unfocus`, `zoom` (`by`), `setState` (`entity` ou `global`, `value`), `toggleState`, `show`,
  `hide`, `setFilter` (`tag`), `openQuiz`, `closeQuiz`, `setMode` (`presentation` / `free`). `script` est réservée
  (refusée tant qu'il n'y a pas d'interpréteur). Sans `entity`, une action vise l'entité du pas ou du déclencheur.
- **Variables** : `$entity`, `$step`, `$focus`, `$panel`.
- **Conditions** (`if`, sur une règle ou une action) : égalités sur `step`, `focus`, `panel`, `media`, `mode`,
  `filter`, `quiz`, `role` (`presenter` / `guest`), `state.<entité>`, `global.<nom>`. Vide = « rien ».

## État

Toute action est une écriture de clés : `xp.step`, `xp.focus`, `xp.zoom`, `xp.panel`, `xp.media`, `xp.mstart` (début
sur l'horloge partagée, ms), `xp.playing`, `xp.filter`, `xp.quiz`, `xp.mode`, `xp.started`, `s.<entité>`, `g.<nom>`,
`v.<entité>` (`show` / `hide`). En **Présentation** (défaut), seul le présentateur (hôte ou seul) joue le scénario et
l'hôte refuse toute clé du contenu venant d'un participant ; en **Libre**, chaque casque a sa vue locale
(`ContentStateRouter`), rien ne part sur le réseau, et le retour en Présentation la jette. Les actions de départ ne
sont jouées qu'une fois par session (`xp.started`) : une reprise d'hôte ne les rejoue pas.

## Réglages

`ContentConfig` : `m_Content` (TextAsset). La fiche est invalide si le fichier manque ou a des problèmes.

## Étapes de démarrage et sorties

Aucune : le contenu commence au `Begin` du bootstrap.

## Services

`ContentRuntime` (enregistré par `DataXpContent` à son `Begin`) : `Document`, `State`, `Changed`, `CanAct`,
`Anchor(entité)`, et les gestes `Select`, `Button`, `MediaEnded` (ignorés quand ce casque n'a pas la main).

## Assemblies

| Asmdef | Contenu |
|---|---|
| `Evaveo.MRKit.Content` (logique pure, testée) | `ContentDocument`, `ContentLoader`, `ContentVocabulary`, `ContentKeys`, `ContentState` (`IContentState`, `MemoryContentState`, `ContentStateRouter`, `ContentConditions`), `ScenarioRunner`, `ContentAuthority` |
| `Evaveo.MRKit.Content.Unity` | `ContentConfig`, `ContentModule`, `DataXpContent`, `ContentRuntime`, `XpContextContentState` |

Tests : `--filter Evaveo.MRKit.Content`.

## Paquets requis

Aucun.

Version minimale du socle : 0.2.2.
