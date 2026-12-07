using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// lumière de nuit déclarée sur l'objet lui-même (prefab de véhicule, lampadaire généré…), allumée par le
    /// contrôleur de saison selon le degré de nuit. Réglages à l'échelle 1 : la portée et l'intensité d'une Light ne
    /// suivent pas l'échelle de ses parents, elles sont ramenées ici à celle de la maquette (portée × échelle,
    /// intensité × échelle², décroissance en 1/d²). Les halos sont des enfants : leur taille suit déjà l'échelle, elle se
    /// règle en mètres réels dans leur transform.
    /// </summary>
    [ExecuteAlways, RequireComponent(typeof(Light))]
    public class NightLight : MonoBehaviour
    {
        [Tooltip("Portée à l'échelle 1 (m).")] public float range = 28f;
        [Tooltip("Intensité à l'échelle 1.")] public float intensity = 600f;
        [Tooltip("Halos allumés avec la lumière : couleur du matériau × degré de nuit.")] public Renderer[] glows = new Renderer[0];
        [Tooltip("Allumée seulement sur un véhicule animé (PathMover dans les parents) : les voitures garées restent éteintes.")]
        public bool onlyWhenMoving;

        /// Lumières actives (le contrôleur les parcourt, sans recherche dans la hiérarchie).
        public static readonly HashSet<NightLight> All = new HashSet<NightLight>();

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        Light lamp;
        MaterialPropertyBlock mpb;

        void OnEnable() { All.Add(this); Apply(SeasonController.Night, SeasonController.GlowCamera); }
        void OnDisable() => All.Remove(this);

        /// n : degré de nuit (0 jour, 1 nuit). cam : caméra vers laquelle tourner les halos qui n'en ont pas.
        public void Apply(float n, Camera cam)
        {
            if (onlyWhenMoving && !GetComponentInParent<PathMover>()) n = 0f;
            bool on = n > 0.001f;
            if (!lamp) lamp = GetComponent<Light>();
            float s = Mathf.Abs(transform.lossyScale.x);
            lamp.enabled = on;
            lamp.range = range * s;
            lamp.intensity = intensity * s * s * n;
            mpb ??= new MaterialPropertyBlock();
            foreach (var g in glows)
            {
                if (!g) continue;
                g.enabled = on;
                if (cam && g.TryGetComponent(out FaceCamera face) && !face.viewCamera) face.viewCamera = cam;
                var c = g.sharedMaterial.GetColor(BaseColor);
                mpb.Clear(); mpb.SetColor(BaseColor, new Color(c.r * n, c.g * n, c.b * n, c.a));
                g.SetPropertyBlock(mpb);
            }
        }
    }
}
