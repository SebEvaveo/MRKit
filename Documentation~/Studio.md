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
- **Textes** : les tables de langues de l'XP (sous son dossier) partent dans son groupe de données à la publication ; changer un texte = republier l'XP, pas le Hub. Les locales (langues disponibles) restent dans le Hub.
- **Compatibilité avec les Hub plus récents** : la publication écrit le contrat de ses données (`XpDataEntry.layout`,
  `TypeLayouts.ForScene` : types sérialisés et leurs champs), le Hub embarque celui de son code
  (`Resources/MRKitTypeLayouts`, `TypeLayouts.ForProject`). Compatible tant que chaque type et champ demandé existe à
  l'identique (`XpData.Missing`) : un Hub plus récent reste compatible, une XP qui utilise un type nouveau demande un
  Hub rebuildé. Publications anciennes : empreinte de code comme avant.

## Paquets requis

Aucun.
