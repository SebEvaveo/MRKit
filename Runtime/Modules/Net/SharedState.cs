using System.Collections.Generic;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// State of an XP shared by every headset: key → value strings. The Kit does not know what the keys mean;
    /// an XP picks its own (<c>exp.pole</c>, <c>exp.season</c>...). Only the host writes it through a session.
    /// </summary>
    public sealed class SharedState : Evaveo.MRKit.Core.Modules.ISharedStateView
    {
        readonly Dictionary<string, string> m_Values = new Dictionary<string, string>();

        /// <summary>Number of the last change applied (host: last change made).</summary>
        public int Sequence { get; internal set; }

        public bool TryGet(string key, out string value) => m_Values.TryGetValue(key, out value);

        public IEnumerable<KeyValuePair<string, string>> Entries => m_Values;

        /// <summary>Fills an initial state before it is handed to a <see cref="HostSession"/>.</summary>
        public void Set(string key, string value)
        {
            SharedStateProtocol.CheckKey(key);
            Apply(key, value);
        }

        /// <summary>True when the value actually changed.</summary>
        internal bool Apply(string key, string value)
        {
            if (m_Values.TryGetValue(key, out var old) && old == value)
                return false;
            m_Values[key] = value;
            return true;
        }
    }
}
