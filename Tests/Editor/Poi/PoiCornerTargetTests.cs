using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Poi.Tests
{
    /// <summary>Le PoiPoint sert de cible de coin à la colocalisation par l'interface du socle (plan 5 tâche 13).</summary>
    public class PoiCornerTargetTests
    {
        [Test]
        public void PoiPoint_IsCornerTarget_AndRaisesPickedOnActivate()
        {
            var go = new GameObject("Poi");
            go.SetActive(false);   // pas d'Awake (pas d'interactable en EditMode)
            try
            {
                var point = go.AddComponent<PoiPoint>();
                var target = go.GetComponent<ICornerTarget>();
                Assert.AreSame(point, target);
                var picked = 0;
                target.Picked += () => picked++;
                point.Activate();
                Assert.AreEqual(1, picked);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
