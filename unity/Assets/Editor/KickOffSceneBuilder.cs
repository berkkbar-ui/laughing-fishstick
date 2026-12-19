#if FOOTBALL_READY
using System;
using System.IO;
using System.Linq;
using FootballSim.Unity;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class KickOffSceneBuilder
{
    const string Output = "Assets/Generated/";
    const string Scene = Output + "KickOff.unity";
    static KickOffSceneBuilder()
    {
        EditorApplication.delayCall += () =>
        {
            if (!Application.isBatchMode && !File.Exists(Scene) && !EditorApplication.isPlayingOrWillChangePlaymode)
                Build();
        };
    }

    static T Store<T>(T data, string file)
        where T : ScriptableObject
    {
        var old = AssetDatabase.LoadAssetAtPath<T>(Output + file);
        if (old)
        {
            Object.DestroyImmediate(data);
            return old;
        }

        AssetDatabase.CreateAsset(data, Output + file);
        return data;
    }

    static GameObject Model(string name)
    {
        var path = "Assets/Models/" + name + ".glb";
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!model)
            throw new InvalidOperationException("glTFast could not import " + path);
        var instance = Object.Instantiate(model);
        instance.name = name;
        return instance;
    }

    static void Lighting()
    {
        var renderer = Store(ScriptableObject.CreateInstance<UniversalRendererData>(), "Forward.asset");
        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Output + "Match.asset");
        if (!pipeline)
        {
            pipeline = UniversalRenderPipelineAsset.Create(renderer);
            pipeline.msaaSampleCount = 4;
            pipeline.shadowDistance = 90;
            AssetDatabase.CreateAsset(pipeline, Output + "Match.asset");
        }

        GraphicsSettings.defaultRenderPipeline = pipeline;
        QualitySettings.renderPipeline = pipeline;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.68f, .77f, .9f);
        RenderSettings.ambientEquatorColor = new Color(.45f, .47f, .52f);
        RenderSettings.ambientGroundColor = new Color(.18f, .24f, .19f);
        var sun = new GameObject("West stand • key").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1, .92f, .81f);
        sun.intensity = 1.75f;
        sun.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(46, -38, 0);
        RenderSettings.sun = sun;
        foreach (int x in new[]
        {
            -56,
            56
        }

        )
            foreach (int z in new[]
            {
                -37,
                37
            }

            )
            {
                var flood = new GameObject("Flood").AddComponent<Light>();
                flood.type = LightType.Spot;
                flood.range = 110;
                flood.spotAngle = 89;
                flood.intensity = 550;
                flood.color = new Color(.72f, .83f, 1);
                flood.transform.position = new Vector3(x, 26, z);
                flood.transform.LookAt(Vector3.zero);
            }
    }

    static void Hud(GameObject root)
    {
        string theme = Output + "Match.tss";
        File.WriteAllText(theme, "@import url(\"unity-theme://default\");\n");
        AssetDatabase.ImportAsset(theme);
        var panel = Store(ScriptableObject.CreateInstance<PanelSettings>(), "Hud.asset");
        panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(theme);
        panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        panel.referenceResolution = new Vector2Int(1600, 900);
        panel.match = .8f;
        EditorUtility.SetDirty(panel);
        root.AddComponent<UIDocument>().panelSettings = panel;
    }

    static void Squad(KickOff game)
    {
        var model = Model("Player");
        if (!model.GetComponentsInChildren<Transform>(true).Any(t => t.name == "ThighL") || model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length == 0)
            throw new InvalidOperationException("Player GLB needs its armature and skin");
        var athlete = model.AddComponent<Athlete>();
        var marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        marker.name = "Control indicator";
        Object.DestroyImmediate(marker.GetComponent<Collider>());
        marker.transform.SetParent(model.transform, false);
        marker.transform.localPosition = Vector3.up * 2.12f;
        marker.transform.localScale = new Vector3(.45f, .045f, .45f);
        athlete.marker = marker.transform;
        game.athletes = new Athlete[22];
        var world = new FootballSim.Match();
        for (int i = 0; i < 22; i++)
        {
            string name = (i < 11 ? "Home" : "Away") + (i % 11 + 1).ToString("00");
            string path = Output + name + ".prefab";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Output + name + ".mat");
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                mat.color = i < 11 ? Color.cyan : Color.yellow;
                AssetDatabase.CreateAsset(mat, Output + name + ".mat");
            }

            marker.GetComponent<Renderer>().sharedMaterial = mat;
            marker.SetActive(false);
            model.name = name;
            var prefab = PrefabUtility.SaveAsPrefabAsset(model, path);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            game.athletes[i] = instance.GetComponent<Athlete>();
            var pos = world.Players[i].P;
            instance.transform.position = new Vector3(pos.X, 0, pos.Y);
        }

        Object.DestroyImmediate(model);
    }

    [MenuItem("Football/Build Complete KickOff Scene")]
    public static void Build()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        if (!AssetDatabase.IsValidFolder("Assets/Generated"))
            AssetDatabase.CreateFolder("Assets", "Generated");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Lighting();
        foreach (string name in new[]
        {
            "Pitch",
            "Goals",
            "Stadium"
        }

        )
        {
            var scenery = Model(name);
            foreach (var item in scenery.GetComponentsInChildren<Transform>())
                item.gameObject.isStatic = true;
        }

        var root = new GameObject("Kick Off");
        Hud(root);
        var game = root.AddComponent<KickOff>();
        game.sound = root.AddComponent<MatchAudio>();
        game.ball = Model("Ball").transform;
        game.ball.position = Vector3.up * .11f;
        Squad(game);
        var camera = new GameObject("Main Camera").AddComponent<Camera>();
        camera.tag = "MainCamera";
        camera.nearClipPlane = .1f;
        camera.farClipPlane = 250;
        camera.gameObject.AddComponent<AudioListener>();
        camera.gameObject.AddComponent<CinemachineBrain>();
        camera.transform.position = new Vector3(0, 29, -38);
        camera.transform.LookAt(Vector3.zero);
        game.rigs = new CinemachineCamera[3];
        string[] labels =
        {
            "BROADCAST",
            "TELE",
            "PRO"
        };
        for (int i = 0; i < 3; i++)
        {
            var rig = new GameObject(labels[i]).AddComponent<CinemachineCamera>();
            rig.Priority = i == 0 ? 20 : 0;
            rig.transform.SetPositionAndRotation(camera.transform.position, camera.transform.rotation);
            var lens = rig.Lens;
            lens.FieldOfView = i == 2 ? 60 : 43;
            rig.Lens = lens;
            game.rigs[i] = rig;
        }

        if (!EditorSceneManager.SaveScene(scene, Scene))
            throw new IOException(Scene);
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(Scene, true)
        };
        AssetDatabase.SaveAssets();
        Debug.Log("Kick Off scene assembled. Press Play.");
    }
}
#endif
