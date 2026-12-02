using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class S25_SceneBuilder
{
    const string Dir = "Assets/S25";
    public const string ScenePath = Dir + "/S25_Landscape.unity";
    const string SrcScene = "Assets/S23/S23_Landscape.unity";
    const string ProbeTexPath = Dir + "/S25_Landscape_ReflectionProbe.exr";
    const string CourseDir = "Assets/S25_Reflection_Decal_Raymarching";

    [MenuItem("CG/S25/Build Landscape Scene")]
    static void BuildMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Build();
    }

    public static void Build()
    {
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets", "S25");
        if (File.Exists(ScenePath)) AssetDatabase.DeleteAsset(ScenePath);
        AssetDatabase.CopyAsset(SrcScene, ScenePath);
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        var shot = Find(scene, "ShotCamera");
        if (shot != null) shot.gameObject.SetActive(false);

        var root = new GameObject("S25").transform;

        var pav = Find(scene, "Pavilion");
        Bounds pb = pav != null ? Encapsulate(pav) : new Bounds(new Vector3(0, 2, 2), new Vector3(8, 4, 8));
        var probeGo = new GameObject("Reflection Probe");
        probeGo.transform.SetParent(root);
        probeGo.transform.position = new Vector3(pb.center.x, 0.5f, pb.min.z - 2.0f);
        var probe = probeGo.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Custom;
        probe.resolution = 512;

        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            var go = r.gameObject;
            var flags = GameObjectUtility.GetStaticEditorFlags(go);
            GameObjectUtility.SetStaticEditorFlags(go, flags | StaticEditorFlags.ReflectionProbeStatic);
        }
        probe.boxProjection = true;
        probe.size = new Vector3(pb.size.x + 12f, 12f, pb.size.z + 10f);
        probe.center = new Vector3(0, 3.5f, pb.extents.z + 2.0f);
        probe.importance = 1;
        probe.blendDistance = 0.1f;

        var puddle = Spawner(root, "DecalSpawner_Puddle", WaterPuddlePrefab(), false);
        var brush = Spawner(root, "DecalSpawner_Brush", CourseDir + "/Decal_Brush.prefab", true);

        var ground = Find(scene, "Plane");
        if (ground != null)
        {
            if (ground.GetComponent<Collider>() == null) ground.gameObject.AddComponent<MeshCollider>();
            var click = ground.gameObject.AddComponent<Trigger_OnClickSurface>();
            click.OnClick = new UnityEvent<Vector3, Vector3>();
            UnityEventTools.AddPersistentListener(click.OnClick, puddle.SpawnAt);

            var drag = ground.gameObject.AddComponent<Trigger_OnDragSurface>();
            drag.Spacing = 0.15f;
            drag.OnDrag = new UnityEvent<Vector3, Vector3>();
            drag.OnDragEnd = new UnityEvent();
            UnityEventTools.AddPersistentListener(drag.OnDrag, brush.SpawnAt);
            UnityEventTools.AddPersistentListener(drag.OnDragEnd, brush.EndPath);
        }
        else Debug.LogWarning("[S25] 바닥(Plane)을 찾지 못함");

        var sample = (GameObject)PrefabUtility.InstantiatePrefab(puddle.DecalPrefab);
        sample.name = "Decal_Puddle_Sample";
        sample.transform.SetParent(root);
        sample.transform.SetPositionAndRotation(new Vector3(pb.center.x, 0f, pb.min.z - 1.2f),
                                                Quaternion.LookRotation(Vector3.down, Vector3.forward));

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        if (Lightmapping.BakeReflectionProbe(probe, ProbeTexPath))
        {
            AssetDatabase.ImportAsset(ProbeTexPath);
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(ProbeTexPath);
            probe.customBakedTexture = cube;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = cube;
            RenderSettings.reflectionIntensity = 1f;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        else Debug.LogWarning("[S25] Reflection Probe Bake 실패");

        Debug.Log("[S25] 씬 생성 완료: " + ScenePath);
    }

    public const string ShieldScenePath = Dir + "/S25_Shield.unity";
    const string ShieldSrcScene = "Assets/S24_AlphaBlending/S24_Shield_Finish.unity";
    const string CourseShieldMat = "Assets/S24_AlphaBlending/Mat_SG_Shield.mat";
    const string MissionGraph = Dir + "/SG_S25_Shield.shadergraph";

    [MenuItem("CG/S25/Build Shield Scene")]
    static void BuildShieldMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildShield();
    }

    public static void BuildShield()
    {
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets", "S25");
        var graph = AssetDatabase.LoadAssetAtPath<Shader>(MissionGraph);
        var courseMat = AssetDatabase.LoadAssetAtPath<Material>(CourseShieldMat);
        if (graph == null || courseMat == null) { Debug.LogError("[S25] 실드 그래프/재질을 찾지 못함"); return; }

        var matOriginal = ShieldMat("Mat_S25_Shield_Original", courseMat.shader, courseMat, courseMat.GetFloat("_Opacity"));
        var matA = ShieldMat("Mat_S25_Shield_MissionA", graph, courseMat, 0f);
        var matB = ShieldMat("Mat_S25_Shield_MissionB", graph, courseMat, courseMat.GetFloat("_Opacity"));
        AssetDatabase.SaveAssets();

        if (File.Exists(ShieldScenePath)) AssetDatabase.DeleteAsset(ShieldScenePath);
        AssetDatabase.CopyAsset(ShieldSrcScene, ShieldScenePath);
        var scene = EditorSceneManager.OpenScene(ShieldScenePath, OpenSceneMode.Single);

        var shield = Find(scene, "Shield");
        if (shield == null) { Debug.LogError("[S25] Shield를 찾지 못함"); return; }
        Vector3 c = shield.position;
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var b = Object.Instantiate(shield.gameObject, shield.parent);
        var a = Object.Instantiate(shield.gameObject, shield.parent);
        Setup(shield.gameObject, "Shield_Original", c + Vector3.left * 1.35f, matOriginal, "원래 실드", font);
        Setup(a, "Shield_MissionA", c, matA, "미션 A (Opacity 0)", font);
        Setup(b, "Shield_MissionB", c + Vector3.right * 1.35f, matB, "미션 B (링이 옅어짐)", font);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[S25] 실드 씬 생성 완료: " + ShieldScenePath);
    }

    static Material ShieldMat(string name, Shader shader, Material from, float opacity)
    {
        string path = Dir + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
        mat.shader = shader;
        mat.CopyPropertiesFromMaterial(from);
        mat.shader = shader;
        mat.SetFloat("_Opacity", opacity);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void Setup(GameObject go, string name, Vector3 pos, Material mat, string label, Font font)
    {
        go.name = name;
        go.transform.position = pos;
        go.GetComponent<Renderer>().sharedMaterial = mat;

        var t = new GameObject("Label").transform;
        t.SetParent(go.transform, false);
        t.position = pos + Vector3.up * 0.72f;
        t.rotation = Quaternion.Euler(0, -6.7f, 0);
        var tm = t.gameObject.AddComponent<TextMesh>();
        tm.text = label;
        tm.font = font;
        tm.fontSize = 48;
        tm.characterSize = 0.02f;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = Color.white;
        t.GetComponent<MeshRenderer>().sharedMaterial = font.material;
    }

    static string WaterPuddlePrefab()
    {
        string matPath = Dir + "/Mat_S25_Decal_Puddle.mat";
        string prefabPath = Dir + "/Decal_S25_Puddle.prefab";
        if (!File.Exists(matPath)) AssetDatabase.CopyAsset(CourseDir + "/Mat_SG_Decal_Puddle.mat", matPath);
        if (!File.Exists(prefabPath)) AssetDatabase.CopyAsset(CourseDir + "/Decal_Puddle.prefab", prefabPath);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        mat.SetFloat("_Metaliic", 1f);
        mat.SetFloat("_Smoothness", 1f);
        mat.SetColor("_PuddleColor", new Color(0.35f, 0.6f, 0.85f, 1f));
        EditorUtility.SetDirty(mat);
        var root = PrefabUtility.LoadPrefabContents(prefabPath);
        root.GetComponentInChildren<DecalProjector>().material = mat;
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        PrefabUtility.UnloadPrefabContents(root);
        AssetDatabase.SaveAssets();
        return prefabPath;
    }

    static Actor_SpawnDecal Spawner(Transform parent, string name, string prefabPath, bool alignToPath)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        var a = go.AddComponent<Actor_SpawnDecal>();
        a.DecalPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        a.AlignToPath = alignToPath;
        if (a.DecalPrefab == null) Debug.LogWarning("[S25] 데칼 프리팹 없음: " + prefabPath);
        return a;
    }

    static Bounds Encapsulate(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.one * 6);
        var b = rs[0].bounds;
        foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds);
        return b;
    }

    static Transform Find(Scene scene, string name)
    {
        foreach (var r in scene.GetRootGameObjects())
            foreach (var t in r.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
        return null;
    }
}

[InitializeOnLoad]
static class S25_ShieldAutoBuild
{
    static S25_ShieldAutoBuild()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || File.Exists(S25_SceneBuilder.ShieldScenePath)) return;
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) { Debug.LogWarning("[S25] 저장 안 된 씬이 있어 실드 씬 자동 생성을 건너뜀 — CG > S25 > Build Shield Scene"); return; }
            S25_SceneBuilder.BuildShield();
        };
    }
}
