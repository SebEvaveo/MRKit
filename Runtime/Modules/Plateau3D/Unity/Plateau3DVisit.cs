using System;
using System.Collections;
using System.Collections.Generic;
using Evaveo.MRKit.Desktop;
using Evaveo.MRKit.Flow;
using Evaveo.MRKit.Poi;
using Evaveo.MRKit.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// Interface de visite d'une maquette Plateau 3D (Kit, 2026-12-04 ; doc : <c>docs/kit/plateau3d.md</c>), en casque et
    /// sur PC : trois panneaux du Kit (<c>PF_MRButtonPanel</c>) qui montrent les écrans de <c>Kit/Plateau3D/UI</c> —
    /// <b>menu</b> (titre de la carte, question fil rouge, choix du parcours), <b>frise des époques</b> (pilote le
    /// <see cref="CarteBoard"/>), <b>cartel</b> du point touché (époque, titre, chiffre clé, texte paginé, sources,
    /// « Version de travail » tant qu'un fait cité n'est pas relu). Les points du parcours sont des <see cref="PoiPoint"/>
    /// posés sur leur ancrage, visibles aux seules époques du point.
    /// <para>
    /// Aucun texte visiteur n'est écrit ici : tout vient de la carte, des packs et des faits. Les libellés d'interface
    /// (« Époques », « Parcours »…) sont des champs. Le parcours choisi est partagé (clé <see cref="m_PackKey"/>) ; le
    /// cartel ouvert reste propre à chaque casque. Sur écran (PC, navigateur, téléphone) : chaque panneau où le disent les
    /// champs « Placement sur écran » (donnée de l'XP) ; un panneau caché l'est par <c>display: none</c>, jamais désactivé
    /// (le document reconstruirait son arbre).
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Plateau3DVisit : MonoBehaviour, Evaveo.MRKit.Core.Modules.IPointSelection, Evaveo.MRKit.Core.Modules.IPointAttention, Evaveo.MRKit.Core.Modules.IPointFilter,
        Evaveo.MRKit.Core.Modules.IBoardFocus
    {
        [Header("Contenu (kit Plateau 3D, copie dans Content/ de l'XP)")]
        [Tooltip("packs/*.json, dans l'ordre du menu (3 au plus sont proposés).")]
        [SerializeField] TextAsset[] m_Packs = Array.Empty<TextAsset>();
        [Tooltip("faits.json : sources et relecture des faits cités.")]
        [SerializeField] TextAsset m_Facts;

        [Header("Prefabs et écrans")]
        [Tooltip("Panneau du Kit (Kit/UI/Prefabs/PF_MRButtonPanel).")]
        [SerializeField] GameObject m_PanelPrefab;
        [Tooltip("Point d'intérêt du Kit (Kit/Poi/Prefabs/PF_PoiPoint).")]
        [SerializeField] PoiPoint m_PoiPrefab;
        [Tooltip("Montrer le menu des parcours (packs). Décoché : le premier pack s'applique, sans panneau (une barre de l'XP mène).")]
        [SerializeField] bool m_ShowMenu = true;
        [Tooltip("Montrer la frise des époques. Décoché : l'XP met les époques ailleurs (ex. sa barre de contrôle).")]
        [SerializeField] bool m_ShowTimeline = true;
        [SerializeField] VisualTreeAsset m_MenuScreen;
        [SerializeField] VisualTreeAsset m_TimelineScreen;
        [SerializeField] VisualTreeAsset m_CartelScreen;
        [Tooltip("Vide = le thème de la fiche de l'XP.")]
        [SerializeField] ThemeStyleSheet m_Theme;

        [Header("Placement en casque (m, devant la tête au démarrage ; entre le visiteur et le bord de la table)")]
        [SerializeField] float m_MenuDistance = 0.42f;
        [SerializeField] float m_MenuSide = -0.42f;
        [SerializeField] float m_MenuEyeOffset = -0.12f;
        [SerializeField] float m_TimelineDistance = 0.36f;
        [SerializeField] float m_TimelineSide;
        [Tooltip("Hauteur du centre de la frise par rapport aux yeux (négatif = plus bas) : bas du champ de vision.")]
        [SerializeField] float m_TimelineEyeOffset = -0.3f;
        [Tooltip("Échelle de la frise (le panneau du Kit fait 1400 px de large) : au plus ~60° de champ horizontal (guide UI).")]
        [SerializeField, Range(0.3f, 1.5f)] float m_TimelineScale = 0.75f;
        [SerializeField] float m_CartelDistance = 0.42f;
        [SerializeField] float m_CartelSide = 0.42f;
        [SerializeField] float m_CartelEyeOffset = -0.12f;

        [Header("Placement sur le plateau (casque) : panneaux attachés à la maquette, pas à la tête")]
        [Tooltip("Marge entre le bord de la maquette (côté visiteur) et le menu / la frise, en mètres.")]
        [SerializeField] float m_EdgeMargin = 0.06f;
        [Tooltip("Hauteur du centre du menu au-dessus du haut de la maquette, en mètres.")]
        [SerializeField] float m_MenuHeight = 0.22f;
        [Tooltip("Position du menu le long du bord, en fraction de la demi-largeur (-1 = coin gauche, 0 = centre).")]
        [SerializeField, Range(-1.5f, 1.5f)] float m_MenuAlong = -1.05f;
        [Tooltip("Hauteur du centre de la frise au-dessus du haut de la maquette, en mètres.")]
        [SerializeField] float m_TimelineHeight = 0.06f;
        [Tooltip("Inclinaison du menu, en degrés (pupitre : 0 = debout, 90 = couché sur la table).")]
        [SerializeField, Range(0f, 90f)] float m_MenuTilt = 20f;
        [Tooltip("Inclinaison de la frise, en degrés (Experis : 25).")]
        [SerializeField, Range(0f, 90f)] float m_TimelineTilt = 25f;
        [Tooltip("Billboard : menu, frise et cartel tournés vers le visiteur à chaque image. Décoché (défaut) : orientés une " +
                 "fois, puis fixes dans le repère du plateau (comme Experis).")]
        [SerializeField] bool m_PanelsFaceViewer;
        [Tooltip("Espace entre le haut de l'étiquette du point ouvert et le BAS du cartel, en mètres (le cartel ne recouvre jamais le point).")]
        [SerializeField] float m_CartelHeight = 0.04f;
        [Tooltip("Décalage du cartel vers le visiteur depuis le point ouvert, en mètres (0 = juste au-dessus).")]
        [SerializeField] float m_CartelTowardViewer;
        [Tooltip("Matériau du fil entre le cartel et son point (teinté de la couleur des points). Vide = celui de la tige du point.")]
        [SerializeField] Material m_TetherMaterial;
        [Tooltip("Épaisseur du fil, en mètres. 0 = pas de fil.")]
        [SerializeField, Min(0f)] float m_TetherWidth = 0.0015f;

        [Header("Placement sur écran (PC, navigateur ; téléphone en paysage si « propre au téléphone »)")]
        [Tooltip("Menu (époques, parcours) sur écran. Écrans dessinés pour le casque (1 unité = 100 px) : à moins de ~1200 px " +
                 "de mise en page, boutons d'époque et parcours écrasés.")]
        [SerializeField] MRPanelLayoutData m_MenuOnScreen = new(new MRScreenPlacement(MRScreenSlot.Left, 0, 1200f));
        [Tooltip("Frise des époques sur écran.")]
        [SerializeField] MRPanelLayoutData m_TimelineOnScreen = new(new MRScreenPlacement(MRScreenSlot.Left, 1, 1200f));
        [Tooltip("Cartel du point ouvert sur écran (caché tant qu'aucun point n'est ouvert). Mis en page large, sinon textes " +
                 "énormes et chiffre clé écrasé.")]
        [SerializeField] MRPanelLayoutData m_CartelOnScreen = new(new MRScreenPlacement(MRScreenSlot.Right, 0, 1000f));

        [Header("Zoom sur le point ouvert (casque et PC)")]
        [Tooltip("Grossissement de la maquette autour du point ouvert (1 = pas de zoom). La croix du cartel revient à la vue d'ensemble.")]
        [SerializeField, Range(1f, 4f)] float m_FocusZoom = 1.8f;
        [Tooltip("Le point ouvert glisse vers le centre de la maquette (0 = il reste en place, 1 = au centre).")]
        [SerializeField, Range(0f, 1f)] float m_FocusToCenter = 0.6f;
        [Tooltip("Vitesse de l'animation du zoom (plus haut = plus vif).")]
        [SerializeField, Min(0.5f)] float m_FocusSharpness = 5f;
        [Tooltip("Zoomé : la maquette est coupée à son emprise au repos (shaders du Kit qui lisent _GMBoardClip, ex. DA " +
                 "Aquarelle) ; les points hors de l'emprise sont cachés.")]
        [SerializeField] bool m_FocusClip = true;
        [Tooltip("Marge ajoutée à l'emprise de découpe, en mètres (négatif = rentrée).")]
        [SerializeField] float m_FocusClipMargin;
        [Tooltip("Profondeur gardée sous le bas de la maquette, en mètres ; en dessous, tout est coupé.")]
        [SerializeField, Min(0.001f)] float m_FocusClipBottom = 0.02f;

        [Header("Points d'intérêt")]
        [Tooltip("Taille du point en monde (1 = celle du prefab), quelle que soit l'échelle de la maquette.")]
        [SerializeField, Min(0.05f)] float m_PoiSize = 1f;
        [Tooltip("Hauteur au-dessus du haut de l'ancrage, en mètres.")]
        [SerializeField] float m_PoiLift = 0.01f;
        [Tooltip("Coché : le point se pose sur l'ancrage lui-même (au sol). Décoché : au-dessus de ce que l'ancrage montre.")]
        [SerializeField] bool m_PoiOnAnchor;
        [Tooltip("Coché : toucher le modèle de l'ancrage (le monument) ouvre aussi le point, pas seulement le marqueur.")]
        [SerializeField] bool m_TouchModel = true;
        [Tooltip("Points posés au sol qu'un modèle cache : la tige s'allonge pour que le point en dépasse. Un ancrage absent de " +
                 "la liste garde la hauteur normale.")]
        [SerializeField] List<RaisedPoi> m_PoiRaised = new();
        [Tooltip("Point relevé : jamais plus haut que ce que l'ancrage montre à l'époque courante, plus cette marge (mètres).")]
        [SerializeField, Min(0f)] float m_PoiRaisedMargin = 0.025f;
        [Tooltip("Couleur des points ; transparente = couleur principale de la fiche.")]
        [SerializeField] Color m_PoiColor = Color.clear;

        [Header("Cartel")]
        [Tooltip("Caractères au plus par page (guide UI : 350, pas de défilement en VR).")]
        [SerializeField, Range(120, 600)] int m_CartelMaxChars = CartelText.DefaultMax;
        [Tooltip("Texte propre à une époque : le même cartel, avec ce texte à la place de celui du pack (ex. le théâtre abandonné).")]
        [SerializeField] List<EpochText> m_EpochTexts = new();
        [Tooltip("Table de textes des clés ci-dessus.")]
        [SerializeField] string m_EpochTextTable;

        [Header("Partage")]
        [Tooltip("Clé de l'état partagé qui porte le parcours choisi (id du pack).")]
        [SerializeField] string m_PackKey = "p3d.pack";

        [Header("Scène de travail (sans XpBootstrap)")]
        [Tooltip("Maquette montrée dès le Play, sans contenu d'XP ni réseau (scène de blocking avec un rig VR). " +
                 "Vide = attendre Begin, appelé par le contenu de l'XP.")]
        [SerializeField] CarteBoard m_StandaloneBoard;
        [Tooltip("Scène de travail : délai maximal d'attente du suivi de la tête avant de poser les panneaux, en secondes.")]
        [SerializeField, Min(0f)] float m_StandaloneHeadWait = 3f;

        [Header("Libellés d'interface")]
        [SerializeField] string m_EpochsLabel = "Époques";
        [SerializeField] string m_PacksLabel = "Parcours";
        [SerializeField] string m_WorkingVersion = "Version de travail";
        [SerializeField] string m_SourcesPrefix = "Sources : ";
        [SerializeField] string m_RecentreLabel = "Rappeler les panneaux";
        [Tooltip("Durée d'un parcours ; {0} = minutes.")]
        [SerializeField] string m_MinutesFormat = "{0} min";

        const int k_MaxPacks = 3;

        sealed class PoiEntry
        {
            public PoiPoint Poi;
            public Pack.Point Point;
            public Transform Anchor;
        }

        readonly List<Pack> m_PackData = new();
        Facts m_FactsData;
        CarteBoard m_Board;
        XpContext m_Context;
        MRButtonPanel m_Menu, m_Timeline, m_Cartel;
        VisualElement m_MenuRoot, m_TimelineRoot, m_CartelRoot;
        readonly List<Button> m_PackButtons = new();
        readonly List<Button> m_EpochButtons = new();
        readonly List<PoiEntry> m_Pois = new();
        readonly List<Renderer> m_Renderers = new();
        int m_Pack = -1;
        Pack.Point m_Open;
        List<string> m_Pages = new();
        int m_Page;
        PoiEntry m_Selected;
        Evaveo.MRKit.Core.Modules.IBoardFocus m_BoardFocus;
        Vector3 m_RestPos, m_RestScale, m_Center, m_FocusPoint;
        bool m_HasRest, m_Focused, m_Animating, m_Clipping;
        float m_Zoom = 1f;
        Vector3 m_WindowLocal;      // centre de l'emprise au repos (bas de la maquette), repère de la racine
        Vector2 m_WindowHalf;
        static readonly int k_ClipOn = Shader.PropertyToID("_GMBoardClipOn");
        static readonly int k_Clip = Shader.PropertyToID("_GMBoardClip");

        public IReadOnlyList<Pack> Packs => m_PackData;
        public Pack CurrentPack => m_Pack >= 0 && m_Pack < m_PackData.Count ? m_PackData[m_Pack] : null;
        public Pack.Point OpenPoint => m_Open;

        /// <summary>Un point a été ouvert dans le cartel (voix off, média… à brancher par l'XP).</summary>
        public event Action<Pack.Point> PointOpened;

        readonly HashSet<string> m_Attention = new HashSet<string>();

        /// <summary>Points qui attirent l'œil (à voir, désignés par un guide) : effet <c>PoiPoint.Attention</c>.</summary>
        public void SetAttention(string id, bool on)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (on) m_Attention.Add(id);
            else m_Attention.Remove(id);
            foreach (var e in m_Pois)
                if (e.Point != null && e.Point.Id == id && e.Poi != null) e.Poi.Attention = on;
        }

        HashSet<string> m_ShowOnly;

        /// <summary>Ne montre que ces points (null : tous) : les points à voir du pas en cours d'un scénario.</summary>
        public void ShowOnly(ICollection<string> ids)
        {
            m_ShowOnly = ids == null ? null : new HashSet<string>(ids);
            RefreshPois();
        }

        public void CloseOpen()
        {
            if (m_Open != null || m_Selected != null) CloseCartel();
        }

        /// <summary>Id du point ouvert sur ce casque (service <c>IPointSelection</c> : le scénario d'une XP en données y réagit).</summary>
        public event Action<string> PointSelected;

        /// <summary>Monte l'interface sur la maquette <paramref name="board"/> ; <paramref name="ctx"/> (facultatif) partage le parcours.</summary>
        public void Begin(CarteBoard board, XpContext ctx)
        {
            End();
            m_Board = board;
            m_Context = ctx;
            if (ctx?.Services != null && !ctx.Services.TryGet<Evaveo.MRKit.Core.Modules.IPointSelection>(out _))
                ctx.Services.Register<Evaveo.MRKit.Core.Modules.IPointSelection>(this);
            if (ctx?.Services != null && !ctx.Services.TryGet<Evaveo.MRKit.Core.Modules.IPointAttention>(out _))
                ctx.Services.Register<Evaveo.MRKit.Core.Modules.IPointAttention>(this);
            if (ctx?.Services != null && !ctx.Services.TryGet<Evaveo.MRKit.Core.Modules.IPointFilter>(out _))
                ctx.Services.Register<Evaveo.MRKit.Core.Modules.IPointFilter>(this);
            if (m_Board == null)
                return;
            Parse();
            var bt = m_Board.transform;
            m_BoardFocus = bt.GetComponentInParent<Evaveo.MRKit.Core.Modules.IBoardFocus>(true);
            if (m_BoardFocus is UnityEngine.Object o && o == null) m_BoardFocus = null;   // « faux nul » de l'Editor
            // Pas de zoom posé sur la maquette : celui de la visite sert aussi au scénario (action « focus »).
            if (m_BoardFocus == null && ctx?.Services != null && !ctx.Services.TryGet<Evaveo.MRKit.Core.Modules.IBoardFocus>(out _))
                ctx.Services.Register<Evaveo.MRKit.Core.Modules.IBoardFocus>(this);
            Evaveo.MRKit.Core.Modules.BoardRest.Requested += OnRestRequested;
            m_RestPos = bt.localPosition;
            m_RestScale = bt.localScale;
            m_HasRest = bt.parent != null;
            m_StepTarget = null;
            m_Focused = false;
            if (m_HasRest)
            {
                // Emprise au repos, une fois : fenêtre de découpe et centre vers lequel glisse le point ouvert.
                var frame = MRBoardFrame.Measure(bt, null, r => r.GetComponentInParent<PoiPoint>() != null);
                var yaw = MRPanelPlacement.Yaw(bt.rotation);
                m_Center = bt.parent.InverseTransformPoint(bt.position + yaw * frame.Center);
                m_WindowLocal = bt.parent.InverseTransformPoint(bt.position + yaw * new Vector3(frame.Center.x, frame.Bottom, frame.Center.z));
                m_WindowHalf = frame.HalfSize;
            }
            var theme = m_Theme != null ? m_Theme : ctx?.Definition != null ? ctx.Definition.Theme : null;
            m_MenuRoot = null;
            m_Menu = !m_ShowMenu ? null : Spawn("Plateau3D Menu", m_MenuScreen, m_MenuDistance, m_MenuSide, m_MenuEyeOffset, theme, out m_MenuRoot);
            m_TimelineRoot = null;
            m_Timeline = !m_ShowTimeline ? null : Spawn("Plateau3D Frise", m_TimelineScreen, m_TimelineDistance, m_TimelineSide, m_TimelineEyeOffset, theme, out m_TimelineRoot);
            m_Cartel = Spawn("Plateau3D Cartel", m_CartelScreen, m_CartelDistance, m_CartelSide, m_CartelEyeOffset, theme, out m_CartelRoot);
            if (m_Timeline != null && !DesktopMode.FlatScreen)
                MRGrabbablePanel.RootOf(m_Timeline).localScale *= m_TimelineScale;
            // Place sur écran : donnée de l'XP (champs « Placement sur écran »), jamais décidée ici.
            MRPanelLayout.Apply(m_Menu, m_MenuOnScreen);
            MRPanelLayout.Apply(m_Timeline, m_TimelineOnScreen);
            MRPanelLayout.Apply(m_Cartel, m_CartelOnScreen);
            BuildMenu();
            BuildTimeline();
            BuildCartel();
            ShowCartel(false);
            if (!DesktopMode.FlatScreen)
                AttachToBoard();   // en casque : menu et frise au bord de la maquette ; le cartel suit le point ouvert

            m_Board.EpochChanged += OnEpoch;
            if (m_Context != null)
                m_Context.StateChanged += OnState;
            Evaveo.MRKit.Core.Modules.TextSources.Changed += OnLanguage;
            var state = m_Context?.SharedState;
            if (state != null && state.TryGet(m_PackKey, out var shared) && IndexOf(shared) >= 0)
                ApplyPack(IndexOf(shared));
            else
                ApplyPack(m_PackData.Count > 0 ? 0 : -1);
            RefreshTimeline();
        }

        // Langue changée : les packs de cette langue, même parcours.
        void OnLanguage()
        {
            if (m_Board == null) return;
            var id = CurrentPack?.Id;
            var before = m_PackData.Count > 0 ? string.Join("|", m_PackData.ConvertAll(p => p.Language)) : "";
            Parse();
            if (string.Join("|", m_PackData.ConvertAll(p => p.Language)) == before) return;
            ApplyPack(id != null && IndexOf(id) >= 0 ? IndexOf(id) : (m_PackData.Count > 0 ? 0 : -1));
        }

        public void End()
        {
            Evaveo.MRKit.Core.Modules.BoardRest.Requested -= OnRestRequested;
            Evaveo.MRKit.Core.Modules.TextSources.Changed -= OnLanguage;
            if (m_Board != null)
                m_Board.EpochChanged -= OnEpoch;
            if (m_Context != null)
                m_Context.StateChanged -= OnState;
            ClearPois();
            Unfocus(true);
            XrUiSetup.DestroyPanel(ref m_Menu);
            XrUiSetup.DestroyPanel(ref m_Timeline);
            XrUiSetup.DestroyPanel(ref m_Cartel);
            m_MenuRoot = m_TimelineRoot = m_CartelRoot = null;
            m_PackButtons.Clear();
            m_EpochButtons.Clear();
            m_Open = null;
            m_CartelPlaced = false;
            m_Pack = -1;
            m_Board = null;
            m_Context = null;
        }

        void OnDestroy() => End();

        /// <summary>Scène de travail : démarre seul une fois la tête suivie (les panneaux se posent devant elle).</summary>
        IEnumerator Start()
        {
            if (m_StandaloneBoard == null || m_Board != null)
                yield break;
            XrUiSetup.EnsureEventSystem(transform);
            XrUiSetup.EnableFarPointing();
            var until = Time.unscaledTime + m_StandaloneHeadWait;
            while (Time.unscaledTime < until && !XrUiSetup.HeadReady(XrUiSetup.ResolveCamera(), m_StandaloneHeadWait))
                yield return null;
            if (m_Board == null && m_StandaloneBoard != null)
                Begin(m_StandaloneBoard, null);
        }

        // ------------------------------------------------------------------ données

        void Parse()
        {
            m_PackData.Clear();
            // Un pack par parcours : celui de la langue courante (champ « langue ») s'il existe, sinon le premier lu.
            var lang = Evaveo.MRKit.Core.Modules.TextSources.Language;
            foreach (var asset in m_Packs)
            {
                if (asset == null) continue;
                Pack pack;
                try { pack = Pack.Parse(asset.text); }
                catch (FormatException e) { Debug.LogError($"[Plateau3D] pack {asset.name} illisible : {e.Message}", this); continue; }
                var same = m_PackData.FindIndex(p => p.Id == pack.Id);
                if (same < 0) m_PackData.Add(pack);
                else if (!string.IsNullOrEmpty(lang) && pack.Language == lang && m_PackData[same].Language != lang) m_PackData[same] = pack;
            }
            m_FactsData = null;
            if (m_Facts != null)
            {
                try { m_FactsData = Facts.Parse(m_Facts.text); }
                catch (FormatException e) { Debug.LogError($"[Plateau3D] faits illisibles : {e.Message}", this); }
            }
        }

        int IndexOf(string packId) => m_PackData.FindIndex(p => p.Id == packId);

        // ------------------------------------------------------------------ panneaux

        MRButtonPanel Spawn(string name, VisualTreeAsset screen, float distance, float side, float? eyeOffset, ThemeStyleSheet theme,
            out VisualElement root)
        {
            root = null;
            if (screen == null)
            {
                Debug.LogError($"[Plateau3D] {this.name} : écran manquant pour « {name} ».", this);
                return null;
            }
            var panel = XrUiSetup.SpawnPanel(m_PanelPrefab, name, distance, side, "plateau3d");
            if (panel == null)
                return null;
            if (eyeOffset.HasValue)
                panel.EyeOffset = eyeOffset.Value;
            MRThemes.Apply(MRGrabbablePanel.RootOf(panel).gameObject, theme);
            panel.SetTitle("");
            root = panel.ShowScreen(screen);
            if (root == null)
                Debug.LogError($"[Plateau3D] {name} : le panneau n'a pas pu montrer son écran.", this);
            return panel;
        }

        static void SetText(VisualElement root, string element, string text)
        {
            var label = root?.Q<Label>(element);
            if (label == null) return;
            label.text = text ?? "";
            label.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        static void Show(VisualElement element, bool shown)
        {
            if (element != null)
                element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        static Button NewButton(string text, Action click, params string[] classes)
        {
            var b = new Button(click) { text = text };
            b.AddToClassList("mr-button");
            foreach (var c in classes) b.AddToClassList(c);
            return b;
        }

        /// <summary>Remet les panneaux à leur place sur la maquette, côté visiteur (en casque).</summary>
        public void Recentre()
        {
            if (DesktopMode.FlatScreen) return;
            AttachToBoard();
            if (m_Open != null) AttachCartel(m_Open);
        }

        /// <summary>
        /// Menu et frise attachés à la maquette (<see cref="MRPanelAnchor"/>) : au bord le plus proche du visiteur, au-
        /// dessus du haut des modèles ; ils suivent la maquette si elle bouge. Mesuré dans le repère du cap du plateau.
        /// </summary>
        void AttachToBoard()
        {
            if (m_Board == null) return;
            // La racine du plateau (et non la maquette, qui grossit au zoom) : les panneaux ne bougent pas au zoom.
            var board = BoardRoot;
            var camera = XrUiSetup.ResolveCamera();
            var frame = MRBoardFrame.Measure(board, camera != null ? camera.transform.position : (Vector3?)null,
                r => r.GetComponentInParent<PoiPoint>() != null);
            if (m_Timeline != null)
                MRPanelAnchor.AttachToEdge(m_Timeline, board, frame, 0f, m_EdgeMargin, m_TimelineHeight, m_TimelineTilt, m_PanelsFaceViewer);
            if (m_Menu != null)
                MRPanelAnchor.AttachToEdge(m_Menu, board, frame, m_MenuAlong, m_EdgeMargin, m_MenuHeight, m_MenuTilt, m_PanelsFaceViewer);
        }

        /// <summary>Cartel au-dessus du point ouvert, un peu vers le visiteur : il suit le point (et la maquette).</summary>
        void AttachCartel(Pack.Point point)
        {
            if (m_Cartel == null || DesktopMode.FlatScreen) return;
            var entry = m_Pois.Find(e => e.Point == point);
            // Cible : la racine du point (immobile) ; le haut de son étiquette à hauteur pleine donne la hauteur, une fois.
            // (Viser le point lui-même faisait trembler le cartel avec l'animation du point.)
            var target = entry?.Poi != null ? entry.Poi.transform : entry?.Anchor;
            if (target == null)
            {
                if (!m_CartelPlaced) m_Cartel.Recentre();   // point sans repère : devant le visiteur, une fois
                m_CartelPlaced = true;
                return;
            }
            var camera = XrUiSetup.ResolveCamera();
            var yaw = MRPanelPlacement.Yaw(target.rotation);
            var toHead = camera != null ? Vector3.ProjectOnPlane(camera.transform.position - target.position, Vector3.up) : Vector3.zero;
            var toward = toHead.sqrMagnitude > 1e-4f ? Quaternion.Inverse(yaw) * toHead.normalized * m_CartelTowardViewer : Vector3.zero;
            var lift = entry?.Poi != null ? Mathf.Max(0f, entry.Poi.FullTop.y - target.position.y) : 0f;
            var anchor = MRPanelAnchor.Attach(m_Cartel, target, Vector3.up * (lift + m_CartelHeight) + toward,
                m_PanelsFaceViewer, bottomAligned: true);
            if (anchor != null)
            {
                var material = m_TetherMaterial;
                if (material == null && m_PoiPrefab != null)
                {
                    var stem = m_PoiPrefab.GetComponentInChildren<LineRenderer>(true);
                    material = stem != null ? stem.sharedMaterial : null;
                }
                anchor.SetTether(m_TetherWidth > 0f ? material : null, PoiColor ?? Color.white, m_TetherWidth,
                    entry?.Poi != null ? entry.Poi.Anchor : null);
            }
            m_CartelPlaced = true;
        }

        // ------------------------------------------------------------------ menu

        void BuildMenu()
        {
            var r = m_MenuRoot;
            if (r == null) return;
            SetText(r, "title", m_Board.Data?.Title);
            SetText(r, "eyebrow", m_PackData.Count > 0 ? m_PacksLabel.ToUpperInvariant() : "");
            var host = r.Q<VisualElement>("packs");
            host.Clear();
            m_PackButtons.Clear();
            for (var i = 0; i < m_PackData.Count && i < k_MaxPacks; i++)
            {
                var index = i;
                var b = NewButton(m_PackData[i].Title, () => RequestPack(index));
                host.Add(b);
                m_PackButtons.Add(b);
            }
            var recentre = r.Q<Button>("recentre");
            if (recentre != null)
            {
                recentre.text = m_RecentreLabel;
                recentre.clicked += Recentre;
                Show(recentre.parent, !DesktopMode.FlatScreen);   // sur PC, les panneaux sont rangés à l'écran
            }
        }

        void RefreshMenu()
        {
            var r = m_MenuRoot;
            if (r == null) return;
            for (var i = 0; i < m_PackButtons.Count; i++)
                m_PackButtons[i].EnableInClassList("p3d-active", i == m_Pack);
            var pack = CurrentPack;
            SetText(r, "question", pack?.Question);
            var info = new List<string>();
            if (pack != null && !string.IsNullOrEmpty(pack.Audience)) info.Add(pack.Audience);
            if (pack != null && pack.Minutes > 0) info.Add(string.Format(m_MinutesFormat, Math.Round(pack.Minutes)));
            SetText(r, "pack-info", string.Join(" · ", info));
        }

        /// <summary>Choisit un parcours : pour tous les casques si un contexte est lié, sinon ici.</summary>
        public void RequestPack(int index)
        {
            if (index < 0 || index >= m_PackData.Count) return;
            if (m_Context != null) m_Context.Request(m_PackKey, m_PackData[index].Id);
            else ApplyPack(index);
        }

        void OnState(string key, string value)
        {
            if (key != m_PackKey) return;
            var i = IndexOf(value);
            if (i >= 0 && i != m_Pack) ApplyPack(i);
        }

        void ApplyPack(int index)
        {
            m_Pack = index;
            CloseCartel();
            RefreshMenu();
            SpawnPois();
        }

        // ------------------------------------------------------------------ frise

        void BuildTimeline()
        {
            var r = m_TimelineRoot;
            if (r == null) return;
            SetText(r, "eyebrow", m_EpochsLabel.ToUpperInvariant());
            var host = r.Q<VisualElement>("nodes");
            host.Clear();
            m_EpochButtons.Clear();
            host.Add(NewButton("‹", () => m_Board.Step(-1), "p3d-arrow"));
            foreach (var e in m_Board.Epochs)
            {
                var id = e.Id;
                var b = NewButton(e.Label, () => m_Board.RequestEpoch(id));
                host.Add(b);
                m_EpochButtons.Add(b);
            }
            host.Add(NewButton("›", () => m_Board.Step(1), "p3d-arrow"));
        }

        void RefreshTimeline()
        {
            var r = m_TimelineRoot;
            if (r == null || m_Board == null) return;
            var i = m_Board.EpochIndex;
            var epochs = m_Board.Epochs;
            SetText(r, "epoch", i >= 0 ? epochs[i].Label : "");
            SetText(r, "period", i >= 0 ? epochs[i].Period : "");
            for (var k = 0; k < m_EpochButtons.Count; k++)
                m_EpochButtons[k].EnableInClassList("p3d-active", k == i);
            var fill = r.Q<VisualElement>("fill");
            if (fill != null)
                fill.style.width = Length.Percent(epochs.Count > 1 ? 100f * Mathf.Max(0, i) / (epochs.Count - 1) : 100f);
        }

        void OnEpoch(string epoch)
        {
            RefreshTimeline();
            RefreshPois();
            if (m_Open == null) return;
            if (IsShown(m_Open, epoch)) FillCartel();
            else CloseCartel();
        }

        // ------------------------------------------------------------------ points

        void SpawnPois()
        {
            ClearPois();
            var pack = CurrentPack;
            if (pack == null || m_Board == null) return;
            if (m_PoiPrefab == null)
            {
                Debug.LogWarning($"[Plateau3D] {name} : pas de prefab de point.", this);
                return;
            }
            var anchors = new Dictionary<string, Transform>();
            foreach (var t in m_Board.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Anchor_", StringComparison.Ordinal) && !anchors.ContainsKey(t.name))
                    anchors.Add(t.name, t);
            var color = PoiColor;
            var missing = new List<string>();
            foreach (var point in pack.Points)
            {
                if (string.IsNullOrEmpty(point.Anchor)) continue;
                if (!anchors.TryGetValue(AnchorNames.AnchorObject(point.Anchor), out var anchor))
                {
                    missing.Add(point.Anchor);
                    continue;
                }
                var poi = Instantiate(m_PoiPrefab, m_Board.transform);
                poi.name = "Poi_" + point.Id;
                poi.SetLabel(point.Title);
                if (color.HasValue) poi.SetColor(color.Value);
                var p = point;
                poi.Activated += _ => Open(p);
                m_Pois.Add(new PoiEntry { Poi = poi, Point = point, Anchor = anchor });
                poi.Attention = m_Attention.Contains(point.Id);   // pack rechargé : l'effet suit
            }
            if (missing.Count > 0)
                Debug.LogWarning($"[Plateau3D] pack {pack.Id} : ancrages absents de la maquette : {string.Join(", ", missing)}", this);
            RefreshPois();
        }

        Color? PoiColor => m_PoiColor.a > 0f ? m_PoiColor
            : m_Context?.Definition != null ? m_Context.Definition.Primary
            : Evaveo.MRKit.Core.Modules.MRThemePalette.Current?.Primary;

        Transform BoardRoot => m_Board == null ? null : m_HasRest ? m_Board.transform.parent : m_Board.transform;

        void ClearPois()
        {
            m_Selected = null;
            foreach (var e in m_Pois)
                if (e.Poi != null) Destroy(e.Poi.gameObject);
            m_Pois.Clear();
        }

        // Un pas qui nomme ses points les montre même hors de leurs époques (ex. toucher un monument abandonné) : sinon la
        // consigne demanderait un geste impossible. Sans liste, chaque point suit ses époques.
        bool IsShown(Pack.Point point, string epoch) =>
            m_ShowOnly != null ? m_ShowOnly.Contains(point.Id) : point.VisibleAt(epoch);

        void RefreshPois()
        {
            var epoch = m_Board != null ? m_Board.Epoch : null;
            foreach (var e in m_Pois)
            {
                if (e.Poi == null) continue;
                var shown = epoch != null && IsShown(e.Point, epoch);
                if (e.Poi.gameObject.activeSelf != shown)
                    e.Poi.gameObject.SetActive(shown);
                if (shown) Place(e);
            }
        }

        /// <summary>Ce que dit le cartel d'un point à une époque donnée (<see cref="m_EpochTexts"/>).</summary>
        [Serializable]
        public sealed class EpochText
        {
            [Tooltip("Identifiant du point dans le pack, ex. « D04 ».")]
            public string Point;
            [Tooltip("Identifiant de l'époque, ex. « repli ».")]
            public string Epoch;
            public string TitleKey, TextKey, SourcesKey;
            [Tooltip("Chiffre clé (vide = pas de chiffre).")]
            public string Figure;
            public string FigureCaptionKey;
            [Tooltip("Coché : porte la mention « Version de travail ».")]
            public bool Working;
        }

        /// <summary>Un point à relever (<see cref="m_PoiRaised"/>).</summary>
        [Serializable]
        public sealed class RaisedPoi
        {
            [Tooltip("Identifiant de l'ancrage dans la carte, ex. « temple ».")]
            public string Anchor;
            [Tooltip("Hauteur du point au repos au-dessus de l'ancrage, en mètres de maquette.")]
            [Min(0f)] public float Height;
        }

        /// <summary>Le point sur l'ancrage ou au-dessus de ce qu'il montre à l'époque courante, à taille constante en monde.</summary>
        void Place(PoiEntry e)
        {
            var board = m_Board.transform;
            var top = e.Anchor.position;
            m_Renderers.Clear();
            e.Anchor.GetComponentsInChildren(false, m_Renderers);
            var any = false;
            var bounds = new Bounds();
            foreach (var r in m_Renderers)
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue;
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            if (any && !m_PoiOnAnchor) top = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            var t = e.Poi.transform;
            t.SetPositionAndRotation(top + board.up * m_PoiLift, board.rotation);
            var s = Mathf.Abs(board.lossyScale.x);
            // l'échelle de la racine du prefab porte sa taille d'origine : on la garde, en annulant celle de la maquette
            t.localScale = m_PoiPrefab.transform.localScale * (m_PoiSize / Mathf.Max(1e-6f, s));
            e.Poi.SetFootprint(m_TouchModel && any ? bounds : default);
            var raised = m_PoiOnAnchor && any ? m_PoiRaised.Find(x => x.Anchor == e.Point.Anchor) : null;
            e.Poi.SetMinDotHeight(raised == null ? 0f
                : Mathf.Min(raised.Height * s, bounds.max.y - e.Anchor.position.y + m_PoiRaisedMargin) - m_PoiLift);
        }

        // ------------------------------------------------------------------ cartel

        void BuildCartel()
        {
            var r = m_CartelRoot;
            if (r == null) return;
            var close = r.Q<Button>("close");
            if (close != null) close.clicked += CloseCartel;
            var prev = r.Q<Button>("prev");
            if (prev != null) prev.clicked += () => Turn(-1);
            var next = r.Q<Button>("next");
            if (next != null) next.clicked += () => Turn(1);
        }

        /// <summary>Ouvre le cartel d'un point (aussi appelé par le toucher d'un point).</summary>
        public void Open(Pack.Point point)
        {
            if (point == null || m_CartelRoot == null) return;
            m_Open = point;
            FillCartel();
            Select(m_Pois.Find(e => e.Point == point));
            ShowCartel(true);
            PointOpened?.Invoke(point);
            PointSelected?.Invoke(point.Id);
        }

        /// <summary>Textes du cartel ouvert : ceux de l'époque courante s'il y en a, sinon ceux du pack.</summary>
        void FillCartel()
        {
            var r = m_CartelRoot;
            var point = m_Open;
            if (r == null || point == null) return;
            var epoch = m_Board != null ? m_Board.Epoch : null;
            var own = m_EpochTexts.Find(e => e.Point == point.Id && e.Epoch == epoch);
            m_Pages = CartelText.Paginate(own != null ? Text(own.TextKey) : point.Text, m_CartelMaxChars);
            m_Page = 0;
            SetText(r, "title", own != null ? Text(own.TitleKey) : point.Title);
            var figure = own != null ? own.Figure : point.KeyFigure;
            Show(r.Q("figure"), !string.IsNullOrEmpty(figure));
            SetText(r, "figure-value", figure);
            SetText(r, "figure-caption", own != null ? Text(own.FigureCaptionKey) : point.KeyFigureCaption);
            SetText(r, "working", (own != null ? own.Working : CartelText.IsWorkingVersion(point, m_FactsData)) ? m_WorkingVersion : "");
            var sources = own != null ? null : CartelText.Sources(point, m_FactsData);
            SetText(r, "sources", own != null ? Text(own.SourcesKey)
                : sources.Count > 0 ? m_SourcesPrefix + string.Join(" · ", sources) : "");
            RefreshCartel();
        }

        string Text(string key) => string.IsNullOrEmpty(key) ? ""
            : Evaveo.MRKit.Core.Modules.TextSources.Current.Get(m_EpochTextTable, key, key);

        /// <summary>Ferme le cartel (croix) : retour à la vue d'ensemble de la maquette.</summary>
        public void CloseCartel()
        {
            m_Open = null;
            Select(null);
            ShowCartel(false);
        }

        // ------------------------------------------------------------------ point choisi et zoom

        void Select(PoiEntry entry)
        {
            if (m_Selected?.Poi != null) m_Selected.Poi.Selected = false;
            m_Selected = entry;
            if (entry?.Poi != null) entry.Poi.Selected = true;
            if (entry?.Anchor != null && m_FocusZoom > 1.001f) Focus(entry.Anchor, m_FocusZoom);
            else if (m_StepTarget != null) Focus(m_StepTarget, m_StepZoom);
            else Unfocus(false);
        }

        // Zoom demandé par le scénario (module Content) : gardé sous un point ouvert, repris à sa fermeture.
        Transform m_StepTarget;
        float m_StepZoom = 1f;

        void Evaveo.MRKit.Core.Modules.IBoardFocus.Focus(Transform target, double zoom)
        {
            if (target == null || m_Board == null) return;
            m_StepTarget = target;
            m_StepZoom = Mathf.Max(1f, (float)zoom);
            if (m_Selected?.Anchor == null) Focus(target, m_StepZoom);
        }

        void Evaveo.MRKit.Core.Modules.IBoardFocus.Focus(Transform target, double zoom, Renderer shape, IReadOnlyList<BoxCollider> extensions) =>
            ((Evaveo.MRKit.Core.Modules.IBoardFocus)this).Focus(target, zoom);

        void Evaveo.MRKit.Core.Modules.IBoardFocus.ResetFocus()
        {
            m_StepTarget = null;
            if (m_Selected?.Anchor == null) Unfocus(false);
        }

        // La plongée prend la maquette : la reposer tout de suite, zoom et découpe compris.
        void OnRestRequested(Transform content)
        {
            if (m_BoardFocus != null || m_Board == null || content != m_Board.transform) return;
            m_StepTarget = null;
            Unfocus(true);
        }

        /// <summary>
        /// Zoom sur un ancrage : le zoom de la table s'il y en a un (<see cref="Evaveo.MRKit.Core.Modules.IBoardFocus"/>),
        /// sinon la maquette grossit autour du point, qui glisse vers le centre (<see cref="m_FocusToCenter"/>).
        /// </summary>
        void Focus(Transform anchor, float zoom)
        {
            if (m_BoardFocus != null)
            {
                m_BoardFocus.Focus(anchor, zoom);
                return;
            }
            if (!m_HasRest) return;
            var bt = m_Board.transform;
            m_FocusPoint = bt.InverseTransformPoint(anchor.position);   // repère de la maquette : fixe
            // Grossir depuis le bas de la maquette, pas depuis le point : sinon, autour d'un point en hauteur (une colline), le
            // sol bas descend sous la table, y est coupé, et ses arbres flottent.
            m_FocusPoint.y = (m_WindowLocal.y - m_RestPos.y) / Mathf.Max(1e-6f, m_RestScale.y);
            m_Zoom = zoom;
            m_Focused = true;
            m_Animating = true;
        }

        void Unfocus(bool instant)
        {
            if (m_BoardFocus != null)
            {
                if (m_Focused || !instant) m_BoardFocus.ResetFocus();
                m_Focused = false;
                return;
            }
            if (!m_Focused && !m_Animating) return;
            m_Focused = false;
            m_Animating = true;
            if (instant && m_Board != null && m_HasRest)
            {
                m_Board.transform.localPosition = m_RestPos;
                m_Board.transform.localScale = m_RestScale;
                m_Animating = false;
            }
            if (instant) SetClip(false);
        }

        // Fenêtre de découpe = emprise de la maquette au repos (la racine ne bouge pas au zoom).
        void SetClip(bool on)
        {
            on &= m_FocusClip && m_HasRest && m_Board != null;
            if (on)
            {
                var root = m_Board.transform.parent;
                var window = Matrix4x4.TRS(root.TransformPoint(m_WindowLocal), MRPanelPlacement.Yaw(root.rotation), Vector3.one);
                var s = Matrix4x4.Scale(new Vector3(1f / Mathf.Max(1e-4f, m_WindowHalf.x + m_FocusClipMargin), 1f / m_FocusClipBottom,
                    1f / Mathf.Max(1e-4f, m_WindowHalf.y + m_FocusClipMargin)));
                Shader.SetGlobalMatrix(k_Clip, s * window.inverse);
            }
            if (on == m_Clipping) return;
            m_Clipping = on;
            Shader.SetGlobalFloat(k_ClipOn, on ? 1f : 0f);
            if (!on)
                foreach (var e in m_Pois)
                    if (e.Poi != null && e.Poi.gameObject.activeSelf) ShowPoi(e, true);
        }

        bool InWindow(Vector3 world)
        {
            var root = m_Board.transform.parent;
            var local = Quaternion.Inverse(MRPanelPlacement.Yaw(root.rotation)) * (world - root.TransformPoint(m_WindowLocal));
            return Mathf.Abs(local.x) <= m_WindowHalf.x + m_FocusClipMargin && Mathf.Abs(local.z) <= m_WindowHalf.y + m_FocusClipMargin;
        }

        // Un point hors de la fenêtre est caché (ses renderers seulement : le point garde son état et ses abonnements).
        static void ShowPoi(PoiEntry e, bool shown)
        {
            foreach (var r in e.Poi.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = !shown;
            foreach (var c in e.Poi.GetComponentsInChildren<Collider>(true)) c.enabled = shown;
        }

        void Update()
        {
            if (m_BoardFocus != null || m_Board == null || !m_HasRest) return;
            SetClip(m_Focused || m_Animating);
            if (m_Clipping)
                foreach (var e in m_Pois)
                    if (e.Poi != null && e.Poi.gameObject.activeSelf) ShowPoi(e, InWindow(e.Poi.transform.position));
            if (!m_Animating) return;
            var bt = m_Board.transform;
            Vector3 pos, scale;
            if (m_Focused)
            {
                scale = m_RestScale * m_Zoom;
                var rest = m_RestPos + bt.localRotation * Vector3.Scale(m_RestScale, m_FocusPoint);
                var goal = Vector3.Lerp(rest, new Vector3(m_Center.x, rest.y, m_Center.z), m_FocusToCenter);
                pos = goal - bt.localRotation * Vector3.Scale(scale, m_FocusPoint);
            }
            else
            {
                scale = m_RestScale;
                pos = m_RestPos;
            }
            var t = 1f - Mathf.Exp(-m_FocusSharpness * Time.deltaTime);
            bt.localScale = Vector3.Lerp(bt.localScale, scale, t);
            bt.localPosition = Vector3.Lerp(bt.localPosition, pos, t);
            if ((bt.localScale - scale).sqrMagnitude < 1e-12f && (bt.localPosition - pos).sqrMagnitude < 1e-10f)
            {
                bt.localScale = scale;
                bt.localPosition = pos;
                m_Animating = false;
            }
            foreach (var e in m_Pois)
                if (e.Poi != null && e.Poi.gameObject.activeSelf) Place(e);   // taille constante en monde pendant le zoom
        }

        void Turn(int delta)
        {
            if (m_Open == null) return;
            m_Page = Mathf.Clamp(m_Page + delta, 0, m_Pages.Count - 1);
            RefreshCartel();
        }

        void RefreshCartel()
        {
            var r = m_CartelRoot;
            if (r == null || m_Open == null) return;
            var i = m_Board != null ? m_Board.EpochIndex : -1;
            var category = i >= 0 ? m_Board.Epochs[i].Label + " · " + m_Board.Epochs[i].Period : "";
            SetText(r, "category", category.ToUpperInvariant());
            SetText(r, "body", m_Pages.Count > 0 ? m_Pages[m_Page] : "");
            var paged = m_Pages.Count > 1;
            Show(r.Q("footer"), paged);
            SetText(r, "page", paged ? $"{m_Page + 1} / {m_Pages.Count}" : "");
            r.Q<Button>("prev")?.SetEnabled(m_Page > 0);
            r.Q<Button>("next")?.SetEnabled(m_Page < m_Pages.Count - 1);
        }

        void ShowCartel(bool shown)
        {
            if (m_Cartel == null) return;
            var doc = m_Cartel.GetComponent<UIDocument>();
            var root = doc != null ? doc.rootVisualElement : null;
            Show(root?.Q("panel"), shown);
            Show(root?.Q("grab-row"), shown);
            // Fermé : plus rien du cartel dans le monde — fil, poignée, colliders (le document reste actif : le
            // désactiver reconstruirait son arbre).
            var grab = MRGrabbablePanel.RootOf(m_Cartel);
            if (!shown && grab.TryGetComponent(out MRPanelAnchor anchor)) anchor.SetTether(null, Color.clear, 0f);
            foreach (var r in grab.GetComponentsInChildren<Renderer>(true)) r.enabled = shown;
            foreach (var c in grab.GetComponentsInChildren<Collider>(true)) c.enabled = shown;
            MRPanelLayout.SetHidden(m_Cartel, !shown);
            if (shown && m_Open != null)
                AttachCartel(m_Open);   // au-dessus du point ouvert (chaque ouverture : le cartel suit le point choisi)
        }

        bool m_CartelPlaced;
    }
}
