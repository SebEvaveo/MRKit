# Placement.Table

## À quoi ça sert

Pose le plateau de l'XP sur la table scannée (mis à la taille du dessus), sinon devant l'utilisateur ; table virtuelle de repli.

## Réglages

`m_FallbackTable` (prefab de table de repli), `m_FallbackTableHeight`, `m_SearchSeconds` (durée de recherche d'une table).

## Étapes de démarrage et sorties

Étapes `permissions` puis `table`. Sorties de `table` choisies par la fiche : `virtual` (table virtuelle), `front` (devant soi), `retry`.

## Services

`IBoardSurface` ; en VR complète, pièce du module `VR`.

## Paquets requis

Requiert le module `Space`.
