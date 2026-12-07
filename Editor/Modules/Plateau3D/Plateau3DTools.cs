using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Plateau3D.Editor
{
    /// <summary>
    /// Outils Editor du Kit Plateau3D, pilotables en CLI (<c>unity command eval</c>) : chaque méthode renvoie « OK … » ou
    /// « ERREUR … » et ne lève jamais d'exception vers l'appelant. Conventions d'une XP Plateau 3D :
    /// <c>Assets/XPs/&lt;Id&gt;/Content/carte.json</c>, maquette = prefab qui porte un <see cref="CarteBoard"/>, ancrages
    /// <c>Anchor_&lt;Id&gt;</c>, prefab final <c>PF_&lt;Id&gt;_01</c>, blocking <c>PF_BLK_&lt;Id&gt;</c>.
    /// </summary>
    public static class Plateau3DTools
    {
        static string Root(string xpId) => $"{Evaveo.MRKit.Editor.StudioSettings.instance.XpRoot}/{xpId}";
        static string CartePath(string xpId) => $"{Root(xpId)}/Content/carte.json";

        /// <summary>Pose (ou met à jour) un <see cref="CarteBoard"/> sur la racine du prefab de maquette, branché sur la carte de l'XP.</summary>
        public static string Setup(string xpId, string maquettePrefabPath)
        {
            try
            {
                var carte = AssetDatabase.LoadAssetAtPath<TextAsset>(CartePath(xpId));
                if (carte == null) return $"ERREUR carte introuvable : {CartePath(xpId)}.";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(maquettePrefabPath) == null) return $"ERREUR prefab introuvable : {maquettePrefabPath}.";
                var root = PrefabUtility.LoadPrefabContents(maquettePrefabPath);
                try
                {
                    var board = root.GetComponent<CarteBoard>();
                    if (board == null) board = root.AddComponent<CarteBoard>();
                    var so = new SerializedObject(board);
                    so.FindProperty("m_Carte").objectReferenceValue = carte;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(root, maquettePrefabPath, out var ok);
                    if (!ok) return $"ERREUR enregistrement de {maquettePrefabPath} refusé.";
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
                return $"OK CarteBoard posé sur {maquettePrefabPath} (carte {CartePath(xpId)}).";
            }
            catch (Exception e) { return "ERREUR " + e.Message; }
        }

        /// <summary>
        /// Bilan de production d'une XP Plateau 3D : problèmes de la carte, ancrages absents de la maquette, facteurs qui
        /// diffèrent de la carte, et pour chaque ancrage le prefab final ou de blocking trouvé. C'est le suivi de la 3D.
        /// </summary>
        public static string Check(string xpId)
        {
            try
            {
                var path = CartePath(xpId);
                if (!File.Exists(path)) return $"ERREUR carte introuvable : {path}.";
                var carte = Carte.Parse(File.ReadAllText(path));
                var sb = new StringBuilder();
                var problems = new List<string>(carte.Problems.Select(p => "carte : " + p));

                CarteBoard board = null;
                GameObject loaded = null;
                string boardPath = null;
                foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { Root(xpId) }))
                {
                    var p = AssetDatabase.GUIDToAssetPath(guid);
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                    if (go != null && go.GetComponent<CarteBoard>() != null) { boardPath = p; break; }
                }
                var anchors = new Dictionary<string, Transform>();
                if (boardPath == null) problems.Add("aucun prefab de maquette avec CarteBoard (Plateau3DTools.Setup)");
                else
                {
                    loaded = PrefabUtility.LoadPrefabContents(boardPath);
                    board = loaded.GetComponent<CarteBoard>();
                    foreach (var t in loaded.GetComponentsInChildren<Transform>(true))
                        if (t.name.StartsWith("Anchor_", StringComparison.Ordinal) && !anchors.ContainsKey(t.name)) anchors.Add(t.name, t);
                }
                try
                {
                    int final = 0, blocking = 0;
                    foreach (var a in carte.Anchors)
                    {
                        var hasFinal = AssetDatabase.FindAssets(AnchorNames.Prefab(a.Id) + " t:Prefab", new[] { Root(xpId) })
                            .Any(g => Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g)) == AnchorNames.Prefab(a.Id));
                        var hasBlk = AssetDatabase.FindAssets(AnchorNames.Blocking(a.Id) + " t:Prefab", new[] { Root(xpId) })
                            .Any(g => Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g)) == AnchorNames.Blocking(a.Id));
                        if (hasFinal) final++;
                        if (hasBlk) blocking++;
                        var line = $"{a.Id} : {(hasFinal ? "final" : hasBlk ? "blocking" : "RIEN")}";
                        if (boardPath != null)
                        {
                            if (!anchors.TryGetValue(AnchorNames.AnchorObject(a.Id), out var t)) line += ", absent de la maquette";
                            else
                            {
                                // facteur effectif = échelle de l'ancrage dans le prefab × dénominateur : vaut pour une racine
                                // à 1:dénominateur (ancrage = facteur) comme pour une racine à 1 (ancrage = facteur / dénominateur)
                                var s = carte.Denominator > 0 ? t.lossyScale.x * (float)carte.Denominator : t.localScale.x;
                                if (Mathf.Abs(s - (float)a.Factor) > 0.001f) line += $", facteur {s:0.##} (carte : {a.Factor:0.##})";
                            }
                        }
                        sb.Append(line).Append(" | ");
                    }
                    foreach (var n in anchors.Keys)
                        if (!carte.Anchors.Any(a => AnchorNames.AnchorObject(a.Id) == n)) problems.Add($"{n} n'est pas dans la carte");
                    var head = $"OK {carte.Id} : {carte.Epochs.Count} époques, {carte.Anchors.Count} ancrages, {final} finaux, {blocking} en blocking" +
                               (boardPath != null ? $", maquette {boardPath}" : "");
                    return head + (problems.Count > 0 ? " | PROBLÈMES : " + string.Join(" ; ", problems) : "") + " | " + sb.ToString().TrimEnd(' ', '|');
                }
                finally
                {
                    if (loaded != null) PrefabUtility.UnloadPrefabContents(loaded);
                }
            }
            catch (Exception e) { return "ERREUR " + e.Message; }
        }
    }
}
