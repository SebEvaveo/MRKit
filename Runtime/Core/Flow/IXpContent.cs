using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Flow
{
    /// <summary>
    /// Extension point of an XP: <see cref="XpBootstrap"/> runs the common welcome path, then hands over.
    /// Implemented by a MonoBehaviour referenced on the bootstrap.
    /// <para>
    /// The role can change while the XP runs: a participant takes over when the host leaves, and a host that hears a
    /// stronger host steps down. Subscribe to <see cref="XpContext.RoleChanged"/> in <see cref="Begin"/> to start or
    /// stop acting as the authority (host-only decisions, extra lines). Requests from participants can be refused by
    /// also implementing <see cref="IXpRequestValidator"/> on the same component.
    /// </para>
    /// </summary>
    public interface IXpContent
    {
        /// <summary>The board is placed, the role is known (and the participant colocalised).</summary>
        void Begin(XpContext ctx);

        /// <summary>The XP stops (bootstrap destroyed).</summary>
        void End();
    }

    /// <summary>
    /// Optional, on the same component as <see cref="IXpContent"/>: the host asks it before applying a participant's
    /// request (request, validate, broadcast). Without it every request is accepted. Not asked for the host's own writes.
    /// </summary>
    public interface IXpRequestValidator
    {
        bool Validate(string key, string value);
    }

    /// <summary>What the XP gets once the welcome path is done. Sessions change on a host takeover / step-down.</summary>
    public sealed class XpContext
    {
        readonly Dictionary<string, string> m_Local = new Dictionary<string, string>();
        Func<int, string, bool> m_Extra;

        /// <summary>
        /// Façade over the modules' services: <see cref="Board"/> reads <see cref="IContentAnchor"/>, <see cref="TableBounds"/>
        /// / <see cref="TableTop"/> read <see cref="ITablePlacement"/>, and the sessions follow <see cref="ISharedSession"/>
        /// (<see cref="ISharedSession"/>) when those are registered.
        /// <paramref name="services"/> may be null (tests, <c>XpTestContexts</c>).
        /// </summary>
        internal XpContext(ExperienceDefinition definition, MRContext services)
        {
            Definition = definition;
            Services = services;
            if (services == null)
                return;
            services.TryGet(out m_Anchor);
            services.TryGet(out m_Placement);
            if (services.TryGet<ISharedSession>(out var session))
                UseSession(session);
        }

        /// <summary>Suit cette session (rôle, état partagé). Une seule fois ; tests : <c>XpTestContexts</c>.</summary>
        internal void UseSession(ISharedSession session)
        {
            Session = session;
            session.Swapped += OnSwapped;
            session.StateChanged += Raise;
        }

        readonly IContentAnchor m_Anchor;
        readonly ITablePlacement m_Placement;
        Transform m_Board;

        public ExperienceDefinition Definition { get; }

        /// <summary>The modules' services (null in tests built without them).</summary>
        public MRContext Services { get; }

        public NetRole Role { get; internal set; } = NetRole.Solo;

        /// <summary>
        /// The board instance: the module's content anchor when one is registered and placed, else the one set by the
        /// bootstrap (from <see cref="ExperienceDefinition.Board"/>); null if none spawned.
        /// </summary>
        public Transform Board
        {
            get
            {
                var anchored = m_Anchor?.Anchor;
                return anchored != null ? anchored : m_Board;
            }
            internal set => m_Board = value;
        }

        Func<Vector2?> m_TableBounds;

        /// <summary>
        /// Size of the scanned table top under the board, in metres: x along the board's right, y along its forward.
        /// Null without a board or without a scanned table under it. Measured on each read (the scan refines over time).
        /// </summary>
        public Vector2? TableBounds => m_Placement != null ? m_Placement.Bounds : m_TableBounds?.Invoke();

        /// <summary>Where <see cref="TableBounds"/> comes from without an <see cref="ITablePlacement"/> service (bootstrap, tests).</summary>
        internal void SetTableBoundsSource(Func<Vector2?> source) => m_TableBounds = source;

        Func<Rect?> m_TableTop;

        /// <summary>
        /// The scanned table top under the board, in metres in the board's frame: <c>x</c> along its right, <c>y</c> along
        /// its forward, centred where the table's centre is (a board is rarely put exactly in the middle). Null without a
        /// board or without a scanned table under it. Measured on each read.
        /// </summary>
        public Rect? TableTop => m_Placement != null ? m_Placement.Top : m_TableTop?.Invoke();

        /// <summary>Where <see cref="TableTop"/> comes from without an <see cref="ITablePlacement"/> service (bootstrap, tests).</summary>
        internal void SetTableTopSource(Func<Rect?> source) => m_TableTop = source;

        /// <summary>La session partagée (module réseau) ; null sans réseau (toujours seul).</summary>
        public ISharedSession Session { get; private set; }

        /// <summary>Ce casque est l'hôte de la session.</summary>
        public bool IsHost => Session != null && Session.IsHost;

        /// <summary>
        /// Ce casque est l'hôte et a choisi le rôle de présentateur : il mène la séance. Faux seul (sans réseau), pour un
        /// participant, et pour un participant devenu hôte parce que personne ne présentait.
        /// </summary>
        public bool ChosePresenter => Session != null && Session.ChosePresenter;

        /// <summary>Ce casque est participant de la session.</summary>
        public bool IsParticipant => Session != null && Session.IsParticipant;

        /// <summary>État partagé de la session (hôte ou participant) ; null seul.</summary>
        public ISharedStateView SharedState => Session?.State;

        /// <summary>Hôte : participants connectés ; vide sinon.</summary>
        public IEnumerable<int> Peers => Session?.Peers ?? Array.Empty<int>();

        /// <summary>Hôte : écrit une valeur partagée sans passer par la validation (reprise d'un état local).</summary>
        public void SetShared(string key, string value) => Session?.SetAsHost(key, value);

        /// <summary>
        /// The session's shared clock in milliseconds (module réseau): the host's own, a participant's estimate
        /// of the host's (within the network latency), this headset's UTC clock in Solo. To start something at the same
        /// moment everywhere, or let a late headset catch up: share a start time, read elapsed time against this.
        /// </summary>
        public long SharedNowMs => Session?.NowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        /// <summary>Host: root of the admin panel (<see cref="ExperienceDefinition.AdminPanel"/>) once built, else null.</summary>
        public VisualElement AdminPanel { get; private set; }

        /// <summary>Host: the admin panel tree was (re)built; bind its buttons here. Raised after every rebuild.</summary>
        public event Action<VisualElement> AdminPanelBuilt;

        internal void SetAdminPanel(VisualElement root)
        {
            AdminPanel = root;
            if (root != null)
                AdminPanelBuilt?.Invoke(root);
        }

        /// <summary>A shared value changed (host authority, or local in Solo).</summary>
        public event Action<string, string> StateChanged;

        /// <summary>Asks for a shared value: the host applies it, a participant asks the host, Solo applies locally.</summary>
        public void Request(string key, string value)
        {
            if (IsHost)
            {
                Session.SetAsHost(key, value);
                return;
            }
            if (IsParticipant)
            {
                Session.Request(key, value);
                return;
            }
            if (m_Local.TryGetValue(key, out var old) && old == value)
                return;
            m_Local[key] = value;
            Raise(key, value);
        }

        internal void Raise(string key, string value) => StateChanged?.Invoke(key, value);

        // ------------------------------------------------------------------ roles

        /// <summary>Raised after the sessions were swapped (role chosen, host takeover, step-down to participant), with
        /// the new role (Host or Participant). <see cref="IsHost"/> / <see cref="IsParticipant"/> already tell the new one.</summary>
        public event Action<NetRole> RoleChanged;

        void OnSwapped()
        {
            if (!IsHost && !IsParticipant)
                return;
            Role = IsHost ? NetRole.Host : NetRole.Participant;
            RoleChanged?.Invoke(Role);
        }

        // ------------------------------------------------------------- validation

        /// <summary>Host: refuses participants' requests (set by the bootstrap from the content). Null = accept all.</summary>
        public IXpRequestValidator Validator { get; set; }

        /// <summary>What the host session calls for each participant request.</summary>
        internal bool Validate(string key, string value) => Validator == null || Validator.Validate(key, value);

        // ------------------------------------------------------------ extra lines

        /// <summary>
        /// The XP's own protocol lines (not shared state). Host: lines from participants, with their peer id.
        /// Participant: lines from the host (peer 0). Return true when consumed. Kept across session swaps.
        /// Lines must not start with a Kit tag: <c>S|</c>, <c>Q|</c>, <c>E|</c> (shared state), <c>T|</c>, <c>C|</c> (table).
        /// </summary>
        public void RouteExtra(Func<int, string, bool> handler) => m_Extra = handler;

        internal bool HandleExtra(int peer, string line) => m_Extra != null && m_Extra(peer, line);

        /// <summary>Sends a raw line: host to every participant, participant to the host. False in Solo (nobody to send to).</summary>
        public bool SendLine(string line) => Session != null && Session.SendLine(line);
    }
}
