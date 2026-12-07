# DA Aquarelle — règles pour l'IA

Avant de produire un asset dans cette DA : lire `Documentation~/01_Bible.md` puis la recette du type d'asset dans
`Documentation~/02_Production.md`, et **ouvrir le sample le plus proche** (`Samples/`) : il montre l'entrée, la
sortie et les chiffres attendus. Imiter le sample plutôt que réinventer.

## Règles

- **Le détail est dans le trait, pas dans la géométrie.** Modèles simples, low-poly ; tout ce qui est petit (tuiles,
  briques, plis, lacets, visage) est dessiné.
- **Personnage** = concept 2D trait + couleurs en aplats (vue de face, A-pose, fond blanc, sans ombre portée ni
  nuancier) → Tripo image-to-model `face_limit` 2000, texture `detailed` → `_Commun/Tools~/Blender/tripo_perso_export.py`
  → matériau copié de `M_DA_Aquarelle_Personnage` (mode BaseColor). Pas de vertex paint, pas d'encre refaite à la main
  (méthodes abandonnées : `Documentation~/Historique.md`).
- **Bâtiment / décor** = modèle Blender low-poly à taille réelle, UV en îlots plans, encre dessinée dans un atlas
  (`Tools~/Blender/da_aquarelle_*.py`), couleur en vertex paint 4 pigments.
- **Pas de modèle fabriqué par script dans Unity** : Blender produit les FBX, Unity place.
- Ne jamais modifier le shader pour un seul projet : régler les copies de matériaux. Une évolution du shader doit
  garder les samples intacts (les recapturer).
- Le pack ne dépend d'aucune XP : pas de référence vers `Assets/XPs/…`, ni vers le reste du Kit hors `DA/_Commun`.
- Chaque asset livré : captures de contrôle (`04_Validation.md`) **dans la scène de référence**, à côté d'un sample.
- Un asset réussi et représentatif devient un sample (dossier `Samples/<Nom>/` + `README.md` + `Source~/`).
- Tripo coûte des crédits : annoncer le coût avant de lancer, une génération à la fois, relever le `task id`.
