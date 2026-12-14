using System.Collections.Generic;
using Evaveo.MRKit.Core;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Aperçu d'un contenu en Play, **sans XpBootstrap** (scène de travail, blocking) : un seul poste, état en mémoire,
    /// scénario joué ici. Ne monte que les systèmes qui n'ont pas besoin du casque : guides parlants et états. Un petit
    /// panneau à l'écran liste les pas (Précédent / Suivant / Fin). Un ancrage absent de la maquette est cherché dans
    /// toute la scène (guide posé à côté de la table). Outil de test : jamais dans une scène d'XP.
    /// </summary>
    public sealed class ContentLocalPreview : MonoBehaviour
    {
        [Tooltip("Fichier de contenu à jouer (content.json).")]
        [SerializeField] TextAsset m_Content;
        [Tooltip("Racine de la maquette (ancrages des entités). Vide : la scène entière.")]
        [SerializeField] Transform m_Board;
        [Tooltip("Pas ouvert au départ (vide : aucun, on choisit dans le panneau).")]
        [SerializeField] string m_StartStep;
        [SerializeField, Range(10, 28)] int m_FontSize = 15;

        ContentDocument m_Doc;
        MemoryContentState m_State;
        ScenarioRunner m_Runner;
        ContentRuntime m_Runtime;
        ContentGuideView m_Guides;
        ContentStateView m_States;
        readonly List<string> m_Log = new List<string>();
        Vector2 m_Scroll;

        void Start()
        {
            if (m_Content == null)
            {
                MRKitLog.Error("ContentLocalPreview : pas de fichier de contenu.");
                return;
            }
            var load = ContentLoader.Load(m_Content.text);
            foreach (var p in load.Problems) MRKitLog.Warn("Content (aperçu) : " + p);
            if (load.Document == null) return;
            m_Doc = load.Document;

            var missing = new List<string>();
            var anchors = ContentRuntime.ResolveAnchors(m_Doc, m_Board, missing);
            foreach (var e in m_Doc.AllEntities)
            {
                if (anchors.ContainsKey(e.Id)) continue;
                var found = FindInScene(e.Anchor);
                if (found != null) anchors[e.Id] = found;
                else MRKitLog.Warn($"Content (aperçu) : ancrage introuvable : {e.Id} → {e.Anchor}");
            }

            m_State = new MemoryContentState();
            var router = new ContentStateRouter(m_State);
            m_Runner = new ScenarioRunner(m_Doc, router, () => "presenter");
            m_Runner.Problem += p => MRKitLog.Warn("Content (aperçu) : " + p);
            m_Runtime = new ContentRuntime(m_Doc, router, m_Runner, () => true, anchors);
            m_Runtime.Changed += (k, v) => Log(k == ContentKeys.Line || k == ContentKeys.Step ? $"{k} = {v}" : null);

            var problems = new List<string>();
            m_Guides = new ContentGuideView(m_Runtime, problems);
            m_States = new ContentStateView(m_Runtime, m_Board, problems);
            foreach (var p in problems) MRKitLog.Warn("Content (aperçu) : " + p);

            m_Runner.Begin();
            if (!string.IsNullOrEmpty(m_StartStep)) m_Runner.GoToStep(m_StartStep);
        }

        Transform FindInScene(string anchor)
        {
            if (string.IsNullOrEmpty(anchor) || anchor == ".") return null;
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                var t = anchor.Contains("/") ? root.transform.Find(anchor) : Find(root.transform, anchor);
                if (t != null) return t;
            }
            return null;
        }

        static Transform Find(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var f = Find(c, name);
                if (f != null) return f;
            }
            return null;
        }

        void Log(string line)
        {
            if (line == null) return;
            m_Log.Add(line);
            if (m_Log.Count > 8) m_Log.RemoveAt(0);
        }

        void OnGUI()
        {
            if (m_Runner == null) return;
            var old = GUI.skin.label.fontSize;
            GUI.skin.label.fontSize = GUI.skin.button.fontSize = m_FontSize;
            GUILayout.BeginArea(new Rect(Screen.width - 330, 10, 320, Screen.height - 20), GUI.skin.box);
            GUILayout.Label("Aperçu du contenu");
            GUILayout.Label("Pas : " + (m_State.Get(ContentKeys.Step) ?? "—"));
            GUILayout.Label("Parle : " + (m_State.Get(ContentKeys.Speaker) ?? "—") + "  " + (m_State.Get(ContentKeys.Line) ?? ""));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("◀ Précédent")) m_Runner.Execute(Action(ContentVocabulary.Previous));
            if (GUILayout.Button("Suivant ▶")) m_Runner.Execute(Action(ContentVocabulary.Next));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Se taire")) m_Runner.Execute(Action(ContentVocabulary.StopSay));
            if (GUILayout.Button("Fin")) m_Runner.Execute(Action(ContentVocabulary.EndTour));
            GUILayout.EndHorizontal();
            m_Scroll = GUILayout.BeginScrollView(m_Scroll);
            foreach (var step in m_Doc.Scenario.Steps)
                if (GUILayout.Button(step.Id)) m_Runner.GoToStep(step.Id);
            GUILayout.Space(8);
            foreach (var l in m_Log) GUILayout.Label(l);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            GUI.skin.label.fontSize = GUI.skin.button.fontSize = old;
        }

        static ContentAction Action(string name) => new ContentAction { Do = name };

        void Update() => m_Guides?.Tick();

        void OnDestroy()
        {
            m_Guides?.Dispose();
            m_States?.Dispose();
        }
    }
}
