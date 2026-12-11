using System.Collections;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Localization;
using UnityEngine;

namespace Evaveo.MRKit.Presenter
{
    /// <summary>
    /// Posé par le module Presenter sur l'hôte (<see cref="MRHost.Ensure{T}"/>) : attend que le plateau soit placé,
    /// fait apparaître le personnage au bord du présentateur, puis joue le script de la fiche, étape par étape, autour
    /// de la table mesurée (<see cref="ITablePlacement.Top"/>, sinon une table supposée).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class PresenterDirector : MonoBehaviour
    {
        PresenterConfig m_Config;
        MRContext m_Services;
        MRPresenter m_Presenter;
        Transform m_Board;
        int m_Index = -1;

        /// <summary>Le personnage en scène (null avant l'apparition).</summary>
        public MRPresenter Presenter => m_Presenter;
        public int CurrentBeat => m_Index;

        internal void Begin(PresenterConfig config, MRContext services)
        {
            m_Config = config;
            m_Services = services;
            StopAllCoroutines();
            StartCoroutine(Run());
        }

        /// <summary>Rejoue à partir de l'étape <paramref name="id"/> (repère du script).</summary>
        public void JumpTo(string id)
        {
            var script = m_Config?.Script;
            int i = script != null ? script.IndexOf(id) : -1;
            if (i < 0 || m_Presenter == null) return;
            m_Presenter.Stop();
            StopAllCoroutines();
            StartCoroutine(Beats(i));
        }

        IEnumerator Run()
        {
            while ((m_Board = FindBoard()) == null) yield return null;
            if (m_Config.StartDelay > 0f) yield return new WaitForSeconds(m_Config.StartDelay);

            var go = Instantiate(m_Config.Prefab, transform);
            go.name = m_Config.Prefab.name;
            m_Presenter = go.GetComponent<MRPresenter>();
            if (m_Presenter == null)
            {
                MRKitLog.Warn("Presenter : le prefab " + m_Config.Prefab.name + " n'a pas de MRPresenter à sa racine.");
                yield break;
            }
            go.transform.localScale = Vector3.one * m_Config.Scale;
            var first = m_Config.Script != null && m_Config.Script.beats.Length > 0 && m_Config.Script.beats[0] != null
                ? m_Config.Script.beats[0].spot : PresenterSpot.Default;
            var pos = Resolve(first, out float yaw);
            m_Presenter.Snap(pos, yaw);
            yield return Beats(0);
        }

        IEnumerator Beats(int from)
        {
            var script = m_Config.Script;
            if (script == null) yield break;
            do
            {
                for (m_Index = from; m_Index < script.beats.Length; m_Index++)
                {
                    var beat = script.beats[m_Index];
                    if (beat == null) continue;
                    var pos = Resolve(beat.spot, out float yaw);
                    yield return m_Presenter.Play(beat, pos, yaw, KitLoc.Current);
                }
                from = 0;
            } while (script.loop && isActiveAndEnabled);
        }

        /// <summary>Point du script en monde : autour du dessus de table, pieds au sol (hauteur réglée sur la fiche).</summary>
        Vector3 Resolve(PresenterSpot spot, out float worldYaw)
        {
            Rect top = PresenterLayout.DefaultTop;
            if (m_Services != null && m_Services.TryGet<ITablePlacement>(out var placement) && placement.Top is Rect measured)
                top = measured;
            var p = PresenterLayout.Position(top, spot, out float yaw);
            var board = m_Board;
            var local = new Vector3(p.x, 0f, p.y);
            var world = board.TransformPoint(Vector3.Scale(local, Inverse(board.lossyScale)));
            world.y = board.position.y - m_Config.FloorBelowBoard;
            var fwd = board.rotation * Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            worldYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            return world;
        }

        static Vector3 Inverse(Vector3 s) => new Vector3(Safe(s.x), Safe(s.y), Safe(s.z));
        static float Safe(float v) => Mathf.Abs(v) < 1e-6f ? 1f : 1f / v;

        Transform FindBoard()
        {
            if (m_Services != null && m_Services.TryGet<IContentAnchor>(out var anchor) && anchor.Anchor != null)
                return anchor.Anchor;
            return null;
        }
    }
}
