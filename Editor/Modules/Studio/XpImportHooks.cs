using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Point d'extension de l'import d'un paquet XP (menu <c>MRKit/Importer un paquet XP…</c>, module Content) : toute
    /// classe non abstraite avec un constructeur sans paramètre qui implémente cette interface est appelée après chaque
    /// import réussi, dans l'ordre de <see cref="Order"/>. Chaque module y branche sa part sans que l'import le connaisse
    /// (ex. Localization : textes du paquet → table de l'XP).
    /// </summary>
    public interface IXpImportHook
    {
        int Order { get; }
        void OnXpImported(XpImportContext context);
    }

    /// <summary>Ce qu'un import vient de faire, pour les hooks.</summary>
    public sealed class XpImportContext
    {
        /// <summary>Id Kit de l'XP (celui de la fiche).</summary>
        public string XpId;
        /// <summary>Dossier de l'XP (ex. Assets/XPs/Solaire).</summary>
        public string XpFolder;
        /// <summary>Dossier des fichiers du paquet (ex. Assets/XPs/Solaire/Storyboard).</summary>
        public string PackageFolder;
        public bool IsNew;
        /// <summary>Identifiant stable de l'XP côté storyboard, son code, son titre, sa version.</summary>
        public string Uid, Code, Title, Version, PreviousVersion;
        /// <summary>Langues du paquet, langue source en tête.</summary>
        public List<string> Languages = new List<string>();
        public string DefaultLanguage;
        /// <summary>manifest.json du paquet (MiniJson : dictionnaires, listes, double, string, bool).</summary>
        public Dictionary<string, object> Manifest;
        /// <summary>Chemins relatifs à <see cref="PackageFolder"/>.</summary>
        public List<string> Added = new List<string>(), Updated = new List<string>(), Removed = new List<string>();
        /// <summary>Lignes du compte rendu (« ATTENTION … » pour ce qui reste à faire).</summary>
        public List<string> Log = new List<string>();

        /// <summary>Chemin Unity d'un fichier du paquet.</summary>
        public string PackagePath(string relative) => PackageFolder + "/" + relative;
    }

    public static class XpImportHooks
    {
        public static void Run(XpImportContext context)
        {
            var hooks = new List<IXpImportHook>();
            foreach (var t in TypeCache.GetTypesDerivedFrom<IXpImportHook>())
            {
                if (t.IsAbstract || t.IsInterface || t.GetConstructor(Type.EmptyTypes) == null) continue;
                try { hooks.Add((IXpImportHook)Activator.CreateInstance(t)); }
                catch (Exception e) { Debug.LogError($"[MRKit] import : hook {t.Name} impossible à créer : {e.Message}"); }
            }
            foreach (var h in hooks.OrderBy(h => h.Order).ThenBy(h => h.GetType().Name))
            {
                try { h.OnXpImported(context); }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    context.Log.Add($"ATTENTION hook {h.GetType().Name} en échec : {e.Message}");
                }
            }
        }
    }
}
