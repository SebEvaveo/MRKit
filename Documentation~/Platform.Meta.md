# Platform.Meta

## À quoi ça sert

Plateforme Meta Quest (OpenXR Meta + AR Foundation) : autorisation de scène USE_SCENE, manifeste « sans limites » (BOUNDARYLESS), contrôle des features OpenXR Meta.

## Réglages

Aucun réglage.

## Étapes de démarrage et sorties

Pas d'étape propre : `USE_SCENE` est ajoutée à `RequiredPermissions`, demandée par l'étape `permissions` (une demande à la fois, `PermissionQueue`).

## Services

`MetaScene.ScenePermission` ; post-processeur Gradle du manifeste ; menu `MRKit/Platform/Meta features`.

## Paquets requis

`com.unity.xr.meta-openxr` (symbole `MRKIT_META_OPENXR`). Sans ce paquet, le module ne compile pas et le socle reste intact.
