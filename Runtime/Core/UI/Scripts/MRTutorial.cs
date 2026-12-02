using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Controls tutorial (Kit panel <c>Resources/PF_MRTutorial</c>, an <see cref="MRPanel"/> that can be grabbed): three
    /// steps done on this panel alone (<see cref="MRTutorialModel"/>) -- aim at the panel with the ray, pinch its button
    /// from afar, touch its button with the finger -- or passed with its Skip button.
    /// <para>
    /// <b>Modal</b> (Seb, 2026-11-10: "tout doit se faire sur le panel, ça évite de perdre les gens"): while it runs,
    /// nothing else reacts. The rig's interactors only see the interaction layer <see cref="m_LockLayer"/>, which only
    /// this panel's interactables carry (points, other panels, grab handles are out of reach), their UI ray is off,
    /// and the 3D keys of other panels are greyed (<see cref="MRKey.Exclusive"/>). Everything is put back when the
    /// steps are done or the tutorial is stopped.
    /// </para>
    /// Local to the headset: an XP that wants everybody to follow it shares the start itself (Experis: its presenter's
    /// Tuto button).
    /// </summary>
    public sealed class MRTutorial : MonoBehaviour
    {
        [Serializable]
        public struct Page
        {
            public string Title;
            [TextArea(2, 5)]
            public string Body;
            [Tooltip("The panel's button to use for this step (empty: none, only Skip).")]
            public string Button;
            [Tooltip("Shown when the button is used the other way (finger instead of ray, or the reverse).")]
            [TextArea(1, 3)]
            public string WrongWay;
        }

        [Header("Textes")]
        [SerializeField]
        Page m_Aim = new()
        {
            Title = "1 · Viser",
            Body = "Tendez la main vers ce panneau : un rayon part de votre main. Posez-le sur le panneau.",
        };

        [SerializeField]
        Page m_Pinch = new()
        {
            Title = "2 · Pincer",
            Body = "De loin, visez le bouton ci-dessous avec le rayon, puis rapprochez le pouce et l'index (manette : la gâchette).",
            Button = "Pincez-moi",
            WrongWay = "Presque ! Celui-ci se fait de loin, avec le rayon.",
        };

        [SerializeField]
        Page m_Touch = new()
        {
            Title = "3 · Toucher",
            Body = "Approchez-vous et appuyez du bout de l'index sur le bouton ci-dessous, comme sur un vrai bouton.",
            Button = "Touchez-moi",
            WrongWay = "Presque ! Celui-ci se touche du doigt, de près.",
        };

        [SerializeField]
        Page m_Done = new()
        {
            Title = "C'est parti !",
            Body = "Vous savez viser, pincer et toucher.",
            Button = "Fermer",
        };

        [SerializeField]
        string m_SkipLabel = "Passer";

        [Header("Gestes")]
        [Tooltip("Aim step: how long the ray must rest on this panel (seconds).")]
        [SerializeField, Range(0f, 2f)]
        float m_AimHold = 0.5f;

        [Tooltip("After a step changes, the panel's buttons are ignored this long (seconds): the press that ends a step " +
                 "must not also press the next step's button.")]
        [SerializeField, Range(0f, 2f)]
        float m_ButtonGuard = 0.8f;

        [Tooltip("The last page stays this long before the panel goes (seconds).")]
        [SerializeField, Range(0f, 15f)]
        float m_DoneLinger = 3f;

        [Tooltip("XRI interaction layer (0-31) reserved for the tutorial: while it runs, the rig's interactors see only " +
                 "this layer, which only the tutorial's own interactables carry. Must be used by nothing else " +
                 "(30 = \"Tutorial\" in XRI's InteractionLayerSettings; 31 is Teleport).")]
        [SerializeField, Range(1, 31)]
        int m_LockLayer = 30;

        [Header("Placement")]
        [Tooltip("Distance of the panel from the head when it opens, in metres.")]
        [SerializeField, Range(0.3f, 2f)]
        float m_Distance = 0.55f;

        [Tooltip("Height of the panel's centre relative to the eyes, in metres (negative = below).")]
        [SerializeField, Range(-0.6f, 0.4f)]
        float m_EyeOffset = -0.12f;

        [Tooltip("Sideways offset, in metres (negative = left).")]
        [SerializeField, Range(-1f, 1f)]
        float m_SideOffset = 0.15f;

        readonly MRTutorialModel m_Model = new();
        readonly List<NearFarInteractor> m_Rays = new();
        readonly Dictionary<XRBaseInteractor, InteractionLayerMask> m_SavedInteractors = new();
        readonly Dictionary<NearFarInteractor, bool> m_SavedUi = new();
        readonly Dictionary<XRBaseInteractable, InteractionLayerMask> m_SavedOwn = new();
        MRPanel m_Panel;
        bool m_Ready;
        bool m_Stopping;
        bool m_Locked;
        int m_TargetIndex = -1;   // The step's own button on the panel, -1: none.
        int m_SkipIndex = -1;
        float m_Aimed;
        float m_StepAt;
        float m_HideAt = -1f;
        float m_NextScan = -1f;

        public MRTutorialModel Model => m_Model;

        public bool Running => m_Model.Running;

        /// <summary>The user went through the three steps (skipped ones included). Not raised by <see cref="Stop"/>.</summary>
        public event Action Finished;

        /// <summary>The Kit's tutorial panel, instantiated (hidden until <see cref="Play"/>).</summary>
        public static MRTutorial Create(Transform parent = null)
        {
            var prefab = Resources.Load<MRTutorial>("PF_MRTutorial");
            if (prefab == null)
            {
                Debug.LogError("MRTutorial: Resources/PF_MRTutorial missing from the Kit");
                return null;
            }
            var tutorial = Instantiate(prefab, parent);
            tutorial.name = "Tutorial";
            tutorial.gameObject.SetActive(false);
            return tutorial;
        }

        /// <summary>From the first step, the panel in front of the user; everything else stops reacting.</summary>
        public void Play()
        {
            Init();
            m_HideAt = -1f;
            Place();
            gameObject.SetActive(true);
            m_Model.Start();
            Lock();
        }

        /// <summary>Closes the tutorial wherever it is, without <see cref="Finished"/>; everything reacts again.</summary>
        public void Stop()
        {
            Init();
            m_Stopping = true;
            m_Model.Stop();
            m_Stopping = false;
            Hide();
        }

        void Awake() => Init();

        void Init()
        {
            if (m_Ready)
                return;
            m_Ready = true;
            m_Panel = GetComponentInChildren<MRPanel>(true);
            if (m_Panel == null)
                Debug.LogError("MRTutorial: no MRPanel under the tutorial", this);
            else
                m_Panel.Clicked += OnClicked;
            m_Model.Changed += OnChanged;
        }

        void OnEnable() => MRKey.AnyClicked += OnKeyClicked;

        void OnDisable()
        {
            MRKey.AnyClicked -= OnKeyClicked;
            Unlock();   // Never leave the scene locked behind a hidden or destroyed tutorial.
        }

        void OnDestroy()
        {
            Unlock();
            if (m_Panel != null)
                m_Panel.Clicked -= OnClicked;
            m_Model.Changed -= OnChanged;
        }

        void Hide()
        {
            m_HideAt = -1f;
            Unlock();
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        void Place()
        {
            var camera = MRButtonPanel.ResolveCamera();
            if (camera == null)
                return;
            var head = camera.transform;
            MRPanelPlacement.Pose(head.position, head.forward, m_Distance, m_SideOffset, m_EyeOffset, out var position, out var rotation);
            transform.SetPositionAndRotation(position, rotation);
        }

        // ------------------------------------------------------------------------------- lock

        InteractionLayerMask LockMask => 1 << m_LockLayer;

        void Lock()
        {
            m_Locked = true;
            MRKey.Exclusive = transform;
            m_NextScan = -1f;
            Scan();
        }

        /// <summary>Puts every interactor (new ones too: hands come and go) and the panel's own interactables (its keys are
        /// rebuilt with each page) on the tutorial's layer.</summary>
        void Scan()
        {
            var lockMask = LockMask;
            foreach (var interactor in FindObjectsByType<XRBaseInteractor>(FindObjectsSortMode.None))
            {
                if (interactor.transform.IsChildOf(transform) || m_SavedInteractors.ContainsKey(interactor))
                    continue;
                m_SavedInteractors[interactor] = interactor.interactionLayers;
                interactor.interactionLayers = lockMask;
                if (interactor is NearFarInteractor ray)
                {
                    m_SavedUi[ray] = ray.enableUIInteraction;
                    ray.enableUIInteraction = false;   // Other UI Toolkit panels: no ray clicks either.
                }
            }
            foreach (var own in GetComponentsInChildren<XRBaseInteractable>(true))
            {
                if (!m_SavedOwn.ContainsKey(own))
                    m_SavedOwn[own] = own.interactionLayers;
                own.interactionLayers = m_SavedOwn[own] | lockMask;
            }
            m_Rays.Clear();
            foreach (var interactor in m_SavedInteractors.Keys)
            {
                if (interactor is NearFarInteractor ray && ray != null)
                    m_Rays.Add(ray);
            }
        }

        void Unlock()
        {
            if (!m_Locked)
                return;
            m_Locked = false;
            if (MRKey.Exclusive == transform)
                MRKey.Exclusive = null;
            foreach (var kv in m_SavedInteractors)
            {
                if (kv.Key != null)
                    kv.Key.interactionLayers = kv.Value;
            }
            foreach (var kv in m_SavedUi)
            {
                if (kv.Key != null)
                    kv.Key.enableUIInteraction = kv.Value;
            }
            foreach (var kv in m_SavedOwn)
            {
                if (kv.Key != null)
                    kv.Key.interactionLayers = kv.Value;
            }
            m_SavedInteractors.Clear();
            m_SavedUi.Clear();
            m_SavedOwn.Clear();
            m_Rays.Clear();
        }

        // ------------------------------------------------------------------------------ steps

        void OnChanged(MRTutorialStep step)
        {
            m_StepAt = Time.unscaledTime;
            m_Aimed = 0f;
            if (step == MRTutorialStep.Done)
            {
                Unlock();   // The scene is back as soon as the steps are done, the last page only says so.
                if (m_Stopping)
                    return;
                ShowPage(m_Done, skip: false);
                m_HideAt = Time.unscaledTime + m_DoneLinger;
                Finished?.Invoke();
                return;
            }
            ShowPage(step switch { MRTutorialStep.Aim => m_Aim, MRTutorialStep.Pinch => m_Pinch, _ => m_Touch }, skip: true);
            m_NextScan = -1f;   // The page's keys are new: put them on the tutorial's layer.
        }

        void ShowPage(Page page, bool skip, string body = null)
        {
            if (m_Panel == null)
                return;
            var entries = new List<MRPanel.Entry>();
            m_TargetIndex = -1;
            m_SkipIndex = -1;
            if (!string.IsNullOrEmpty(page.Button))
            {
                m_TargetIndex = entries.Count;
                entries.Add(new MRPanel.Entry { Label = page.Button, Primary = true });
            }
            if (skip)
            {
                m_SkipIndex = entries.Count;
                entries.Add(new MRPanel.Entry { Label = m_SkipLabel });
            }
            m_Panel.Show(page.Title, body ?? page.Body, entries);
        }

        // A key press reaches us twice: MRKey.AnyClicked (how: finger or ray) and the panel's Clicked (which button,
        // through a UI Toolkit submit that may come a little later). Whichever comes second judges the press.
        const float k_PairWindow = 0.5f;
        float m_KeyAt = -10f, m_TargetAt = -10f;
        bool m_KeyByFinger;

        void OnClicked(int index)
        {
            if (!m_Model.Running)
            {
                Hide();   // The last page's Close.
                return;
            }
            var now = Time.unscaledTime;
            if (now - m_StepAt < m_ButtonGuard)
                return;
            if (index == m_SkipIndex)
            {
                m_Model.Skip();
                return;
            }
            if (index != m_TargetIndex)
                return;
            if (now - m_KeyAt < k_PairWindow)
            {
                m_KeyAt = -10f;
                Judge(m_KeyByFinger);
            }
            else
                m_TargetAt = now;
        }

        void OnKeyClicked(MRKey key, bool byFinger)
        {
            if (!m_Model.Running || key == null || !key.transform.IsChildOf(transform))
                return;
            var now = Time.unscaledTime;
            if (now - m_TargetAt < k_PairWindow)
            {
                m_TargetAt = -10f;
                Judge(byFinger);
                return;
            }
            m_KeyAt = now;
            m_KeyByFinger = byFinger;
        }

        /// <summary>The step's own button was pressed: right way, the step ends; wrong way, the page says how.</summary>
        void Judge(bool byFinger)
        {
            if (!m_Model.Running || m_TargetIndex < 0)
                return;
            var step = m_Model.Step;
            var right = step == MRTutorialStep.Pinch ? !byFinger : step == MRTutorialStep.Touch && byFinger;
            if (right)
                m_Model.Report(step);
            else
            {
                var page = step == MRTutorialStep.Pinch ? m_Pinch : m_Touch;
                ShowPage(page, skip: true, body: page.WrongWay + "\n" + page.Body);
                m_NextScan = -1f;
            }
        }

        void Update()
        {
            var now = Time.unscaledTime;
            if (m_HideAt >= 0f && now >= m_HideAt)
            {
                Hide();
                return;
            }
            if (!m_Model.Running)
                return;
            if (m_Locked && (now >= m_NextScan || m_Rays.Contains(null)))
            {
                m_NextScan = now + 0.5f;
                Scan();
            }
            if (m_Model.Step != MRTutorialStep.Aim)
                return;
            // Aim: a ray rests on this panel (its own interactables are the only ones left on the tutorial's layer).
            var aiming = false;
            foreach (var ray in m_Rays)
            {
                if (ray == null || !ray.isActiveAndEnabled)
                    continue;
                foreach (var hovered in ray.interactablesHovered)
                {
                    if (hovered is Component c && c != null && c.transform.IsChildOf(transform))
                        aiming = true;
                }
            }
            m_Aimed = aiming ? m_Aimed + Time.unscaledDeltaTime : 0f;
            if (m_Aimed >= m_AimHold)
                m_Model.Report(MRTutorialStep.Aim);
        }
    }
}
