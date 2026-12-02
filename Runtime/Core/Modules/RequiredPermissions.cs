using System.Collections.Generic;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Autorisations Android que les modules demandent au démarrage (étape « permissions », par PermissionQueue).
    /// Enregistré par le socle dans le <see cref="MRContext"/> avant les Install.
    /// </summary>
    public sealed class RequiredPermissions
    {
        readonly List<string> m_All = new();

        public IReadOnlyList<string> All => m_All;

        public void Add(string androidPermission)
        {
            if (!string.IsNullOrEmpty(androidPermission) && !m_All.Contains(androidPermission)) m_All.Add(androidPermission);
        }
    }
}
