# Evaveo MR Kit (`com.evaveo.mrkit`)

Socle MR/AR pour casques (Meta Quest d'abord) et modules optionnels : placement sur table, multijoueur local,
colocalisation, mains physiques, éclairage, VR complète, outils d'éditeur.

## Installation

**Consommation** (projet qui utilise le paquet) — dans `Packages/manifest.json` :

```json
"com.evaveo.mrkit": "https://github.com/SebEvaveo/MRKit.git#v0.1.0"
```

**Édition** (projet qui fait évoluer le paquet) : cloner le dépôt dans `Packages/com.evaveo.mrkit` (sous-module si
le projet est lui-même sous Git). `git pull` avant de travailler ; commit + push du paquet avant le commit du projet.

**Accès** : dépôt privé. Identifiants Git du poste (gestionnaire d'identifiants) ou clé SSH ; rien n'est demandé
dans l'Editor (un dépôt inaccessible rend une erreur, sans bloquer).

**Plateforme** : le paquet de plateforme reste au projet hôte, par exemple `com.unity.xr.meta-openxr` pour le module
`Platform.Meta`. Sans lui, ce module ne compile pas et le socle fonctionne.

## Exemples

Package Manager → Evaveo MR Kit → Samples.

## Documentation

[Documentation~/index.md](Documentation~/index.md) ; une page par module. Historique : [CHANGELOG.md](CHANGELOG.md).
