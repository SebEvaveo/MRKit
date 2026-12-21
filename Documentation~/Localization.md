# Localization

## À quoi ça sert

Langues : langues du projet (ses locales Unity), langues proposées par chaque XP, chaîne de repli explicite (jamais de
texte vide), tables de textes chargées avant le contenu, rapport des textes manquants, onglet Langues du gestionnaire
d'XP (langues du projet + / −, profil de l'XP, grille de traduction, liens Google Sheets, import TSV). Le texte
TextMeshPro passe par `ArabicShaper.ForTmp` (ou `LocTmp.Set`, qui pose aussi la police de la langue). Étiquette
posée dans la scène sans code : `LocTmpLabel` (table + clé dans l'Inspector, suit le changement de langue).

## Langues du projet = ses locales

Aucune liste écrite dans le code. Une langue = une locale Unity (`Locale xx.asset`, dans le dossier des langues des
réglages du Studio, `LanguagesRoot`, par défaut `Assets/Localization`) portant la métadonnée **`KitLanguage`** : nom
dans la langue (sélecteur ; vide = nom de la culture), droite à gauche, police UI Toolkit, police TextMeshPro. La langue
**source** est la *project locale* des réglages Localization (`en` à défaut) : dernier maillon de toute chaîne de repli,
langue des textes du Kit.

- Ajouter : onglet Langues › « + Ajouter la langue », ou `XpLang.AddLanguage("he")` (`nativeName`, `rightToLeft`
  facultatifs, sinon tirés de la culture) : locale + une table dans **chaque** collection (Kit, XP, voix off). La colonne du
  Google Sheet est créée à la prochaine **poussée** (en-tête = le code).
- Retirer : « − » (avec confirmation) ou `XpLang.RemoveLanguage("mt")` : tables et locale supprimées ; la source ne peut pas
  l'être ; les colonnes du Sheet restent (ignorées).
- `XpLang.Languages()` : liste. `XpLang.MoveLanguagesToProject()` (bouton « Ranger dans le projet ») : déplace réglages et
  locales encore dans le paquet vers le dossier du projet (GUID gardés).
- Nouveau projet : `MRKit/Langues/Mettre en place` (`KitLocSetup.Ensure()`) part de `en` + `fr` (langues des textes du Kit).

## Réglages (fiche, module Localization, v2)

| Champ | Rôle |
|---|---|
| `m_Languages` | langues proposées, « fr, en, ar » ; vide = toutes celles du projet (ordre du projet) |
| `m_AuthoredLanguage` | langue d'écriture de l'XP (★ dans la grille) ; vide = source |
| `m_DefaultLanguage` | langue au premier lancement ; vide = système si proposée, sinon langue d'écriture |
| `m_Mode` | `Choice` (le joueur choisit, gardé sur l'appareil) · `Forced` (langue par défaut imposée, pas de sélecteur) · `System` (langue de l'appareil si proposée) |
| `m_Fallback` | langues essayées avant la langue d'écriture, « en » ; vide = aucune |
| `m_Fonts` | polices propres à l'XP par langue (remplacent celles de `KitLanguage`) |
| `m_Tables`, `m_LoadSeconds` | tables de l'XP attendues au démarrage, attente maximale |

CLI : `XpLang.Xp(id)` (profil et chaîne de chaque langue), `XpLang.SetXp(id, languages|authored|default|mode|fallback, valeur)`.
Mise à niveau v1 → v2 : champs neutres, comportement inchangé.

## Chaîne de repli

`langue courante → m_Fallback → m_AuthoredLanguage → source → clé` (sans doublon, limitée aux langues du projet ;
`LocRules.Chain`). Les tables du Kit : `courante → source → clé`. Toutes les langues de la chaîne sont chargées ; une
langue hors chaîne n'est jamais utilisée. Ex. Experis (écrite en `fr`) sur un casque en anglais : `en → fr → clé`.

Langue de départ (`LocRules.StartLanguage`) : Forced = défaut, sinon écriture ; System = appareil, puis comme Choice ;
Choice = choix gardé, défaut, appareil, écriture ; chacune seulement si proposée, sinon la première proposée.

## Textes manquants

Plus d'avertissement par clé au runtime. Rapport par XP : bloc de l'onglet Langues, `XpLang.MissingKeys(id)` (par langue
proposée : cases vides et langue affichée à la place ; clés sans aucun texte dans la chaîne, affichées par leur clé), et
`XpCli.Doctor(id)` signale ces dernières ainsi qu'une langue proposée ou d'écriture absente du projet
(`IModuleDiagnostic` du Studio).

## Étapes de démarrage et sorties

`languages` (phase Permissions) : applique le profil de la fiche (`KitLoc.Configure`), pose la langue de départ dès que
Unity Localization est prêt, attend les tables (toute la chaîne). Sortie : `skip` (continuer sans attendre).

## Services

Aucun service enregistré ; `KitLoc` (langue courante, `Available` = langues de l'XP, `CanChoose`, `UiFont` / `TmpFont`,
textes), `LanguagePicker` (masqué si rien à choisir), `LocUi` (texte lié, sens, police), `LocTmp`, onglet Langues.

## Paquets requis

`com.unity.localization` 1.5.14 ou plus (`MRKIT_LOCALIZATION`).
