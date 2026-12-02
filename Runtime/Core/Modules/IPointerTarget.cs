namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>Objet que l'on pointe à la souris (variante navigateur) : survol, et clic quand <paramref name="click"/>.</summary>
    public interface IPointerTarget
    {
        void PointerOver(bool click);
    }
}
