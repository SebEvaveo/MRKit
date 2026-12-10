using System;
using UnityEngine;

namespace Evaveo.MRKit.Phone
{
    /// <summary>
    /// Variante téléphone d'une XP (Android, ARCore, tactile) : pas de casque ni de scan de pièce. Le plateau est posé
    /// par l'utilisateur sur une table détectée par la caméra, guidé pas à pas (<c>PhoneTableGuide</c>). Allumée par la
    /// scène Kit <c>PhoneShell</c>, présente seulement dans le build téléphone : le choix se fait au build.
    /// </summary>
    public static class PhoneMode
    {
        /// <summary>Posé par le shell téléphone dans son Awake (avant le chargement de la scène de l'XP).</summary>
        public static bool Forced;

        public static bool Active => Forced;

        /// <summary>Pose du centre visible du plateau, choisie par l'utilisateur (null tant qu'il n'a pas touché la table).</summary>
        public static Pose? TablePose { get; private set; }

        /// <summary>Échelle du plateau voulue par l'utilisateur (1 = taille de la fiche).</summary>
        public static float TableScale { get; private set; } = 1f;

        /// <summary>L'étape « table » attend une pose : l'accompagnement s'affiche (pas avant, ni sur la bibliothèque du Hub).</summary>
        public static bool Requested { get; private set; }

        /// <summary>Appelé par l'étape « table » au téléphone.</summary>
        public static void Request()
        {
            Requested = true;
            Changed?.Invoke();
        }

        /// <summary>L'utilisateur a validé la pose : l'étape « table » se termine.</summary>
        public static bool Validated { get; private set; }

        /// <summary>Suivi perdu après la pose : plateau caché (jamais de plateau deviné).</summary>
        public static bool BoardHidden { get; private set; }

        /// <summary>Pose, échelle ou visibilité changées.</summary>
        public static event Action Changed;

        public static void SetTable(Pose pose, float scale)
        {
            TablePose = pose;
            TableScale = scale;
            Changed?.Invoke();
        }

        public static void Validate()
        {
            if (TablePose == null)
                return;
            Validated = true;
            Changed?.Invoke();
        }

        public static void SetHidden(bool hidden)
        {
            if (BoardHidden == hidden)
                return;
            BoardHidden = hidden;
            Changed?.Invoke();
        }

        /// <summary>« Recommencer » : plus de pose, l'utilisateur rebalaye la table.</summary>
        public static void Reset(bool clearRequest = false)
        {
            TablePose = null;
            TableScale = 1f;
            Validated = false;
            BoardHidden = false;
            if (clearRequest) Requested = false;
            Changed?.Invoke();
        }
    }
}
