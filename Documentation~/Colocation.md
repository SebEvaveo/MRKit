# Colocation

## À quoi ça sert

Colocalise les casques par la table scannée (distances aux murs, cap donné une fois par deux coins pincés) ; jamais de plateau deviné : ambigu ou introuvable = caché.

## Réglages

`m_TableReach`, `m_RescanInterval`, `m_BoardHeight`, `m_CornerSnap`, `m_CornerTarget` (prefab avec un `ICornerTarget`), `m_CornerTargetScale`, `m_RecheckDelay`, `m_FollowAfterWake`.

## Étapes de démarrage et sorties

Étape `coloc`. Sorties : `solo`, `retry`, `back` (recharge la scène).

## Services

`ICornerPicking` ; assembly pure `Colocation.Sync` (`TableColocaliser`, `TableSync`).

## Paquets requis

Requiert `Net` et `Placement.Table`.
