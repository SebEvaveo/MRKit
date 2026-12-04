using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Evaveo.MRKit.Json
{
    /// <summary>
    /// Écrit en JSON indenté ce que <see cref="MiniJson.Parse"/> lit : dictionnaires (clés dans l'ordre d'insertion),
    /// listes, chaînes, nombres (culture invariante), booléens, null. Sert aux exports (contenu d'une XP en données).
    /// </summary>
    public static class MiniJsonWriter
    {
        public static string Write(object value)
        {
            var sb = new StringBuilder();
            Append(sb, value, 0);
            sb.Append('\n');
            return sb.ToString();
        }

        static void Append(StringBuilder sb, object v, int depth)
        {
            switch (v)
            {
                case null: sb.Append("null"); return;
                case string s: Quote(sb, s); return;
                case bool b: sb.Append(b ? "true" : "false"); return;
                case float f: sb.Append(Number(f)); return;
                case double d: sb.Append(Number(d)); return;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); return;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); return;
                case IDictionary<string, object> map:
                    if (map.Count == 0) { sb.Append("{}"); return; }
                    sb.Append("{\n");
                    var first = true;
                    foreach (var kv in map)
                    {
                        if (!first) sb.Append(",\n");
                        first = false;
                        Indent(sb, depth + 1);
                        Quote(sb, kv.Key);
                        sb.Append(": ");
                        Append(sb, kv.Value, depth + 1);
                    }
                    sb.Append('\n');
                    Indent(sb, depth);
                    sb.Append('}');
                    return;
                case IEnumerable list:
                    var items = new List<object>();
                    foreach (var o in list) items.Add(o);
                    if (items.Count == 0) { sb.Append("[]"); return; }
                    var simple = items.TrueForAll(o => !(o is IDictionary<string, object>) && !(o is IList));
                    if (simple)
                    {
                        sb.Append('[');
                        for (var k = 0; k < items.Count; k++)
                        {
                            if (k > 0) sb.Append(", ");
                            Append(sb, items[k], depth + 1);
                        }
                        sb.Append(']');
                        return;
                    }
                    sb.Append("[\n");
                    for (var k = 0; k < items.Count; k++)
                    {
                        if (k > 0) sb.Append(",\n");
                        Indent(sb, depth + 1);
                        Append(sb, items[k], depth + 1);
                    }
                    sb.Append('\n');
                    Indent(sb, depth);
                    sb.Append(']');
                    return;
                default:
                    throw new ArgumentException($"MiniJsonWriter : type non pris en charge ({v.GetType().Name}).");
            }
        }

        static string Number(double d) =>
            Math.Abs(d - Math.Round(d)) < 1e-9 && Math.Abs(d) < 1e15
                ? ((long)Math.Round(d)).ToString(CultureInfo.InvariantCulture)
                : d.ToString("0.######", CultureInfo.InvariantCulture);

        static void Indent(StringBuilder sb, int depth) => sb.Append(' ', depth * 2);

        static void Quote(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (var c in s)
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            sb.Append('"');
        }
    }
}
