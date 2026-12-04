using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Module Content : aucune étape de démarrage, le contenu commence une fois le plateau posé
    /// (<see cref="DataXpContent"/>, qui enregistre <see cref="ContentRuntime"/> dans le contexte). <c>Install</c> ne touche
    /// ni scène ni ressource.
    /// </summary>
    public sealed class ContentModule : IMRModule
    {
        public string Id => ContentConfig.Id;

        public void Install(MRContext ctx, ICollection<IStartupStep> steps) { }
    }
}
