using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Evaveo.MRKit.Json;

namespace Evaveo.MRKit.Content.Import
{
    /// <summary>
    /// Fusion des retouches locales (<c>Content/content.overrides.json</c>) dans le contenu importé, sur des valeurs
    /// <see cref="MiniJson"/>. Objets : clé par clé, la retouche l'emporte, <c>null</c> retire la clé. Tableaux d'objets
    /// portant tous un <c>"id"</c> (entités, pas) : élément par élément, un id inconnu est ajouté,
    /// <c>{"id": "x", "$remove": true}</c> retire l'élément. Tout autre tableau ou valeur : remplacé.
    /// </summary>
    public static class ContentMerge
    {
        public const string RemoveFlag = "$remove";

        public static object Merge(object a, object b)
        {
            if (b == null) return Clone(a);
            if (a is Dictionary<string, object> ao && b is Dictionary<string, object> bo)
            {
                var r = (Dictionary<string, object>)Clone(ao);
                foreach (var kv in bo)
                {
                    if (kv.Value == null) { r.Remove(kv.Key); continue; }
                    r[kv.Key] = r.TryGetValue(kv.Key, out var cur) ? Merge(cur, kv.Value) : Clone(kv.Value);
                }
                return r;
            }
            if (a is List<object> aa && b is List<object> ba && ba.Count > 0 && Keyed(aa) && Keyed(ba))
            {
                var r = aa.Select(Clone).ToList();
                foreach (Dictionary<string, object> item in ba)
                {
                    var id = (string)item["id"];
                    var i = r.FindIndex(x => (string)((Dictionary<string, object>)x)["id"] == id);
                    if (item.TryGetValue(RemoveFlag, out var rm) && rm is bool remove && remove)
                    {
                        if (i >= 0) r.RemoveAt(i);
                        continue;
                    }
                    if (i >= 0) r[i] = Merge(r[i], item);
                    else r.Add(Clone(item));
                }
                return r;
            }
            return Clone(b);
        }

        static bool Keyed(List<object> list) =>
            list.All(x => x is Dictionary<string, object> o && o.TryGetValue("id", out var id) && id is string);

        public static object Clone(object v) => v switch
        {
            Dictionary<string, object> d => d.ToDictionary(kv => kv.Key, kv => Clone(kv.Value)),
            List<object> l => l.Select(Clone).ToList(),
            _ => v,
        };
    }

    /// <summary>Petits accès MiniJson communs à l'import.</summary>
    static class Json
    {
        public static string Text(object v) => v switch
        {
            null => null,
            string s => s,
            bool b => b ? "true" : "false",
            double d => d.ToString(CultureInfo.InvariantCulture),
            _ => v.ToString(),
        };

        public static string Text(Dictionary<string, object> o, string key) =>
            o != null && o.TryGetValue(key, out var v) ? Text(v) : null;

        public static List<string> Strings(List<object> list) =>
            list == null ? new List<string>() : list.Where(v => v != null).Select(Text).ToList();
    }
}
