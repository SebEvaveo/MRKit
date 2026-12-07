# 04 — Validation d'un asset

Un asset n'est pas fini tant que ces points ne sont pas vérifiés **dans la scène de référence**
(`Samples/Scene_Reference/DA_Aquarelle_Reference.unity`), à côté du sample de sa famille.

## Captures obligatoires

- Gros plan de face, 3/4 et dos (caméra à ~2 hauteurs de l'objet).
- Plan moyen avec le sample voisin (même cadrage que la capture du sample, `Source~/capture_unity.png`).
- Capture en **niveaux de gris** du plan moyen : l'objet se détache-t-il par la valeur ?
- Pour un perso : rendu Blender 4 vues de la texture Tripo brute, avant Unity.

## Checklist

- [ ] Papier visible : pas d'aplat qui couvre tout ; les blancs restent du papier.
- [ ] Trait présent, lisible au plan moyen, même couleur d'encre que le reste (#2B1C14).
- [ ] Couleurs dans la palette de la famille (ou celles du concept pour un perso), sans saturation parasite.
- [ ] Silhouette lisible (coque fine, sans pointes ni trous).
- [ ] Pas de couture d'UV blanche sur les arêtes ; pas de facette blanche isolée.
- [ ] Échelle cohérente avec les voisins ; pied au sol ; face vers −Z.
- [ ] Budget respecté (`01_Bible.md`, Budgets).
- [ ] Console Unity : 0 erreur, 0 warning liés à l'asset.
- [ ] Lumière rebakée si l'objet est static.
- [ ] En casque, quand c'est le but : lisible à la distance de jeu.

## Devenir un sample

Si l'asset est représentatif et réussi : dossier `Samples/<Nom>/` avec le FBX, la texture, le matériau, un
`README.md` (entrée, commandes, chiffres, défauts connus) et `Source~/` (concept, prompt, requête, captures).
