# DA Aquarelle — maquette de musée peinte sur papier

Une maquette posée sur un carnet : **papier Canson partout, trait crayon / encre qui porte le détail, touches
d'aquarelle** (taches qui laissent du papier, cerne au bord, pigment dans le grain). Modélisation simple, le détail
est dans le trait. Faite pour la VR (Quest, URP, Single Pass Instanced).

Scène de référence : `Samples/Scene_Reference/DA_Aquarelle_Reference.unity` (ville gallo-romaine sur un carnet).

## Contenu

| Dossier | Contenu |
|---|---|
| `Shaders/` | `DA_Aquarelle.shader` (`GodMode/DA/Aquarelle`), modes de peinture **Palette 4 pigments** (vertex paint), **Texture couleur** (persos), **Aplat** (couleur unie, blocking ; quantité 0 = papier nu), **Couleur libre** ; `VP_DA_Aquarelle.asset` = profil Vertex Paint d'Evabox (4 pigments nommés). Option **Battement d'ailes** (`_FLAP`, 2026-12-08) pour les oiseaux en vol : modèle sans squelette, avant +Z, ailes le long de X ; même déformation dans toutes les passes ; phase par oiseau `_Phase` (bloc de propriétés, posé par exemple par `BirdFlocks` du Kit GodMode) |
| `Editor/` | `AquarelleShaderGUI` : inspecteur des matériaux (2026-12-08) — sections repliables à la URP Lit, seuls les réglages du mode choisi, pastilles pigment + nuance sur une ligne ; pose les mots-clés du mode. Asmdef `Evaveo.MRKit.DA.Aquarelle.Editor` (Core RP Editor). Nettoyage du même jour : modes SphereTest (→ Aplat) et ShapeTexture, atlas de motifs, texture de hachures, « mesh noir », « inverser le masque » retirés |
| `Materials/` | **modèles** à copier par projet : `M_DA_Aquarelle_Batiment`, `_Sol`, `_Vegetation`, `_Papier`, `_Personnage` (mode BaseColor) |
| `Textures/` | communes à la DA : grain Canson (`_PaperGrain_DT`), pinceau / eau (`_Brush`), hachures (`_Hatch`) |
| `Samples/` | `Scene_Reference/` (scène, modèles, encres, matériaux) ; `Perso_Garcon/` (perso Tripo complet, avec ses sources) |
| `Tools~/Blender/` | modèles et encres de la scène de référence (bâtiments, végétation, sol, planche de contrôle) |
| `Documentation~/` | `01_Bible` (l'intention), `02_Production` (recettes par type d'asset), `03_Integration` (Unity), `04_Validation` (checklist), `Historique`, `Prompts/` |

Outils partagés (Tripo, export d'un perso Tripo) : `../_Commun/`.

## Appliquer la DA à un projet

1. Copier les matériaux modèles de `Materials/` dans le projet (une copie par famille d'assets) ; régler la palette
   des copies, jamais le shader.
2. Produire les assets selon `Documentation~/02_Production.md` (bâtiments : modèle + encre en UV + vertex paint ;
   personnages : concept trait + couleurs → Tripo → mode BaseColor).
3. Lumière : Shadowmask baké + soleil Mixed, objets static (`03_Integration.md`).
4. Contrôler avec `04_Validation.md` : captures dans la scène de référence, à côté des samples.

## Dépendances

URP uniquement. Optionnel : Evabox (outil Vertex Paint, profil `VP_DA_Aquarelle`). Le triplanar « Plateau » lit les
globales `_AquaBoardOn` / `_AquaBoardWorldToLocal` si un composant du projet les publie (sinon repli en monde).
La scène de référence contient un rig XR tiré des samples de l'XR Interaction Toolkit (pour la regarder en casque).
