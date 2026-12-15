using System.Collections.Generic;
using System;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Textes de l'interface : traduction, sens d'écriture, mise en forme pour TextMeshPro (arabe). Le socle n'en a
    /// qu'une version brute ; le module de langues pose la sienne dans <see cref="TextSources.Current"/>.
    /// </summary>
    public interface ITextSource
    {
        bool IsRtl { get; }

        /// <summary>Texte de la clé dans la langue courante, <paramref name="fallback"/> si absente.</summary>
        string Get(string table, string key, string fallback);

        /// <summary>Texte prêt pour TextMeshPro (lettres arabes liées, ordre visuel).</summary>
        string ForTmp(string text);

        /// <summary>La table de textes est chargée (sinon <see cref="Get"/> rendrait des clés brutes).</summary>
        bool IsReady(string table);

        event Action Changed;
    }

    /// <summary>
    /// Une source de textes qui connaît la langue courante (code : fr, en…). À part de <see cref="ITextSource"/> pour ne
    /// pas casser ses implémentations ; lue par <see cref="TextSources.Language"/>.
    /// </summary>
    public interface ILanguageSource
    {
        string Language { get; }
    }

    /// <summary>
    /// Choix de la langue par le visiteur (posé par le module de langues sur sa source de textes) : langues offertes,
    /// nom de chacune dans sa propre langue, choix retenu. Lu par l'accueil pour proposer la langue avant le rôle.
    /// </summary>
    public interface ILanguageChoice
    {
        /// <summary>Plus d'une langue offerte et la fiche ne l'impose pas.</summary>
        bool CanChoose { get; }
        IReadOnlyList<string> Languages { get; }
        /// <summary>Nom de la langue écrit dans cette langue (Français, English…).</summary>
        string NativeName(string code);
        void Choose(string code);
    }

    /// <summary>Sans module de langues : texte de repli, gauche à droite, rien à transformer.</summary>
    public sealed class RawTextSource : ITextSource
    {
        public bool IsRtl => false;
        public string Get(string table, string key, string fallback) => fallback;
        public string ForTmp(string text) => text;
        public bool IsReady(string table) => true;

        public event Action Changed { add { } remove { } }
    }

    /// <summary>Source de textes courante, et relais de ses changements (langue choisie, source remplacée).</summary>
    public static class TextSources
    {
        static ITextSource s_Current;

        /// <summary>Langue courante si la source la connaît (module de langues), sinon null.</summary>
        public static string Language => (s_Current as ILanguageSource)?.Language;

        /// <summary>Langue changée ou source remplacée : redessiner les textes.</summary>
        public static event Action Changed;

        public static ITextSource Current
        {
            get => s_Current ??= new RawTextSource();
            set
            {
                if (s_Current != null) s_Current.Changed -= Raise;
                s_Current = value ?? new RawTextSource();
                s_Current.Changed += Raise;
                Raise();
            }
        }

        static void Raise() => Changed?.Invoke();
    }
}
