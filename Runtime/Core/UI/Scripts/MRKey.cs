using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// A panel button with real depth (<c>PF_MRKey</c>), working as a push button: a socket and a cap that sinks; the
    /// click fires once, when the cap reaches the bottom of its travel, and the key re-arms only once it is back up.
    /// <list type="bullet">
    /// <item>Finger: the cap follows the fingertip (any <see cref="XRPokeInteractor"/>), read from its position every
    /// frame — no interaction state that could stay stuck; the finger leaves, the cap springs back.</item>
    /// <item>Ray: <see cref="Rays"/> follows every <see cref="NearFarInteractor"/> with the rig's own far-cast settings
    /// (the key that reacts is the one the visible line ends on) and gives each pinch to one key. A pinch commits a
    /// full press: the cap goes down, clicks at the bottom, and comes back up when the pinch is released (or at once if
    /// it already was).</item>
    /// </list>
    /// XRI's own hover/select on the key are not used (the panel's UI ray handling could swallow them); the
    /// <see cref="XRSimpleInteractable"/> stays so the ray treats the key as a target, not the flat UI behind it.
    /// Keys are round: a disc, or a pill (a box between two cylinders). Sizes are set by <see cref="Place"/>: the meshes
    /// of the prefab are only stretched and moved. The front face is -Z, like the panels.
    /// </summary>
    [RequireComponent(typeof(BoxCollider), typeof(XRSimpleInteractable), typeof(XRPokeFilter))]
    public sealed class MRKey : MonoBehaviour, Evaveo.MRKit.Core.Modules.IPointerTarget
    {
        [SerializeField, Tooltip("Socket, unit mesh stretched to the key's size.")]
        Transform m_Base;

        [SerializeField, Tooltip("Moves along +Z when pressed; its back face is at its origin.")]
        Transform m_Cap;

        [SerializeField, Tooltip("Cap mesh, unit mesh stretched to the key's size.")]
        Renderer m_CapMesh;

        [SerializeField]
        Renderer m_BaseMesh;

        [SerializeField, Tooltip("Two cylinders (axis Y, rotated to face -Z): the socket's round ends.")]
        Renderer[] m_BaseEnds = Array.Empty<Renderer>();

        [SerializeField, Tooltip("Two cylinders under the cap: the cap's round ends.")]
        Renderer[] m_CapEnds = Array.Empty<Renderer>();

        [SerializeField]
        TextMeshPro m_Label;

        [Header("Depth, in metres")]
        [SerializeField, Min(0.001f)]
        float m_CapDepth = 0.012f;

        [SerializeField, Min(0.0005f)]
        float m_BaseDepth = 0.003f;

        [SerializeField, Min(0f), Tooltip("Socket margin around the cap.")]
        float m_BaseMargin = 0.003f;

        [Header("Push")]
        [SerializeField, Range(0.5f, 1f), Tooltip("Share of the travel at which the click fires (bottom).")]
        float m_ClickAt = 0.95f;

        [SerializeField, Range(0f, 0.9f), Tooltip("The key re-arms once the cap is back above this share of the travel.")]
        float m_RearmAt = 0.35f;

        [SerializeField, Min(0f), Tooltip("Finger: how far around the cap (metres) the fingertip still pushes it.")]
        float m_FingerSlack = 0.006f;

        [SerializeField, Min(1f), Tooltip("Ray press and spring-back speed.")]
        float m_Sharpness = 25f;

        [Header("Colours")]
        [SerializeField, Range(0f, 1f), Tooltip("Hover: how much the cap colour moves towards white.")]
        float m_HoverLighten = 0.25f;

        [SerializeField, Range(0f, 1f), Tooltip("Pressed: how much the cap colour moves towards black.")]
        float m_PressDarken = 0.2f;

        [SerializeField, Range(0f, 1f), Tooltip("Socket: how much darker than the cap.")]
        float m_BaseDarken = 0.35f;

        [Header("Sons")]
        [SerializeField, Tooltip("Played when the finger or the ray comes onto the key.")]
        AudioClip m_HoverClip;
        [SerializeField, Tooltip("Played when it leaves; empty = the hover sound, lower.")]
        AudioClip m_UnhoverClip;
        [SerializeField, Tooltip("Played on the click (cap at the bottom).")]
        AudioClip m_ClickClip;
        [SerializeField, Range(0f, 1f)]
        float m_HoverVolume = 0.35f;
        [SerializeField, Range(0f, 1f)]
        float m_ClickVolume = 0.8f;

        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");
        const int k_KeyQueue = 3100;

        /// <summary>Raised once per press, when the cap reaches the bottom.</summary>
        public event Action Clicked;

        int PointerHoveredFrame = -10;
        int PointerClickedFrame = -10;

        /// <summary>Desktop pointer (mouse) over this key this frame; <paramref name="click"/> = button pressed.</summary>
        public void PointerOver(bool click)
        {
            PointerHoveredFrame = Time.frameCount;
            if (click)
                PointerClickedFrame = Time.frameCount;
        }

        /// <summary>Any key clicked, with true when the finger pushed it (false: the ray). For a tutorial listening to
        /// every panel at once (<see cref="MRTutorial"/>).</summary>
        public static event Action<MRKey, bool> AnyClicked;

        /// <summary>Non-null: only the keys under this root react (the others turn grey). Set by a modal panel such as
        /// <see cref="MRTutorial"/> while it runs, null again after.</summary>
        public static Transform Exclusive { get; set; }

        bool Live => Interactable && (Exclusive == null || transform.IsChildOf(Exclusive));

        public bool Interactable { get; set; } = true;

        /// <summary>
        /// Replay of a recorded take (videos made from a headset session): every key shows the state given by
        /// <see cref="SetReplayed"/> instead of reading the rig's fingers and rays, and never fires <see cref="Clicked"/>
        /// (what the click did is replayed by whoever recorded it). Set by the replay, false again after.
        /// </summary>
        public static bool Replaying { get; set; }

        /// <summary>Keys currently enabled, for a recorder that captures their hover and press.</summary>
        public static IReadOnlyList<MRKey> All => s_All;
        static readonly List<MRKey> s_All = new();

        /// <summary>Replay only (<see cref="Replaying"/>): the key shows this hover and this cap travel (0 = up, 1 = bottom).</summary>
        public void SetReplayed(bool hovered, float pressed)
        {
            m_ReplayHovered = hovered;
            m_ReplayPressed = Mathf.Clamp01(pressed);
        }

        bool m_ReplayHovered;
        float m_ReplayPressed;

        /// <summary>A finger or a ray is on the key (for panels that show the press on their own flat button).</summary>
        public bool Hovered => m_Hovered;

        /// <summary>How far past the key's edge (metres) the laser is still held on it during a pinch.</summary>
        internal const float k_HoldSlack = 0.04f;

        /// <summary>
        /// Where the laser ends while this key is being pinched: the very point <paramref name="ray"/> aims at on the front
        /// face, so nothing jumps when the pinch starts and the laser keeps following the hand. Closing the fingers drags
        /// the aim a little: just past the edge the end stays on the edge; further than <see cref="k_HoldSlack"/> the
        /// hand has really left, the laser is free again (null).
        /// </summary>
        public Vector3? HeldPoint(Ray ray)
        {
            if (m_Collider == null)
                return null;
            var centre = m_Collider.center - new Vector3(0f, 0f, m_Collider.size.z * 0.5f);
            var face = new Plane(transform.forward, transform.TransformPoint(centre));
            if (!face.Raycast(ray, out var distance))
                return null;
            var aimed = ray.GetPoint(distance);
            var local = transform.InverseTransformPoint(aimed);
            var half = m_Collider.size * 0.5f;
            var held = transform.TransformPoint(new Vector3(
                Mathf.Clamp(local.x, centre.x - half.x, centre.x + half.x),
                Mathf.Clamp(local.y, centre.y - half.y, centre.y + half.y), centre.z));
            return (held - aimed).sqrMagnitude <= k_HoldSlack * k_HoldSlack ? held : null;
        }

        /// <summary>Cap travel, 0 = up, 1 = bottom (for tests and debugging).</summary>
        public float Pressed => m_Pressed;

        BoxCollider m_Collider;
        Material m_CapMaterial, m_BaseMaterial, m_LabelMaterial;
        Color m_CapColour = Color.white;
        float m_UnitsPerMetre = 1f;
        Vector2 m_CapSize;
        float m_Pressed;
        bool m_Armed = true;
        bool m_RayCommitted;
        bool m_Hovered;
        bool m_FingerEngaged, m_FingerWasInFront;
        AudioSource m_Audio;

        void Awake()
        {
            m_Collider = GetComponent<BoxCollider>();
            // Own materials: the colour comes from the panel's theme, per key.
            m_CapMaterial = m_CapMesh.material;
            m_BaseMaterial = m_BaseMesh.material;
            foreach (var end in m_CapEnds)
                end.sharedMaterial = m_CapMaterial;
            foreach (var end in m_BaseEnds)
                end.sharedMaterial = m_BaseMaterial;
            // World-space UI Toolkit panels draw in the transparent queue, over anything drawn before them: the key
            // goes after the panels, and its label after the key (own material instance, the font asset stays shared).
            m_CapMaterial.renderQueue = k_KeyQueue;
            m_BaseMaterial.renderQueue = k_KeyQueue;
            m_LabelMaterial = m_Label.fontMaterial;
            m_LabelMaterial.renderQueue = k_KeyQueue + 1;
            if (!TryGetComponent(out m_Audio))
                m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 1f;   // Heard from the key: the panel is at arm's length.
            m_Audio.minDistance = 0.5f;
            m_Audio.maxDistance = 5f;
            m_Audio.rolloffMode = AudioRolloffMode.Linear;
        }

        void Play(AudioClip clip, float volume, float pitch)
        {
            if (clip == null || m_Audio == null || !m_Audio.isActiveAndEnabled)
                return;
            m_Audio.pitch = pitch;
            m_Audio.PlayOneShot(clip, volume);
        }

        void OnEnable()
        {
            m_Pressed = 0f;
            m_Hovered = false;
            m_Armed = true;
            m_RayCommitted = false;
            m_FingerEngaged = false;
            m_ReplayHovered = false;
            m_ReplayPressed = 0f;
            ApplyPress();
            s_All.Add(this);
        }

        void OnDisable() => s_All.Remove(this);

        void OnDestroy()
        {
            Destroy(m_CapMaterial);
            Destroy(m_BaseMaterial);
            Destroy(m_LabelMaterial);
        }

        /// <summary>
        /// Puts the key on its parent's plane: <paramref name="centre"/> and <paramref name="size"/> in the parent's
        /// local units (a UI Toolkit panel's local plane), depth in metres whatever the parent's scale.
        /// </summary>
        public void Place(Vector2 centre, Vector2 size)
        {
            var scale = transform.parent != null ? Mathf.Abs(transform.parent.lossyScale.z) : 1f;
            m_UnitsPerMetre = scale > 1e-6f ? 1f / scale : 1f;
            var capDepth = m_CapDepth * m_UnitsPerMetre;
            var baseDepth = m_BaseDepth * m_UnitsPerMetre;
            var margin = m_BaseMargin * m_UnitsPerMetre;

            transform.localPosition = new Vector3(centre.x, centre.y, 0f);
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;

            // The socket fills the button's rect, the cap sits inside it: neighbouring keys keep a gap.
            m_CapSize = new Vector2(Mathf.Max(size.x - 2f * margin, size.x * 0.5f), Mathf.Max(size.y - 2f * margin, size.y * 0.5f));
            Round(m_Base, m_BaseEnds, size, baseDepth);
            Round(m_CapMesh.transform, m_CapEnds, m_CapSize, capDepth);
            m_Label.rectTransform.localPosition = new Vector3(0f, 0f, -capDepth - 0.01f * baseDepth);
            m_Label.rectTransform.sizeDelta = m_CapSize;

            // The collider is the whole key at rest (socket + cap): what the ray aims at.
            if (m_Collider == null)
                m_Collider = GetComponent<BoxCollider>();
            m_Collider.center = new Vector3(0f, 0f, -(baseDepth + capDepth) * 0.5f);
            m_Collider.size = new Vector3(size.x, size.y, baseDepth + capDepth);
            ApplyPress();
        }

        public void SetLabel(string text, Color colour, float fontSizePixels) => SetLabel(text, colour, fontSizePixels, false);

        /// <summary>Label as on the panel button: text, colour, size and weight (same face as the panels).</summary>
        public void SetLabel(string text, Color colour, float fontSizePixels, bool bold)
        {
            m_Label.fontStyle = bold ? TMPro.FontStyles.Bold : TMPro.FontStyles.Normal;
            // TextMeshPro neither joins Arabic letters nor lays them right to left: shaped here (Greek, Maltese and
            // Arabic glyphs come from the Kit font's fallbacks, menu MRKit/Langues/Polices TextMeshPro).
            text = Evaveo.MRKit.Core.Modules.TextSources.Current.ForTmp(text);
            if (m_Label.text != text)
                m_Label.text = text;
            m_Label.color = colour;
            // A UI Toolkit panel's local plane is 1 unit = 100 px; TextMeshPro's font size 10 is about 1 unit.
            m_Label.fontSize = fontSizePixels * 0.1f;
        }

        public void SetColour(Color cap) => m_CapColour = cap;

        void Update()
        {
            if (Replaying)
            {
                UpdateReplayed();
                return;
            }
            Interactors.Refresh();
            var inFront = false;
            var live = Live;
            var finger = live ? FingerDepth(out inFront) : -1f;
            // A finger counts only if it came in through the front face: it was in front of the key the frame before
            // (a fast tap can cross most of the travel in one frame), not pulled back out from behind the panel.
            if (finger < 0f)
                m_FingerEngaged = false;
            else if (!m_FingerEngaged && (m_FingerWasInFront || finger < 0.5f))
                m_FingerEngaged = true;
            m_FingerWasInFront = inFront;
            if (!m_FingerEngaged)
                finger = -1f;
            var rayPinchStarted = false;
            var rayHolding = false;
            var rayOn = live && RayState(out rayPinchStarted, out rayHolding);
            // Desktop (WebGL) mouse: hovering counts as a ray on the key, a click as a pinch.
            if (live && PointerHoveredFrame >= Time.frameCount - 1)
            {
                rayOn = true;
                if (PointerClickedFrame >= Time.frameCount - 1)
                    rayPinchStarted = true;
            }
            if (rayPinchStarted && m_Armed)
                m_RayCommitted = true;
            var hovered = finger >= 0f || rayOn;
            if (hovered != m_Hovered)
            {
                if (hovered)
                    Play(m_HoverClip, m_HoverVolume, 1f);
                else
                    Play(m_UnhoverClip != null ? m_UnhoverClip : m_HoverClip, m_HoverVolume * 0.7f, m_UnhoverClip != null ? 1f : 0.8f);
            }
            m_Hovered = hovered;

            var blend = 1f - Mathf.Exp(-m_Sharpness * Time.unscaledDeltaTime);
            if (finger >= 0f)
            {
                // The cap is under the fingertip: it follows it down at once, springs back smoothly.
                m_Pressed = finger >= m_Pressed ? finger : Mathf.Lerp(m_Pressed, finger, blend);
            }
            else if (m_RayCommitted || (rayHolding && !m_Armed))
            {
                // Ray: a committed press goes all the way down; held down after the click while the pinch lasts.
                m_Pressed = Mathf.Lerp(m_Pressed, 1f, blend);
                if (m_Pressed > 0.995f) m_Pressed = 1f;
            }
            else
            {
                m_Pressed = Mathf.Lerp(m_Pressed, 0f, blend);
                if (m_Pressed < 0.002f) m_Pressed = 0f;
            }

            if (m_Armed && m_Pressed >= m_ClickAt)
            {
                m_Armed = false;
                m_RayCommitted = false;
                if (live)
                {
                    Play(m_ClickClip, m_ClickVolume, 1f);
                    Clicked?.Invoke();
                    AnyClicked?.Invoke(this, finger >= 0f);
                }
            }
            else if (!m_Armed && m_Pressed <= m_RearmAt)
            {
                m_Armed = true;
            }
            ApplyPress();
            ApplyColour(live);
        }

        /// <summary>Replay: hover and travel as recorded, sounds on the same transitions, no click event.</summary>
        void UpdateReplayed()
        {
            if (m_ReplayHovered != m_Hovered)
            {
                if (m_ReplayHovered)
                    Play(m_HoverClip, m_HoverVolume, 1f);
                else
                    Play(m_UnhoverClip != null ? m_UnhoverClip : m_HoverClip, m_HoverVolume * 0.7f, m_UnhoverClip != null ? 1f : 0.8f);
            }
            m_Hovered = m_ReplayHovered;
            m_Pressed = m_ReplayPressed;
            if (m_Armed && m_Pressed >= m_ClickAt)
            {
                m_Armed = false;
                Play(m_ClickClip, m_ClickVolume, 1f);
            }
            else if (!m_Armed && m_Pressed <= m_RearmAt)
            {
                m_Armed = true;
            }
            ApplyPress();
            ApplyColour(Live);
        }

        void ApplyColour(bool live)
        {
            var colour = m_CapColour;
            if (!live)
                colour = Color.Lerp(colour, Color.gray, 0.35f);
            else if (m_Hovered)
                colour = Color.Lerp(colour, Color.white, m_HoverLighten);
            colour = Color.Lerp(colour, Color.black, m_PressDarken * m_Pressed);
            m_CapMaterial.SetColor(k_BaseColor, colour);
            m_BaseMaterial.SetColor(k_BaseColor, Color.Lerp(m_CapColour, Color.black, m_BaseDarken));
        }

        /// <summary>
        /// Deepest push of any fingertip on the cap, 0 = touching the front face, 1 = bottom; -1 if no fingertip is on
        /// the cap (outside its outline, in front of it, or behind the panel).
        /// </summary>
        float FingerDepth(out bool inFront)
        {
            inFront = false;
            var deepest = -1f;
            var capDepth = m_CapDepth * m_UnitsPerMetre;
            var baseDepth = m_BaseDepth * m_UnitsPerMetre;
            var slack = m_FingerSlack * m_UnitsPerMetre;
            var front = -(baseDepth + capDepth);
            foreach (var poke in Interactors.Pokes)
            {
                if (poke == null || !poke.isActiveAndEnabled)
                    continue;
                var tip = transform.InverseTransformPoint(poke.GetAttachTransform(null).position);
                if (Mathf.Abs(tip.x) > m_CapSize.x * 0.5f + slack || Mathf.Abs(tip.y) > m_CapSize.y * 0.5f + slack)
                    continue;
                // In front of the face (not touching yet: up to 5 cm away), or past the socket (through the panel).
                if (tip.z < front)
                {
                    inFront |= tip.z > front - 0.05f * m_UnitsPerMetre;
                    continue;
                }
                if (tip.z > capDepth * 0.5f)
                    continue;
                deepest = Mathf.Max(deepest, Mathf.Clamp01((tip.z - front) / capDepth));
            }
            return deepest;
        }

        /// <summary>
        /// True if a ray's nearest hit is this key. <paramref name="pinchStarted"/>: a pinch began this frame on it;
        /// <paramref name="holding"/>: a pinch that began on it is still held.
        /// </summary>
        bool RayState(out bool pinchStarted, out bool holding)
        {
            pinchStarted = false;
            holding = false;
            var on = false;
            foreach (var ray in Rays.States)
            {
                on |= ray.Current == this;
                if (ray.Owner != this)
                    continue;
                holding = true;
                pinchStarted |= ray.OwnedFrame == Time.frameCount;
            }
            return on || holding;
        }

        /// <summary>A round slab of <paramref name="size"/>, its back face on its parent's origin: middle box + two ends.</summary>
        static void Round(Transform middle, Renderer[] ends, Vector2 size, float depth)
        {
            var diameter = Mathf.Min(size.x, size.y);
            var straight = size.x - diameter;
            middle.localPosition = new Vector3(0f, 0f, -depth * 0.5f);
            middle.localScale = new Vector3(straight, size.y, depth);
            middle.gameObject.SetActive(straight > 1e-4f);
            for (var i = 0; i < ends.Length; i++)
            {
                var side = i == 0 ? -1f : 1f;
                var end = ends[i].transform;
                end.localPosition = new Vector3(side * straight * 0.5f, 0f, -depth * 0.5f);
                end.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                // Sized from the mesh's own bounds, whatever cylinder the prefab holds.
                var extents = ends[i].GetComponent<MeshFilter>().sharedMesh.bounds.extents;
                end.localScale = new Vector3(diameter * 0.5f / extents.x, depth * 0.5f / extents.y, diameter * 0.5f / extents.z);
            }
        }

        void ApplyPress()
        {
            var baseDepth = m_BaseDepth * m_UnitsPerMetre;
            var capDepth = m_CapDepth * m_UnitsPerMetre;
            m_Cap.localPosition = new Vector3(0f, 0f, -baseDepth + m_Pressed * capDepth);
        }

        /// <summary>Rig interactors, looked up once a second (rigs and hands appear late), shared by all keys.</summary>
        static class Interactors
        {
            public static readonly List<XRPokeInteractor> Pokes = new();
            public static readonly List<NearFarInteractor> Rays = new();
            static float s_Next = -1f;
            static int s_Frame = -1;

            public static void Refresh()
            {
                if (s_Frame == Time.frameCount)
                    return;
                s_Frame = Time.frameCount;
                // A scene-wide search: every 5 s (or when an interactor went away), not every second — on a board
                // of ~14 000 objects it was a regular hitch.
                if (Time.unscaledTime >= s_Next || Rays.Contains(null) || Pokes.Contains(null))
                {
                    s_Next = Time.unscaledTime + 5f;
                    Pokes.Clear();
                    Pokes.AddRange(FindObjectsByType<XRPokeInteractor>(FindObjectsSortMode.None));
                    Rays.Clear();
                    Rays.AddRange(FindObjectsByType<NearFarInteractor>(FindObjectsSortMode.None));
                    LogHandsOnce();
                }
                MRKey.Rays.Update(Rays);
            }

            static bool s_HandsLogged;

            /// <summary>
            /// Once tracked hands show up: the state of the hand meshes that write the hand's depth (tag [GMHAND]) —
            /// which are drawn, in which queues, and whether anything still displaces them off the real hand.
            /// </summary>
            static void LogHandsOnce()
            {
                if (s_HandsLogged)
                    return;
                var log = new System.Text.StringBuilder("[GMHAND]");
                var any = false;
                foreach (var hand in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))
                {
                    if (!hand.name.EndsWith("Hand"))
                        continue;
                    any = true;
                    log.Append($" {hand.transform.parent.name}: on={hand.enabled && hand.gameObject.activeInHierarchy} queues=");
                    foreach (var material in hand.sharedMaterials)
                        log.Append(material != null ? $"{material.shader.name}@{material.renderQueue} " : "null ");
                    var displacer = hand.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Inputs.XRHandSkeletonPokeDisplacer>();
                    log.Append($"displacer={(displacer != null && displacer.enabled ? "ON" : "off")};");
                }
                if (!any)
                    return;   // Hands not tracked yet: retried with the next lookup.
                s_HandsLogged = true;
                Debug.Log(log.ToString());
            }
        }

        /// <summary>
        /// What each hand / controller ray points at, once per frame for all keys. The ray is the one XRI draws and
        /// casts: same stabilised origin and direction, same mask, length and trigger rule as the rig's far caster, so
        /// the key that reacts is the one the visible line ends on. A pinch is given to one key only: the key the ray
        /// was on <see cref="k_PinchLookBack"/> earlier (closing the fingers moves the hand's aim a little), else the
        /// key it is on now; it stays that key's until the pinch is released.
        /// </summary>
        internal static class Rays
        {
            /// <summary>How far back (seconds) the pinch looks for the key that was aimed at.</summary>
            internal const float k_PinchLookBack = 0.08f;
            const float k_History = 0.3f;

            internal sealed class State
            {
                public NearFarInteractor Ray;
                public MRKey Current;
                public MRKey Owner;
                public int OwnedFrame = -1;
                public bool Selecting;
                public readonly List<(float Time, MRKey Key)> History = new();
            }

            internal static readonly List<State> States = new();

            internal static void Update(List<NearFarInteractor> rays)
            {
                States.RemoveAll(s => s.Ray == null || !rays.Contains(s.Ray));
                foreach (var ray in rays)
                {
                    if (ray == null)
                        continue;
                    var state = States.Find(s => s.Ray == ray);
                    if (state == null)
                        States.Add(state = new State { Ray = ray });
                    Track(state, Time.unscaledTime);
                }
            }

            static void Track(State state, float now)
            {
                var ray = state.Ray;
                if (state.Selecting && state.Owner == null)
                    Evaveo.MRKit.Rig.RayLineToHit.Pin(ray, null);   // The clicked key is gone (panel closed): unpin.
                state.Current = ray.isActiveAndEnabled && ray.enableFarCasting ? KeyUnder(ray) : null;
                state.History.Add((now, state.Current));
                state.History.RemoveAll(h => now - h.Time > k_History);

                var selecting = ray.isActiveAndEnabled && ray.selectInput != null && ray.selectInput.ReadIsPerformed();
                if (selecting && !state.Selecting)
                {
                    state.Owner = AimedBefore(state, now - k_PinchLookBack) ?? state.Current;
                    state.OwnedFrame = Time.frameCount;
                    LogPinch(state);
                    // The laser is kept from slipping off the key while the pinch lasts (pinching drags the aim), but it
                    // ends where the hand aims, never on the key's centre: it used to jump there on every click (Seb, 2026-12-23).
                    var owner = state.Owner;
                    if (owner != null)
                        Evaveo.MRKit.Rig.RayLineToHit.Pin(ray, () => owner != null && Aim(ray) is { } aim ? owner.HeldPoint(aim) : null);
                }
                else if (!selecting && state.Selecting)
                {
                    state.Owner = null;
                    Evaveo.MRKit.Rig.RayLineToHit.Pin(ray, null);
                }
                else if (!selecting)
                {
                    state.Owner = null;
                }
                state.Selecting = selecting;
            }

            static Ray? Aim(NearFarInteractor ray) =>
                ray != null && ray.farInteractionCaster is UnityEngine.XR.Interaction.Toolkit.Interactors.Casters.CurveInteractionCaster caster
                && caster.effectiveCastOrigin != null
                    ? new Ray(caster.effectiveCastOrigin.position, caster.effectiveCastOrigin.forward)
                    : null;

            /// <summary>The key the ray was on at <paramref name="time"/> (the latest sample not after it).</summary>
            static MRKey AimedBefore(State state, float time)
            {
                MRKey key = null;
                foreach (var (t, k) in state.History)
                {
                    if (t > time)
                        break;
                    key = k;
                }
                return key != null && key.isActiveAndEnabled && key.Interactable ? key : null;
            }

            /// <summary>
            /// One log line per pinch (tag [GMRAY], read with logcat on the headset): what the ray hits, the key that
            /// gets the press, and how far the tip of the visible line is from the real hit (the line must end on it).
            /// </summary>
            static void LogPinch(State state)
            {
                var ray = state.Ray;
                if (ray.farInteractionCaster is not UnityEngine.XR.Interaction.Toolkit.Interactors.Casters.CurveInteractionCaster caster
                    || caster.effectiveCastOrigin == null)
                    return;
                var origin = caster.effectiveCastOrigin;
                var hits = Physics.Raycast(origin.position, origin.forward, out var hit, caster.castDistance, caster.raycastMask,
                    caster.raycastTriggerInteraction);
                var line = ray.GetComponentInChildren<LineRenderer>();
                var gap = hits && line != null && line.enabled && line.positionCount > 0
                    ? $"{(line.GetPosition(line.positionCount - 1) - hit.point).magnitude * 1000f:F0} mm"
                    : "n/a";
                Debug.Log($"[GMRAY] pinch {ray.transform.parent?.name}: hit={(hits ? hit.collider.name : "none")} " +
                          $"key={(state.Owner != null ? state.Owner.name : "none")} line-to-hit={gap} " +
                          $"cast={caster.hitDetectionType} stab={caster.angleStabilization}/{caster.positionStabilization}");
            }

            static MRKey KeyUnder(NearFarInteractor ray)
            {
                if (ray.farInteractionCaster is not UnityEngine.XR.Interaction.Toolkit.Interactors.Casters.CurveInteractionCaster caster)
                    return null;
                var origin = caster.effectiveCastOrigin;
                if (origin == null)
                    return null;
                if (!Physics.Raycast(origin.position, origin.forward, out var hit, caster.castDistance, caster.raycastMask,
                        caster.raycastTriggerInteraction))
                    return null;
                return hit.collider.TryGetComponent<MRKey>(out var key) && key.isActiveAndEnabled && key.Interactable ? key : null;
            }
        }
    }
}
