# Presenter — personnage présentateur

## À quoi ça sert

Un personnage à taille réelle qui **parle à l'utilisateur** et **se présente autour de la table** : il apparaît au
bord du présentateur une fois le plateau posé, va d'un point à l'autre autour du dessus de table mesuré, se tourne
vers l'utilisateur quand il lui parle (trois quarts, réglable) et revient face à la table. Bouche synchronisée sur la
voix (visèmes Evabox), clignements, expression, gestes du corps.

Tout est en **données** : l'XP n'a pas de code (fiche + prefab du personnage + script + voix).

## Chaîne voix → bouche (norme)

Le Kit **ne refait pas** la synchro labiale : il s'appuie sur le paquet **Evabox** (≥ 0.33), qui fait foi.

| Rôle | Type Evabox |
|---|---|
| Une réplique : audio + texte (ou JSON de visèmes datés) + clés calculées | `EvaboxVisemeTrack` (asset) |
| Visage : 15 visèmes Meta/Oculus, clignements, sourire, sourcils | `EvaboxFace` |
| Joue l'audio et branche la piste sur le visage | `EvaboxSpeaker` (+ `AudioSource`) |
| Texte → visèmes calés sur l'audio (français, anglais), horodatage TTS, Rhubarb | `EvaboxVisemeAligner`, `EvaboxVisemeFile` |

Le Kit ajoute : le déplacement et le regard (`MRPresenter`), les gestes du corps sans clip (`PresenterGestures`,
repris de `GauloisParle`), le script en données (`PresenterScript`), la mise en scène autour de la table
(`PresenterDirector`) et le rangement des voix (`PresenterVoiceTools`).

### Fichiers d'un personnage

```
Art/Characters/<…>/<Perso>/
  PF_<Perso>.prefab          MRPresenter (racine) · Animator humanoïde · EvaboxFace · EvaboxSpeaker + AudioSource · PresenterGestures
  Voice/
    VO_<Perso>_01_fr.mp3     audio (wav / mp3 / ogg)
    VO_<Perso>_01_fr.txt     le texte dit, UTF-8            — ou —
    VO_<Perso>_01_fr.json    visèmes datés (format Evabox, Rhubarb, ou « alignment » d'ElevenLabs)
    VO_<Perso>_01_fr_Visemes.asset   piste calculée (EvaboxVisemeTrack) : c'est elle que le script référence
    VO_<Perso>_01_en.mp3 …   même numéro = même réplique dans une autre langue (fr, en, el, mt, ar)
  SO_Presenter_<Perso>.asset le script
```

**Ranger d'un coup** : clic droit sur le dossier `Voice` → *MRKit > Personnage > Normaliser les voix du dossier*
(CLI : `Evaveo.MRKit.Presenter.Editor.PresenterVoiceTools.Normalize("<dossier>")`). Renomme audio, texte et piste
existante au format ci-dessus (GUID gardés, références intactes), réécrit un `.txt` mal encodé en UTF-8, convertit
une ancienne piste SAPI `ms;visème;durée` (générateur `GauloisVoix`) en `.json` Evabox, puis calcule une piste par audio.
Un audio sans texte ni JSON est signalé, pas calculé (la bouche suivrait alors seulement le volume).

## Réglages (fiche)

| Champ | Rôle |
|---|---|
| `m_Prefab` | Prefab du personnage, `MRPresenter` à la racine. |
| `m_Script` | `PresenterScript` (menu *Create > MRKit > Personnage > Présentateur (script)*). |
| `m_Scale` | 1 = taille réelle, debout à côté de la table. |
| `m_FloorBelowBoard` | Hauteur du sol sous le plateau (m), défaut 0,75. |
| `m_StartDelay` | Attente après la pose du plateau (s). |

### Le script

Une suite d'étapes (`PresenterBeat`) : `id` (repère), `spot` (où il se tient), `lines` (une piste par langue ; la
langue courante `KitLoc.Current`, sinon la première), `smile`, `pauseAfter`. `loop` rejoue tout.

`spot` = **bord** de la table (`Presenter` = bord pincé à la colocalisation, côté -Z du plateau ; `Opposite`, `Left`,
`Right`), **position le long du bord** (-1 coin de gauche … 1 coin de droite, vu de l'extérieur face à la table) et
**recul** hors du bord (m). Calculé sur le dessus de table mesuré (`ITablePlacement.Top`), sinon une table supposée de
1,2 × 0,8 m.

### Le personnage (`MRPresenter`)

Vitesse de marche et de rotation, regard vers l'utilisateur pendant qu'il parle (et part du corps tournée), voix 3D ou
plate, noms des booléens d'Animator `Walk` / `Talk` (ceux d'`AC_Figurant` ; absents = ignorés). Sans clip de parole,
`PresenterGestures` anime respiration, tête et bras à partir d'`EvaboxFace.Talking`.

## Étapes de démarrage et sorties

Aucune : le module pose `PresenterDirector` sur l'hôte, qui attend le plateau (`IContentAnchor`) puis joue le script.

## Services

`PresenterDirector` (enregistré dans `MRContext`) : `Presenter` (le personnage), `CurrentBeat`, `JumpTo(id)`.

## Paquets requis

`com.evaveo.evabox` ≥ 0.33 (symbole `MRKIT_PRESENTER`). Module `Localization` (langue de la réplique).

Version minimale du socle : 0.4.0.

## Limites

- Marche en ligne droite d'un point à l'autre, sans évitement : choisir des points qui ne traversent pas la table
  (passer par un coin si besoin).
- Le sol est déduit de la hauteur du plateau (`m_FloorBelowBoard`), pas du scan.
- Un seul présentateur par XP ; pas de réplication réseau (chaque casque joue le script de son côté).
