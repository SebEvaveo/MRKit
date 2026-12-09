using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// Banc d'essai sans casque d'une XP Plateau 3D (Kit, 2026-12-01) : en Play dans l'Editor, une caméra qui tourne autour
    /// de la maquette et une interface simple (IMGUI) pour tester le concept de bout en bout — curseur d'époques, packs,
    /// déroulé du médiateur, points d'intérêt (texte, chiffre clé, voix off, média, questions, quiz), quiz de fin.
    /// Tout le contenu vient des fichiers du kit ; rien n'est écrit ici. Outil de test, pas l'interface du produit.
    /// Souris : clic droit glissé = tourner, clic molette glissé (ou Alt + clic gauche) = déplacer, molette = zoom.
    /// Clavier : ← → = époque, Échap = fermer la fenêtre.
    /// </summary>
    public sealed class Plateau3DDesktopPreview : MonoBehaviour
    {
        [SerializeField] CarteBoard m_Board;
        [Tooltip("packs/*.json du kit.")]
        [SerializeField] TextAsset[] m_Packs = Array.Empty<TextAsset>();
        [Tooltip("faits.json du kit (statut et relecture des faits).")]
        [SerializeField] TextAsset m_Facts;
        [SerializeField] Camera m_Camera;
        [Header("Caméra")]
        [SerializeField] float m_Distance = 1.1f;
        [SerializeField] float m_Yaw = 0f;
        [SerializeField] float m_Pitch = 38f;
        [SerializeField] float m_MinDistance = 0.08f;
        [SerializeField] float m_MaxDistance = 3f;
        [Header("Interface")]
        [SerializeField] int m_FontSize = 14;

        readonly List<Pack> m_LoadedPacks = new();
        Facts m_FactBase;
        int m_Pack;
        bool m_Guided;
        int m_Step = -1;            // -1 = avant ; Steps.Count = après
        Pack.Point m_Point;
        int m_QuizChoice = -1;
        bool m_ShowMediator;
        bool m_FinalQuiz;
        int[] m_FinalAnswers = Array.Empty<int>();
        Vector3 m_Target;
        Vector2 m_LeftScroll, m_RightScroll;
        readonly Dictionary<string, Transform> m_Anchors = new();
        readonly Dictionary<string, float> m_Tops = new();
        Rect m_LeftRect, m_RightRect, m_QuizRect;
        GUIStyle m_Wrap, m_Title, m_Big, m_Small, m_Tag, m_Pin, m_PinHot, m_Box;

        Pack CurrentPack => m_Pack >= 0 && m_Pack < m_LoadedPacks.Count ? m_LoadedPacks[m_Pack] : null;

        void Start()
        {
            if (m_Board == null) m_Board = FindAnyObjectByType<CarteBoard>();
            if (m_Camera == null) m_Camera = Camera.main;
            foreach (var t in m_Packs)
                if (t != null)
                {
                    try { m_LoadedPacks.Add(Pack.Parse(t.text)); }
                    catch (FormatException e) { Debug.LogWarning($"[Plateau3D] pack {t.name} illisible : {e.Message}", this); }
                }
            if (m_Facts != null)
            {
                try { m_FactBase = Facts.Parse(m_Facts.text); }
                catch (FormatException e) { Debug.LogWarning($"[Plateau3D] faits illisibles : {e.Message}", this); }
            }
            if (m_Board != null)
            {
                m_Target = m_Board.transform.position;
                foreach (var t in m_Board.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("Anchor_", StringComparison.Ordinal) && !m_Anchors.ContainsKey(t.name)) m_Anchors.Add(t.name, t);
                m_Board.EpochChanged += _ => m_Tops.Clear();
            }
        }

        void LateUpdate()
        {
            if (m_Camera == null || HeadsetActive()) return;     // en VR, la caméra est au casque : on n'y touche pas
            var rot = Quaternion.Euler(m_Pitch, m_Yaw, 0);
            m_Camera.transform.position = m_Target - rot * Vector3.forward * m_Distance;
            m_Camera.transform.rotation = rot;
            m_Camera.nearClipPlane = Mathf.Min(0.01f, m_Distance * 0.05f);
        }

        static readonly List<UnityEngine.XR.XRDisplaySubsystem> s_Displays = new();

        /// <summary>Un casque affiche (affichage XR en marche) : le banc d'essai bureau ne pilote plus la caméra (2026-12-08).</summary>
        static bool HeadsetActive()
        {
            SubsystemManager.GetSubsystems(s_Displays);
            foreach (var d in s_Displays) if (d.running) return true;
            return false;
        }

        // ------------------------------------------------------------------ actions

        void SetEpoch(string id)
        {
            if (m_Board == null) return;
            m_Board.RequestEpoch(id);
            if (m_Point != null && !m_Point.VisibleAt(id)) m_Point = null;
        }

        void Open(Pack.Point p)
        {
            m_Point = p;
            m_QuizChoice = -1;
            m_RightScroll = Vector2.zero;
            var a = AnchorOf(p.Anchor);
            if (a != null) m_Target = new Vector3(a.position.x, m_Board.transform.position.y, a.position.z);
        }

        void GoStep(int i)
        {
            var pack = CurrentPack;
            if (pack == null) return;
            m_Step = Mathf.Clamp(i, -1, pack.Steps.Count);
            m_Point = null;
            if (m_Step >= 0 && m_Step < pack.Steps.Count && !string.IsNullOrEmpty(pack.Steps[m_Step].Epoch))
                SetEpoch(pack.Steps[m_Step].Epoch);
            else if (m_Step == -1 && pack.Steps.Count > 0 && !string.IsNullOrEmpty(pack.Steps[0].Epoch))
                SetEpoch(pack.Steps[0].Epoch);
        }

        Transform AnchorOf(string id) => id != null && m_Anchors.TryGetValue(AnchorNames.AnchorObject(id), out var t) ? t : null;

        float TopOf(string anchorId, Transform a)
        {
            if (m_Tops.TryGetValue(anchorId, out var y)) return y;
            y = a.position.y;
            foreach (var r in a.GetComponentsInChildren<Renderer>(false))
                if (r.enabled) y = Mathf.Max(y, r.bounds.max.y);
            m_Tops[anchorId] = y;
            return y;
        }

        bool Ready(IEnumerable<string> facts) => m_FactBase != null && m_FactBase.AllReady(facts);

        // ------------------------------------------------------------------ IMGUI

        void Styles()
        {
            if (m_Wrap != null) return;
            m_Wrap = new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = m_FontSize, richText = true };
            m_Title = new GUIStyle(m_Wrap) { fontSize = m_FontSize + 6, fontStyle = FontStyle.Bold };
            m_Big = new GUIStyle(m_Wrap) { fontSize = m_FontSize + 16, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.72f, 0.55f) } };
            m_Small = new GUIStyle(m_Wrap) { fontSize = m_FontSize - 2, normal = { textColor = new Color(0.8f, 0.8f, 0.8f) } };
            m_Tag = new GUIStyle(GUI.skin.box) { fontSize = m_FontSize - 2, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.85f, 0.4f) } };
            m_Box = new GUIStyle(GUI.skin.box) { wordWrap = true, alignment = TextAnchor.UpperLeft, fontSize = m_FontSize, padding = new RectOffset(8, 8, 6, 6) };
            m_Pin = new GUIStyle(GUI.skin.button) { fontSize = m_FontSize - 2 };
            m_PinHot = new GUIStyle(m_Pin) { fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.8f, 0.3f) } };
            foreach (var s in new[] { GUI.skin.button, GUI.skin.toggle }) s.fontSize = m_FontSize;
        }

        void OnGUI()
        {
            if (m_Board == null || m_Board.Data == null)
            {
                GUI.Label(new Rect(10, 10, 600, 30), "Plateau3D : pas de CarteBoard ou de carte.");
                return;
            }
            Styles();
            m_LeftRect = new Rect(10, 10, 360, Screen.height - 50);
            m_RightRect = m_Point != null ? new Rect(Screen.width - 450, 10, 440, Screen.height - 50) : Rect.zero;
            m_QuizRect = m_FinalQuiz ? new Rect(Screen.width / 2f - 300, 60, 600, Screen.height - 140) : Rect.zero;

            CameraInput();
            Pins();
            GUILayout.BeginArea(m_LeftRect, GUI.skin.box);
            m_LeftScroll = GUILayout.BeginScrollView(m_LeftScroll);
            LeftPanel();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            if (m_Point != null)
            {
                GUILayout.BeginArea(m_RightRect, GUI.skin.box);
                m_RightScroll = GUILayout.BeginScrollView(m_RightScroll);
                PointPanel(m_Point);
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            if (m_FinalQuiz) FinalQuizWindow();
            var notice = m_Board.Data.ScaleNotice;
            GUI.Label(new Rect(380, Screen.height - 36, Screen.width - 840, 34),
                (string.IsNullOrEmpty(notice) ? "" : notice + "   ·   ") + "clic droit : tourner · molette : zoom · clic molette / Alt+clic : déplacer · ← → : époque", m_Small);
        }

        void CameraInput()
        {
            var e = Event.current;
            var over = m_LeftRect.Contains(e.mousePosition) || m_RightRect.Contains(e.mousePosition) || m_QuizRect.Contains(e.mousePosition);
            if (e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.RightArrow) { m_Board.Step(1); e.Use(); }
                else if (e.keyCode == KeyCode.LeftArrow) { m_Board.Step(-1); e.Use(); }
                else if (e.keyCode == KeyCode.Escape) { m_Point = null; m_FinalQuiz = false; e.Use(); }
            }
            if (over) return;
            if (e.type == EventType.ScrollWheel)
            {
                m_Distance = Mathf.Clamp(m_Distance * (1f + e.delta.y * 0.05f), m_MinDistance, m_MaxDistance);
                e.Use();
            }
            else if (e.type == EventType.MouseDrag)
            {
                if (e.button == 1)
                {
                    m_Yaw += e.delta.x * 0.3f;
                    m_Pitch = Mathf.Clamp(m_Pitch + e.delta.y * 0.3f, 5f, 89f);
                    e.Use();
                }
                else if (e.button == 2 || (e.button == 0 && e.alt))
                {
                    var k = m_Distance * 0.0015f;
                    var right = Quaternion.Euler(0, m_Yaw, 0) * Vector3.right;
                    var fwd = Quaternion.Euler(0, m_Yaw, 0) * Vector3.forward;
                    m_Target += (-right * e.delta.x + fwd * e.delta.y) * k;
                    e.Use();
                }
            }
        }

        void Pins()
        {
            var pack = CurrentPack;
            if (pack == null || m_Camera == null) return;
            var step = m_Guided && m_Step >= 0 && m_Step < pack.Steps.Count ? pack.Steps[m_Step] : null;
            foreach (var p in pack.Points)
            {
                if (!p.VisibleAt(m_Board.Epoch)) continue;
                var a = AnchorOf(p.Anchor);
                if (a == null) continue;
                var w = new Vector3(a.position.x, TopOf(p.Anchor, a) + 0.01f, a.position.z);
                var s = m_Camera.WorldToScreenPoint(w);
                if (s.z <= 0) continue;
                var hot = step != null && step.Points.Contains(p.Id);
                var label = p.Id + " " + p.Title;
                var size = m_Pin.CalcSize(new GUIContent(label));
                var r = new Rect(s.x - size.x / 2, Screen.height - s.y - size.y, size.x, size.y);
                if (m_LeftRect.Overlaps(r) || m_RightRect.Overlaps(r)) continue;
                if (GUI.Button(r, label, hot || m_Point == p ? m_PinHot : m_Pin)) Open(p);
            }
        }

        void LeftPanel()
        {
            var carte = m_Board.Data;
            GUILayout.Label(carte.Title ?? carte.Id, m_Title);

            GUILayout.Space(6);
            GUILayout.Label("<b>Époques</b>", m_Wrap);
            foreach (var e in m_Board.Epochs)
            {
                var on = e.Id == m_Board.Epoch;
                if (GUILayout.Toggle(on, $"{e.Label}  <size={m_FontSize - 3}>({e.Period})</size>", GUI.skin.button) && !on) SetEpoch(e.Id);
            }

            var pack = CurrentPack;
            if (m_LoadedPacks.Count == 0) { GUILayout.Label("Aucun pack.", m_Wrap); return; }
            GUILayout.Space(8);
            GUILayout.Label("<b>Pack</b>", m_Wrap);
            var titles = m_LoadedPacks.Select(p => p.Title ?? p.Id).ToArray();
            var sel = GUILayout.SelectionGrid(m_Pack, titles, 1);
            if (sel != m_Pack) { m_Pack = sel; m_Point = null; m_Step = -1; m_FinalQuiz = false; pack = CurrentPack; }
            GUILayout.Label($"{pack.Audience} · {pack.Minutes:0} min" + (string.IsNullOrEmpty(pack.GroupSize) ? "" : " · " + pack.GroupSize), m_Small);
            if (!Ready(pack.AllFacts())) GUILayout.Label("VERSION DE TRAVAIL — faits non relus", m_Tag);
            if (!string.IsNullOrEmpty(pack.Question)) GUILayout.Label($"<i>{pack.Question}</i>", m_Wrap);

            GUILayout.Space(6);
            var guided = GUILayout.Toolbar(m_Guided ? 1 : 0, new[] { "Visite libre", "Déroulé médiateur" }) == 1;
            if (guided != m_Guided) { m_Guided = guided; if (guided) GoStep(-1); }

            if (m_Guided) Guided(pack);
            else
            {
                GUILayout.Space(6);
                GUILayout.Label("<b>Points à cette époque</b>", m_Wrap);
                var any = false;
                foreach (var p in pack.Points.Where(p => p.VisibleAt(m_Board.Epoch)))
                {
                    any = true;
                    if (GUILayout.Button($"{p.Id}  {p.Title}")) Open(p);
                }
                if (!any) GUILayout.Label("aucun point de ce pack à cette époque", m_Small);
                GUILayout.Space(6);
                if (pack.FinalQuiz.Count > 0 && GUILayout.Button("Quiz de fin de séance")) OpenFinalQuiz(pack);
            }
        }

        void Guided(Pack pack)
        {
            GUILayout.Space(6);
            string head, body;
            if (m_Step < 0) { head = $"Avant ({pack.BeforeMinutes:0} min)"; body = pack.Before; }
            else if (m_Step >= pack.Steps.Count) { head = "Après"; body = pack.After; }
            else
            {
                var s = pack.Steps[m_Step];
                var ep = m_Board.Epochs.FirstOrDefault(e => e.Id == s.Epoch);
                head = $"Étape {m_Step + 1}/{pack.Steps.Count} · {s.Title} ({s.Minutes:0} min, {ep?.Label ?? s.Epoch})";
                body = s.Instruction;
            }
            GUILayout.Label($"<b>{head}</b>", m_Wrap);
            if (!string.IsNullOrEmpty(body)) GUILayout.Label(body, m_Box);
            if (m_Step >= 0 && m_Step < pack.Steps.Count)
                foreach (var id in pack.Steps[m_Step].Points)
                {
                    var p = pack.Find(id);
                    if (p != null && GUILayout.Button($"{p.Id}  {p.Title}")) Open(p);
                }
            if (m_Step >= pack.Steps.Count)
            {
                if (pack.FinalQuiz.Count > 0 && GUILayout.Button("Quiz de fin de séance")) OpenFinalQuiz(pack);
                if (!string.IsNullOrEmpty(pack.FollowUp)) GUILayout.Label("<b>Prolongement</b>\n" + pack.FollowUp, m_Wrap);
            }
            GUILayout.BeginHorizontal();
            GUI.enabled = m_Step > -1;
            if (GUILayout.Button("◀ Précédent")) GoStep(m_Step - 1);
            GUI.enabled = m_Step < pack.Steps.Count;
            if (GUILayout.Button("Suivant ▶")) GoStep(m_Step + 1);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (pack.Objectives.Count > 0)
            {
                GUILayout.Space(6);
                GUILayout.Label("<b>Objectifs</b>", m_Wrap);
                foreach (var o in pack.Objectives) GUILayout.Label($"{o.Id} · {o.Text}", m_Small);
            }
        }

        void PointPanel(Pack.Point p)
        {
            GUILayout.BeginHorizontal();
            var ep = m_Board.Epochs.FirstOrDefault(e => e.Id == m_Board.Epoch);
            GUILayout.Label($"{p.Id} · {ep?.Label} · {ep?.Period}", m_Small);
            if (GUILayout.Button("✕", GUILayout.Width(30))) { m_Point = null; GUILayout.EndHorizontal(); return; }
            GUILayout.EndHorizontal();
            var facts = p.Facts.Concat(new[] { p.KeyFigureFact, p.Quiz?.Fact }).Where(f => !string.IsNullOrEmpty(f)).Distinct().ToList();
            if (!Ready(facts)) GUILayout.Label("VERSION DE TRAVAIL", m_Tag);
            GUILayout.Label(p.Title, m_Title);
            if (!string.IsNullOrEmpty(p.KeyFigure))
            {
                GUILayout.Label(p.KeyFigure, m_Big);
                GUILayout.Label(p.KeyFigureCaption, m_Small);
            }
            GUILayout.Space(4);
            GUILayout.Label(p.Text, m_Wrap);

            if (!string.IsNullOrEmpty(p.Voice))
            {
                GUILayout.Space(6);
                var words = p.Voice.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;
                GUILayout.Label($"<b>Voix off</b>  <size={m_FontSize - 3}>(≈ {words / 2.5f:0} s, à enregistrer)</size>", m_Wrap);
                GUILayout.Label(p.Voice, m_Box);
            }
            if (!string.IsNullOrEmpty(p.MediaType))
            {
                GUILayout.Space(6);
                GUILayout.Label($"<b>Média : {p.MediaType}</b>" + (p.MediaSeconds > 0 ? $" ({p.MediaSeconds:0} s)" : "") + "  <size=" + (m_FontSize - 3) + ">à produire</size>", m_Wrap);
                if (!string.IsNullOrEmpty(p.MediaDescription)) GUILayout.Label(p.MediaDescription, m_Box);
            }
            if (p.Questions.Count > 0)
            {
                GUILayout.Space(6);
                m_ShowMediator = GUILayout.Toggle(m_ShowMediator, " Questions pour l'accompagnant");
                if (m_ShowMediator)
                    foreach (var q in p.Questions) GUILayout.Label($"<b>{q.Question}</b>\n{q.Answer}", m_Box);
            }
            if (p.Quiz != null)
            {
                GUILayout.Space(8);
                GUILayout.Label("<b>Question</b>", m_Wrap);
                QuizBlock(p.Quiz, ref m_QuizChoice);
            }
            if (!string.IsNullOrEmpty(p.FurtherReading))
            {
                GUILayout.Space(6);
                GUILayout.Label("<b>Pour aller plus loin</b>\n" + p.FurtherReading, m_Small);
            }
            GUILayout.Space(8);
            GUILayout.Label("<b>Sources</b>", m_Small);
            foreach (var id in facts)
            {
                Facts.Fact f = null;
                m_FactBase?.ById.TryGetValue(id, out f);
                var st = f == null ? "inconnu" : f.Ready ? "relu" : f.Status + (string.IsNullOrEmpty(f.ReviewedBy) ? ", non relu" : "");
                GUILayout.Label($"{id} · {st}" + (f?.SourceTitle != null ? " · " + f.SourceTitle : ""), m_Small);
            }
        }

        void QuizBlock(Pack.Quiz q, ref int choice)
        {
            GUILayout.Label(q.Question, m_Wrap);
            for (var i = 0; i < q.Choices.Count; i++)
            {
                var label = q.Choices[i];
                if (choice >= 0 && i == q.Answer) label = "✔ " + label;
                else if (choice == i) label = "✘ " + label;
                GUI.enabled = choice < 0;
                if (GUILayout.Button(label)) choice = i;
                GUI.enabled = true;
            }
            if (choice >= 0)
            {
                GUILayout.Label(choice == q.Answer ? "<b>Bonne réponse.</b>" : "<b>Ce n'est pas ça.</b>", m_Wrap);
                if (!string.IsNullOrEmpty(q.Explanation)) GUILayout.Label(q.Explanation, m_Wrap);
            }
        }

        void OpenFinalQuiz(Pack pack)
        {
            m_FinalQuiz = true;
            m_FinalAnswers = Enumerable.Repeat(-1, pack.FinalQuiz.Count).ToArray();
        }

        void FinalQuizWindow()
        {
            var pack = CurrentPack;
            if (pack == null) { m_FinalQuiz = false; return; }
            GUILayout.BeginArea(m_QuizRect, GUI.skin.window);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Quiz de fin de séance", m_Title);
            if (GUILayout.Button("✕", GUILayout.Width(30))) m_FinalQuiz = false;
            GUILayout.EndHorizontal();
            for (var i = 0; i < pack.FinalQuiz.Count && i < m_FinalAnswers.Length; i++)
            {
                GUILayout.Space(6);
                GUILayout.Label($"<b>{i + 1}.</b>", m_Wrap);
                QuizBlock(pack.FinalQuiz[i], ref m_FinalAnswers[i]);
            }
            if (m_FinalAnswers.All(a => a >= 0))
                GUILayout.Label($"<b>Score : {pack.FinalQuiz.Where((q, i) => m_FinalAnswers[i] == q.Answer).Count()} / {pack.FinalQuiz.Count}</b>", m_Title);
            GUILayout.EndArea();
        }
    }
}
