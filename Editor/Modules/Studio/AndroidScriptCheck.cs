using UnityEditor;
using UnityEditor.Build.Player;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Compiles the scripts for Android without building: the <c>#if UNITY_ANDROID &amp;&amp; !UNITY_EDITOR</c>
    /// code (permissions, Wi-Fi Aware plugin) is never compiled by the Editor, so it can only break at build time.
    /// </summary>
    public static class AndroidScriptCheck
    {
        [MenuItem("MRKit/Check Android scripts compile")]
        public static void Run()
        {
            var settings = new ScriptCompilationSettings { target = BuildTarget.Android, group = BuildTargetGroup.Android };
            var result = PlayerBuildInterface.CompilePlayerScripts(settings, "Temp/AndroidScriptCheck");
            if (result.assemblies == null || result.assemblies.Count == 0)
                Debug.LogError("Android script check: compilation FAILED (see the errors above).");
            else
                Debug.Log($"Android script check: OK, {result.assemblies.Count} assemblies compiled for Android.");
        }
    }
}
