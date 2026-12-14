using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>État partagé de la session, en lecture (clés texte).</summary>
    public interface ISharedStateView
    {
        IEnumerable<KeyValuePair<string, string>> Entries { get; }

        bool TryGet(string key, out string value);
    }

    /// <summary>
    /// Session partagée vue par le socle (<c>XpContext</c>) : ce casque est hôte, participant, ou seul. Fournie par le
    /// module réseau ; absente = toujours seul.
    /// </summary>
    public interface ISharedSession
    {
        NetRole Role { get; }

        bool IsHost { get; }

        bool IsParticipant { get; }

        /// <summary>
        /// Ce casque est l'hôte **et** a choisi le rôle de présentateur (pas un participant devenu hôte par élection) :
        /// c'est lui qui mène la séance.
        /// </summary>
        bool ChosePresenter { get; }

        /// <summary>État partagé de la session courante ; null quand ce casque n'est ni hôte ni participant.</summary>
        ISharedStateView State { get; }

        /// <summary>Hôte : identifiants des participants connectés ; vide sinon.</summary>
        IEnumerable<int> Peers { get; }

        /// <summary>Horloge partagée en ms (celle de l'hôte) ; null hors session.</summary>
        long? NowMs { get; }

        /// <summary>Hôte : écrit une valeur partagée (sans validation).</summary>
        void SetAsHost(string key, string value);

        /// <summary>Participant : demande une valeur à l'hôte.</summary>
        void Request(string key, string value);

        /// <summary>Ligne brute : hôte vers tous les participants, participant vers l'hôte. Faux hors session.</summary>
        bool SendLine(string line);

        /// <summary>La session a changé (rôle choisi, reprise d'hôte, passage participant, session perdue).</summary>
        event Action Swapped;

        /// <summary>Une valeur partagée a changé.</summary>
        event Action<string, string> StateChanged;
    }

    /// <summary>
    /// Ce que le socle demande à la session : valider une demande d'un participant (hôte), traiter une ligne propre à
    /// l'XP. Enregistré par le point d'entrée, lu par le module réseau.
    /// </summary>
    public sealed class SessionHooks
    {
        public Func<string, string, bool> Validate;
        public Func<int, string, bool> Extra;
    }
}
