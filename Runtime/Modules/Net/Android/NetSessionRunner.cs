using UnityEngine;

namespace Evaveo.MRKit.Net
{
    /// <summary>Anime la <see cref="NetSession"/> du module Net : un pas par frame, fermée avec l'objet porteur.</summary>
    [AddComponentMenu("")]
    public sealed class NetSessionRunner : MonoBehaviour
    {
        NetSession m_Session;

        public NetSession Session => m_Session;

        public void Bind(NetSession session) => m_Session = session;

        void Update() => m_Session?.Tick(Time.deltaTime);

        void OnDestroy() => m_Session?.Dispose();
    }
}
