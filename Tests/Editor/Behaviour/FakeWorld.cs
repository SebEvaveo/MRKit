using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour.Tests
{
    sealed class FakeWorld : IUnitWorld
    {
        public readonly Dictionary<string, Vector3> Points = new();
        public readonly HashSet<string> Items = new();

        public bool TryResolve(in Target target, UnitContext unit, System.Random rng, out Vector3 position)
        {
            var key = target.Kind == TargetKind.AssignedZone ? unit.AssignedZone ?? "" : target.Name ?? "";
            return Points.TryGetValue(key, out position);
        }

        public bool Has(UnitContext unit, string itemId) => Items.Contains(itemId);

        public readonly Dictionary<string, List<Vector3>> Routes = new();
        public readonly Dictionary<string, Vector3> Units = new();
        public Vector3? Threat;

        public bool TryGetRoute(string name, out IReadOnlyList<Vector3> points)
        {
            var found = Routes.TryGetValue(name ?? "", out var list);
            points = list;
            return found;
        }

        public bool TryGetUnitPosition(in Target target, UnitContext self, out Vector3 position) =>
            Units.TryGetValue(target.Name ?? "", out position);

        public bool TryRandomPointNear(Vector3 center, float radius, System.Random rng, out Vector3 position)
        {
            var angle = (float)rng.NextDouble() * Mathf.PI * 2f;
            var dist = (float)rng.NextDouble() * radius;
            position = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist;
            return true;
        }

        public bool TryGetThreat(Vector3 position, float radius, out Vector3 threat)
        {
            threat = Threat ?? default;
            return Threat.HasValue && (Threat.Value - position).sqrMagnitude <= radius * radius;
        }

        // Zone job / haul: scripted answers and a log of what the steps asked.
        public bool CanStartWork = true;
        public float WorkSeconds = 2f;
        public readonly List<string> Calls = new();
        public bool CanPlanHaul = true;
        public bool PickupExists = true;
        public bool StillCarried = true;
        public Vector3 HaulPickup = new(1, 0, 0);
        public Vector3 HaulDestination = new(0, 0, 3);

        public bool TryStartWork(UnitContext unit, out float seconds)
        {
            seconds = WorkSeconds;
            Calls.Add("start");
            return CanStartWork;
        }

        public void SetWorkProgress(UnitContext unit, float progress) { }
        public void FinishWork(UnitContext unit) => Calls.Add("finish");
        public void AbortWork(UnitContext unit) => Calls.Add("abort");

        public bool TryPlanHaul(UnitContext unit)
        {
            Calls.Add("plan");
            return CanPlanHaul;
        }

        public bool TryGetHaulPickup(UnitContext unit, out Vector3 position)
        {
            position = HaulPickup;
            return PickupExists;
        }

        public bool TryPickUp(UnitContext unit, out Vector3 destination)
        {
            Calls.Add("pickup");
            destination = HaulDestination;
            return true;
        }

        public bool DropOff(UnitContext unit)
        {
            Calls.Add("dropoff");
            return StillCarried;
        }

        public void CancelHaul(UnitContext unit) => Calls.Add("cancel");

        static readonly List<Object> s_Created = new();

        public static void Cleanup()
        {
            foreach (var o in s_Created)
                if (o != null)
                    Object.DestroyImmediate(o);
            s_Created.Clear();
        }

        public static BehaviourProfile Profile(params BehaviourStep[] steps)
        {
            var profile = ScriptableObject.CreateInstance<BehaviourProfile>();
            s_Created.Add(profile);
            profile.Steps.AddRange(steps);
            return profile;
        }

        public UnitContext Unit(uint seed = 1) => new() { World = this, Seed = seed };
    }
}
