using System.Collections.Generic;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Contrôle avant build apporté par un module (éclairage, features Meta…), découvert par TypeCache : une classe
    /// publique avec un constructeur sans paramètre.
    /// </summary>
    public interface IXpBuildCheck
    {
        IEnumerable<Check> Run(string xpId);
    }
}
