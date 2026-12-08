# Showcase — effets de vitrine d'une maquette

## À quoi ça sert

Repris d'Egypte (2026-12-07). Le contenu (points, fiches, quiz, visite, coupe) passe par le module **Content**
(`DataXpContent`, `BoxCutaway`) ; Showcase n'a que ce qui n'y est pas :

| Composant | Rôle |
|---|---|
| `ScanSweep` | Balayage holographique joué au démarrage et à chaque changement de vue de `BoardZoomPan` (global shader réglable). |
| `BoardClipWalls` | Profil du terrain sur les parois de la découpe du zoom (texture globale 4 lignes, noms réglables). |

## Réglages

Aucun sur la fiche. Les réglages sont les champs de `ScanSweep` et `BoardClipWalls`, posés sur la maquette.

## Étapes de démarrage et sorties

Aucune.

## Services

Aucun.

## Paquets requis

Aucun déclaré sur la fiche, mais l'assembly ne compile qu'avec `com.unity.xr.meta-openxr` (contrainte `MRKIT_META_OPENXR`).
`com.evaveo.evabox` est pris en compte s'il est présent (`MRKIT_EVABOX`, optionnel).
