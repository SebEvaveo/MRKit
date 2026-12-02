using System.Collections.Generic;
using Evaveo.MRKit.Lighting.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Lighting.Tests
{
    /// <summary>
    /// Matching of a scene's baked renderers to a prefab's (SceneLightmapHarvest): by sibling path, checked by mesh,
    /// lightmaps renumbered from 0 in order of use.
    /// </summary>
    public sealed class SceneLightmapHarvestTests
    {
        readonly List<Object> m_Made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in m_Made)
                Object.DestroyImmediate(o);
            m_Made.Clear();
        }

        Mesh MakeMesh(string name)
        {
            var m = new Mesh { name = name };
            m_Made.Add(m);
            return m;
        }

        GameObject Node(string name, Transform parent, Mesh mesh = null)
        {
            var go = new GameObject(name);
            if (parent == null)
                m_Made.Add(go);
            else
                go.transform.SetParent(parent, false);
            if (mesh != null)
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>();
            }
            return go;
        }

        static List<SceneLightmapHarvest.Entry> Entries(params (string path, Mesh mesh, int map, float s)[] e)
        {
            var list = new List<SceneLightmapHarvest.Entry>();
            foreach (var (path, mesh, map, s) in e)
                list.Add(new SceneLightmapHarvest.Entry { Path = path, Mesh = mesh, Lightmap = map, ScaleOffset = new Vector4(s, s, 0f, 0f) });
            return list;
        }

        [Test]
        public void Match_FindsRenderersBySiblingPath_EvenWithRepeatedNames()
        {
            var leg = MakeMesh("leg");
            var root = Node("Room", null);
            var table = Node("Table", root.transform);
            var a = Node("Leg", table.transform, leg);
            var b = Node("Leg", table.transform, leg);

            var used = new List<int>();
            var slots = SceneLightmapHarvest.Match(root.transform, Entries(("0/0", leg, 3, 0.1f), ("0/1", leg, 3, 0.2f)), used, out var missing);

            Assert.AreEqual(0, missing);
            Assert.AreEqual(2, slots.Length);
            Assert.AreSame(a.GetComponent<MeshRenderer>(), slots[0].Renderer);
            Assert.AreSame(b.GetComponent<MeshRenderer>(), slots[1].Renderer);
            Assert.AreEqual(0.2f, slots[1].ScaleOffset.x, 1e-6f);
        }

        [Test]
        public void Match_RenumbersLightmapsInOrderOfUse()
        {
            var m = MakeMesh("m");
            var root = Node("Room", null);
            Node("A", root.transform, m);
            Node("B", root.transform, m);
            Node("C", root.transform, m);

            var used = new List<int>();
            var slots = SceneLightmapHarvest.Match(root.transform, Entries(("0", m, 5, 1f), ("1", m, 2, 1f), ("2", m, 5, 1f)), used, out _);

            CollectionAssert.AreEqual(new[] { 5, 2 }, used);
            Assert.AreEqual(0, slots[0].Lightmap);
            Assert.AreEqual(1, slots[1].Lightmap);
            Assert.AreEqual(0, slots[2].Lightmap);
        }

        [Test]
        public void Match_SkipsMissingObjectsAndOtherMeshes()
        {
            var m = MakeMesh("m");
            var other = MakeMesh("other");
            var root = Node("Room", null);
            Node("A", root.transform, other);

            var used = new List<int>();
            var slots = SceneLightmapHarvest.Match(root.transform, Entries(("0", m, 0, 1f), ("4", m, 0, 1f)), used, out var missing);

            Assert.AreEqual(0, slots.Length);
            Assert.AreEqual(2, missing);
            Assert.AreEqual(0, used.Count);
        }

        [Test]
        public void Collect_KeepsOnlyRenderersWithASceneLightmap()
        {
            var m = MakeMesh("m");
            var root = Node("Room", null);
            Node("Baked", root.transform, m).GetComponent<MeshRenderer>().lightmapIndex = 0;
            Node("Dynamic", root.transform, m).GetComponent<MeshRenderer>().lightmapIndex = -1;
            Node("Stale", root.transform, m).GetComponent<MeshRenderer>().lightmapIndex = 7;

            var entries = SceneLightmapHarvest.Collect(root.transform, 1);

            Assert.AreEqual(1, entries.Count);
            Assert.AreEqual("0", entries[0].Path);
        }
    }
}
