using System;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Table;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Evaveo.MRKit.Colocation
{
    /// <summary>
    /// The pinches that give the table's heading. While <see cref="Begin"/> is on, a target (the Kit's point of interest,
    /// <see cref="ICornerTarget"/>, e.g. PoiPoint) stands on each of the four corners of the scanned top: the user pinches it with the ray or
    /// touches it with a finger. The first one picked is marked "1"; a second one on the same edge gives the heading
    /// (<see cref="Done"/>); a diagonal one starts again from it.
    /// <para>
    /// Without a target prefab, a ray pinch on the table plane is snapped to the nearest corner (fallback).
    /// </para>
    /// </summary>
    public sealed class TableCornerPicker : MonoBehaviour
    {
        /// <summary>The heading was given: the table and the turn from its box axis.</summary>
        public event Action<ScannedTable, double> Done;

        float m_SnapRadius = 0.3f;
        GameObject m_TargetPrefab;
        float m_TargetScale = 1f;
        Color m_Color = new(1f, 0.75f, 0.2f);

        NearFarInteractor[] m_Rays;
        float m_NextRayLookup;
        ScannedTable m_Table;
        bool m_Active;
        int m_First = -1;
        readonly ICornerTarget[] m_Targets = new ICornerTarget[4];
        readonly GameObject[] m_TargetObjects = new GameObject[4];

        public bool Active => m_Active;

        /// <summary>Corners picked so far (0 or 1).</summary>
        public int Picked => m_First >= 0 ? 1 : 0;

        /// <summary>Set by <c>XpBootstrap</c> from its own fields (this component is added at runtime).</summary>
        public void Configure(float snapRadius, GameObject targetPrefab, float targetScale, Color color)
        {
            m_SnapRadius = snapRadius;
            m_TargetPrefab = targetPrefab;
            m_TargetScale = targetScale;
            m_Color = color;
        }

        /// <summary>Start (or keep) asking for the corners of <paramref name="table"/>; its latest pose is used.</summary>
        public void Begin(ScannedTable table)
        {
            var same = m_Active && table.Id1 == m_Table.Id1 && table.Id2 == m_Table.Id2;
            m_Table = table;
            if (!same)
            {
                m_Active = true;
                m_First = -1;
                Debug.Log("XpBootstrap: corner targets shown, pinch two corners of the presenter's edge");
            }
            ShowTargets();
        }

        public void End()
        {
            if (!m_Active)
                return;
            m_Active = false;
            m_First = -1;
            foreach (var go in m_TargetObjects)
                if (go != null)
                    go.SetActive(false);
        }

        /// <summary>Forget the first corner (the user wants to start again).</summary>
        public void Restart()
        {
            m_First = -1;
            if (m_Active)
                ShowTargets();
        }

        void OnDestroy()
        {
            foreach (var go in m_TargetObjects)
                if (go != null)
                    Destroy(go);
        }

        void ShowTargets()
        {
            if (m_TargetPrefab == null)
                return;
            for (var i = 0; i < 4; i++)
            {
                var target = m_Targets[i];
                var targetObject = m_TargetObjects[i];
                if (targetObject == null)
                {
                    var go = Instantiate(m_TargetPrefab);
                    go.name = $"Corner target {i}";
                    target = go.GetComponent<ICornerTarget>();
                    if (target == null)
                    {
                        Debug.LogError("XpBootstrap: the corner target prefab has no ICornerTarget (e.g. PoiPoint)", go);
                        Destroy(go);
                        m_TargetPrefab = null;
                        return;
                    }
                    var corner = i;
                    target.Picked += () => Pick(corner);
                    target.SetColor(m_Color);
                    // The prefab's own scale (authored tiny: ~10 cm target) times the XP's factor.
                    go.transform.localScale = m_TargetPrefab.transform.localScale * m_TargetScale;
                    m_Targets[i] = target;
                    m_TargetObjects[i] = targetObject = go;
                }
                var (x, z) = TableCorners.World(m_Table, i);
                // A little inside the corner, so the target stands on the table, not over its edge.
                var dx = x - m_Table.X;
                var dz = z - m_Table.Z;
                var length = Math.Sqrt(dx * dx + dz * dz);
                const double inset = 0.04;
                if (length > inset)
                {
                    x -= dx / length * inset;
                    z -= dz / length * inset;
                }
                targetObject.transform.position = new Vector3((float)x, (float)m_Table.TopY, (float)z);
                target.SetLabel(i == m_First ? "1" : "Coin");
                targetObject.SetActive(true);
            }
        }

        void Update()
        {
            if (!m_Active || m_TargetPrefab != null)
                return;   // Targets: their own select / poke picks them.

            if (m_Rays == null || Time.time >= m_NextRayLookup)
            {
                m_Rays = FindObjectsByType<NearFarInteractor>(FindObjectsSortMode.None);
                m_NextRayLookup = Time.time + 2f;
            }
            foreach (var ray in m_Rays)
            {
                if (ray == null || !ray.isActiveAndEnabled || ray.curveOrigin == null || ray.selectInput == null ||
                    !ray.selectInput.ReadWasPerformedThisFrame())
                    continue;
                var r = new Ray(ray.curveOrigin.position, ray.curveOrigin.forward);
                var plane = new Plane(Vector3.up, new Vector3(0f, (float)m_Table.TopY, 0f));
                if (!plane.Raycast(r, out var distance))
                    continue;
                var hit = r.GetPoint(distance);
                if (TableCorners.TryNearest(m_Table, hit.x, hit.z, m_SnapRadius, out var corner))
                    Pick(corner);
                else
                    Debug.Log($"XpBootstrap: corner pinch at ({hit.x:0.00}, {hit.z:0.00}) is not near a corner, ignored");
                if (!m_Active)
                    return;
            }
        }

        void Pick(int corner)
        {
            if (!m_Active)
                return;
            if (m_First < 0 || corner == m_First || !TableCorners.TryTurn(m_Table, m_First, corner, out var turn))
            {
                m_First = corner;   // First corner, or a diagonal: start again from this one.
                Debug.Log($"XpBootstrap: first corner {corner} picked");
                ShowTargets();
                return;
            }

            Debug.Log($"XpBootstrap: corners {m_First} and {corner} picked, table turned {turn:0}° from its box");
            var table = m_Table;
            End();
            Done?.Invoke(table, turn);
        }
    }
}
