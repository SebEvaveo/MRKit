# Net

## À quoi ça sert

Multijoueur en réseau local (Wi-Fi) : menu de partie, balise UDP + lignes TCP, reprise de l'hôte, état partagé relayé par
l'hôte (demande → validation → diffusion).

## Menu de partie

On choisit une **partie**, pas un rôle.

| Écran | Ce qu'on peut faire |
|---|---|
| Accueil | « Jouer à plusieurs » (ouvre une partie), « Rejoindre la table bleue » pour chaque partie ouverte autour (nombre de casques, déjà commencée ou non), « Jouer seul » |
| Partie ouverte ici | nombre de casques connectés, « Je guide la séance : oui / non », « Commencer », « Annuler » |
| Connexion | « Annuler » ; retour à l'accueil avec un message après 8 s sans réponse |

- La **couleur** est tirée parmi celles que personne n'utilise autour. C'est un nom : les parties sont séparées par un
  identifiant, deux tables de même couleur ne se mélangent pas.
- **Guider** : seul le guide fait avancer le scénario (`XpContext.ChosePresenter`, clé `xp.lead`). Sans guide, tout le
  monde peut agir. « Non » par défaut.
- **Sans Wi-Fi**, le menu le dit et ne propose que « Jouer seul ».
- On peut rejoindre une partie déjà commencée.

Côté code : `RoleStep` (étape `role`) porte `IPartyMenu` ; `XpBootstrap` le dessine dans la rangée `roles` du panneau
d'accueil. Textes : `PartyTexts` (clés `kit.party.*`, table « Kit », repli anglais / français dans le code pour les XP
publiées avant ces clés).

## Réglages

`m_SingleRole` (personne ne guide : le bouton « Je guide » n'apparaît pas), délais (`m_HostLostSeconds`,
`m_HostSilenceSeconds`), transport (`m_Transport` : `Auto` = Wi-Fi local ; Wi-Fi Aware, absent des casques récents, n'a pas
de liste de parties), reprise (`m_MinTakeover`, `m_MaxTakeover`). `m_AdminRole` et `m_ParticipantRole` ne sont plus
affichés ; ils restent sur la fiche pour ne pas rendre les XP publiées incompatibles.

## Si l'hôte s'en va

Un autre casque prend le relais avec l'état du groupe. À son retour, l'ancien hôte rejoint la partie et reçoit cet état ;
s'il guidait, il reprend alors la main. Le groupe ne recule pas. L'app du guide relancée : il rejoint sa partie dans la
liste et reprend la main de la même façon.

## Étapes de démarrage et sorties

Étape `role` : elle attend le joueur, sans délai ni sortie automatique.

## Services

`ISharedSession`, `IPartyMenu`, `ILineLink`.

## Versions

Les casques d'un même groupe doivent avoir la même version du Hub : un Hub d'avant les parties (2026-12-23) et un Hub plus
récent ne se voient pas.

## Paquets requis

Aucun.
