using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Evaveo.MRKit.Json
{
    /// <summary>
    /// Petit lecteur JSON du Kit (Plateau3D 2026-12-01, commun depuis le 2026-12-04 : Content) : objets → <see cref="Dictionary{TKey,TValue}"/>, tableaux →
    /// <see cref="List{T}"/>, nombres → <see cref="double"/>, plus string, bool et null. Sert à lire les fichiers du kit
    /// Plateau 3D (carte, packs, faits), dont les objets à clés libres (états par époque) ne passent pas par
    /// <c>JsonUtility</c>. Logique pure, testée. Lève <see cref="FormatException"/> sur un JSON mal formé.
    /// </summary>
    public static class MiniJson
    {
        public static object Parse(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            var p = new Parser(json);
            p.SkipWs();
            var v = p.Value();
            p.SkipWs();
            if (!p.End) throw p.Error("contenu après la valeur");
            return v;
        }

        // ---- accès commodes ------------------------------------------------------------------------------------
        public static Dictionary<string, object> Obj(object o, string key) =>
            o is Dictionary<string, object> d && d.TryGetValue(key, out var v) ? v as Dictionary<string, object> : null;
        public static List<object> Arr(object o, string key) =>
            o is Dictionary<string, object> d && d.TryGetValue(key, out var v) ? v as List<object> : null;
        public static string Str(object o, string key) =>
            o is Dictionary<string, object> d && d.TryGetValue(key, out var v) ? v as string : null;
        public static double? Num(object o, string key) =>
            o is Dictionary<string, object> d && d.TryGetValue(key, out var v) && v is double n ? n : (double?)null;

        sealed class Parser
        {
            readonly string m_S;
            int m_I;
            public Parser(string s) => m_S = s;
            public bool End => m_I >= m_S.Length;
            public FormatException Error(string what) => new FormatException($"JSON : {what} (position {m_I}).");

            public void SkipWs()
            {
                while (m_I < m_S.Length && char.IsWhiteSpace(m_S[m_I])) m_I++;
            }

            char Peek => m_I < m_S.Length ? m_S[m_I] : '\0';

            public object Value()
            {
                switch (Peek)
                {
                    case '{': return Object();
                    case '[': return Array();
                    case '"': return String();
                    case 't': Word("true"); return true;
                    case 'f': Word("false"); return false;
                    case 'n': Word("null"); return null;
                    default:
                        if (Peek == '-' || char.IsDigit(Peek)) return Number();
                        throw Error("valeur attendue");
                }
            }

            void Word(string w)
            {
                if (string.CompareOrdinal(m_S, m_I, w, 0, w.Length) != 0) throw Error($"« {w} » attendu");
                m_I += w.Length;
            }

            Dictionary<string, object> Object()
            {
                var d = new Dictionary<string, object>();
                m_I++;
                SkipWs();
                if (Peek == '}') { m_I++; return d; }
                while (true)
                {
                    SkipWs();
                    if (Peek != '"') throw Error("clé attendue");
                    var k = String();
                    SkipWs();
                    if (Peek != ':') throw Error("« : » attendu");
                    m_I++;
                    SkipWs();
                    d[k] = Value();
                    SkipWs();
                    if (Peek == ',') { m_I++; continue; }
                    if (Peek == '}') { m_I++; return d; }
                    throw Error("« , » ou « } » attendu");
                }
            }

            List<object> Array()
            {
                var l = new List<object>();
                m_I++;
                SkipWs();
                if (Peek == ']') { m_I++; return l; }
                while (true)
                {
                    SkipWs();
                    l.Add(Value());
                    SkipWs();
                    if (Peek == ',') { m_I++; continue; }
                    if (Peek == ']') { m_I++; return l; }
                    throw Error("« , » ou « ] » attendu");
                }
            }

            string String()
            {
                var sb = new StringBuilder();
                m_I++;
                while (true)
                {
                    if (End) throw Error("chaîne non terminée");
                    var c = m_S[m_I++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    if (End) throw Error("échappement non terminé");
                    var e = m_S[m_I++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (m_I + 4 > m_S.Length) throw Error("\\u incomplet");
                            sb.Append((char)int.Parse(m_S.Substring(m_I, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            m_I += 4;
                            break;
                        default: throw Error("échappement inconnu");
                    }
                }
            }

            double Number()
            {
                var start = m_I;
                if (Peek == '-') m_I++;
                while (!End && (char.IsDigit(Peek) || Peek == '.' || Peek == 'e' || Peek == 'E' || Peek == '+' || Peek == '-')) m_I++;
                if (!double.TryParse(m_S.Substring(start, m_I - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                    throw Error("nombre invalide");
                return d;
            }
        }
    }
}
