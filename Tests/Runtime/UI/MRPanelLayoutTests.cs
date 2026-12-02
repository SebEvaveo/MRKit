using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI.Tests
{
    /// <summary>
    /// Every Kit panel, whatever its size or content (2026-11-25, demandé par Seb : « peu importe la taille ou le contenu ») :
    /// the grab row sits right under the card, centred, inside the document, with no content over it; the body collider
    /// is the card, the handle collider is the row (500 px wide at most); real raycasts hit the handle on the bar, the
    /// body just above it, nothing just below. A Fixed document whose content no longer fits grows taller, and comes
    /// back to its authored height when the content shrinks (<see cref="MRPanelColliders"/>).
    /// </summary>
    public class MRPanelLayoutTests
    {
        static readonly string[] s_Panels =
        {
            "Packages/com.evaveo.mrkit/Runtime/Core/UI/Prefabs/PF_MRPanel.prefab",
            "Packages/com.evaveo.mrkit/Runtime/Core/UI/Prefabs/PF_MRButtonPanel.prefab",
            "Packages/com.evaveo.mrkit/Runtime/Core/UI/Prefabs/PF_MRCatalogPanel.prefab",
            "Packages/com.evaveo.mrkit/Runtime/Core/UI/Prefabs/PF_MRControlPanel.prefab",
            "Packages/com.evaveo.mrkit/Runtime/Core/UI/Prefabs/PF_MRMediaPanel.prefab",
            "Packages/com.evaveo.mrkit/Runtime/Core/UI/Resources/PF_MRTutorial.prefab",
        };

        // size: "authored", "WxH" (Fixed) or "dynamic"; content: 0 as authored, 1 long texts, 2 long texts + 6 buttons,
        // 3 = 2 + a long text in a box of fixed height (growing cannot help it: the panel must not grow forever).
        static readonly (string size, int content, float scale)[] s_Cases =
        {
            ("authored", 0, 1f), ("authored", 1, 1f), ("authored", 2, 1f),
            ("600x400", 0, 1f), ("600x400", 2, 1f),
            ("1800x500", 1, 1f), ("900x1600", 2, 1f),
            ("dynamic", 2, 1f),
            ("authored", 2, 1.7f),
            ("authored", 3, 1f), ("600x400", 3, 1f),
        };

        static IEnumerable<TestCaseData> Cases() =>
            from p in s_Panels
            from c in s_Cases
            select new TestCaseData(p, c.size, c.content, c.scale)
                .Returns(null)   // [UnityTest] + TestCaseSource: the coroutine's "return value" must be declared
                .SetName($"{System.IO.Path.GetFileNameWithoutExtension(p)}_{c.size}_contenu{c.content}_x{c.scale}");

        const string k_FixedBox = "fixed-box";
        const string k_Long = "Texte long de test qui pousse la mise en page vers le bas, encore et encore. ";

        GameObject m_Panel;

        [TearDown]
        public void TearDown()
        {
            if (m_Panel != null)
                Object.Destroy(m_Panel);
        }

        [UnityTest, TestCaseSource(nameof(Cases))]
        public IEnumerator GrabBarAndCollidersFollowSizeAndContent(string prefab, string size, int content, float scale)
        {
            var doc = Spawn(prefab, scale);
            var asAuthored = doc.worldSpaceSize.y;
            yield return Settle();
            var authored = doc.worldSpaceSize.y;
            Assert.AreEqual(asAuthored, authored, 0.5f, "le panel garde sa hauteur d'origine avec son contenu d'origine");

            if (size == "dynamic")
                doc.worldSpaceSizeMode = UIDocument.WorldSpaceSizeMode.Dynamic;
            else if (size != "authored")
            {
                var wh = size.Split('x');
                doc.worldSpaceSize = new Vector2(float.Parse(wh[0]), float.Parse(wh[1]));
                authored = doc.worldSpaceSize.y;
            }
            yield return Settle();
            AssertPanel(doc, $"{size} contenu d'origine");
            // What the content as authored needs at this size (more than asked when the size is too small for it).
            var before = doc.worldSpaceSize.y;
            if (size != "dynamic")
                Assert.GreaterOrEqual(before, authored - 0.5f, "jamais moins que la hauteur demandée");

            var restore = Fill(doc, content);
            yield return Settle();
            AssertPanel(doc, $"{size} contenu {content}");
            var grown = doc.worldSpaceSize.y;
            yield return Settle();
            Assert.AreEqual(grown, doc.worldSpaceSize.y, 0.5f, "la hauteur est stable (ne grandit pas sans fin)");

            if (content > 0 && size != "dynamic")
            {
                restore();
                yield return Settle();
                AssertPanel(doc, $"{size} contenu revenu");
                // Back between the asked height and the height it had before (the way back can find a tighter fit
                // than the first sizing did; AssertPanel above proves that height holds everything).
                Assert.LessOrEqual(doc.worldSpaceSize.y, before + 0.5f, "le document redescend (jamais plus haut qu'avant)");
                Assert.GreaterOrEqual(doc.worldSpaceSize.y, authored - 0.5f, "jamais moins que la hauteur demandée");
            }
        }

        UIDocument Spawn(string path, float scale)
        {
#if UNITY_EDITOR
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
#else
            GameObject asset = null;
#endif
            Assert.IsNotNull(asset, path);
            m_Panel = Object.Instantiate(asset, new Vector3(0f, 300f, 0f), Quaternion.Euler(0f, 37f, 0f));
            m_Panel.transform.localScale *= scale;
            foreach (var rb in m_Panel.GetComponentsInChildren<Rigidbody>(true))
                rb.isKinematic = true;
            return m_Panel.GetComponentInChildren<UIDocument>(true);
        }

        static System.Action Fill(UIDocument doc, int content)
        {
            var card = MRPanelColliders.Shallowest(doc.rootVisualElement, "panel");
            var undo = new List<System.Action>();
            if (content >= 1)
                foreach (var l in card.Query<Label>().ToList())
                    if (!(l.parent is Button))
                    {
                        var before = l.text;
                        l.text = string.Concat(Enumerable.Repeat(k_Long, 6));
                        undo.Add(() => l.text = before);
                    }
            if (content >= 2)
            {
                var box = new[] { "actions", "buttons", "tools" }.Select(n => MRPanelColliders.Shallowest(card, n))
                    .FirstOrDefault(e => e != null) ?? card;
                for (var i = 0; i < 6; i++)
                {
                    var b = new Button { text = "Bouton " + i };
                    box.Add(b);
                    undo.Add(() => b.RemoveFromHierarchy());
                }
            }
            if (content >= 3)
            {
                var stuck = new Label(string.Concat(Enumerable.Repeat(k_Long, 8))) { name = k_FixedBox };
                stuck.style.whiteSpace = WhiteSpace.Normal;
                stuck.style.height = 60f;
                stuck.style.flexShrink = 0f;
                card.Add(stuck);
                undo.Add(() => stuck.RemoveFromHierarchy());
            }
            return () => { foreach (var u in undo) u(); };
        }

        /// <summary>Waits until the document's height has not moved for 10 frames (a content change can take a few
        /// steps: back to the authored height, then grow by what is missing), 300 frames at most.</summary>
        IEnumerator Settle()
        {
            var doc = m_Panel != null ? m_Panel.GetComponentInChildren<UIDocument>(true) : null;
            var last = float.NaN;
            var still = 0;
            for (var i = 0; i < 300 && still < 10; i++)
            {
                yield return null;
                var h = doc != null ? doc.worldSpaceSize.y : 0f;
                still = Mathf.Abs(h - last) < 0.5f ? still + 1 : 0;
                last = h;
            }
            Assert.GreaterOrEqual(still, 10, "la hauteur du panel se stabilise");
            yield return null;   // colliders fitted on the settled layout
        }

        static void AssertPanel(UIDocument doc, string when)
        {
            var root = doc.rootVisualElement;
            var pc = doc.GetComponent<MRPanelColliders>();
            Assert.IsNotNull(pc, "MRPanelColliders sur le document");
            var card = MRPanelColliders.Shallowest(root, "panel");
            var row = MRPanelColliders.Shallowest(root, "grab-row");
            var bar = MRPanelColliders.Shallowest(root, "grab");
            Rect Px(VisualElement e) => root.WorldToLocal(e.worldBound);
            var c = Px(card);
            var r = Px(row);
            var g = Px(bar);
            var w = $"[{when}] ";

            // The bar, as drawn.
            Assert.AreEqual(c.yMax, r.yMin, 1f, w + "rangée collée sous la carte");
            Assert.AreEqual(c.center.x, r.center.x, 1f, w + "rangée centrée sur la carte");
            Assert.AreEqual(r.center.x, g.center.x, 1f, w + "barre centrée dans la rangée");
            Assert.AreEqual(r.center.y, g.center.y, 1f, w + "barre centrée dans la rangée (hauteur)");
            Assert.LessOrEqual(r.yMax, root.layout.height + 1f, w + "rangée dans le document");
            Assert.GreaterOrEqual(c.yMin, -1f, w + "carte dans le document");
            var shown = card.Query<VisualElement>().ToList()
                .Where(e => e != card && e.resolvedStyle.display != DisplayStyle.None && e.visible &&
                            e.resolvedStyle.position != Position.Absolute && e.worldBound.height > 0f).ToList();
            var deepest = shown.Select(e => Px(e).yMax).DefaultIfEmpty(c.yMin).Max();
            Assert.LessOrEqual(deepest, c.yMax + 1f, w + "aucun contenu sur la barre");
            // Wrapping texts: all their lines inside their own box (a squeezed label would run its lines over the bar).
            foreach (var text in shown.OfType<TextElement>().Where(x => !string.IsNullOrEmpty(x.text) && x.contentRect.width > 0f &&
                         (x.resolvedStyle.whiteSpace == WhiteSpace.Normal || x.resolvedStyle.whiteSpace == WhiteSpace.PreWrap) &&
                         x.name != k_FixedBox))
            {
                var wanted = text.MeasureTextSize(text.text, text.contentRect.width, VisualElement.MeasureMode.Exactly, 0f,
                    VisualElement.MeasureMode.Undefined).y;
                Assert.LessOrEqual(wanted, text.contentRect.height + 1f, w + $"texte entier dans son cadre ({text.name})");
            }

            // The colliders, in document units.
            var body = pc.Body;
            var handle = pc.Handle;
            var cw = card.worldBound;
            var rw = row.worldBound;
            Assert.IsTrue(body.enabled && handle.enabled, w + "colliders allumés");
            Assert.AreEqual(cw.center.x, body.center.x, 1e-3f, w + "corps x");
            Assert.AreEqual(cw.center.y, body.center.y, 1e-3f, w + "corps y");
            Assert.AreEqual(cw.width, body.size.x, 1e-3f, w + "corps largeur");
            Assert.AreEqual(cw.height, body.size.y, 1e-3f, w + "corps hauteur");
            var dt = pc.transform;
            var hc = dt.InverseTransformPoint(handle.transform.TransformPoint(handle.center));
            var hs = dt.InverseTransformVector(handle.transform.TransformVector(handle.size));
            var unitsPerPx = root.worldBound.width / root.layout.width;
            var hw = Mathf.Min(rw.width, 500f * unitsPerPx);
            Assert.AreEqual(rw.center.x, hc.x, 1e-3f, w + "poignée x");
            Assert.AreEqual(rw.center.y, hc.y, 1e-3f, w + "poignée y");
            Assert.AreEqual(rw.height, Mathf.Abs(hs.y), 1e-3f, w + "poignée hauteur");
            Assert.AreEqual(hw, Mathf.Abs(hs.x), 1e-3f, w + "poignée largeur");

            // Real raycasts through the panel (from far enough: a ray starting inside a collider does not hit it).
            Physics.SyncTransforms();
            string Hit(float x, float y)
            {
                var p = dt.TransformPoint(new Vector3(x, y, 0f));
                var f = dt.forward;
                var hits = Physics.RaycastAll(p - f * 50f, f, 100f, ~0, QueryTriggerInteraction.Collide);
                return hits.Any(h => h.collider == handle) ? "poignée" : hits.Any(h => h.collider == body) ? "corps" : "rien";
            }
            const float m = 0.03f;
            Assert.AreEqual("poignée", Hit(rw.center.x, rw.center.y), w + "tir sur la barre");
            Assert.AreEqual("poignée", Hit(rw.center.x, rw.yMin + m), w + "tir en bas de la rangée");
            Assert.AreEqual("rien", Hit(rw.center.x, rw.yMin - m), w + "tir sous la rangée");
            Assert.AreEqual("corps", Hit(rw.center.x, rw.yMax + m), w + "tir juste au-dessus de la barre");
            Assert.AreEqual("poignée", Hit(rw.center.x - hw / 2f + m, rw.center.y), w + "bord gauche de la poignée");
            Assert.AreEqual("poignée", Hit(rw.center.x + hw / 2f - m, rw.center.y), w + "bord droit de la poignée");
            Assert.AreEqual("corps", Hit(cw.center.x, cw.center.y), w + "centre de la carte");
            Assert.AreEqual("rien", Hit(cw.xMax + m, cw.center.y), w + "à côté de la carte");
        }
    }
}
