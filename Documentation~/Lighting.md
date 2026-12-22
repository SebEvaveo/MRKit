# Lighting

## À quoi ça sert

Éclairage : jour / nuit temps réel ou lightmaps précalculées, pipeline de rendu propre à l'XP, fondu de zones.

## Réglages

`m_RenderPipeline` (vide = celui du projet), `m_LightmapMaxSizeAndroid`, `m_LightmapCompressionAndroid`, `m_BakePrefab`,
`m_LightLayerUsage` (usage de chaque calque de lumière dans l'XP, voir plus bas).

## Étapes de démarrage et sorties

Aucune.

## Services

`IRenderPipelineSource` (pipeline posé le temps du build) ; onglet Éclairage du gestionnaire d'XP.

## Paquets requis

Aucun.

## Calques de lumière (2026-12-18)

- Plage de Rendering Layers **partagée par toutes les XP** : « Light Layer 01 » à « Light Layer 10 », indices fixes 2 à 11
  (`LightLayers` : `Name`, `Index`, `Mask`). Une lumière dont le masque ne contient qu'un calque n'éclaire que les objets
  de ce calque : une intensité par objet (ex. une lumière par planète, intensité compensant la distance).
- Une seule XP tourne à la fois : chacune réutilise la plage librement. Ce qu'elle met sur chaque calque est noté dans sa
  fiche (`m_LightLayerUsage`, une case par calque), affiché et modifiable dans l'onglet **Éclairage** du gestionnaire d'XP.
- Noms dans les réglages du projet : bouton « Nommer les calques du projet » de l'onglet, ou `LightLayerNames.Ensure()`
  (refuse si un indice de la plage porte déjà un autre nom).
- Le pipeline de l'XP doit avoir les Rendering Layers activés (`m_SupportsLightLayers`). En **Forward**, Unity garde au
  plus 4 à 8 lumières par objet sans tenir compte des calques : un objet à portée de nombreuses lumières perd la sienne.
  Passer alors le renderer de l'XP en **Forward+** (pas de limite par objet, calques filtrés dans le shader).
- Ombres : par défaut un objet ne porte d'ombre que pour les lumières de son calque ; pour qu'un autre objet fasse
  ombre (éclipse), `UniversalAdditionalLightData.customShadowLayers` + `shadowRenderingLayers` sur la lumière.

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
- **Page Éclairage** du Gestionnaire d'XP, section *Ciel de la plongée* : état de chaque ciel du plateau (à jour ou
  pourquoi pas, lumière, soleil relevé et peint, branché ou non sur `BoardDive`) et boutons **Cuire le ciel**,
  **Relever le soleil**, **Ouvrir la scène de cuisson** (en additif), **Brancher sur la plongée**, **Fiche** ;
  **Créer le ciel…** (nom + dôme facultatif + dossier).
- **Outils** (`BakedSkies`, CLI) : `Create(xp, dossier, nom, dôme)` crée la fiche `BakedSky_<nom>` (repère = contenu de
  `BoardDive`, lumière = première directionnelle du plateau, relevée), la scène `SkyBake_<nom>` (probe Custom 2048 HDR,
  fond papier, calque 31) et le matériau Skybox/Cubemap `M_Sky_<nom>`, sans toucher la scène ouverte ;
  `Survey(fiche)` relève la direction de la lumière (le script de peinture la lit) ; `Bake(fiche)` cuit la probe
  (scène ouverte en additif si besoin, dôme passé en *Reflection Probe Static* si besoin, compilation de shaders
  synchrone), crée `TX_Sky_<nom>.exr` à la première cuisson, le règle (Cube, sans convolution ni mips, ASTC 6x6 sur
  Android), le pose dans le matériau et note ce qu'elle a vu (`m_BakedInputs`) ; `Hook(fiche)` pose le matériau sur `BoardDive` ;
  `OpenBakeScene`, `Status`. Peinture du dôme dans la DA : recette « Ciel » du pack (DA Aquarelle :
  `Tools~/Blender/da_aquarelle_sky*.py`, matériau `M_DA_Aquarelle_Ciel`). Sans soleil peint (`m_PaintInfo` vide), rien
  n'est aligné.
- **Contrôle de build** (`BakedSkyBuildCheck`, **bloquant**) : lumière déplacée depuis le relevé, soleil peint ailleurs
  que la lumière (tolérance `m_Tolerance`, 1°), ou scène / dôme / valeurs du matériau / textures changés depuis la
  cuisson (le message nomme ce qui a changé). **Avertit sans bloquer** : shader ou réglages d'import changés depuis (le
  shader de la DA évolue avec le Kit ; recuire si le rendu du dôme a changé). Le relevé (`BakedSkyInputs`) lit le contenu
  des fichiers, jamais `GetAssetDependencyHash`, qui varie avec la plateforme, le poste et le code des shaders. `XpBuild.Build`, `BuildWebGL`, `BuildDesktop` et la publication en données refusent alors l'XP
  (`BuildChecks.BlockingModuleProblems`), comme l'onglet Build.
- **Pièges** (traités par `Bake`) : dôme pas *Reflection Probe Static* = cubemap uni, couleur de fond de la probe ;
  cubemap avec convolution ou mips = flou ; première capture après un import = première face vide ou sans ses traits
  (shader et textures pas encore prêts), d'où deux captures par cuisson.
- Exemple : GalloRomaine, `Art/Environments/Sky/` (recette dans son `Art/CLAUDE.md`).
