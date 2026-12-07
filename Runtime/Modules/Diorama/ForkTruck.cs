using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// engin de manutention animé (chariot à mât rétractable, transpalette), en plus de son trajet
    /// (<see cref="PathMover"/>, même objet) : aux arrêts listés dans <see cref="stops"/>, le mât avance, les fourches
    /// montent ou descendent et la charge (une palette de la scène) est prise ou posée. Un conducteur à pied
    /// (<see cref="walker"/>, transpalette) marche au rythme de l'engin et se retourne avant chaque changement de sens.
    ///
    /// Tout dépend du temps de la boucle du trajet (Time.time + timeOffset, comme PathMover) : manœuvres, position de la
    /// charge et marche du conducteur sont précalculées au premier appel, rien ne dérive d'un tour à l'autre.
    /// Une manœuvre se joue au début de l'attente de son point d'arrêt (waypoint.wait) ; une attente trop courte l'accélère
    /// (le constructeur règle les attentes sur <see cref="ManeuverDurations"/>).
    /// La charge est portée entre une prise et la dépose suivante ; au repos elle est là où les fourches l'ont laissée
    /// (pose déduite du trajet, en boucle : avant la première prise, celle de la dernière dépose).
    /// Au rack, lever ou descendre fourches dans la face du rack les fait traverser les lisses : on lève en retrait (arrêt
    /// Lift), on avance au pas fourches levées, on pose ou prend en gardant la hauteur (hold), on recule, puis on descend.
    /// Pièces au pivot de l'engin (repos = position locale nulle) : <see cref="mast"/> avance le long de +Z local,
    /// <see cref="carriage"/> (enfant du mât s'il y en a un) monte le long de +Y local.
    /// Conducteur à pied : cadence de marche = sa vitesse au sol (les pieds ne glissent pas), il piétine pendant ses demi-tours,
    /// et en Play ses poignets sont posés sur la tête du timon par une IK à deux os, après l'Animator.
    /// Ne bouge qu'en Play ; en Editor, <see cref="ApplyPose"/> pose l'engin, ses pièces et sa charge à un instant donné.
    /// </summary>
    [RequireComponent(typeof(PathMover))]
    public class ForkTruck : MonoBehaviour
    {
        /// Pick / Drop : prendre / poser la charge au niveau `level` ; Lift : amener les fourches à la hauteur `level`.
        public enum Action { None, Pick, Drop, Lift }

        [Serializable]
        public struct Stop
        {
            [Tooltip("Index du point d'arrêt dans PathMover.waypoints : son attente doit couvrir la manœuvre.")] public int waypoint;
            public Action action;
            [Tooltip("Pick / Drop : hauteur du dessous de la charge posée (m, échelle 1, depuis le sol de l'engin), 0 = au sol. " +
                     "Lift : hauteur des fourches à atteindre.")] public float level;
            [Tooltip("Pick / Drop : garder les fourches à hauteur après la manœuvre (l'engin recule fourches levées, un arrêt Lift " +
                     "les descend ensuite). Sinon : fourches en bas après une dépose, à la hauteur de roulage après une prise.")]
            public bool hold;
        }

        [Header("Pièces")]
        [Tooltip("Mât, avance le long de +Z local. Vide = pas de mât mobile (transpalette).")] public Transform mast;
        [Tooltip("Tablier et fourches, montent le long de +Y local.")] public Transform carriage;

        [Header("Manœuvres")]
        public List<Stop> stops = new List<Stop>();
        [Tooltip("Avancée du mât pour prendre ou poser (m).")] public float reach;
        [Tooltip("Hauteur des fourches en roulant chargé (m).")] public float travelLift = 0.3f;
        [Tooltip("Marge au-dessus du niveau : avant de poser, après avoir pris (m).")] public float clearance = 0.1f;
        [Tooltip("Descente sous le niveau pour dégager les fourches après la dépose (m).")] public float release = 0.06f;
        [Tooltip("Vitesses (m/s) : levée, descente, approche fine du niveau, avancée du mât.")]
        public float liftSpeed = 0.45f, lowerSpeed = 0.5f, fineSpeed = 0.15f, reachSpeed = 0.3f;
        [Tooltip("Pause entre deux mouvements d'une manœuvre (s).")] public float phasePause = 0.25f;

        [Header("Charge")]
        [Tooltip("Charge manutentionnée (palette de la scène). Sa pose vient du trajet.")] public Transform load;
        [Tooltip("Pose de la charge sur les fourches, repère de l'engin, fourches en bas et mât rentré.")]
        public Vector3 loadPosition;
        public Vector3 loadEuler;

        [Header("Conducteur à pied")]
        [Tooltip("Animator du conducteur accompagnant (paramètre Speed : 0 idle → 1 marche). Vide = aucun.")] public Animator walker;
        [Tooltip("Vitesse de marche du clip (m/s, échelle 1).")] public float walkSpeed = 1f;
        [Tooltip("Cap local du conducteur quand l'engin avance (fourches devant), et quand il recule.")]
        public float walkerYawForward, walkerYawReverse = 180f;
        [Tooltip("Durée du demi-tour du conducteur, juste avant que l'engin reparte (s).")] public float walkerTurnTime = 1f;
        [Tooltip("Mains du conducteur sur la tête du timon (Play, après l'Animator) : les deux quand il pousse (cap walkerYawForward), " +
                 "la droite seule, derrière lui, quand il tire (cap walkerYawReverse).")]
        public bool walkerHands = true;
        [Tooltip("Prises sur la tête du timon, repère de l'engin (poignets) : main gauche et main droite quand il pousse, main droite quand il tire.")]
        public Vector3 gripPushLeft = new Vector3(-0.17f, 1.3f, -0.66f), gripPushRight = new Vector3(0.17f, 1.3f, -0.66f),
                       gripPull = new Vector3(-0.08f, 1.28f, -0.66f);

        struct Phase { public float t0, t1, l0, l1, r0, r1; }
        struct Step { public float l, r, d; public int evt; }   // evt : 1 prise, -1 dépose (à la fin du pas)
        struct LoadEvent { public float t; public bool attach; public Vector3 pos; public Quaternion rot; }
        struct Motion { public float t0, t1; public bool forward; }

        static readonly int SpeedId = Animator.StringToHash("Speed");
        const float SampleStep = 0.05f;   // échantillonnage des mouvements du trajet (s)
        const float MovingSpeed = 0.03f;  // en dessous (m/s), l'engin est à l'arrêt

        PathMover mover;
        List<Phase> phases;
        readonly List<LoadEvent> events = new List<LoadEvent>();
        readonly List<Motion> motions = new List<Motion>();
        float period, endLift, endReach;

        void OnValidate() { phases = null; }

        /// À appeler après avoir modifié le trajet ou les arrêts par script.
        public void Rebuild() { phases = null; }

        void Start()
        {
            if (walker) walker.applyRootMotion = false;
        }

        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            Build();
            if (mover) ApplyPose(Time.time + mover.timeOffset);
        }

        /// Pose les pièces, la charge et le conducteur à un instant de la boucle (PathMover.ApplyPose pose l'engin).
        public void ApplyPose(float time)
        {
            Build();
            if (period <= 0f) return;
            float t = Mathf.Repeat(time, period);
            LiftReach(t, out float l, out float r);
            if (mast) mast.localPosition = new Vector3(0f, 0f, r);
            if (carriage) carriage.localPosition = new Vector3(0f, l, mast ? 0f : r);
            if (load && events.Count > 0)
            {
                var e = LastEvent(t);
                Vector3 p = e.pos;
                Quaternion q = e.rot;
                if (!e.attach || CarriedPose(t, l, r, out p, out q))
                {
                    var parent = transform.parent;
                    load.SetPositionAndRotation(parent ? parent.TransformPoint(p) : p, parent ? parent.rotation * q : q);
                }
            }
            if (walker) Walk(t);
        }

        /// Durée de chaque manœuvre de <see cref="stops"/> (s, à vitesse normale), pauses comprises.
        public float[] ManeuverDurations()
        {
            var order = Ordered();
            var d = new float[stops.Count];
            InitialState(order, out float l, out float r);
            foreach (int i in order)
            {
                var steps = Steps(stops[i], ref l, ref r);
                d[i] = Total(steps);
            }
            return d;
        }

        // ------------------------------------------------------------------ construction

        /// Arrêts valides, dans l'ordre du trajet (l'ordre des points est celui du temps).
        List<int> Ordered()
        {
            var m = GetComponent<PathMover>();
            var order = new List<int>();
            for (int i = 0; i < stops.Count; i++)
                if (m && stops[i].waypoint >= 0 && stops[i].waypoint < m.waypoints.Count) order.Add(i);
            order.Sort((a, b) => stops[a].waypoint.CompareTo(stops[b].waypoint));
            return order;
        }

        /// État des fourches en début de boucle : celui que laisse la dernière manœuvre (les états de fin ne dépendent pas
        /// de l'état de départ, un tour à blanc suffit).
        void InitialState(List<int> order, out float l, out float r)
        {
            l = r = 0f;
            foreach (int i in order) Steps(stops[i], ref l, ref r);
        }

        void Build()
        {
            if (phases != null) return;
            mover = GetComponent<PathMover>();
            phases = new List<Phase>();
            events.Clear();
            motions.Clear();
            period = mover ? mover.Period : 0f;
            if (period <= 0f) return;

            var order = Ordered();
            InitialState(order, out float l, out float r);
            endLift = l; endReach = r;
            foreach (int i in order)
            {
                var s = stops[i];
                float l0 = l, r0 = r;
                var steps = Steps(s, ref l, ref r);
                float total = Total(steps);
                if (total <= 0f) continue;
                int wp = s.waypoint;
                float t = wp <= 0 ? 0f : mover.TimeAtWaypoint(wp);   // TimeAtWaypoint(0) = fin de l'attente de départ
                float window = mover.waypoints[wp].wait;
                float k = window > 0f && total > window ? window / total : 1f;
                bool first = true;
                foreach (var st in steps)
                {
                    if (st.d > 0f)
                    {
                        if (!first) t += phasePause * k;
                        first = false;
                        phases.Add(new Phase { t0 = t, t1 = t + st.d * k, l0 = l0, l1 = st.l, r0 = r0, r1 = st.r });
                        t += st.d * k;
                    }
                    l0 = st.l; r0 = st.r;
                    if (st.evt == 0) continue;
                    var e = new LoadEvent { t = t, attach = st.evt > 0 };
                    if (!e.attach) CarriedPose(t, st.l, st.r, out e.pos, out e.rot);
                    events.Add(e);
                }
                endLift = l; endReach = r;
            }
            BuildMotions();
        }

        /// Mouvements d'une manœuvre depuis l'état (l, r), qui devient l'état final.
        List<Step> Steps(Stop s, ref float l, ref float r)
        {
            var steps = new List<Step>();
            float cl = l, cr = r;
            void Lift(float to, float speed, int evt = 0)
            {
                float d = Mathf.Abs(to - cl) > 1e-4f ? Mathf.Abs(to - cl) / Mathf.Max(0.01f, speed) : 0f;
                if (d > 0f || evt != 0) steps.Add(new Step { l = to, r = cr, d = d, evt = evt });
                cl = to;
            }
            void Reach(float to)
            {
                if (Mathf.Abs(to - cr) > 1e-4f) steps.Add(new Step { l = cl, r = to, d = Mathf.Abs(to - cr) / Mathf.Max(0.01f, reachSpeed) });
                cr = to;
            }
            float h = s.level, below = Mathf.Max(0f, h - release);
            switch (s.action)
            {
                case Action.Drop:
                    if (h > 0f && cl < h + clearance) Lift(h + clearance, liftSpeed);
                    Reach(reach);
                    Lift(h, fineSpeed, -1);
                    Lift(below, fineSpeed);
                    Reach(0f);
                    if (!s.hold) Lift(0f, lowerSpeed);
                    break;
                case Action.Pick:
                    Lift(below, below > cl ? liftSpeed : lowerSpeed);
                    Reach(reach);
                    Lift(h, fineSpeed, 1);
                    Lift(h + clearance, fineSpeed);
                    Reach(0f);
                    if (!s.hold) Lift(travelLift, travelLift > cl ? liftSpeed : lowerSpeed);
                    break;
                case Action.Lift:
                    Lift(h, h > cl ? liftSpeed : lowerSpeed);
                    break;
            }
            l = cl; r = cr;
            return steps;
        }

        float Total(List<Step> steps)
        {
            float total = 0f;
            int moves = 0;
            foreach (var st in steps) if (st.d > 0f) { total += st.d; moves++; }
            return total + Mathf.Max(0, moves - 1) * phasePause;
        }

        /// Mouvements de l'engin sur la boucle (pour le conducteur) : début, fin, sens.
        void BuildMotions()
        {
            int n = Mathf.CeilToInt(period / SampleStep);
            bool moving = false;
            float t0 = 0f, sense = 0f;
            for (int i = 0; i < n; i++)
            {
                float ta = i * SampleStep, tb = Mathf.Min(ta + SampleStep, period - 1e-4f);
                mover.Evaluate(ta, out var pa, out float yaw, out _);
                mover.Evaluate(tb, out var pb, out _, out _);
                var d = pb - pa; d.y = 0f;
                bool now = tb > ta && d.magnitude / (tb - ta) > MovingSpeed;
                if (now)
                {
                    if (!moving) { t0 = ta; sense = 0f; }
                    float yr = yaw * Mathf.Deg2Rad;
                    sense += Vector3.Dot(d, new Vector3(Mathf.Sin(yr), 0f, Mathf.Cos(yr)));
                }
                else if (moving) motions.Add(new Motion { t0 = t0, t1 = ta, forward = sense >= 0f });
                moving = now;
            }
            if (moving) motions.Add(new Motion { t0 = t0, t1 = period, forward = sense >= 0f });
        }

        // ------------------------------------------------------------------ évaluation

        void LiftReach(float t, out float l, out float r)
        {
            l = endLift; r = endReach;   // avant la première manœuvre : état laissé par la dernière (boucle)
            foreach (var ph in phases)
            {
                if (t < ph.t0) return;
                if (t <= ph.t1)
                {
                    float u = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ph.t0, ph.t1, t));
                    l = Mathf.Lerp(ph.l0, ph.l1, u);
                    r = Mathf.Lerp(ph.r0, ph.r1, u);
                    return;
                }
                l = ph.l1; r = ph.r1;
            }
        }

        LoadEvent LastEvent(float t)
        {
            var last = events[events.Count - 1];   // avant le premier : le dernier de la boucle
            foreach (var e in events)
            {
                if (e.t > t) break;
                last = e;
            }
            return last;
        }

        /// Pose de la charge sur les fourches (repère du parent de l'engin) à l'instant t, fourches à (l, r).
        bool CarriedPose(float t, float l, float r, out Vector3 pos, out Quaternion rot)
        {
            pos = default; rot = Quaternion.identity;
            if (!mover.Evaluate(t, out var p, out float yaw, out _, out float pitch, out _, out _)) return false;
            var q = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-pitch, 0f, 0f) * Quaternion.Euler(0f, mover.modelYaw, 0f) *
                    Quaternion.Euler(mover.modelEuler);
            // pièces et fourches sont dans le repère de l'engin : la pose suit son échelle (maquette agrandie ×1,7, §23)
            pos = p + q * ((loadPosition + new Vector3(0f, l, r)) * Scale);
            rot = q * Quaternion.Euler(loadEuler);
            return true;
        }

        void Walk(float t)
        {
            // vitesse du conducteur lui-même : dans un virage, elle n'est pas celle du pivot de l'engin
            var offset = walker.transform.localPosition;
            float dt = Mathf.Min(t, SampleStep), v = 0f;
            if (dt > 0f && WalkerPoint(t, offset, out var p1) && WalkerPoint(t - dt, offset, out var p0))
            {
                var d = p1 - p0; d.y = 0f;
                v = d.magnitude / dt;
            }
            WalkerState(t, out float yaw, out bool pushing, out float turn);
            // marche pleine dès 0,35 m/s, cadence = vitesse au sol / vitesse du clip : les pieds ne glissent pas
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.35f, v));
            float speed = Mathf.Lerp(1f, v / Mathf.Max(0.1f, walkSpeed * Scale), blend);
            if (turn > 0f && blend < 0.5f)   // demi-tour sur place : il piétine
            {
                float k = Mathf.Sin(turn * Mathf.PI);
                blend = Mathf.Max(blend, 0.5f * k);
                speed = Mathf.Lerp(speed, 0.7f, k);
            }
            walker.SetFloat(SpeedId, blend);
            walker.speed = speed;
            walker.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (walkerHands && Application.isPlaying) Hands(pushing, turn);
        }

        /// Position du conducteur (repère du parent de l'engin) à l'instant t.
        bool WalkerPoint(float t, Vector3 offset, out Vector3 p)
        {
            p = default;
            if (!mover.Evaluate(t, out var pos, out float yaw, out _)) return false;
            p = pos + Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, mover.modelYaw, 0f) * Quaternion.Euler(mover.modelEuler) * (offset * Scale);
            return true;
        }

        /// Échelle (uniforme) de l'engin : 1 dans la maquette d'origine, 1,7 dans l'intérieur agrandi.
        float Scale => transform.localScale.x;

        /// Cap du conducteur et sens de sa prise (pousse = l'engin avance) : ceux du mouvement en cours ; à l'arrêt, ceux du
        /// dernier mouvement, puis demi-tour vers le sens du prochain départ pendant walkerTurnTime. turn = avancement du
        /// demi-tour (0 hors demi-tour).
        void WalkerState(float t, out float yaw, out bool pushing, out float turn)
        {
            turn = 0f;
            if (motions.Count == 0) { yaw = walkerYawForward; pushing = true; return; }
            int next = motions.Count;
            for (int i = 0; i < motions.Count; i++)
            {
                if (t < motions[i].t0) { next = i; break; }
                if (t <= motions[i].t1) { yaw = Yaw(motions[i]); pushing = motions[i].forward; return; }
            }
            var prev = motions[(next - 1 + motions.Count) % motions.Count];
            var nm = motions[next % motions.Count];
            float start = next < motions.Count ? nm.t0 : nm.t0 + period;
            float u = Mathf.InverseLerp(start - walkerTurnTime, start, t);
            if (prev.forward != nm.forward && u > 0f && u < 1f) turn = u;
            u = Mathf.SmoothStep(0f, 1f, u);
            yaw = Mathf.LerpAngle(Yaw(prev), Yaw(nm), u);
            pushing = u < 0.5f ? prev.forward : nm.forward;
        }

        float Yaw(Motion m) => m.forward ? walkerYawForward : walkerYawReverse;

        // ------------------------------------------------------------------ mains sur le timon

        readonly Transform[] arm = new Transform[6];   // gauche : bras, avant-bras, main ; droite : idem
        bool armsFound;

        /// Après l'Animator (LateUpdate) : poignets sur les prises du timon, lâchés au milieu d'un demi-tour.
        void Hands(bool pushing, float turn)
        {
            if (!armsFound)
            {
                armsFound = true;
                var bones = new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                                    HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand };
                for (int i = 0; i < bones.Length; i++) arm[i] = walker.isHuman ? walker.GetBoneTransform(bones[i]) : null;
            }
            float weight = turn > 0f ? Mathf.Abs(2f * turn - 1f) : 1f;
            if (weight < 0.01f) return;
            var side = walker.transform.right;
            if (pushing)
            {
                SolveArm(0, transform.TransformPoint(gripPushLeft), -side, weight);
                SolveArm(3, transform.TransformPoint(gripPushRight), side, weight);
            }
            else SolveArm(3, transform.TransformPoint(gripPull), side, weight);
        }

        /// IK à deux os : poignet (arm[i + 2]) sur target, coude vers le bas et vers l'extérieur (side), dosé par weight.
        void SolveArm(int i, Vector3 target, Vector3 side, float weight)
        {
            Transform upper = arm[i], lower = arm[i + 1], hand = arm[i + 2];
            if (!upper || !lower || !hand) return;
            Quaternion u0 = upper.localRotation, l0 = lower.localRotation;
            Vector3 a = upper.position, b = lower.position, c = hand.position;
            float l1 = (b - a).magnitude, l2 = (c - b).magnitude;
            if (l1 < 1e-6f || l2 < 1e-6f) return;
            var to = target - a;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + 1e-6f, (l1 + l2) * 0.999f);
            var dir = to.normalized;
            var pole = Vector3.ProjectOnPlane(-walker.transform.up + side * 0.6f, dir).normalized;
            float cos = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            var elbow = a + dir * (l1 * cos) + pole * (l1 * Mathf.Sqrt(1f - cos * cos));
            upper.rotation = Quaternion.FromToRotation(b - a, elbow - a) * upper.rotation;
            b = lower.position; c = hand.position;
            lower.rotation = Quaternion.FromToRotation(c - b, a + dir * d - b) * lower.rotation;
            if (weight >= 1f) return;
            upper.localRotation = Quaternion.Slerp(u0, upper.localRotation, weight);
            lower.localRotation = Quaternion.Slerp(l0, lower.localRotation, weight);
        }
    }
}
