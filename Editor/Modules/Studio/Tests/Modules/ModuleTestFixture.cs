using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Editor.Tests
{
    public enum FakeMode { Slow, Fast }

    /// <summary>Étape factice : id, phase, sorties.</summary>
    public sealed class FakeModuleStep : IStartupStep
    {
        public FakeModuleStep(string id, StartupPhase phase, params string[] exits)
        {
            Id = id;
            Phase = phase;
            Exits = exits.Select(e => new StepExit(e, e)).ToArray();
        }

        public string Id { get; }
        public StartupPhase Phase { get; }
        public IReadOnlyList<StepExit> Exits { get; }
        public void Begin(StepHandle handle) { }
        public void Tick(float dt) { }
        public void TakeExit(string exitId) { }
    }

    /// <summary>Module factice qui ajoute les étapes données, ou lève si <c>Throws</c>.</summary>
    public sealed class FakeModule : IMRModule
    {
        readonly IStartupStep[] m_Steps;
        readonly string m_Throws;

        public FakeModule(string id, string throws, params IStartupStep[] steps)
        {
            Id = id;
            m_Throws = throws;
            m_Steps = steps;
        }

        public string Id { get; }

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {
            if (m_Throws != null) throw new InvalidOperationException(m_Throws);
            foreach (var s in m_Steps) steps.Add(s);
        }
    }

    [Serializable]
    public sealed class FakeAConfig : ModuleConfig
    {
        [SerializeField] int m_Count = 3;
        [SerializeField] float m_Speed = 1f;
        [SerializeField] bool m_On;
        [SerializeField] FakeMode m_Mode;
        [SerializeField] string m_Label = "a";
        [SerializeField] UnityEngine.Object m_Asset;

        public static int Current = 1;
        public static string ValidateError;

        public int Count => m_Count;
        public float Speed => m_Speed;
        public bool On => m_On;
        public FakeMode Mode => m_Mode;
        public string Label => m_Label;
        public UnityEngine.Object Asset => m_Asset;
        public override string ModuleId => "Fake.A";
        public override int CurrentVersion => Current;
        public override string Validate() => ValidateError;
        public override IMRModule CreateModule() =>
            new FakeModule(ModuleId, null, new FakeModuleStep("fa", StartupPhase.Content, "go", "skip"));
    }

    [Serializable]
    public sealed class FakeBConfig : ModuleConfig
    {
        public static string Throws;
        public override string ModuleId => "Fake.B";
        public override int CurrentVersion => 1;
        public override IMRModule CreateModule() =>
            new FakeModule(ModuleId, Throws, new FakeModuleStep("fb", StartupPhase.Space, "retry", "solo"));
    }

    [Serializable]
    public sealed class FakeCConfig : ModuleConfig
    {
        public override string ModuleId => "Fake.C";
        public override int CurrentVersion => 1;
        public override IMRModule CreateModule() =>
            new FakeModule(ModuleId, null, new FakeModuleStep("fc", StartupPhase.Permissions, "ok"));
    }

    [Serializable]
    public sealed class FakeXConfig : ModuleConfig
    {
        public override string ModuleId => "Fake.X";
        public override int CurrentVersion => 1;
        public override IMRModule CreateModule() => new FakeModule(ModuleId, null);
    }

    [Serializable]
    public sealed class FakeYConfig : ModuleConfig
    {
        public override string ModuleId => "Fake.Y";
        public override int CurrentVersion => 1;
        public override IMRModule CreateModule() => new FakeModule(ModuleId, null);
    }

    /// <summary>Paquets factices : ensemble installé, file d'installation, erreur.</summary>
    sealed class FakePackages : IPackageGateway
    {
        public readonly Dictionary<string, string> Installed = new();
        public readonly List<string> InstallCalls = new();
        public bool Busy { get; set; }
        public string LastError { get; set; }

        public bool IsInstalled(string name, string minVersion) =>
            Installed.TryGetValue(name, out var v) && PackageManagerGateway.CompareVersions(v, minVersion) >= 0;

        public string InstalledVersion(string name) => Installed.TryGetValue(name, out var v) ? v : null;

        public string InstallThrows;

        public void Install(IReadOnlyList<string> packageIds)
        {
            if (InstallThrows != null) throw new InvalidOperationException(InstallThrows);
            InstallCalls.AddRange(packageIds);
        }
    }

    /// <summary>
    /// Fiche temporaire (asset sous <see cref="XpTestRoot.Path"/>) et catalogue factice en mémoire :
    /// A requiert B, B requiert C ; X et Y se requièrent l'un l'autre.
    /// </summary>
    abstract class ModuleTestFixture
    {
        protected ExperienceDefinition Def;
        protected FakePackages Packages;
        protected List<ModuleDescriptor> Descriptors;
        bool m_CreatedXps;
        Func<IReadOnlyList<ModuleDescriptor>> m_SavedDescriptors;
        IPackageGateway m_SavedPackages;

        protected static ModuleDescriptor Descriptor(string id, Type config, ModuleCategory category, string[] requires = null,
            PackageRequirement[] packages = null, bool obsolete = false, string description = null, string[] keywords = null)
        {
            var d = ScriptableObject.CreateInstance<ModuleDescriptor>();
            d.SetForTest(id, id.Replace("Fake.", "Faux "), category, config?.FullName ?? "No.Such.Config");
            d.SetRequirementsForTest(requires, packages, obsolete, description, keywords);
            return d;
        }

        protected static PackageRequirement Package(string name, string min) => new() { Name = name, MinVersion = min };

        [NUnit.Framework.SetUp]
        public void BaseSetUp()
        {
            FakeAConfig.Current = 1;
            FakeAConfig.ValidateError = null;
            FakeBConfig.Throws = null;
            SessionState.EraseString(PendingModuleAdd.Key);
            m_CreatedXps = XpTestRoot.Begin();
            if (!AssetDatabase.IsValidFolder("Assets/XPs")) AssetDatabase.CreateFolder("Assets", "XPs");
            if (!AssetDatabase.IsValidFolder(XpTestRoot.Path)) AssetDatabase.CreateFolder("Assets/XPs", "__TestXp");
            Def = ScriptableObject.CreateInstance<ExperienceDefinition>();
            Def.SetForTest("TestXp", null);
            Def.ReplaceModules(null, null, 1);
            AssetDatabase.CreateAsset(Def, XpTestRoot.Path + "/TestXp.asset");
            Descriptors = new List<ModuleDescriptor>
            {
                Descriptor("Fake.A", typeof(FakeAConfig), ModuleCategory.Content, new[] { "Fake.B" }),
                Descriptor("Fake.B", typeof(FakeBConfig), ModuleCategory.Space, new[] { "Fake.C" }),
                Descriptor("Fake.C", typeof(FakeCConfig), ModuleCategory.Platform),
                Descriptor("Fake.X", typeof(FakeXConfig), ModuleCategory.Tools, new[] { "Fake.Y" }),
                Descriptor("Fake.Y", typeof(FakeYConfig), ModuleCategory.Tools, new[] { "Fake.X" }),
            };
            m_SavedDescriptors = XpModules.Descriptors;
            m_SavedPackages = XpModules.Packages;
            XpModules.Descriptors = () => Descriptors;
            Packages = new FakePackages();
            XpModules.Packages = Packages;
        }

        [NUnit.Framework.TearDown]
        public void BaseTearDown()
        {
            XpModules.Descriptors = m_SavedDescriptors;
            XpModules.Packages = m_SavedPackages;
            SessionState.EraseString(PendingModuleAdd.Key);
            foreach (var d in Descriptors) UnityEngine.Object.DestroyImmediate(d);
            XpTestRoot.End(m_CreatedXps);
        }

        protected ModuleConfig Config(string id) => Def.Modules.FirstOrDefault(m => m != null && m.ModuleId == id);

        protected string Ids() => string.Join(",", Def.Modules.Select(m => m.ModuleId + (m.Enabled ? "" : "(off)")));
    }
}
