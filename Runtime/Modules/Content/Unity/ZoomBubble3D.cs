using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Bulle de zoom en 3D : quand l'objet s'active (état d'entité via <see cref="StateTarget"/>), il quitte la place de
    /// son astre / point et flotte, agrandi, au milieu de la table au-dessus du plateau, face au joueur, sans masquer le
    /// reste. Un trait (LineRenderer de l'asset, facultatif) le relie à ce qu'il montre. Le contenu est celui de l'asset
    /// (verre, planète, lunes…) : le composant ne fait que le placer et le mettre à l'échelle.
    /// </summary>
    public sealed class ZoomBubble3D : MonoBehaviour
    {
        [Tooltip("Plateau (repère de la table). Vide : la racine de la hiérarchie.")]
        [SerializeField] Transform m_Board;
        [Tooltip("Ce que la bulle grossit (le trait part de lui). Vide : le parent de la bulle.")]
        [SerializeField] Transform m_Subject;
        [Tooltip("Diamètre de la bulle une fois ouverte (m).")]
        [SerializeField, Range(0.1f, 1f)] float m_Diameter = 0.34f;
        [Tooltip("Hauteur du centre de la bulle au-dessus du centre du plateau (m).")]
        [SerializeField, Range(0.1f, 1f)] float m_Lift = 0.36f;
        [Tooltip("Rotation lente du contenu autour de la verticale (degrés / s), 0 = fixe.")]
        [SerializeField, Range(0f, 60f)] float m_Spin = 8f;
        [Tooltip("Durée de l'ouverture (s) : la bulle grossit depuis l'astre jusqu'au centre.")]
        [SerializeField, Range(0f, 2f)] float m_OpenSeconds = 0.6f;
        [Tooltip("Trait vers ce que la bulle montre (facultatif).")]
        [SerializeField] LineRenderer m_Line;

        float m_NativeSize = -1f, m_Open, m_Angle;
        Vector3 m_NativeScale;

        void OnEnable()
        {
            if (m_NativeSize < 0f)
            {
                m_NativeScale = transform.localScale;
                m_NativeSize = MeasureSize();
            }
            m_Open = m_OpenSeconds <= 0f ? 1f : 0f;
            LateUpdate();
        }

        void OnDisable()
        {
            if (m_NativeSize >= 0f) transform.localScale = m_NativeScale;
            if (m_Line != null) m_Line.enabled = false;
        }

        float MeasureSize()
        {
            var found = false;
            var b = new Bounds();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is LineRenderer) continue;
                if (!found) { b = r.bounds; found = true; }
                else b.Encapsulate(r.bounds);
            }
            var lossy = transform.lossyScale.x;
            return found && lossy > 1e-6f ? Mathf.Max(b.size.x, b.size.z) / lossy : 0.1f;
        }

        void LateUpdate()
        {
            var board = m_Board != null ? m_Board : transform.root;
            var subject = m_Subject != null ? m_Subject : transform.parent;
            if (m_OpenSeconds > 0f) m_Open = Mathf.MoveTowards(m_Open, 1f, Time.deltaTime / m_OpenSeconds);
            var t = Mathf.SmoothStep(0f, 1f, m_Open);

            var target = board.position + board.up * m_Lift;
            var start = subject != null ? subject.position : target;
            transform.position = Vector3.Lerp(start, target, t);

            m_Angle += m_Spin * Time.deltaTime;
            var cam = Camera.main;
            var facing = board.forward;
            if (cam != null)
            {
                var flat = Vector3.ProjectOnPlane(transform.position - cam.transform.position, board.up);
                if (flat.sqrMagnitude > 1e-6f) facing = flat.normalized;
            }
            transform.rotation = Quaternion.AngleAxis(m_Angle, board.up) * Quaternion.LookRotation(facing, board.up);

            // Échelle : la bulle passe de sa taille d'origine au diamètre voulu (en mètres monde).
            var parentScale = transform.parent != null ? transform.parent.lossyScale.x : 1f;
            var native = m_NativeSize * m_NativeScale.x * parentScale;
            var goal = native > 1e-6f ? m_Diameter / native : 1f;
            transform.localScale = m_NativeScale * Mathf.Lerp(1f, goal, t);

            if (m_Line != null && subject != null)
            {
                m_Line.enabled = t > 0.05f;
                m_Line.positionCount = 2;
                m_Line.useWorldSpace = true;
                m_Line.SetPosition(0, subject.position);
                m_Line.SetPosition(1, transform.position - board.up * (m_Diameter * 0.5f * t));
            }
        }
    }
}
