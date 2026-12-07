# Showcase — effets de vitrine d'une maquette

Repris d'Egypte (2026-12-07). Le contenu (points, fiches, quiz, visite, coupe) passe par le module **Content**
(`DataXpContent`, `BoxCutaway`) ; Showcase n'a que ce qui n'y est pas :

| Composant | Rôle |
|---|---|
| `ScanSweep` | Balayage holographique joué au démarrage et à chaque changement de vue de `BoardZoomPan` (global shader réglable). |
| `BoardClipWalls` | Profil du terrain sur les parois de la découpe du zoom (texture globale 4 lignes, noms réglables). |
