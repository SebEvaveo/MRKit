using UnityEngine;

namespace Evaveo.MRKit.DA
{
    /// <summary>
    /// Publie le repere du plateau pour le shader aquarelle (mode triplanar « Plateau ») :
    /// les textures de papier, de pinceau et de hachures sont alors collees a la maquette
    /// quand on deplace, tourne ou zoome le plateau, sans glisser ni changer de grain.
    ///
    /// A poser sur la racine du plateau (l'objet que le zoom / deplacement transforme).
    /// Globals : _AquaBoardOn (0/1), _AquaBoardWorldToLocal (monde -> repere plateau).
    /// Le repere plateau est mis a l'echelle de reference : a l'echelle m_ReferenceScale,
    /// une unite du repere = une unite monde, donc les reglages de densite (_TexScale...)
    /// sont les memes en mode Plateau et en mode Monde.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("MRKit/DA/Aquarelle - Repere plateau")]
    public class AquarelleBoardSpace : MonoBehaviour
    {
        static readonly int s_On = Shader.PropertyToID("_AquaBoardOn");
        static readonly int s_WorldToLocal = Shader.PropertyToID("_AquaBoardWorldToLocal");

        [Tooltip("Echelle uniforme du plateau a laquelle les densites de texture ont ete reglees.")]
        [SerializeField] float m_ReferenceScale = 1f;

        static AquarelleBoardSpace s_Active;
        Matrix4x4 m_Last;

        void OnEnable()
        {
            s_Active = this;
            Publish(true);
        }

        void OnDisable()
        {
            if (s_Active != this) return;
            s_Active = null;
            Shader.SetGlobalFloat(s_On, 0f);
        }

        void LateUpdate() => Publish(false);

        void Publish(bool force)
        {
            if (s_Active != this) return;
            var t = transform;
            float scale = t.lossyScale.x / Mathf.Max(1e-6f, m_ReferenceScale);
            var m = Matrix4x4.TRS(t.position, t.rotation, Vector3.one * scale).inverse;
            if (!force && m == m_Last) return;
            m_Last = m;
            Shader.SetGlobalMatrix(s_WorldToLocal, m);
            Shader.SetGlobalFloat(s_On, 1f);
        }

        [ContextMenu("Prendre l'echelle actuelle comme reference")]
        void UseCurrentScale()
        {
            m_ReferenceScale = Mathf.Max(1e-6f, transform.lossyScale.x);
            Publish(true);
        }
    }
}
