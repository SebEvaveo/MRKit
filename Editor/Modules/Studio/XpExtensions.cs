using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Editor
{
    /// <summary>Marks the editor extension of one XP (<see cref="IXpEditorExtension"/>), found by its id.</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class XpEditorExtensionAttribute : Attribute
    {
        public XpEditorExtensionAttribute(string xpId) => XpId = xpId;
        public string XpId { get; }
    }

    /// <summary>
    /// What an XP tells the kit's tools without the kit knowing the XP: which prefab to bake, what may be baked, and
    /// what the optimisation actions must never touch (moving objects, UI, objects shown or hidden by script…).
    /// </summary>
    public interface IXpEditorExtension
    {
        /// <summary>Prefab to bake; null = the board of the XP's definition.</summary>
        string BakePrefab { get; }
        /// <summary>Lightmap folder; null = "&lt;prefab&gt;_Lighting" next to it.</summary>
        string BakeOutFolder { get; }
        /// <summary>May this renderer receive a lightmap (after the kit's own rules)?</summary>
        bool MayBake(Renderer r);
        /// <summary>May an optimisation action (merge, hide, material swap) touch this renderer?</summary>
        bool MayTouch(Renderer r);
        /// <summary>Called on the temporary instance before the bake.</summary>
        void PrepareBake(GameObject instance);
    }

    public static class XpEditorExtensions
    {
        /// <summary>The extension declared for <paramref name="xpId"/>, or null.</summary>
        public static IXpEditorExtension For(string xpId)
        {
            if (string.IsNullOrEmpty(xpId))
                return null;
            foreach (var type in TypeCache.GetTypesWithAttribute<XpEditorExtensionAttribute>())
            {
                foreach (XpEditorExtensionAttribute a in type.GetCustomAttributes(typeof(XpEditorExtensionAttribute), false))
                {
                    if (a.XpId == xpId && typeof(IXpEditorExtension).IsAssignableFrom(type) && !type.IsAbstract)
                        return (IXpEditorExtension)Activator.CreateInstance(type);
                }
            }
            return null;
        }

        /// <summary>The kit's rule (opaque, not under an Animator) and the XP's.</summary>
        public static bool MayTouch(IXpEditorExtension extension, Renderer r)
        {
            if (r == null || r.GetComponentInParent<Animator>(true) != null)
                return false;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null || m.renderQueue >= (int)RenderQueue.AlphaTest + 50)
                    return false;
            }
            return extension == null || extension.MayTouch(r);
        }

        /// <summary>"ERREUR …" while Unity builds a player (nothing may change then), otherwise null.</summary>
        public static string BusyReason() =>
            BuildPipeline.isBuildingPlayer ? "ERREUR un build est en cours : réessayer après" : null;
    }
}
