# Placement.Table

## À quoi ça sert

Pose le plateau de l'XP sur la table scannée (mis à la taille du dessus), sinon devant l'utilisateur ; table virtuelle de repli.

## Réglages

`m_FallbackTable` (prefab de table de repli), `m_FallbackTableHeight`, `m_SearchSeconds` (durée de recherche d'une table).

## Étapes de démarrage et sorties

Étapes `permissions` puis `table`. Sorties de `table` choisies par la fiche : `virtual` (table virtuelle), `front` (devant soi), `retry`.

## Hauteur de la table (PICO, 2026-12-22)

Le sol réglé sur le casque et le sol scanné peuvent différer de dizaines de centimètres. À chaque lancement, une fois la
table trouvée, l'étape `table` demande de poser une main à plat dessus (`TableHeightCheck`) : quatre bouts de doigts au
même niveau, immobiles 1 s (2,5 s loin des hauteurs du scan). L'écart (`TableHeights.Offset`) s'ajoute à toute lecture du
scan (`PlateRoomScan`), pour le Hub puis ses XP. Redemandé si l'écart entre les deux sols change de plus de 5 cm. « Passer »
garde la hauteur du scan. Réglages : `Runtime/Modules/Table/Unity/Resources/TableHeightSettings.asset` (pas sur la fiche :
un champ de plus rendrait incompatibles les XP publiées). Pas demandé sur Quest (aucun `IRoomSource`).

## Services

`IBoardSurface` ; en VR complète, pièce du module `VR`.

## Paquets requis

Requiert le module `Space`.

## Plongée à l'échelle : `BoardDive` (2026-12-14)

Sur la racine du plateau. `DiveAt(repère)` : la maquette (`m_Content`, pas la racine qui porte guides et panneaux)
grandit de `m_Scale` (le dénominateur de l'échelle : 830 pour 1:830) autour d'un repère posé dans la maquette, en
`m_Duration` secondes, et le repère vient sous les pieds du joueur (les yeux restent à leur hauteur, le sol est `m_EyeHeight` = 1,7 m plus bas, ou `m_Floor` s'il est donné ;
jamais l'origine du rig, à hauteur de tête en suivi « Device »). Poser le repère **dans une rue dégagée**, au niveau du sol
de la maquette (pas dans un bâtiment), tourné vers son regard (`m_FaceMarker`). `Surface()` la ramène sur la table. Pendant la
plongée : `m_HideDuring` cachés, découpe de la table coupée (`_GMBoardClipOn`), plan lointain à `m_FarClip`.

Avec une XP en données : un objet hors de la maquette porte un `StateTarget` (valeurs `off` / `on`, `Entered` →
`Surface` / `DiveAt(repère)`), ancrage d'une entité à états avec `selectToggles` et un `poi` : toucher le point plonge,
le retoucher remonte, pour tout le groupe (état partagé ; chacun plonge à sa place). Exemple : GalloRomaine, `d01_plongee`.
