using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// <see cref="ISharedSession"/> au-dessus de la session courante : un <see cref="HostSession"/>, un
    /// <see cref="ParticipantSession"/>, ou rien (seul). <see cref="Swap"/> la remplace (rôle choisi, reprise, passage
    /// participant).
    /// </summary>
    public sealed class SessionPair : ISharedSession
    {
        public HostSession Host { get; private set; }

        public ParticipantSession Participant { get; private set; }

        public NetRole Role => Host != null ? NetRole.Host : Participant != null ? NetRole.Participant : NetRole.Solo;

        public bool IsHost => Host != null;

        public bool IsParticipant => Participant != null;

        /// <summary>Ce casque mène la séance quand il est hôte (posé par <c>NetSession</c>) ; null = lu sur le jeton de l'hôte.</summary>
        public bool? Guide { get; set; }

        public bool ChosePresenter => Host != null && (Guide ?? NetToken.IsPresenter(Host.Token));

        public ISharedStateView State => (ISharedStateView)Host?.State ?? Participant?.State;

        public IEnumerable<int> Peers => Host?.Peers ?? Enumerable.Empty<int>();

        public long? NowMs => Host != null ? Host.Now : Participant?.HostNow;

        public event Action Swapped;

        public event Action<string, string> StateChanged;

        public void Swap(HostSession host, ParticipantSession participant)
        {
            if (Host != null) Host.Changed -= OnChanged;
            if (Participant != null) Participant.Changed -= OnChanged;
            Host = host;
            Participant = participant;
            if (Host != null) Host.Changed += OnChanged;
            if (Participant != null) Participant.Changed += OnChanged;
            Swapped?.Invoke();
        }

        public void SetAsHost(string key, string value) => Host?.Set(key, value);

        public void Request(string key, string value) => Participant?.Request(key, value);

        public bool SendLine(string line)
        {
            if (Host != null)
            {
                Host.SendLine(line);
                return true;
            }
            if (Participant != null)
            {
                Participant.SendLine(line);
                return true;
            }
            return false;
        }

        void OnChanged(string key, string value) => StateChanged?.Invoke(key, value);
    }
}
