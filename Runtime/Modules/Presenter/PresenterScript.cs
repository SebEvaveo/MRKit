using System;
using Evabox;
using UnityEngine;

namespace Evaveo.MRKit.Presenter
{
    /// <summary>
    /// Une étape du présentateur : où il va, ce qu'il dit (une piste Evabox par langue : audio + texte + visèmes),
    /// son expression, puis un silence.
    /// </summary>
    [Serializable]
    public sealed class PresenterBeat
    {
        [Tooltip("Repère libre (ex. accueil, forum, fin) : pour s'y retrouver et pour Say(id).")]
        public string id;
        [Tooltip("Où il se tient pendant cette étape.")]
        public PresenterSpot spot = PresenterSpot.Default;
        [Tooltip("La réplique, une piste par langue (EvaboxVisemeTrack.language = fr, en, el, mt, ar). " +
                 "Langue courante absente : la première. Vide : il se déplace sans parler.")]
        public EvaboxVisemeTrack[] lines = Array.Empty<EvaboxVisemeTrack>();
        [Tooltip("Expression pendant la réplique (0..1).")]
        [Range(0f, 1f)] public float smile = 0.3f;
        [Tooltip("Silence après la réplique (s).")]
        public float pauseAfter = 0.8f;

        /// <summary>La piste de la langue <paramref name="language"/> (fr, fr-FR…), sinon la première non vide.</summary>
        public EvaboxVisemeTrack LineFor(string language)
        {
            EvaboxVisemeTrack first = null;
            foreach (var l in lines)
            {
                if (l == null || l.clip == null) continue;
                if (first == null) first = l;
                if (!string.IsNullOrEmpty(language) && !string.IsNullOrEmpty(l.language)
                    && language.StartsWith(l.language, StringComparison.OrdinalIgnoreCase))
                    return l;
            }
            return first;
        }
    }

    /// <summary>
    /// Ce que dit et fait le personnage présentateur d'une XP : une suite d'étapes. Donnée de l'XP (asset
    /// <c>SO_Presenter_&lt;Perso&gt;</c>), posée sur la fiche (module Presenter).
    /// </summary>
    [CreateAssetMenu(menuName = "MRKit/Personnage/Présentateur (script)", fileName = "SO_Presenter_", order = 500)]
    public sealed class PresenterScript : ScriptableObject
    {
        [Tooltip("Rejoue tout depuis le début après la dernière étape.")]
        public bool loop;
        public PresenterBeat[] beats = Array.Empty<PresenterBeat>();

        public int IndexOf(string id) => Array.FindIndex(beats, b => b != null && b.id == id);
    }
}
