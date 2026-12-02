using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;

namespace Evaveo.MRKit.Editor
{
    /// <summary><see cref="IPackageGateway"/> réel : <c>UnityEditor.PackageManager.Client</c>.</summary>
    internal sealed class PackageManagerGateway : IPackageGateway
    {
        AddAndRemoveRequest m_Request;

        public bool IsInstalled(string name, string minVersion)
        {
            var installed = InstalledVersion(name);
            return installed != null && CompareVersions(installed, minVersion) >= 0;
        }

        public string InstalledVersion(string name) =>
            UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()
                .FirstOrDefault(p => p.name == name)?.version;

        public bool Busy => m_Request != null && !m_Request.IsCompleted;

        public void Install(IReadOnlyList<string> packageIds) =>
            m_Request = Client.AddAndRemove(packageIds.ToArray(), null);

        public string LastError =>
            m_Request != null && m_Request.IsCompleted && m_Request.Status == StatusCode.Failure
                ? m_Request.Error?.message ?? "échec sans message"
                : null;

        /// <summary>Compare deux versions « a.b.c[-x] » nombre par nombre ; une version vide vaut toutes les autres.</summary>
        internal static int CompareVersions(string a, string b)
        {
            if (string.IsNullOrEmpty(b) || string.IsNullOrEmpty(a)) return 0;
            int[] Parse(string v) => v.Split('-', '+')[0].Split('.')
                .Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
            var x = Parse(a);
            var y = Parse(b);
            for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                var c = (i < x.Length ? x[i] : 0).CompareTo(i < y.Length ? y[i] : 0);
                if (c != 0) return c;
            }
            return 0;
        }
    }
}
