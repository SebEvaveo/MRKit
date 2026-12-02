# Localization

## À quoi ça sert

Langues : langue de départ de l'XP, tables de textes chargées avant le contenu, onglet Langues du gestionnaire d'XP
(grille de traduction, liens Google Sheets, import / export). Le texte TextMeshPro passe par `ArabicShaper.ForTmp`.

## Réglages

`m_DefaultLanguage` (code, ex. `en` ; vide = langue du système ; appliqué tant que rien n'a été choisi sur l'appareil), `m_Tables` (tables de l'XP),
`m_LoadSeconds` (attente maximale des tables).

## Étapes de démarrage et sorties

`languages` (phase Permissions) : pose la langue de départ, attend les tables. Sortie : `skip` (continuer sans attendre).

## Services

Aucun service enregistré ; `KitLoc` (langue courante, textes), `LanguagePicker`, onglet Langues.

## Paquets requis

`com.unity.localization` 1.5.14 ou plus (`MRKIT_LOCALIZATION`).
