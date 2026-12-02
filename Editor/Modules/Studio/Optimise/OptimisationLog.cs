using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>One "Appliquer" of the XP manager: what changed, from what, to what, and what it created.</summary>
    [Serializable]
    public sealed class OptimisationEntry
    {
        public string Id;
        public string Date;
        public string Xp;
        public string Action;
        /// <summary>"assetGuid:path inside the asset" (path empty for the asset itself).</summary>
        public string Target;
        public string Property;
        public string OldValue;
        public string NewValue;
        /// <summary>Assets this action created (deleted again by its revert).</summary>
        public string[] CreatedAssets = Array.Empty<string>();
        public bool Reverted;
    }

    public enum RevertCheck { Ok, AlreadyReverted, ChangedSince, NewerEntryFirst, Unknown }

    /// <summary>
    /// The undo log of the XP manager's actions. Undo is per action: refused when the value was changed by hand since
    /// (it would overwrite that change) or when a newer, still applied action touches the same target and property.
    /// </summary>
    [Serializable]
    public sealed class OptimisationLog
    {
        public List<OptimisationEntry> Entries = new();

        public OptimisationEntry Add(string xp, string action, string target, string property, string oldValue, string newValue)
        {
            var e = new OptimisationEntry
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 12),
                Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                Xp = xp, Action = action, Target = target, Property = property,
                OldValue = oldValue ?? "", NewValue = newValue ?? "",
            };
            Entries.Add(e);
            return e;
        }

        public OptimisationEntry Find(string id) => Entries.Find(e => e.Id == id);

        public RevertCheck CanRevert(string id, string currentValue)
        {
            var index = Entries.FindIndex(e => e.Id == id);
            if (index < 0)
                return RevertCheck.Unknown;
            var entry = Entries[index];
            if (entry.Reverted)
                return RevertCheck.AlreadyReverted;
            for (var i = index + 1; i < Entries.Count; i++)
            {
                var later = Entries[i];
                if (!later.Reverted && later.Target == entry.Target && later.Property == entry.Property)
                    return RevertCheck.NewerEntryFirst;
            }
            return (currentValue ?? "") == entry.NewValue ? RevertCheck.Ok : RevertCheck.ChangedSince;
        }

        public void MarkReverted(string id)
        {
            var e = Find(id);
            if (e != null)
                e.Reverted = true;
        }
    }

    /// <summary>The log on disk: versioned with the project, so another machine can undo too.</summary>
    public static class OptimisationJournal
    {
        public const string Path = "ProjectSettings/GodModeOptimisations.json";

        public static OptimisationLog Load() =>
            File.Exists(Path) ? JsonUtility.FromJson<OptimisationLog>(File.ReadAllText(Path)) ?? new OptimisationLog()
                              : new OptimisationLog();

        public static void Save(OptimisationLog log) => File.WriteAllText(Path, JsonUtility.ToJson(log, true));

        public static string Describe(RevertCheck check) => check switch
        {
            RevertCheck.Ok => "OK",
            RevertCheck.AlreadyReverted => "ERREUR déjà annulé",
            RevertCheck.ChangedSince => "ERREUR la valeur a été changée à la main depuis : annulation refusée",
            RevertCheck.NewerEntryFirst => "ERREUR une action plus récente touche la même chose : l'annuler d'abord",
            _ => "ERREUR action inconnue",
        };
    }
}
