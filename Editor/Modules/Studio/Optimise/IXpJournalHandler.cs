using System;
using System.Linq;
using UnityEditor;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Undo of a journal action the Kit does not know itself, written by an optional module (ex. the Evabox bridge).
    /// <see cref="OptimiseActions.Revert"/> hands it the entries whose <see cref="OptimisationEntry.Action"/> it
    /// claims; the handler checks, undoes, marks the entry reverted and saves the journal.
    /// </summary>
    public interface IXpJournalHandler
    {
        bool Handles(string action);

        /// <summary>« OK … » / « ERREUR … », like every Kit action.</summary>
        string Revert(string entryId);
    }

    public static class XpJournalHandlers
    {
        /// <summary>The handler that claims <paramref name="action"/>, or null.</summary>
        public static IXpJournalHandler For(string action) =>
            TypeCache.GetTypesDerivedFrom<IXpJournalHandler>()
                .Where(t => !t.IsAbstract && !t.IsInterface && t.GetConstructor(Type.EmptyTypes) != null)
                .Select(t => (IXpJournalHandler)Activator.CreateInstance(t))
                .FirstOrDefault(h => h.Handles(action));
    }
}
