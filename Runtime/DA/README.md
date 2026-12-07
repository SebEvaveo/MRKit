# Bibliothèque de DA

Une **DA** (direction artistique) = un pack prêt à poser sur un projet : shader, matériaux modèles, textures
communes, outils de production, documentation pour l'humain et pour l'IA, et des **samples** complets qui servent
d'exemples à imiter. Construite dans GodMode tant qu'elle mûrit ; **à terme, dépôt à part** (paquet Unity
`com.evaveo.da`, pas Evabox), pour la récupérer sur d'autres projets.

| Dossier | Rôle |
|---|---|
| `_Commun/` | ce qui sert à **plusieurs DA** : fiche « Échelle de maquette », outils Tripo, export Blender d'un perso Tripo, (à venir) import Unity automatique, assets neutres |
| `Aquarelle/` | DA « maquette de musée peinte à l'aquarelle sur papier Canson » — voir `Aquarelle/README.md` |

## Règles de la bibliothèque

- **Un pack ne dépend d'aucune XP ni du reste du Kit** : seulement des paquets Unity (URP) et de `_Commun/`. C'est
  ce qui permet de le sortir tel quel dans son propre dépôt.
- **Ce qui sert à deux DA monte dans `_Commun/`** (un outil, une texture neutre, un script d'import). Une DA ne
  référence jamais une autre DA.
- **Valeurs artistiques modifiables par projet, technique commune** : un projet ajuste ses matériaux (copies des
  matériaux modèles), il ne modifie pas le shader ni les outils du pack. Ce qui est validé sur un projet et vaut
  pour tous remonte dans le pack.
- **Les samples font partie du pack** (dossier `Samples/` de chaque DA, visible dans Unity) : scène de référence +
  un dossier par asset exemplaire (entrée, sortie, chiffres, captures). On en ajoute à chaque asset réussi.
- Dossiers en `~` (`Tools~`, `Documentation~`, `Source~`) : ignorés par Unity, versionnés. Scripts, docs et
  fichiers sources (concepts, `.blend`, GLB) y vivent sans être importés.
- Nommage : `SM_` / `TX_` / `M_` + `DA_<Nom>_` + objet (`SM_DA_Aquarelle_Maison_01`).

## Ajouter une DA

1. Dossier `DA/<Nom>/` avec la même forme qu'`Aquarelle/` (README, CLAUDE.md, `Documentation~/`, `Shaders/`,
   `Materials/`, `Textures/`, `Samples/`, `Tools~/`).
2. Reprendre ce qui existe dans `_Commun/` plutôt que le copier.
3. Une scène de référence dans `Samples/` dès le début : c'est elle qui juge la DA.
