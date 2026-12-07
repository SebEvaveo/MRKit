using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Modules de plateforme (Platform.Meta, Platform.Pico) : ils suivent le casque qui fait tourner l'APK, pas la fiche
    /// de l'XP. Une XP en données publiée une fois tourne dans le hub Quest comme dans le hub PICO ; sans cette règle, la
    /// fiche d'une XP faite sur Quest (Platform.Meta) laissait un PICO sans passthrough, sans mains ni table.
    /// Chaque module s'enregistre (<see cref="Register"/>) avec sa détection du casque ; <c>XpBootstrap.ModulesOf</c>
    /// retire ceux de la fiche qui ne sont pas le casque courant et ajoute celui du casque courant s'il manque.
    /// </summary>
    public static class PlatformModules
    {
        readonly struct Entry
        {
            public readonly string Id;
            public readonly Func<bool> IsCurrent;
            public readonly Func<IMRModule> Create;
            public Entry(string id, Func<bool> isCurrent, Func<IMRModule> create) { Id = id; IsCurrent = isCurrent; Create = create; }
        }

        static readonly List<Entry> s_Entries = new();

        /// <summary>Déclare un module de plateforme (appelé au chargement par son assembly).</summary>
        public static void Register(string id, Func<bool> isCurrent, Func<IMRModule> create)
        {
            s_Entries.RemoveAll(e => e.Id == id);
            s_Entries.Add(new Entry(id, isCurrent, create));
        }

        /// <summary>Vrai si <paramref name="id"/> est un module de plateforme connu.</summary>
        public static bool IsPlatform(string id) => s_Entries.Exists(e => e.Id == id);

        /// <summary>Vrai si <paramref name="id"/> est le module du casque courant.</summary>
        public static bool IsCurrent(string id)
        {
            foreach (var e in s_Entries)
                if (e.Id == id)
                    return Safe(e.IsCurrent);
            return false;
        }

        /// <summary>Le module du casque courant, s'il est connu (null sinon : Editor, navigateur, casque inconnu).</summary>
        public static IMRModule CreateCurrent(out string id)
        {
            foreach (var e in s_Entries)
                if (Safe(e.IsCurrent))
                {
                    id = e.Id;
                    return e.Create();
                }
            id = null;
            return null;
        }

        static bool Safe(Func<bool> f)
        {
            try { return f(); }
            catch { return false; }
        }
    }
}
