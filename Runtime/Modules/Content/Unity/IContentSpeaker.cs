using System;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Ce qui fait parler un guide (composant <c>guide</c>), posé sur son ancrage ou un enfant. Le Kit fournit
    /// <c>EvaboxContentSpeaker</c> (Evabox : voix + synchro labiale) quand Evabox est installé.
    /// </summary>
    public interface IContentSpeaker
    {
        /// <summary>Ce haut-parleur connaît la réplique (identifiant = nom de la piste).</summary>
        bool HasLine(string line);

        /// <summary>
        /// Dit la réplique à partir de <paramref name="offset"/> secondes (casque arrivé en cours) ; appelle
        /// <paramref name="ended"/> une fois finie (pause après comprise), jamais après <see cref="Stop"/>.
        /// </summary>
        void Play(string line, float offset, Action ended);

        /// <summary>Se tait, sans appeler la fin.</summary>
        void Stop();
    }

    /// <summary>
    /// Haut-parleur qui sait où il en est de la réplique en cours : la bulle du guide cale son texte sur la voix.
    /// Sans lui, la bulle estime la durée d'après la longueur du texte.
    /// </summary>
    public interface IContentSpeakerClock
    {
        /// <summary>Une réplique est en train d'être dite.</summary>
        bool IsSpeaking { get; }

        /// <summary>Temps lu de la réplique en cours (s).</summary>
        float LineTime { get; }

        /// <summary>Durée de la réplique en cours (s), 0 si inconnue.</summary>
        float LineLength { get; }
    }
}
