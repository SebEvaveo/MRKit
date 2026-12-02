namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>Vue qui remplace la scène (vidéo 360…) : ouverte ou non, et demande d'en sortir.</summary>
    public interface IImmersiveView
    {
        bool IsOpen { get; }
        void RequestQuit();
    }
}
