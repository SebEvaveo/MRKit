# Historique de la DA Aquarelle

Né dans l'XP GalloRomaine (`Assets/XPs/GalloRomaine/RnD_DA_Aquarelle`, 2026-12-03), rangé en pack le 2026-12-04.
État d'avant rangement : Plastic cs:726. Scripts abandonnés : `D:\10_Projects\_GalloRomaine\Blender\Scripts\_Abandonne\`.

## Passes (2026-12-03)

- **Analyse des essais de blocking** : l'encre est une texture dessinée en UV (pas un effet), la couleur est en
  vertex paint par canaux (4 pigments), le papier est un grain en relief.
- **Modèles Blender** : les maisons « cellas étirées » du premier jet remplacées par des modèles à îlots UV plans et
  un atlas d'encre commun.
- **Éclairage baké** : Shadowmask + lavis d'occlusion dans le shader, passe Meta.
- **Passe contraste** (test en niveaux de gris) : bâtiments de même valeur que le sol (écart-type 37 contre 73 sur la
  référence) → encre 2× plus épaisse et brun-noir, coque de silhouette sur végétation et persos, ombres plus fortes,
  verts éteints, composition resserrée (écart-type 58 après).
- **Passe 3** : coutures d'UV (bande d'encre centrée sur l'arête), 3 familles de toits, 5 silhouettes de personnages,
  encre du sol dessinée d'après le plan de la scène.

## Personnages (2026-12-04) — trois essais

1. **Perso procédural Blender** (`rnd_da_perso.py` + `rnd_da_perso_ink.py`) : ~4 000 sommets, une pièce = un îlot UV
   paramétrique, encre dessinée par script, couleurs en vertex color. Correct mais trop « jouet », très long à
   décliner. *Abandonné.*
2. **Tripo depuis le trait seul + encre refaite** : concept de l'utilisateur, trait extrait en local, Tripo
   `face_limit` 2000 ; texture Tripo jetée, encre recomposée (trait du concept projeté de face + traits Tripo passés
   au crayon), couleurs projetées en vertex paint. Taches blanches, dos pauvre, raccords visibles. *Abandonné.*
3. **Tripo depuis un concept trait + couleurs, mode BaseColor du shader** : Tripo dessine tout le perso (dos et
   flancs compris) dans la DA du concept ; le shader rejoue la texture en encre + lavis. **Retenu** (sample
   `Perso_Garcon`).

Leçons : le concept fixe la DA (soigner le concept, pas le post-traitement) ; un ChatGPT qui « redessine au trait »
change le style (refusé) ; reconstruire un pigment pur depuis une couleur sature tout.
