// S27. VFX Graph 실습: 정자의 먼지(S27_Dust)와 반딧불(S27_Firefly)
// 슬라이드의 표(컨텍스트 / 블록 / 값)를 그대로 그래프에 적용한다.
// VFX Graph의 모델 API가 internal이라, 패키지가 허용한 friend 어셈블리 이름으로 asmdef를 만들었다.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEditor.VFX;
using UnityEditor.VFX.Block;
using UnityEditor.VFX.UI;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.VFX;
using Object = UnityEngine.Object;

[InitializeOnLoad]
static class S27_Builder
{
    const string Dir = "Assets/S27";
    const string DustPath = Dir + "/S27_Dust.vfx";
    const string FireflyPath = Dir + "/S27_Firefly.vfx";
    const string ScenePath = Dir + "/S27_Landscape.unity";
    const string SrcScene = "Assets/S26/S26_Landscape.unity";
    const string OutDir = "S27_Output";
    const string BuildFlag = OutDir + "/.build";
    const string RecordFlag = OutDir + "/.record";
    const string GraphFlag = OutDir + "/.graph";
    const string RecordingKey = "S27_Recording";

    static S27_Builder()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorApplication.delayCall += AutoRun;
    }

    // ───────────────────────── 자동 실행 (플래그 파일) ─────────────────────────
    static void AutoRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
            {
                if (File.Exists(BuildFlag) || File.Exists(RecordFlag) || File.Exists(GraphFlag))
                    Debug.LogWarning("[S27] 저장되지 않은 씬이 있어 자동 실행을 건너뜀 — CG > S27 메뉴를 사용하세요.");
                return;
            }

        if (File.Exists(BuildFlag) || !File.Exists(ScenePath) || !File.Exists(FireflyPath))
        {
            if (File.Exists(BuildFlag)) File.Delete(BuildFlag);
            BuildAll();
        }
        if (File.Exists(RecordFlag))
        {
            File.Delete(RecordFlag);
            Record();
            return;
        }
        if (File.Exists(GraphFlag))
        {
            File.Delete(GraphFlag);
            OpenFireflyGraph(true);
        }
    }

    // ───────────────────────── 메뉴 ─────────────────────────
    [MenuItem("CG/S27/Build All (Dust, Firefly, Scene)")]
    static void BuildMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildAll();
    }

    [MenuItem("CG/S27/Record Game View 10s (mp4)")]
    static void RecordMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Record();
    }

    [MenuItem("CG/S27/Open S27_Firefly Graph")]
    static void OpenGraphMenu() => OpenFireflyGraph(false);

    [MenuItem("CG/S27/Open S27_Firefly Graph + Capture PNG")]
    static void CaptureGraphMenu() => OpenFireflyGraph(true);

    static void BuildAll()
    {
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets", "S27");
        Directory.CreateDirectory(OutDir);
        BuildDust();
        BuildFirefly();
        BuildScene();
        AssetDatabase.SaveAssets();
    }

    // ───────────────────────── 정자의 먼지 ─────────────────────────
    static void BuildDust()
    {
        // Create > Visual Effects > Visual Effect Graph > Simple Loop 과 같은 동작
        var pkg = UnityEditor.PackageManager.PackageInfo.FindForPackageName("com.unity.visualeffectgraph");
        var template = Path.Combine(pkg.resolvedPath, "Editor/Templates/02_Simple_Loop.vfx");
        if (File.Exists(DustPath)) AssetDatabase.DeleteAsset(DustPath);
        VisualEffectAssetEditorUtility.CreateTemplateAsset(DustPath, template);

        var graph = Graph(DustPath);
        var spawn = graph.children.OfType<VFXBasicSpawner>().First();
        var init = graph.children.OfType<VFXBasicInitialize>().First();
        var update = graph.children.OfType<VFXBasicUpdate>().First();
        var output = graph.children.OfType<VFXAbstractParticleOutput>().First();
        var data = (VFXDataParticle)init.GetData();

        // (1/4) Spawn, 공간, Capacity, Bounds
        Slot(spawn.children.OfType<VFXSpawnerConstantRate>().First(), "Rate").value = 20f;
        data.space = VFXSpace.Local;
        data.SetSettingValue("capacity", 300u);
        data.SetSettingValue("boundsMode", BoundsSettingMode.Manual);
        Slot(init, "bounds").value = new AABox { center = new Vector3(0, 1.5f, 0), size = new Vector3(3.5f, 4f, 3.5f) };

        // (2/4) 수명, 위치, 속도, 크기
        var life = init.children.OfType<SetAttribute>().First(b => b.attribute == "lifetime");
        life.SetSettingValue("Random", RandomMode.Uniform);
        Slot(life, "A").value = 8f;
        Slot(life, "B").value = 12f;

        var pos = init.children.OfType<PositionShape>().First();
        pos.SetSettingValue("shape", PositionShapeBase.Type.OrientedBox);
        pos.SetSettingValue("positionMode", PositionBase.PositionMode.Volume);
        Slot(pos, "Box").value = new OrientedBox { center = new Vector3(0, 1.5f, 0), angles = Vector3.zero, size = new Vector3(3, 3, 3) };

        var vel = init.children.OfType<VelocityDirection>().First();
        vel.SetSettingValue("speedMode", VelocityBase.SpeedMode.Random);
        Slot(vel, "MinSpeed").value = 0f;
        Slot(vel, "MaxSpeed").value = 0.02f;

        var size = ScriptableObject.CreateInstance<SetAttribute>();
        size.SetSettingValue("attribute", "size");
        size.SetSettingValue("Random", RandomMode.Uniform);
        init.AddChild(size);
        Slot(size, "A").value = 0.001f;
        Slot(size, "B").value = 0.01f;

        // (3/4) Gravity 끔, Linear Drag 그대로, Turbulence 추가
        update.children.OfType<Gravity>().First().activationSlot.value = false;
        var turb = ScriptableObject.CreateInstance<Turbulence>();
        update.AddChild(turb);
        Slot(turb, "Intensity").value = 0.1f;
        Slot(turb, "frequency").value = 0.5f;
        Slot(turb, "Drag").value = 1f;

        // (4/4) Output: Alpha, DefaultDot, Face Camera Plane 그대로 / Size Over Life 끔 / 알파 0 → 80 → 0
        output.SetSettingValue("blendMode", VFXAbstractRenderedOutput.BlendMode.Alpha);
        var curves = output.children.OfType<AttributeFromCurve>().ToList();
        curves.First(b => b.attribute == "size").activationSlot.value = false;
        Slot(curves.First(b => b.attribute == "color"), "Color").value =
            WhiteAlphaGradient(new[] { 0f, 0.5f, 1f }, new[] { 0f, 80f / 255f, 0f });

        Save(graph, DustPath);
        Debug.Log("[S27] S27_Dust 그래프 완료");
    }

    // ───────────────────────── 정자의 반딧불 (먼지 복제 후 값만 변경) ─────────────────────────
    static void BuildFirefly()
    {
        if (File.Exists(FireflyPath)) AssetDatabase.DeleteAsset(FireflyPath);
        AssetDatabase.CopyAsset(DustPath, FireflyPath);   // Ctrl+D
        AssetDatabase.ImportAsset(FireflyPath);

        var graph = Graph(FireflyPath);
        var spawn = graph.children.OfType<VFXBasicSpawner>().First();
        var init = graph.children.OfType<VFXBasicInitialize>().First();
        var update = graph.children.OfType<VFXBasicUpdate>().First();
        var output = graph.children.OfType<VFXAbstractParticleOutput>().First();
        var data = (VFXDataParticle)init.GetData();

        // (1/2)
        Slot(spawn.children.OfType<VFXSpawnerConstantRate>().First(), "Rate").value = 0.5f;
        data.SetSettingValue("capacity", 10u);

        var life = init.children.OfType<SetAttribute>().First(b => b.attribute == "lifetime");
        Slot(life, "A").value = 4f;
        Slot(life, "B").value = 6f;

        var size = init.children.OfType<SetAttribute>().First(b => b.attribute == "size");
        Slot(size, "A").value = 0.03f;
        Slot(size, "B").value = 0.05f;

        // Set Color: HDR 노랑-초록 (91, 191, 0), Intensity 4.7
        var color = ScriptableObject.CreateInstance<SetAttribute>();
        color.SetSettingValue("attribute", "color");
        init.AddChild(color);
        float k = Mathf.Pow(2f, 4.7f);
        var baseLinear = new Color(91f / 255f, 191f / 255f, 0f).linear;
        color.inputSlots[0].value = new Vector3(baseLinear.r * k, baseLinear.g * k, baseLinear.b * k);

        var turb = update.children.OfType<Turbulence>().First();
        Slot(turb, "Intensity").value = 0.6f;
        Slot(turb, "frequency").value = 0.4f;

        // (2/2) Additive, 알파 봉우리 3개 (0, 255, 0, 255, 0, 255, 0), 색 키 흰색
        output.SetSettingValue("blendMode", VFXAbstractRenderedOutput.BlendMode.Additive);
        var colorCurve = output.children.OfType<AttributeFromCurve>().First(b => b.attribute == "color");
        Slot(colorCurve, "Color").value = WhiteAlphaGradient(
            new[] { 0f, 1f / 6f, 2f / 6f, 3f / 6f, 4f / 6f, 5f / 6f, 1f },
            new[] { 0f, 1f, 0f, 1f, 0f, 1f, 0f });

        Save(graph, FireflyPath);
        Debug.Log("[S27] S27_Firefly 그래프 완료");
    }

    // ───────────────────────── 씬: S26 정자 씬을 S27_Landscape로 ─────────────────────────
    static void BuildScene()
    {
        if (File.Exists(ScenePath)) AssetDatabase.DeleteAsset(ScenePath);
        AssetDatabase.CopyAsset(SrcScene, ScenePath);   // File > Save As
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        var pav = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Pavilion");
        Vector3 floor;
        Bounds pb;
        if (pav != null)
        {
            var rs = pav.GetComponentsInChildren<Renderer>();
            pb = rs[0].bounds;
            foreach (var r in rs) pb.Encapsulate(r.bounds);
            // 정자 바닥: 정자 폭의 절반 이상을 덮는 얇은 판들 중 가장 높은 윗면 (지붕 제외: 아래쪽 1/3 안)
            float floorY = pb.min.y;
            foreach (var r in rs)
            {
                var b = r.bounds;
                bool wide = b.size.x > pb.size.x * 0.5f && b.size.z > pb.size.z * 0.5f;
                bool low = b.max.y < pb.min.y + pb.size.y * 0.33f;
                if (wide && low && b.size.y < 1.0f) floorY = Mathf.Max(floorY, b.max.y);
            }
            floor = new Vector3(pb.center.x, floorY, pb.center.z);
            Debug.Log($"[S27] Pavilion bounds={pb} floor={floor}");
        }
        else
        {
            Debug.LogWarning("[S27] Pavilion을 찾지 못해 원점에 둠");
            floor = Vector3.zero;
            pb = new Bounds(new Vector3(0, 2, 0), new Vector3(6, 4, 6));
        }

        Place("S27_Dust", DustPath, floor);
        Place("S27_Firefly", FireflyPath, floor);

        // Game 뷰 카메라(ShotCamera)를 정자 안쪽이 보이게 둔다
        var shot = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Camera>(true))
            .FirstOrDefault(c => c.name == "ShotCamera");
        if (shot != null)
        {
            shot.gameObject.SetActive(true);
            var target = floor + Vector3.up * 1.3f;
            shot.transform.position = target + new Vector3(-0.35f, 0.12f, -1f).normalized * 4.2f;
            shot.transform.LookAt(target);
            shot.fieldOfView = 50f;
            var add = shot.GetUniversalAdditionalCameraData();
            add.renderPostProcessing = true;   // Bloom
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[S27] 씬 생성 완료: " + ScenePath);
    }

    static void Place(string name, string vfxPath, Vector3 pos)
    {
        var go = new GameObject(name);
        go.transform.position = pos;
        var ve = go.AddComponent<VisualEffect>();
        ve.visualEffectAsset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(vfxPath);
    }

    // ───────────────────────── 녹화 (Recorder, Game 뷰, 10초) ─────────────────────────
    static void Record()
    {
        if (SceneManager.GetActiveScene().path != ScenePath)
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Directory.CreateDirectory(OutDir);
        SessionState.SetBool(RecordingKey, true);
        EditorApplication.isPlaying = true;
    }

    static RecorderController s_Controller;

    static void OnPlayModeChanged(PlayModeStateChange s)
    {
        if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(RecordingKey, false))
        {
            SessionState.SetBool(RecordingKey, false);
            var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
            var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
            movie.name = "S27 Game View";
            movie.Enabled = true;
            movie.EncoderSettings = new CoreEncoderSettings
            {
                Codec = CoreEncoderSettings.OutputCodec.MP4,
                EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High
            };
            movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1920, OutputHeight = 1080 };
            movie.AudioInputSettings.PreserveAudio = false;
            movie.OutputFile = Path.GetFullPath(Path.Combine(OutDir, "S27_GameView"));
            settings.AddRecorderSettings(movie);
            settings.FrameRatePlayback = FrameRatePlayback.Constant;
            settings.FrameRate = 30;
            settings.CapFrameRate = true;
            // 먼지가 정자 안에 쌓이도록 6초 뒤부터 10초간 녹화
            settings.SetRecordModeToTimeInterval(6f, 16f);
            s_Controller = new RecorderController(settings);
            s_Controller.PrepareRecording();
            s_Controller.StartRecording();
            EditorApplication.update += WaitForRecording;
            Debug.Log("[S27] 녹화 시작 (6~16초)");
        }
    }

    static void WaitForRecording()
    {
        if (s_Controller == null || s_Controller.IsRecording() || Time.time < 16.5f) return;
        EditorApplication.update -= WaitForRecording;
        s_Controller = null;
        Debug.Log("[S27] 녹화 완료: " + Path.GetFullPath(Path.Combine(OutDir, "S27_GameView.mp4")));
        EditorApplication.isPlaying = false;
    }

    // ───────────────────────── 그래프 창 ─────────────────────────
    static void OpenFireflyGraph(bool capture)
    {
        var asset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(FireflyPath);
        var win = VFXViewWindow.GetWindow(asset, true);
        win.LoadAsset(asset, null);
        win.Show();
        win.Focus();
        int frames = 0;
        void Tick()
        {
            frames++;
            if (frames == 20) win.graphView?.FrameAll();
            if (frames < 60) { win.Repaint(); return; }
            EditorApplication.update -= Tick;
            if (!capture) return;
            float ppp = EditorGUIUtility.pixelsPerPoint;
            var r = win.position;
            int w = Mathf.RoundToInt(r.width * ppp), h = Mathf.RoundToInt(r.height * ppp);
            var px = InternalEditorUtility.ReadScreenPixel(r.position, w, h);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.SetPixels(px);
            tex.Apply();
            Directory.CreateDirectory(OutDir);
            File.WriteAllBytes(Path.Combine(OutDir, "S27_Firefly_Graph.png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log("[S27] 그래프 창 캡처: " + Path.GetFullPath(Path.Combine(OutDir, "S27_Firefly_Graph.png")));
        }
        EditorApplication.update += Tick;
    }

    // ───────────────────────── helpers ─────────────────────────
    static VFXGraph Graph(string path)
    {
        var resource = VisualEffectResource.GetResourceAtPath(path);
        return resource.GetOrCreateGraph();
    }

    static VFXSlot Slot(IVFXSlotContainer model, string name)
    {
        var s = model.inputSlots.FirstOrDefault(x => string.Equals(x.property.name, name, StringComparison.OrdinalIgnoreCase));
        if (s == null)
            throw new Exception($"[S27] {model.GetType().Name}에 '{name}' 슬롯이 없음: " +
                                string.Join(", ", model.inputSlots.Select(x => x.property.name)));
        return s;
    }

    static Gradient WhiteAlphaGradient(float[] t, float[] a)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  t.Select((x, i) => new GradientAlphaKey(a[i], x)).ToArray());
        return g;
    }

    static void Save(VFXGraph graph, string path)
    {
        graph.SetExpressionGraphDirty();
        var resource = graph.GetResource();
        VFXGraph.explicitCompile = true;
        graph.CompileAndUpdateAsset(resource.asset);
        VFXGraph.explicitCompile = false;
        resource.WriteAssetWithSubAssets();
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
    }
}
