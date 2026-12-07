using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Localization
{
    /// <summary>
    /// Module « Localization » (Langues) : étape <see cref="LanguagesStep"/> (phase Permissions, la première) qui pose la
    /// langue de départ et attend les tables de textes de l'XP. Ne touche pas la scène.
    /// </summary>
    public sealed class LocalizationModule : IMRModule
    {
        readonly LocalizationConfig m_Config;

        public LocalizationModule(LocalizationConfig config) => m_Config = config;

        public string Id => LocalizationConfig.Id;

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            var text = ctx.TryGet<MRHost>(out var host) ? host.Text : null;
            steps.Add(new LanguagesStep(m_Config?.Profile ?? LocProfile.Default, m_Config?.Tables ?? Array.Empty<string>(),
                m_Config?.LoadSeconds ?? 10f, new KitLocBackend(), text));
        }
    }

    /// <summary>Ce dont l'étape a besoin de Unity Localization (remplacé dans les tests).</summary>
    public interface ILocBackend
    {
        bool IsInitialized { get; }
        void Configure(LocProfile profile);
        string ApplyStartLanguage();
        void Require(string table);
        bool IsReady(string table);
    }

    sealed class KitLocBackend : ILocBackend
    {
        public bool IsInitialized => KitLoc.IsInitialized;
        public void Configure(LocProfile profile) => KitLoc.Configure(profile);
        public string ApplyStartLanguage() => KitLoc.ApplyStartLanguage();
        public void Require(string table) => KitLoc.Require(table);
        public bool IsReady(string table) => KitLoc.IsReady(table);
    }

    /// <summary>
    /// Étape « languages » : applique le profil de langues de la fiche (langues proposées, repli, polices), pose la langue
    /// de départ (<see cref="LocRules.StartLanguage"/>) dès que Unity Localization est prêt, puis attend les tables. Sortie
    /// <c>skip</c> : continuer sans attendre (textes affichés par leur clé tant qu'ils manquent).
    /// </summary>
    public sealed class LanguagesStep : IStartupStep
    {
        public const string StepId = "languages";
        public const string ExitSkip = "skip";

        readonly LocProfile m_Profile;
        readonly string[] m_Tables;
        readonly float m_LoadSeconds;
        readonly ILocBackend m_Loc;
        readonly Func<string, string> m_Text;
        StepHandle m_Handle;
        bool m_Running;
        bool m_Started;
        float m_Elapsed;

        public LanguagesStep(LocProfile profile, string[] tables, float loadSeconds, ILocBackend loc, Func<string, string> text = null)
        {
            m_Profile = profile ?? LocProfile.Default;
            m_Tables = (tables ?? Array.Empty<string>()).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().ToArray();
            m_LoadSeconds = loadSeconds;
            m_Loc = loc ?? throw new ArgumentNullException(nameof(loc));
            m_Text = text ?? (key => key);
        }

        public string Id => StepId;
        public StartupPhase Phase => StartupPhase.Permissions;
        public IReadOnlyList<StepExit> Exits => new[] { new StepExit(ExitSkip, m_Text("kit.exit.skip")) };

        public void Begin(StepHandle handle)
        {
            m_Handle = handle;
            m_Running = true;
            m_Elapsed = 0f;
            m_Started = false;
            m_Loc.Configure(m_Profile);
            foreach (var table in m_Tables)
                m_Loc.Require(table);
            Check();
        }

        public void Tick(float dt)
        {
            if (!m_Running) return;
            m_Elapsed += dt;
            Check();
        }

        public void TakeExit(string exitId)
        {
            if (m_Running && exitId == ExitSkip) Finish();
        }

        void Check()
        {
            if (!m_Started && m_Loc.IsInitialized)
            {
                m_Loc.ApplyStartLanguage();
                m_Started = true;
            }
            if (m_Started && m_Tables.All(m_Loc.IsReady)) { Finish(); return; }
            if (m_Elapsed >= m_LoadSeconds) m_Handle.Fail(m_Text("kit.welcome.texts"));
        }

        void Finish()
        {
            m_Running = false;
            m_Handle.Done();
        }
    }
}
