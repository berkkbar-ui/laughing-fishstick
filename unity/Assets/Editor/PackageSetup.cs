#if !FOOTBALL_READY
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;
using System.Linq;

// UPM owns the manifest. Resume after domain reload if package installation recompiles scripts.
[InitializeOnLoad]
public static class PackageSetup
{
    static AddAndRemoveRequest request;
    static readonly string[] Dependencies =
    {
        "com.unity.inputsystem@1.14.2",
        "com.unity.cinemachine@3.1.3",
        "com.unity.render-pipelines.universal@17.3.0",
        "com.unity.cloud.gltfast@6.7.1",
        "com.unity.modules.audio@1.0.0",
        "com.unity.modules.uielements@1.0.0",
        "com.unity.modules.physics@1.0.0",
        "com.unity.modules.animation@1.0.0"
    };
    static PackageSetup() => EditorApplication.delayCall += Resolve;
    static void Resolve()
    {
        var loaded = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Select(p => p.name).ToArray();
        var missing = Dependencies.Where(d => !loaded.Contains(d.Split('@')[0])).ToList();
        if (!loaded.Contains("com.football.sim"))
            missing.Add("file:../../src/FootballSim.Core");
        if (missing.Count == 0)
        {
            Enable();
            return;
        }

        request = Client.AddAndRemove(missing.ToArray(), new string[0]);
        EditorApplication.update += Wait;
    }

    static void Wait()
    {
        if (!request.IsCompleted)
            return;
        EditorApplication.update -= Wait;
        if (request.Status == StatusCode.Failure)
        {
            Debug.LogError(request.Error.message);
            return;
        }

        Enable();
    }

    static void Enable()
    {
        var target = NamedBuildTarget.Standalone;
        string symbols = PlayerSettings.GetScriptingDefineSymbols(target);
        PlayerSettings.SetScriptingDefineSymbols(target, symbols + ";FOOTBALL_READY");
    }
}
#endif
