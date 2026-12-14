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
}
