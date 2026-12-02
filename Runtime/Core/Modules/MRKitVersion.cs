namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>Version du socle. « 0.0.0 » = non versionné, jusqu'au paquet (plan 6, lu dans package.json).</summary>
    public static class MRKitVersion
    {
        public static string Current => "0.0.0";

        public static bool Unversioned => Current == "0.0.0";
    }
}
