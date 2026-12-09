using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Réglages de debug (Kit, 2026-12-08) : une XP déclare ici des valeurs à régler pendant un test (nom, bornes, pas,
    /// lecture, écriture) ; le panneau <see cref="MRDebugPanel"/> les affiche avec −, + et un curseur. Le registre ne
    /// connaît aucune XP et ne garde rien d'une session à l'autre (vidé à chaque lancement).
    /// </summary>
    public static class MRDebugTweaks
    {
        public sealed class Tweak
        {
            public string Label;
            public float Min, Max, Step;
            public string Format;
            public Func<float> Get;
            public Action<float> Set;

            /// <summary>Valeur bornée et ramenée au pas le plus proche (le pas part de <see cref="Min"/>).</summary>
            public float Clamp(float value)
            {
                value = Mathf.Clamp(value, Min, Max);
                if (Step > 0f) value = Mathf.Clamp(Min + Mathf.Round((value - Min) / Step) * Step, Min, Max);
                return value;
            }

            public void Apply(float value) => Set?.Invoke(Clamp(value));

            public float Value => Get != null ? Get() : Min;
        }

        static readonly List<Tweak> s_Tweaks = new();

        /// <summary>Les réglages déclarés, dans l'ordre d'ajout.</summary>
        public static IReadOnlyList<Tweak> All => s_Tweaks;

        /// <summary>Levé quand un réglage est ajouté ou retiré (le panneau se reconstruit).</summary>
        public static event Action Changed;

        /// <summary>Déclare un réglage ; un réglage du même nom est remplacé.</summary>
        public static Tweak Add(string label, float min, float max, float step, Func<float> get, Action<float> set,
            string format = "0.00")
        {
            s_Tweaks.RemoveAll(t => t.Label == label);
            var tweak = new Tweak { Label = label, Min = Mathf.Min(min, max), Max = Mathf.Max(min, max), Step = Mathf.Max(0f, step),
                Format = format, Get = get, Set = set };
            s_Tweaks.Add(tweak);
            Changed?.Invoke();
            return tweak;
        }

        public static void Remove(Tweak tweak)
        {
            if (tweak != null && s_Tweaks.Remove(tweak)) Changed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLaunch()
        {
            s_Tweaks.Clear();
            Changed = null;
        }
    }
}
