# Net

## À quoi ça sert

Multijoueur en réseau local : balise UDP + lignes TCP (Wi-Fi local), élection d'hôte, état partagé relayé par l'hôte (demande → validation → diffusion).

## Réglages

Rôles (`m_AdminRole`, `m_ParticipantRole`, `m_SingleRole`), délais (`m_HostLostSeconds`, `m_HostSilenceSeconds`), transport (`m_Transport`), reprise (`m_MinTakeover`, `m_MaxTakeover`).

## Étapes de démarrage et sorties

Étape `role` (présentateur / invité). Sortie : `solo`.

## Services

`ISharedSession`, `IRoleChoice`, `ILineLink`.

## Paquets requis

Aucun.
