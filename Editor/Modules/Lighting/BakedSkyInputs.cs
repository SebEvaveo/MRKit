using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Lighting.Editor
{
    /// <summary>
    /// Ce que la cuisson d'un ciel a vu, entrée par entrée. Tout vient du <b>contenu des fichiers</b>, jamais de
    /// <c>AssetDatabase.GetAssetDependencyHash</c> : ce dernier suit l'import (plateforme active, version des importeurs,
    /// paquets, code des shaders) et déclarait périmé, sur le serveur de build, un ciel que personne n'avait touché.
    /// </summary>
    public static class BakedSkyInputs
    {
        /// <summary>Une entrée de la cuisson : un fichier, ou une propriété d'un matériau.</summary>
        [Serializable]
        public struct Entry
        {
            [Tooltip("Identité stable : GUID du fichier, suivi de la propriété pour un matériau.")]
            public string m_Key;
            [Tooltip("Nom affiché.")]
            public string m_Name;
            public string m_Value;
            [Tooltip("Coché : un changement (shader, réglage d'import) avertit sans bloquer le build.")]
            public bool m_WarnOnly;

            public Entry(string key, string name, string value, bool warnOnly = false)
            {
                m_Key = key;
                m_Name = name;
                m_Value = value;
                m_WarnOnly = warnOnly;
            }
        }

        static readonly string[] s_ShaderFiles = { ".shader", ".hlsl", ".cginc", ".shadergraph", ".shadersubgraph", ".compute" };
        static readonly string[] s_CodeFiles = { ".cs", ".dll", ".asmdef", ".asmref" };

        /// <summary>Relevé des entrées de la scène de cuisson, sans le cubemap produit ni les scripts.</summary>
        public static List<Entry> Collect(string scenePath, string cubemapPath)
        {
            var list = new List<Entry>();
            foreach (var path in AssetDatabase.GetDependencies(scenePath, true).OrderBy(p => p, StringComparer.Ordinal))
            {
                if (path == cubemapPath || HasExtension(path, s_CodeFiles)) continue;
                var file = FileUtil.GetPhysicalPath(path);
                if (!File.Exists(file)) continue;
                var guid = AssetDatabase.AssetPathToGUID(path);
                var name = Path.GetFileName(path);
                if (HasExtension(path, s_ShaderFiles))
                {
                    list.Add(new Entry(guid, name, ContentHash(File.ReadAllBytes(file)), true));
                    continue;
                }
                if (AssetDatabase.LoadMainAssetAtPath(path) is Material material)
                {
                    AddMaterial(list, guid, name, material);
                    continue;
                }
                list.Add(new Entry(guid, name, ContentHash(File.ReadAllBytes(file))));
                if (File.Exists(file + ".meta") && AssetImporter.GetAtPath(path) is ModelImporter or TextureImporter)
                    list.Add(new Entry(guid + ":import", name + " (réglages d'import)", ContentHash(File.ReadAllBytes(file + ".meta")), true));
            }
            return list;
        }

        /// <summary>
        /// Un matériau par ses valeurs, pas par son fichier : Unity réécrit le .mat dès que le shader gagne une propriété.
        /// Les mots-clés suivent leurs propriétés, ils ne sont pas relevés. Une propriété que le .mat n'enregistre pas prend le
        /// défaut du shader : si elle change, c'est le shader qui a bougé, donc avertissement.
        /// </summary>
        static void AddMaterial(List<Entry> list, string guid, string name, Material material)
        {
            var shader = material.shader;
            var saved = SavedProperties(material);
            list.Add(new Entry(guid + ":shader", name + " (shader)", GuidOf(shader) ?? shader.name));
            for (var i = 0; i < shader.GetPropertyCount(); i++)
            {
                var id = shader.GetPropertyNameId(i);
                var value = shader.GetPropertyType(i) switch
                {
                    ShaderPropertyType.Color => Text(material.GetColor(id)),
                    ShaderPropertyType.Vector => Text(material.GetVector(id)),
                    ShaderPropertyType.Texture => TextureText(material, id),
                    ShaderPropertyType.Int => material.GetInteger(id).ToString(CultureInfo.InvariantCulture),
                    _ => Text(material.GetFloat(id)),
                };
                var property = shader.GetPropertyName(i);
                list.Add(new Entry(guid + ":" + property, name + " (" + property + ")", value, !saved.Contains(property)));
            }
        }

        static HashSet<string> SavedProperties(Material material)
        {
            var names = new HashSet<string>();
            using var so = new SerializedObject(material);
            foreach (var kind in new[] { "m_TexEnvs", "m_Ints", "m_Floats", "m_Colors" })
            {
                var array = so.FindProperty("m_SavedProperties." + kind);
                for (var i = 0; array != null && i < array.arraySize; i++)
                    names.Add(array.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue);
            }
            return names;
        }

        static string TextureText(Material material, int id)
        {
            var texture = material.GetTexture(id);
            if (texture == null) return "";
            Vector2 scale = material.GetTextureScale(id), offset = material.GetTextureOffset(id);
            return (GuidOf(texture) ?? texture.name) + " " + Text(new Vector4(scale.x, scale.y, offset.x, offset.y));
        }

        static string GuidOf(UnityEngine.Object asset) =>
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out var guid, out long id) ? guid + "/" + id : null;

        static string Text(float v) => v.ToString("G6", CultureInfo.InvariantCulture);
        static string Text(Vector4 v) => $"{Text(v.x)} {Text(v.y)} {Text(v.z)} {Text(v.w)}";

        static bool HasExtension(string path, string[] extensions) =>
            extensions.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Entrées changées depuis la cuisson. Seules comptent celles que la cuisson a relevées : une propriété ajoutée ou
        /// retirée par une évolution du shader n'en est pas une (le shader lui-même est relevé, en avertissement) ; un
        /// fichier ajouté ou retiré se voit dans la scène ou le matériau qui le référence.
        /// </summary>
        public static (List<string> blocking, List<string> warnings) Compare(IEnumerable<Entry> baked, IEnumerable<Entry> now)
        {
            var current = new Dictionary<string, Entry>();
            foreach (var e in now) current[e.m_Key] = e;
            var blocking = new List<string>();
            var warnings = new List<string>();
            foreach (var e in baked)
                if (current.TryGetValue(e.m_Key, out var c) && c.m_Value != e.m_Value)
                    (c.m_WarnOnly ? warnings : blocking).Add(c.m_Name);
            return (blocking, warnings);
        }

        /// <summary>Empreinte d'un contenu, fins de ligne neutralisées pour un texte (Plastic et Git peuvent les convertir).</summary>
        public static string ContentHash(byte[] bytes)
        {
            if (Array.IndexOf(bytes, (byte)0) < 0) bytes = Array.FindAll(bytes, b => b != (byte)'\r');
            using var md5 = MD5.Create();
            var sb = new StringBuilder(32);
            foreach (var b in md5.ComputeHash(bytes)) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }
}
