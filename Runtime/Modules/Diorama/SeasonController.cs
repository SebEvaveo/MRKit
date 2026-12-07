using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Diorama
{
    public enum Season { Ete, Printemps, Automne, Hiver }

    /// <summary>
    /// mode saison de la scène de look, non destructif, avec transitions.
    /// - Feuillage, herbe, haies : déclarés par <see cref="SeasonFoliage"/> sur les prefabs ; teintes par
    ///   MaterialPropertyBlocks (jamais enregistrés, ni dans la scène ni dans les matériaux).
    /// - Éclairages de nuit : déclarés par <see cref="NightLight"/> (valeurs à l'échelle 1).
    /// - Neige : couches transparentes sur les pelouses, opacité par bloc de propriétés, masquées hors hiver.
    /// - Fleurs : Renderer.forceRenderingOff (non enregistré).
    /// - Soleil, ambiante, étalonnage (deux volumes en fondu) : modifiés dans la scène, mais l'été d'origine est
    ///   capturé dans <see cref="summer"/> et réappliqué tel quel en fin de transition vers l'Été.
    /// Été = état de référence : une fois arrivé en Été, aucun bloc de propriétés n'est posé.
    /// </summary>
    [ExecuteAlways]
    public class SeasonController : MonoBehaviour
    {
        [Serializable]
        public class SeasonLook
        {
            [Header("Lumière")]
            public Vector3 sunEuler;
            public Color sunColor = Color.white;
            public float sunIntensity = 1f;
            public float ambientIntensity = 1f;
            [Tooltip("Profil d'étalonnage de la saison. Vide = étalonnage du look seul.")]
            public VolumeProfile volumeProfile;

            [Header("Feuillage (teintes absolues : remplacent celle du matériau)")]
            public bool overrideLeaves;
            public Color leafTint = Color.white;
            public Texture leafTexture;
            [Tooltip("Multiplicateurs tirés par arbre (selon sa position), pour varier les couleurs.")]
            public Color[] leafVariation = new Color[0];
            [Tooltip("Arbres nus : le seuil d'alpha monte à 1, les feuilles s'éclaircissent jusqu'à disparaître.")]
            public bool hideLeaves;

            [Header("Herbe et haies (teintes absolues)")]
            public bool overrideGrass;
            public Color grassTint = Color.white;
            public bool overrideHedge;
            public Color hedgeTint = Color.white;

            [Header("Neige et fleurs")]
            [Range(0, 1)] public float snowCover;
            public bool hideFlowers;

            [Header("Météo (0 = rien, 1 = maximum)")]
            [Tooltip("Ombres de nuages qui défilent sur la maquette.")] [Range(0, 1)] public float cloudCover;
            [Tooltip("Chute de neige.")] [Range(0, 1)] public float snowfall;
            [Tooltip("Pluie.")] [Range(0, 1)] public float rainfall;
        }

        public Season season = Season.Ete;

        [Header("Transition")]
        [Tooltip("Durée d'une transition entre deux saisons (s). 0 = instantané.")] public float transitionDuration = 4f;
        [Tooltip("Part de la transition pendant laquelle les arbres démarrent l'un après l'autre (0 = tous ensemble).")]
        [Range(0, 0.9f)] public float treeStagger = 0.5f;

        [Header("Cycle automatique (Play seulement)")]
        public bool autoCycle;
        [Tooltip("Temps passé dans chaque saison avant la transition suivante (s).")] public float holdDuration = 8f;

        [Header("Cibles")]
        [Tooltip("Racine de la maquette (EXP_Plateau) : seuls les SeasonFoliage qui sont dessous changent de saison.")] public Transform scope;
        public Light sun;
        [Tooltip("Volumes globaux dédiés, au-dessus du volume de look : A = saison de départ, B = saison d'arrivée.")]
        public Volume seasonVolume, seasonVolumeB;
        public Renderer[] flowers = new Renderer[0];
        public Renderer[] snowOverlays = new Renderer[0];

        [Header("Météo")]
        [Tooltip("Décoché : ni nuages, ni neige, ni pluie, quelle que soit la saison.")] public bool weather = true;
        [Tooltip("Décal qui projette les ombres de nuages sur le plateau.")] public UnityEngine.Rendering.Universal.DecalProjector cloudShadows;
        [Tooltip("Défilement des ombres de nuages (UV par seconde, Play seulement).")] public Vector2 cloudDrift = new Vector2(0.006f, 0.002f);
        public ParticleSystem snowfallParticles, rainfallParticles;
        [Tooltip("Flocons et gouttes émis par seconde quand la valeur de la saison vaut 1.")] public float snowfallRate = 1500f, rainfallRate = 4000f;

        [Header("Nuit (par-dessus la saison)")]
        public bool nightMode;
        [Tooltip("Durée du passage jour ↔ nuit (s).")] public float nightTransition = 3f;
        public Vector3 nightSunEuler = new Vector3(28f, -150f, 0f);
        public Color nightSunColor = new Color(0.55f, 0.68f, 1f);
        public float nightSunIntensity = 0.35f, nightAmbient = 0.4f;
        [Tooltip("Volume global de nuit (priorité au-dessus des saisons), poids = degré de nuit.")] public Volume nightVolume;
        [Tooltip("Caméra vers laquelle tourner les halos des NightLight qui n'en ont pas (ceux des prefabs).")] public Camera glowCamera;

        [Header("Été = état de référence, capturé à la création du contrôleur")]
        public SeasonLook summer = new SeasonLook();
        public SeasonLook spring = new SeasonLook(), autumn = new SeasonLook(), winter = new SeasonLook();

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), BaseMap = Shader.PropertyToID("_BaseMap"),
                            Cutoff = Shader.PropertyToID("_Cutoff");
        static readonly Season[] CycleOrder = { Season.Printemps, Season.Ete, Season.Automne, Season.Hiver };

        // état affiché (non enregistré)
        SeasonLook from, to;
        float startTime = -1f, arrivedTime;
        bool pending, weatherDirty;
        MaterialPropertyBlock mpb;
        float lastE = 1f, nightBlend;
        bool lastFinal = true;
        readonly List<(Renderer r, int i, Material m)> slots = new List<(Renderer r, int i, Material m)>();

        /// Degré de nuit appliqué (lissé) et caméra des halos : lus par une NightLight qui s'active.
        public static float Night { get; private set; }
        public static Camera GlowCamera { get; private set; }
        static bool dirty;

        /// Un SeasonFoliage vient d'apparaître : réappliquer la saison à la prochaine mise à jour.
        public static void MarkDirty()
        {
            dirty = true;
    #if UNITY_EDITOR
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
    #endif
        }

        public SeasonLook Look(Season s) => s switch
        {
            Season.Printemps => spring,
            Season.Automne => autumn,
            Season.Hiver => winter,
            _ => summer,
        };

        public bool InTransition => startTime >= 0f;

        void OnEnable()
        {
            nightBlend = nightMode ? 1f : 0f;
            from = to = Look(season);
            startTime = -1f;
            arrivedTime = Now;
            Push(1f);
        }

        void OnDisable()
        {
    #if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= EditorTick;
    #endif
            ClearOverrides();
        }

        void OnValidate()
        {
            pending = true;
            weatherDirty = true;
    #if UNITY_EDITOR
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
    #endif
        }

        void Update()
        {
            if (pending) { pending = false; if (to != Look(season)) SetSeason(season); }
            if (weatherDirty) { weatherDirty = false; if (!InTransition && to != null) { from = to; PushWeather(1f); } }   // case « Météo » cochée / décochée
            if (dirty) { dirty = false; if (!InTransition) Push(1f); }
            if (!Application.isPlaying) return;
            Tick();
            NightTick(Time.deltaTime);
            if (autoCycle && !InTransition && Now - arrivedTime >= holdDuration)
            {
                int i = Array.IndexOf(CycleOrder, season);
                SetSeason(CycleOrder[(i + 1) % CycleOrder.Length]);
            }
        }

        // horloge du jeu en Play (suit Time.captureFramerate pendant un tournage), temps réel en Editor
        static float Now => Application.isPlaying ? Time.time : Time.realtimeSinceStartup;

        /// Lance la transition vers la saison s (instantanée si transitionDuration = 0).
        public void SetSeason(Season s)
        {
            if (to == null) { from = to = Look(season); }
            // départ = ce qui est affiché maintenant ; une transition interrompue repart de sa saison d'arrivée
            from = to;
            season = s;
            to = Look(s);
            if (transitionDuration <= 0f || from == to) { from = to; startTime = -1f; arrivedTime = Now; Push(1f); return; }
            startTime = Now;
            Push(0f);
    #if UNITY_EDITOR
            if (!Application.isPlaying) { UnityEditor.EditorApplication.update -= EditorTick; UnityEditor.EditorApplication.update += EditorTick; }
    #endif
        }

        /// Passe en nuit (true) ou en jour (false), en fondu.
        public void SetNight(bool on)
        {
            nightMode = on;
            if (nightTransition <= 0f) nightBlend = on ? 1f : 0f;
            PushLighting();   // applique aussitôt l'état courant (utile après reconstruction des lumières)
            if (nightTransition <= 0f) return;
    #if UNITY_EDITOR
            if (!Application.isPlaying) { UnityEditor.EditorApplication.update -= EditorTick; UnityEditor.EditorApplication.update += EditorTick; lastTick = Now; }
    #endif
        }

        /// Active ou coupe la météo (nuages, neige, pluie), en suivant la saison courante.
        public void SetWeather(bool on)
        {
            if (weather == on) return;
            weather = on;
            weatherDirty = true;
        }

        /// Degré de nuit affiché (0 jour, 1 nuit).
        public float NightBlend => nightBlend;

        bool NightMoving =>!Mathf.Approximately(nightBlend, nightMode ? 1f : 0f);

        void NightTick(float dt)
        {
            if (!NightMoving) return;
            nightBlend = Mathf.MoveTowards(nightBlend, nightMode ? 1f : 0f, dt / Mathf.Max(0.01f, nightTransition));
            PushLighting();
        }

        /// Applique la saison courante sans transition.
        public void Apply() { from = to = Look(season); startTime = -1f; Push(1f); }

        void Tick()
        {
            if (startTime < 0f) return;
            float t = Mathf.Clamp01((Now - startTime) / Mathf.Max(0.01f, transitionDuration));
            if (t >= 1f) { from = to; startTime = -1f; arrivedTime = Now; }
            Push(t);
        }

    #if UNITY_EDITOR
        float lastTick;
        void EditorTick()
        {
            if (this == null || Application.isPlaying) { UnityEditor.EditorApplication.update -= EditorTick; return; }
            Tick();
            float now = Now; NightTick(Mathf.Clamp(now - lastTick, 0f, 0.1f)); lastTick = now;
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
            UnityEditor.SceneView.RepaintAll();
            if (!InTransition && !NightMoving) UnityEditor.EditorApplication.update -= EditorTick;
        }
    #endif

        // ------------------------------------------------------------------ application

        void Push(float t)
        {
            if (!scope || from == null || to == null) return;
            bool final = !InTransition;   // arrivé : valeurs exactes de la saison d'arrivée
            if (final) { from = to; t = 1f; }
            float e = Mathf.SmoothStep(0f, 1f, t);
            lastE = e; lastFinal = final;
            PushLighting();

            mpb ??= new MaterialPropertyBlock();
            foreach (var f in SeasonFoliage.All)
            {
                if (!f || !f.transform.IsChildOf(scope)) continue;
                slots.Clear(); f.CollectSlots(slots);
                // chaque arbre démarre à son heure : départ entre 0 et treeStagger, durée 1 − treeStagger
                // (tirage sur la racine du composant : tous les LODs d'un arbre changent ensemble)
                int h = Hash(f.transform.position);
                float start = (h % 1000) / 1000f * treeStagger;
                float ti = f.kind != FoliageKind.Feuillage ? e
                         : final ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - start) / Mathf.Max(0.01f, 1f - treeStagger)));
                foreach (var (r, i, m) in slots)
                {
                    mpb.Clear();
                    if (f.kind == FoliageKind.Feuillage)
                    {
                        if (final && !to.overrideLeaves && !to.hideLeaves) { r.SetPropertyBlock(null, i); continue; }
                        var c = Color.Lerp(LeafTint(from, h, m), LeafTint(to, h, m), ti); c.a = 1f;
                        mpb.SetColor(BaseColor, c);
                        mpb.SetFloat(Cutoff, Mathf.Lerp(LeafCutoff(from, m), LeafCutoff(to, m), ti));
                        var tex = ti < 0.5f ? LeafTexture(from, m) : LeafTexture(to, m);
                        if (tex) mpb.SetTexture(BaseMap, tex);
                    }
                    else if (f.kind == FoliageKind.Herbe)
                    {
                        if (final && !to.overrideGrass) { r.SetPropertyBlock(null, i); continue; }
                        mpb.SetColor(BaseColor, Color.Lerp(Tint(from.overrideGrass, from.grassTint, m), Tint(to.overrideGrass, to.grassTint, m), e));
                    }
                    else
                    {
                        if (final && !to.overrideHedge) { r.SetPropertyBlock(null, i); continue; }
                        mpb.SetColor(BaseColor, Color.Lerp(Tint(from.overrideHedge, from.hedgeTint, m), Tint(to.overrideHedge, to.hedgeTint, m), e));
                    }
                    r.SetPropertyBlock(mpb, i);
                }
                // imposteurs : matériau de la saison, échangé à mi-parcours de l'arbre
                if (f.impostorSummer) f.SetImpostor(ti < 0.5f ? SeasonOf(from) : SeasonOf(to));
            }

            float snow = Mathf.Lerp(from.snowCover, to.snowCover, e);
            foreach (var s in snowOverlays)
            {
                if (!s) continue;
                s.forceRenderingOff = snow <= 0.001f;
                mpb.Clear();
                var sc = s.sharedMaterial && s.sharedMaterial.HasProperty(BaseColor) ? s.sharedMaterial.GetColor(BaseColor) : Color.white;
                sc.a *= snow; // l'alpha du matériau de neige est la couverture maximale
                mpb.SetColor(BaseColor, sc);
                s.SetPropertyBlock(mpb);
            }
            bool hideFlowers = e < 0.5f ? from.hideFlowers : to.hideFlowers;
            foreach (var f in flowers) if (f) f.forceRenderingOff = hideFlowers;
            PushWeather(e);
        }

        void PushWeather(float e)
        {
            float w = weather ? 1f : 0f;
            if (cloudShadows)
            {
                float c = Mathf.Lerp(from.cloudCover, to.cloudCover, e) * w;
                cloudShadows.fadeFactor = c;
                cloudShadows.enabled = c > 0.001f;
            }
            Precipitation(snowfallParticles, Mathf.Lerp(from.snowfall, to.snowfall, e) * w * snowfallRate);
            Precipitation(rainfallParticles, Mathf.Lerp(from.rainfall, to.rainfall, e) * w * rainfallRate);
        }

        static void Precipitation(ParticleSystem ps, float rate)
        {
            if (!ps) return;
            var em = ps.emission;
            em.rateOverTimeMultiplier = rate;
            if (!Application.isPlaying) return;
            if (rate > 0f && !ps.isPlaying) ps.Play();
        }

        void LateUpdate()
        {
            // défilement des nuages, en Play
            if (Application.isPlaying && cloudShadows && cloudShadows.enabled)
            {
                var b = cloudShadows.uvBias + cloudDrift * Time.deltaTime;
                cloudShadows.uvBias = new Vector2(Mathf.Repeat(b.x, 1f), Mathf.Repeat(b.y, 1f));
            }
        }

        /// Soleil, ambiante, volumes et éclairages de nuit : saison (lastE), puis nuit par-dessus.
        void PushLighting()
        {
            if (from == null || to == null) return;
            float e = lastE, n = Mathf.SmoothStep(0f, 1f, nightBlend);
            // écriture systématique : à l'arrivée, les valeurs sont exactement celles de la saison
            // (une garde « seulement si ça change » laissait un écart sous la tolérance, ex. 0,02° sur le soleil)
            if (sun)
            {
                var rot = lastFinal ? Quaternion.Euler(to.sunEuler) : Quaternion.Slerp(Quaternion.Euler(from.sunEuler), Quaternion.Euler(to.sunEuler), e);
                var col = Color.Lerp(from.sunColor, to.sunColor, e);
                float inten = Mathf.Lerp(from.sunIntensity, to.sunIntensity, e);
                sun.transform.rotation = n > 0f ? Quaternion.Slerp(rot, Quaternion.Euler(nightSunEuler), n) : rot;
                sun.color = n > 0f ? Color.Lerp(col, nightSunColor, n) : col;
                sun.intensity = n > 0f ? Mathf.Lerp(inten, nightSunIntensity, n) : inten;
            }
            float amb = Mathf.Lerp(from.ambientIntensity, to.ambientIntensity, e);
            RenderSettings.ambientIntensity = n > 0f ? Mathf.Lerp(amb, nightAmbient, n) : amb;
            PushVolumes(e);
            if (nightVolume) nightVolume.weight = n;
            Night = n; GlowCamera = glowCamera;
            foreach (var l in NightLight.All) if (l) l.Apply(n, glowCamera);
        }

        // A sous B : en fondu, B monte par-dessus A à pleine force ; vers l'été (B vide), A s'efface
        void PushVolumes(float e)
        {
            var a = from.volumeProfile; var b = to.volumeProfile;
            if (seasonVolume)
            {
                if (seasonVolume.sharedProfile != (a ? a : b)) seasonVolume.sharedProfile = a ? a : b;
                seasonVolume.weight = a ? (b ? 1f : 1f - e) : (b ? e : 0f);
            }
            if (seasonVolumeB)
            {
                var p = a && b ? b : null;
                if (seasonVolumeB.sharedProfile != p) seasonVolumeB.sharedProfile = p;
                seasonVolumeB.weight = p ? e : 0f;
            }
        }

        // valeurs d'été = celles du matériau du slot
        static Color LeafTint(SeasonLook l, int hash, Material m)
        {
            var c = l.overrideLeaves ? l.leafTint : m.GetColor(BaseColor);
            if (l.overrideLeaves && l.leafVariation != null && l.leafVariation.Length > 0) c *= l.leafVariation[hash % l.leafVariation.Length];
            return c;
        }
        static float LeafCutoff(SeasonLook l, Material m) => l.hideLeaves ? 1.01f : m.GetFloat(Cutoff);
        static Texture LeafTexture(SeasonLook l, Material m) => l.overrideLeaves && l.leafTexture ? l.leafTexture : m.GetTexture(BaseMap);
        static Color Tint(bool overridden, Color tint, Material m) => overridden ? tint : m.GetColor(BaseColor);
        Season SeasonOf(SeasonLook l) => l == spring ? Season.Printemps : l == autumn ? Season.Automne : l == winter ? Season.Hiver : Season.Ete;

        /// Retire tout ce qui n'est pas enregistré (blocs de propriétés, neige, fleurs masquées) et remet les imposteurs
        /// d'été. La lumière reste en l'état.
        public void ClearOverrides()
        {
            if (!scope) return;
            foreach (var f in SeasonFoliage.All)
            {
                if (!f || !f.transform.IsChildOf(scope)) continue;
                slots.Clear(); f.CollectSlots(slots);
                foreach (var (r, i, _) in slots) r.SetPropertyBlock(null, i);
                if (f.impostorSummer) f.SetImpostor(Season.Ete);
            }
            foreach (var s in snowOverlays) if (s) s.forceRenderingOff = true;
            foreach (var f in flowers) if (f) f.forceRenderingOff = false;
        }

        static int Hash(Vector3 p)
        {
            unchecked
            {
                int h = Mathf.RoundToInt(p.x * 1000f) * 73856093 ^ Mathf.RoundToInt(p.z * 1000f) * 19349663;
                return h & 0x7fffffff;
            }
        }
    }
}
