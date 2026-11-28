using System.IO;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

// 과제23 씬(S23_Landscape)을 S17 풍경 씬을 바탕으로 자동 구성하는 에디터 도구
//   CG > S23 > Build Scene          : 씬 생성(덩굴 줄기, 나뭇잎, 캐노피 지붕, 고래 2마리)
//   CG > S23 > Capture Screenshots  : 촬영용 카메라로 스크린샷을 S23_Screenshots 폴더에 저장
[InitializeOnLoad]
static class S23_SceneBuilder
{
    const string Dir = "Assets/S23";
    const string MatDir = Dir + "/Materials";
    const string ScenePath = Dir + "/S23_Landscape.unity";
    const string SrcScene = "Assets/S17_Texture/S17_Landscape.unity";
    const string ShotDir = "S23_Screenshots";
    const string RebuildFlag = ShotDir + "/.rebuild";

    static S23_SceneBuilder()
    {
        EditorApplication.delayCall += AutoBuild;
    }

    static void AutoBuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        bool flag = File.Exists(RebuildFlag);
        if (File.Exists(ScenePath) && !flag) return;
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            if (SceneManager.GetSceneAt(i).isDirty)
            {
                Debug.LogWarning("[S23] 저장되지 않은 씬이 있어 자동 생성을 건너뜀 — CG > S23 > Build Scene 메뉴를 사용하세요.");
                return;
            }
        }
        if (flag) File.Delete(RebuildFlag);
        Build();
        Capture();
    }

    [MenuItem("CG/S23/Build Scene")]
    static void BuildMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Build();
    }

    // ────────────────────────────────────────────────────────────
    static void Build()
    {
        if (File.Exists(ScenePath)) AssetDatabase.DeleteAsset(ScenePath);
        AssetDatabase.CopyAsset(SrcScene, ScenePath);
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        // ── 재질 ──
        var matStem = LitMat("Mat_S23_Stem");
        matStem.SetColor("_BaseColor", new Color(0.13f, 0.30f, 0.10f));
        matStem.SetFloat("_Smoothness", 0.35f);

        var matLeaf = LitMat("Mat_S23_Leaf");
        matLeaf.SetTexture("_BaseMap", Tex(Dir + "/Textures/Leaf_43b42237e5634af69e325bbbf6a2ef8b.png"));
        matLeaf.SetTexture("_BumpMap", Tex(Dir + "/Textures/Leaf_43b42237e5634af69e325bbbf6a2ef8b__Png_normal.png"));
        matLeaf.EnableKeyword("_NORMALMAP");
        matLeaf.SetTexture("_OcclusionMap", Tex(Dir + "/Textures/Leaf_43b42237e5634af69e325bbbf6a2ef8b__Png_ao.png"));
        matLeaf.EnableKeyword("_OCCLUSIONMAP");
        matLeaf.SetFloat("_Smoothness", 0.4f);
        AlphaClip(matLeaf);
        DoubleSided(matLeaf);

        var matCanopy = LitMat("Mat_S23_Canopy");
        matCanopy.SetTexture("_BaseMap", Tex("Assets/ThirdParty/Pavilion/Textures/Roof.png"));
        matCanopy.SetTextureScale("_BaseMap", new Vector2(3, 3));
        matCanopy.SetTexture("_BumpMap", Tex("Assets/ThirdParty/Pavilion/Textures/Roof_n.png"));
        matCanopy.SetTextureScale("_BumpMap", new Vector2(3, 3));
        matCanopy.EnableKeyword("_NORMALMAP");
        matCanopy.SetFloat("_Smoothness", 0.2f);
        DoubleSided(matCanopy);

        var matToon = ShaderMat("Mat_S23_S20Toon", "CG/S20_Toon_Finish");
        var matOutline = ShaderMat("Mat_S23_S20Outline", "CG/S20_Outline_Finish");
        var matVColor = ShaderMat("Mat_S23_S20VertexColor", "CG/S20_VertexColor_Finish");
        var matMerged = ShaderMat("Mat_S23_ToonOutlineVertexColor", "CG/S23_ToonOutlineVertexColor");
        AssetDatabase.SaveAssets();

        var root = new GameObject("S23").transform;

        // ── 4. 파빌리온 지붕 → bilinear patch 캐노피 ──
        Transform roof = FindInScene(scene, "Pavilion_Roof");
        Bounds rb = roof != null ? roof.GetComponent<Renderer>().bounds : new Bounds(new Vector3(0, 4.7f, 2), new Vector3(5, 1.5f, 5));
        if (roof != null) roof.gameObject.SetActive(false);

        // 원래 씬은 Directional Light 색이 검정(밤)이라 툰 명암·나뭇잎 질감이 안 보임 → 은은한 달빛으로 변경
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) { l.color = new Color(0.62f, 0.68f, 0.85f); l.intensity = 1.1f; l.transform.rotation = Quaternion.Euler(45f, 45f, 0f); }

        var canopy = new GameObject("S23_Canopy_BilinearRoof");
        canopy.transform.SetParent(root);
        canopy.transform.position = new Vector3(rb.center.x, rb.min.y + 1.5f, rb.center.z);
        float hx = rb.extents.x * 1.2f, hz = rb.extents.z * 1.2f, amp = 1.4f;
        // 쌍곡포물면(말안장): 대각선 두 모서리는 올리고, 나머지 두 모서리는 내림
        var c00 = Corner(canopy.transform, "Corner00", new Vector3(-hx, +amp, -hz));
        var c10 = Corner(canopy.transform, "Corner10", new Vector3(+hx, -amp, -hz));
        var c01 = Corner(canopy.transform, "Corner01", new Vector3(-hx, -amp, +hz));
        var c11 = Corner(canopy.transform, "Corner11", new Vector3(+hx, +amp, +hz));
        Patch(canopy, c00, c10, c01, c11, 12, 12, matCanopy);

        // ── 2. Spline Extrude 덩굴 줄기 ──
        var vineA = Vine(root, "S23_Vine_A", new Vector3(-3.02f, 0f, 1.88f), 1f, matStem);
        var vineB = Vine(root, "S23_Vine_B", new Vector3(3.02f, 0f, 1.88f), -1f, matStem);

        // ── 3. bilinear patch 나뭇잎 (덩굴 위에 번갈아 붙임) ──
        int leafNo = 0;
        foreach (var vine in new[] { vineA, vineB })
        {
            var container = vine.GetComponent<SplineContainer>();
            float[] ts = { 0.22f, 0.38f, 0.52f, 0.66f, 0.8f, 0.93f };
            for (int k = 0; k < ts.Length; k++)
            {
                Vector3 p = container.EvaluatePosition(ts[k]);
                // 파빌리온 바깥쪽(A는 -x, B는 +x)과 앞쪽을 향하도록, 좌우로 번갈아 벌어지게 붙임
                float baseYaw = vine == vineA ? -125f : 125f;
                float yaw = baseYaw + (k % 2 == 0 ? 50f : -50f) + k * 6f;
                Vector3 outDir = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                float size = 0.75f + 0.25f * Mathf.Sin(k * 1.7f + leafNo);
                Leaf(vine.transform, "S23_Leaf_" + (++leafNo), p, outDir.normalized, size, matLeaf);
            }
        }

        // ── 5. 고래: 재질 3개를 겹친 것 vs 합친 셰이더 하나 ──
        var whaleModel = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "/Models/smeerws_2018-03-03_09-02-26wal.fbx");
        Vector3 whaleBase = new Vector3(rb.center.x, 1.9f, rb.center.z - 7.5f);
        var w1 = Whale(root, whaleModel, "S23_Whale_ThreeMaterials", whaleBase + Vector3.left * 1.4f,
                       new[] { matToon, matOutline, matVColor });
        var w2 = Whale(root, whaleModel, "S23_Whale_MergedShader", whaleBase + Vector3.right * 1.4f,
                       new[] { matMerged });

        // ── 촬영용 카메라 ──
        var shots = new GameObject("S23_ShotCameras").transform;
        shots.SetParent(root);
        Vector3 cc = canopy.transform.position;
        ShotCam(shots, "Shot_Overview", cc + new Vector3(-7.5f, 1.5f, -10f), cc + Vector3.down * 2f);
        ShotCam(shots, "Shot_CanopyAbove", cc + new Vector3(4.5f, 7.5f, -6.5f), cc);
        ShotCam(shots, "Shot_CanopyBelow", new Vector3(rb.max.x + 5.5f, 0.8f, cc.z - 1.5f), cc + new Vector3(0, -0.6f, 0));
        Vector3 vm = vineA.GetComponent<SplineContainer>().EvaluatePosition(0.6f);
        ShotCam(shots, "Shot_VineLeaves", vm + new Vector3(-2.0f, 0.2f, -2.0f), vm + Vector3.down * 0.1f);
        var leaf1 = vineA.transform.Find("S23_Leaf_3");
        var lr = leaf1.GetComponent<Renderer>();
        ShotCam(shots, "Shot_LeafCloseUp", lr.bounds.center + new Vector3(-0.8f, 0.35f, -0.8f), lr.bounds.center);
        Vector3 wm = (w1.transform.position + w2.transform.position) * 0.5f;
        ShotCam(shots, "Shot_Whales", wm + new Vector3(0, 0.3f, -3.6f), wm);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[S23] 씬 생성 완료: " + ScenePath);
    }

    // ── 덩굴: 기둥을 따라 흔들리며 올라가는 Spline + SplineExtrude ──
    static GameObject Vine(Transform parent, string name, Vector3 basePos, float dir, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = basePos;

        var container = go.AddComponent<SplineContainer>();
        var spline = new Spline();
        int n = 9;
        for (int k = 0; k < n; k++)
        {
            float y = k * 0.36f;
            float x = dir * (0.09f * Mathf.Sin(k * 1.4f) - 0.02f * k);
            float z = 0.12f * Mathf.Cos(k * 1.1f) - 0.12f;
            spline.Add(new BezierKnot(new float3(x, y, z)), TangentMode.AutoSmooth);
        }
        // 끝부분은 살짝 말려 올라감
        spline.Add(new BezierKnot(new float3(dir * -0.25f, n * 0.36f - 0.05f, 0.15f)), TangentMode.AutoSmooth);
        container.Spline = spline;

        var extrude = go.AddComponent<SplineExtrude>();
        extrude.Container = container;
        extrude.Radius = 0.028f;
#pragma warning disable 618
        extrude.Sides = 10;
#pragma warning restore 618
        extrude.SegmentsPerUnit = 8;
        extrude.Capped = true;
        extrude.Rebuild();
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    // ── 나뭇잎: 좌우는 좁고 위아래는 긴 bilinear patch ──
    static void Leaf(Transform parent, string name, Vector3 pos, Vector3 outDir, float size, Material mat)
    {
        var leaf = new GameObject(name);
        leaf.transform.SetParent(parent);
        leaf.transform.position = pos;
        leaf.transform.rotation = Quaternion.LookRotation(outDir, Vector3.up) * Quaternion.Euler(18f, 0, 0);

        // 텍스처 속 잎은 왼쪽 아래(잎자루) → 오른쪽 위(잎끝) 대각선 방향이므로
        // 그 대각선이 잎의 진행 방향(+Z)과 맞도록 코너 묶음을 Y축으로 돌림
        float W = 0.38f * size, H = 0.6f * size;
        var corners = new GameObject("Corners").transform;
        corners.SetParent(leaf.transform, false);
        corners.localRotation = Quaternion.Euler(0, -Mathf.Atan2(W, H) * Mathf.Rad2Deg, 0);
        var c00 = Corner(corners, "Corner00", new Vector3(0, 0, 0));
        var c10 = Corner(corners, "Corner10", new Vector3(W, 0.025f * size, 0));
        var c01 = Corner(corners, "Corner01", new Vector3(0, 0.025f * size, H));
        var c11 = Corner(corners, "Corner11", new Vector3(W, -0.05f * size, H)); // 잎끝이 아래로 처짐 → 면이 휘어짐
        Patch(leaf, c00, c10, c01, c11, 6, 6, mat);
    }

    static GameObject Whale(Transform parent, GameObject model, string name, Vector3 pos, Material[] mats)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(-90f, 180f, 0);
        var rends = go.GetComponentsInChildren<Renderer>();
        Bounds b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);
        float s = 1.6f / Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        go.transform.localScale *= s;
        foreach (var r in rends) r.sharedMaterials = mats;
        return go;
    }

    // ── 공용 도우미 ──
    static void Patch(GameObject go, Transform c00, Transform c10, Transform c01, Transform c11, int us, int vs, Material mat)
    {
        go.AddComponent<MeshFilter>();
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        var p = go.AddComponent<S23_BilinearPatch>();
        p.corner00 = c00; p.corner10 = c10; p.corner01 = c01; p.corner11 = c11;
        p.uSegments = us; p.vSegments = vs;
        p.BuildMesh();
    }

    static Transform Corner(Transform parent, string name, Vector3 localPos)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;
        return t;
    }

    static void ShotCam(Transform parent, string name, Vector3 pos, Vector3 target)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        go.transform.LookAt(target);
        var cam = go.AddComponent<Camera>();
        cam.fieldOfView = 50;
        cam.enabled = false;
    }

    static Transform FindInScene(Scene scene, string name)
    {
        foreach (var r in scene.GetRootGameObjects())
            foreach (var t in r.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
        return null;
    }

    static Texture2D Tex(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

    static Material LitMat(string name) =>
        ShaderMat(name, "Universal Render Pipeline/Lit");

    static Material ShaderMat(string name, string shader)
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Dir, "Materials");
        string path = MatDir + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(mat, path);
        }
        else mat.shader = Shader.Find(shader);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void AlphaClip(Material m)
    {
        m.SetFloat("_AlphaClip", 1);
        m.SetFloat("_Cutoff", 0.5f);
        m.EnableKeyword("_ALPHATEST_ON");
        m.SetOverrideTag("RenderType", "TransparentCutout");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
    }

    static void DoubleSided(Material m)
    {
        m.SetFloat("_Cull", 0); // Render Face: Both
        m.doubleSidedGI = true;
    }

    // ────────────────────────────────────────────────────────────
    [MenuItem("CG/S23/Capture Screenshots")]
    static void Capture()
    {
        var shots = GameObject.Find("S23/S23_ShotCameras");
        if (shots == null) { Debug.LogWarning("[S23] 촬영 카메라 없음"); return; }
        foreach (var b in Object.FindObjectsByType<S23_BilinearPatch>(FindObjectsSortMode.None)) b.BuildMesh();
        Directory.CreateDirectory(ShotDir);
        const int w = 1600, h = 900;
        foreach (var cam in shots.GetComponentsInChildren<Camera>(true))
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 4;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(ShotDir, cam.name + ".png"), tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
        }
        Debug.Log("[S23] 스크린샷 저장: " + Path.GetFullPath(ShotDir));
    }
}
