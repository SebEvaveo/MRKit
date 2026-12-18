# Lighting

## À quoi ça sert

Éclairage : jour / nuit temps réel ou lightmaps précalculées, pipeline de rendu propre à l'XP, fondu de zones.

## Réglages

`m_RenderPipeline` (vide = celui du projet), `m_LightmapMaxSizeAndroid`, `m_LightmapCompressionAndroid`, `m_BakePrefab`.

## Étapes de démarrage et sorties

Aucune.

## Services

`IRenderPipelineSource` (pipeline posé le temps du build) ; onglet Éclairage du gestionnaire d'XP.

## Paquets requis

Aucun.

## Lumière cuite d'un prefab : un jeu ou plusieurs (2026-12-07)

- **`PrefabLightmaps`** (sur la racine du prefab) porte la cuisson : un seul jeu de lightmaps, posé seul au démarrage,
  ou plusieurs **variantes nommées** (clé libre : id d'époque, saison, état de chantier…). Cuisson des variantes :
  `LightmapVariantCapture` (Editor), une cuisson par état montré.
- **`LightmapVariantDriver`** choisit la variante selon les paramètres de l'XP :
  - **source** de la clé : tout composant qui implémente `ILightmapKeySource` (socle ; ex. `CarteBoard` de Plateau3D,
    clé = époque), trouvé dans les parents si le champ est vide ; ou le code de l'XP (`Show(clé)`) ;
  - **alias** : plusieurs clés pour une même cuisson ;
  - **repli** d'une clé non cuite : variante précédente puis suivante dans l'ordre de la source (défaut), précédente,
    suivante, variante par défaut, ou rien.
- Un module qui veut piloter des lightmaps implémente `ILightmapKeySource` : il ne dépend pas de Lighting.

## Cuisson par variante automatique (2026-12-08)

- **« Cuire l'éclairage »** (`XpExtensions.Bake(id)`) cuit **une variante par clé** quand le prefab cuit contient une source
  qui sait montrer un état dans l'Editor (`ILightmapKeyPreview`, socle ; ex. `CarteBoard` : l'époque) avec au moins deux
  clés : chaque clé est montrée, cuite, puis rangée comme variante de `PrefabLightmaps` (anciennes cuissons oubliées,
  variante par défaut = première clé). `LightmapVariantDriver` choisit ensuite la variante en Play. Sinon : un seul jeu.
- Lightmaps : `<prefab>_Lightmap-<clé>-<i>_light|shadowmask` dans le dossier de cuisson, réglage Android de la fiche appliqué.
- `Options.ByVariant = false` pour forcer un seul jeu. `LightmapVariantCapture` (scène ouverte, à la main) reste disponible.

## Light probes qui suivent le plateau (2026-12-15)

Les probes de Unity sont figées dans le monde, à la pose de la cuisson ; le plateau est posé et tourné sur la table
au runtime, donc les objets mobiles (personnages, animaux, bateaux) ne les trouvaient plus. Et la cuisson par variante
retire les données d'éclairage de la scène, probes comprises.

- **Cuisson** : placer des `Light Probe Group` dans la scène de travail (au-dessus du plateau, plus serrés là où la
  lumière change : sous les arbres, au bord des bâtiments), puis cuire avec les boutons de `LightmapVariantDriver`
  (`VariantSceneBake` / `LightmapVariantCapture`). Chaque variante relève les probes dans l'espace du plateau
  (`PrefabLightmaps.Variant.Probes`) et `BoardLightProbes` est posé sur la racine du prefab. Le baker en scène
  temporaire (`PrefabLightmapBaker`) ne relève pas de probes : la scène temporaire n'en a pas.
- **En jeu** : `BoardLightProbes` éclaire les renderers sous le plateau qui lisent les probes (*Light Probes* = Blend
  Probes) et ne sont pas dans les lightmaps : mélange des probes voisines de leur position sur le plateau, rotation du
  plateau appliquée (`BoardProbeMath.Rotate`, exacte), donné par `LightProbeUsage.CustomProvided`. Recalcul seulement
  quand le plateau bouge, qu'un objet se déplace de plus de `m_MoveThreshold` sur le plateau ou que la variante change ;
  objets apparus repérés toutes les `m_RescanInterval` s. Local à chaque casque, rien sur le réseau.
- Un objet mobile **hors** du plateau (pas enfant) n'est pas suivi.

## Aperçu hors Play

`LightmapVariantDriver` implémente `ILightmapPreview` (socle) : un outil Editor montre la cuisson d'une clé hors Play
(`ShowLightmapPreview`) puis remet la scène exactement comme avant (`EndLightmapPreview`). Ex. le panneau « Époques » de
Plateau3D. La cuisson ignore les objets non enregistrés (`HideFlags.DontSave`, ex. les oiseaux d'aperçu).

## Ciel cuit (skybox d'une plongée, 2026-12-18)

Un ciel peint (dôme modélisé et peint dans la DA) devient une skybox Cubemap : une **reflection probe** au centre du
dôme, dans une scène de cuisson à part, en tire le cubemap ; le dôme n'entre jamais dans le build. Pendant la plongée,
`BoardDive` (module Table) pose ce matériau et le fait **tourner avec la maquette** (`m_SkyFollowsContent`) : le ciel
est cuit dans le repère de la maquette, un soleil peint y reste aligné sur sa lumière quelle que soit la table.

- **Fiche `BakedSky`** (menu *Create > MRKit > Ciel cuit*, Editor) : plateau + chemin du repère (la maquette) + chemin de
  la lumière, scène de cuisson, cubemap, `m_PaintInfo` (JSON `{"sun": [azimut, élévation, rayon]}` écrit par l'outil
  qui peint le dôme). Azimut 0 = +Z, 90 = +X, dans le repère de la maquette.
- **Outils** (`BakedSkies`, CLI) : `Survey(fiche)` relève la direction de la lumière dans la fiche (le script de
  peinture la lit) ; `Bake(fiche)` cuit la probe (scène ouverte en additif si besoin, compilation de shaders
  synchrone) et note l'empreinte de ce qu'elle a vu ; `Status(fiche)`.
- **Contrôle de build** (`BakedSkyBuildCheck`, **bloquant**) : lumière déplacée depuis le relevé, soleil peint ailleurs
  que la lumière (tolérance `m_Tolerance`, 1°), ou scène / dôme / matériaux / shaders / textures changés depuis la
  cuisson. `XpBuild.Build`, `BuildWebGL`, `BuildDesktop` et la publication en données refusent alors l'XP
  (`BuildChecks.BlockingModuleProblems`), comme l'onglet Build.
- **Pièges** : le dôme doit être *Reflection Probe Static* (sinon cubemap uni, couleur de fond de la probe) ; importer
  le cubemap **sans convolution ni mips** (sinon flou) ; Android en ASTC.
- Exemple : GalloRomaine, `Art/Environments/Sky/` (recette dans son `Art/CLAUDE.md`).
