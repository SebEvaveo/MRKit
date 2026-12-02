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

## Prérequis du projet hôte

**TextMesh Pro Essentials** (Window → TextMeshPro → Import TMP Essential Resources) : shaders et police par défaut de
TextMesh Pro. Les assets d'exemple dont le rig a besoin (XR Interaction Toolkit Starter Assets et Hands Interaction
Demo, XR Hands HandVisualizer) sont livrés dans le paquet (`Runtime/Core/Rig/ThirdParty`) : ne pas les réimporter
depuis le Package Manager (ils peuvent coexister : leurs assemblies sont renommées `Evaveo.MRKit.ThirdParty.*`).

**Générateur de texte avancé de UI Toolkit** (Project Settings → UI Toolkit, ou menu `MRKit/Activer le texte avancé
(UI Toolkit)`) : les panneaux du Kit en ont besoin ; un avertissement le rappelle au chargement de l'Editor.

## Exemples

Package Manager → Evaveo MR Kit → Samples : **Minimal MR** (socle seul), **Tabletop** (table, réseau, colocalisation), **Full VR** (VR complète ; poser une pièce sur la fiche, le paquet n'en fournit pas).

## Documentation

[Documentation~/index.md](Documentation~/index.md) ; une page par module. Historique : [CHANGELOG.md](CHANGELOG.md).
