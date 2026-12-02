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
            steps.Add(new LanguagesStep(m_Config?.DefaultLanguage, m_Config?.Tables ?? Array.Empty<string>(),
                m_Config?.LoadSeconds ?? 10f, new KitLocBackend(), text));
        }
    }

    /// <summary>Ce dont l'étape a besoin de Unity Localization (remplacé dans les tests).</summary>
    public interface ILocBackend
    {
        string Current { get; }
        IReadOnlyList<string> Available { get; }
        bool HasChosen { get; }
        void Set(string code);
        void Require(string table);
        bool IsReady(string table);
    }

    sealed class KitLocBackend : ILocBackend
    {
        public string Current => KitLoc.Current;
        public IReadOnlyList<string> Available => KitLoc.Available;
        public bool HasChosen => KitLoc.HasSaved;
        public void Set(string code) => KitLoc.Set(code);
        public void Require(string table) => KitLoc.Require(table);
        public bool IsReady(string table) => KitLoc.IsReady(table);
    }

    /// <summary>
    /// Étape « languages » : langue de départ (si le joueur n'en a jamais choisi), puis attente des tables. Sortie
    /// <c>skip</c> : continuer sans attendre (textes affichés par leur clé tant qu'ils manquent).
    /// </summary>
    public sealed class LanguagesStep : IStartupStep
    {
        public const string StepId = "languages";
        public const string ExitSkip = "skip";

        readonly string m_Default;
        readonly string[] m_Tables;
        readonly float m_LoadSeconds;
        readonly ILocBackend m_Loc;
        readonly Func<string, string> m_Text;
        StepHandle m_Handle;
        bool m_Running;
        float m_Elapsed;

        public LanguagesStep(string defaultLanguage, string[] tables, float loadSeconds, ILocBackend loc, Func<string, string> text = null)
        {
            m_Default = defaultLanguage;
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
            if (!m_Loc.HasChosen && !string.IsNullOrEmpty(m_Default) && m_Loc.Available.Contains(m_Default)
                && m_Loc.Current != m_Default)
                m_Loc.Set(m_Default);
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
            if (m_Tables.All(m_Loc.IsReady)) { Finish(); return; }
            if (m_Elapsed >= m_LoadSeconds) m_Handle.Fail(m_Text("kit.welcome.texts"));
        }

        void Finish()
        {
            m_Running = false;
            m_Handle.Done();
        }
    }
}
