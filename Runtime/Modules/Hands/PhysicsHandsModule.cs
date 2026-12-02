using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Hands
{
    /// <summary>Module « Hands.Physics » : instancie le prefab des mains physiques sous <see cref="MRHost.Root"/>, sans étape.</summary>
    public sealed class PhysicsHandsModule : IMRModule
    {
        public const string ModuleId = "Hands.Physics";

        readonly PhysicsHandsConfig m_Config;

        public PhysicsHandsModule(PhysicsHandsConfig config) => m_Config = config;

        public string Id => ModuleId;

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            var prefab = m_Config?.Prefab;
            if (prefab == null) return;
            var parent = ctx.TryGet<MRHost>(out var host) && host.Root != null ? host.Root.transform : null;
            Object.Instantiate(prefab, parent).name = prefab.name;
        }
    }
}
