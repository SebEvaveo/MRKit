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

## Aperçu hors Play

`LightmapVariantDriver` implémente `ILightmapPreview` (socle) : un outil Editor montre la cuisson d'une clé hors Play
(`ShowLightmapPreview`) puis remet la scène exactement comme avant (`EndLightmapPreview`). Ex. le panneau « Époques » de
Plateau3D. La cuisson ignore les objets non enregistrés (`HideFlags.DontSave`, ex. les oiseaux d'aperçu).
