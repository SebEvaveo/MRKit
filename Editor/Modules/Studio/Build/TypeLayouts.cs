using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using Evaveo.MRKit.Core;
using Object = UnityEngine.Object;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Contrat entre une XP publiée en données et l'APK du Hub : pour chaque type sérialisé, ses champs sérialisés et
    /// leur type (« Type, Assembly|champ:type;… », lu par <c>XpData.ParseLayouts</c>). La publication écrit les types
    /// dont la scène dépend ; le build du Hub, tous les types du code du projet. Un Hub plus récent reste compatible
    /// tant qu'il garde, à l'identique, chaque type et champ demandés (le code peut changer, des champs s'ajouter).
    /// </summary>
    public static class TypeLayouts
    {
        /// <summary>Clé d'un type : nom complet + assembly (comme Unity retrouve un script).</summary>
        public static string Key(Type type) => $"{type.FullName}, {type.Assembly.GetName().Name}";

        /// <summary>Assemblies runtime du code du projet (Assets/ et paquet MRKit), tests exclus.</summary>
        public static HashSet<string> ProjectAssemblies()
        {
            var root = MRKitPaths.Root.Replace('\\', '/').TrimEnd('/') + "/";
            return CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies)
                .Where(a => a.sourceFiles.Any(f => f.Replace('\\', '/').StartsWith("Assets/") || f.Replace('\\', '/').StartsWith(root)))
                .Select(a => a.name).ToHashSet(StringComparer.Ordinal);
        }

        /// <summary>
        /// Types d'un contrat (lignes « Type, Assembly|… ») écrits hors du paquet MRKit (code d'une XP ou du projet) :
        /// une XP qui en dépend oblige à rebuilder le Hub à chaque changement. Le but : aucun.
        /// </summary>
        public static List<string> OwnCode(IEnumerable<string> layout)
        {
            var root = MRKitPaths.Root.Replace('\\', '/').TrimEnd('/') + "/";
            var own = CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies)
                .Where(a => a.sourceFiles.Length > 0 && !a.sourceFiles.All(f => f.Replace('\\', '/').StartsWith(root))
                            && a.sourceFiles.Any(f => f.Replace('\\', '/').StartsWith("Assets/")))
                .Select(a => a.name).ToHashSet(StringComparer.Ordinal);
            return layout.Select(l => l.Split('|')[0]).Where(k => k.Contains(", ") && own.Contains(k.Substring(k.LastIndexOf(", ") + 2)))
                .Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
        }

        /// <summary>Contrat de tout le code du projet : écrit dans l'APK du Hub à son build.</summary>
        public static List<string> ForProject()
        {
            var assemblies = ProjectAssemblies();
            // Toutes les classes [Serializable] aussi : les valeurs [SerializeReference] (configs de modules) n'apparaissent
            // pas dans le type de leur champ.
            var roots = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => assemblies.Contains(a.GetName().Name))
                .SelectMany(a => { try { return a.GetTypes(); } catch (ReflectionTypeLoadException e) { return e.Types.Where(t => t != null).ToArray(); } })
                .Where(t => !t.IsGenericTypeDefinition && (typeof(MonoBehaviour).IsAssignableFrom(t) || typeof(ScriptableObject).IsAssignableFrom(t) || IsCustomSerializable(t)));
            return Lines(roots, assemblies);
        }

        /// <summary>Contrat des données d'une scène : types de ses scripts et de ses ScriptableObject, champs compris.</summary>
        public static List<string> ForScene(string scenePath, IEnumerable<string> extraAssets = null)
        {
            var assemblies = ProjectAssemblies();
            var paths = AssetDatabase.GetDependencies(scenePath, true).AsEnumerable();
            if (extraAssets != null)
                paths = paths.Concat(extraAssets.Where(p => !string.IsNullOrEmpty(p)).SelectMany(p => AssetDatabase.GetDependencies(p, true)));
            var roots = new HashSet<Type>();
            foreach (var path in paths.Distinct())
            {
                if (path.Contains("/Editor/")) continue;
                if (path.EndsWith(".cs"))
                {
                    if (AssetDatabase.LoadAssetAtPath<MonoScript>(path)?.GetClass() is { } cls) roots.Add(cls);
                    continue;
                }
                if (path.EndsWith(".asset"))
                    foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
                        if (obj is ScriptableObject so && so != null)
                        {
                            roots.Add(so.GetType());
                            // Valeurs [SerializeReference] (configs de modules de la fiche) : leur type réel.
                            var it = new SerializedObject(so).GetIterator();
                            while (it.Next(true))
                                if (it.propertyType == SerializedPropertyType.ManagedReference && it.managedReferenceValue != null)
                                    roots.Add(it.managedReferenceValue.GetType());
                        }
            }
            return Lines(roots.Where(t => assemblies.Contains(t.Assembly.GetName().Name)), assemblies);
        }

        /// <summary>Lignes du contrat des <paramref name="roots"/> et des types [Serializable] du projet qu'ils contiennent.</summary>
        public static List<string> Lines(IEnumerable<Type> roots, ISet<string> assemblies)
        {
            var done = new Dictionary<string, string>(StringComparer.Ordinal);
            var queue = new Queue<Type>(roots);
            while (queue.Count > 0)
            {
                var type = queue.Dequeue();
                var key = Key(type);
                if (done.ContainsKey(key)) continue;
                var fields = new SortedDictionary<string, string>(StringComparer.Ordinal);
                foreach (var field in SerializedFields(type))
                {
                    fields[field.Name] = TypeName(field.FieldType);
                    var element = ElementType(field.FieldType);
                    if (element != null && !typeof(Object).IsAssignableFrom(element) && IsCustomSerializable(element)
                        && assemblies.Contains(element.Assembly.GetName().Name))
                        queue.Enqueue(element);
                }
                done[key] = key + "|" + string.Join(";", fields.Select(f => $"{f.Key}:{f.Value}"));
            }
            return done.Values.OrderBy(l => l, StringComparer.Ordinal).ToList();
        }

        /// <summary>Champs que Unity sérialise sur <paramref name="type"/> (bases comprises, jusqu'aux classes de Unity).</summary>
        static IEnumerable<FieldInfo> SerializedFields(Type type)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (var t = type; t != null && t != typeof(object) && t != typeof(MonoBehaviour) && t != typeof(ScriptableObject)
                 && t != typeof(Behaviour) && t != typeof(Component) && t != typeof(Object); t = t.BaseType)
                foreach (var f in t.GetFields(flags))
                {
                    if (f.IsInitOnly || f.IsLiteral || f.IsNotSerialized) continue;
                    var byRef = f.IsDefined(typeof(SerializeReference), true);
                    if (!f.IsPublic && !f.IsDefined(typeof(SerializeField), true) && !byRef) continue;
                    if (f.Name.Contains("k__BackingField") && !f.IsDefined(typeof(SerializeField), true)) continue;
                    if (!byRef && !IsSerializable(f.FieldType)) continue;
                    yield return f;
                }
        }

        static bool IsSerializable(Type t)
        {
            var e = ElementType(t);
            if (e == null) return false;
            if (e.IsPrimitive || e.IsEnum || e == typeof(string) || typeof(Object).IsAssignableFrom(e)) return true;
            if (e.Namespace != null && e.Namespace.StartsWith("UnityEngine")) return e.IsValueType || e.IsSerializable || IsUnityStruct(e);
            return IsCustomSerializable(e);
        }

        static bool IsUnityStruct(Type t) => t == typeof(AnimationCurve) || t == typeof(Gradient) || t == typeof(RectOffset) || t == typeof(GUIStyle);

        static bool IsCustomSerializable(Type t) =>
            !t.IsAbstract && !t.IsInterface && !typeof(Delegate).IsAssignableFrom(t) && !t.IsGenericTypeDefinition
            && t.IsDefined(typeof(SerializableAttribute), false) && !typeof(IDictionary).IsAssignableFrom(t);

        /// <summary>Type des éléments d'un tableau ou d'une List, sinon le type lui-même ; null si collection non sérialisée.</summary>
        static Type ElementType(Type t)
        {
            if (t.IsArray) return t.GetArrayRank() == 1 ? t.GetElementType() : null;
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) return t.GetGenericArguments()[0];
            return t;
        }

        /// <summary>Nom stable d'un type de champ (sans version d'assembly).</summary>
        static string TypeName(Type t)
        {
            if (t.IsArray) return TypeName(t.GetElementType()) + "[]";
            if (t.IsGenericType)
            {
                var def = t.GetGenericTypeDefinition();
                var name = def.FullName ?? def.Name;
                var tick = name.IndexOf('`');
                if (tick > 0) name = name.Substring(0, tick);
                return name + "<" + string.Join(",", t.GetGenericArguments().Select(TypeName)) + ">";
            }
            return (t.FullName ?? t.Name).Replace('+', '.');
        }
    }
}
