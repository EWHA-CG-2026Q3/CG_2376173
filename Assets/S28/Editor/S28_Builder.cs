// S28. 포스트프로세싱 실습: S27 정자 씬에 Global / Local Volume을 더한다.
// 슬라이드의 표(Override / 설정 / 값)를 그대로 S28_Profile, S28_Local_Profile에 적용한다.
// CG > S28 메뉴, 또는 S28_Output/ 의 플래그 파일(.build .preview .record .inspector)로 실행.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

[InitializeOnLoad]
static class S28_Builder
{
    const string Dir = "Assets/S28";
    const string ScenePath = Dir + "/S28_Landscape.unity";
    const string SrcScene = "Assets/S27/S27_Landscape.unity";
    const string ProfilePath = Dir + "/S28_Profile.asset";
    const string LocalProfilePath = Dir + "/S28_Local_Profile.asset";
    const string OutDir = "S28_Output";
    const string RecordingKey = "S28_Recording";

    // 녹화 타임라인 (Play 모드 시간, 초)
    const float RecStart = 4f;     // 반딧불이 몇 마리 떠오른 뒤부터
    const float PpOnAt = 3.5f;     // 녹화 시작 후 3.5초: Post Processing 켬
    const float WalkAt = 6.5f;     // 녹화 시작 후 6.5초: 정자 안으로 걸어 들어감
    const float RecLength = 12f;

    static S28_Builder()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorApplication.delayCall += AutoRun;
    }

    // ───────────────────────── 자동 실행 (플래그 파일) ─────────────────────────
    static string Flag(string n) => Path.Combine(OutDir, "." + n);

    static bool TakeFlag(string n)
    {
        if (!File.Exists(Flag(n))) return false;
        File.Delete(Flag(n));
        return true;
    }

    static void AutoRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        string[] flags = { "build", "preview", "record", "inspector" };
        if (!flags.Any(f => File.Exists(Flag(f)))) return;
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
            {
                Debug.LogWarning("[S28] 저장되지 않은 씬이 있어 자동 실행을 건너뜀 — CG > S28 메뉴를 사용하세요.");
                return;
            }

        if (TakeFlag("build")) BuildAll();
        if (TakeFlag("preview")) Preview();
        if (TakeFlag("inspector")) { CaptureInspectors(); return; }
        if (TakeFlag("record")) Record();
    }

    // ───────────────────────── 메뉴 ─────────────────────────
    [MenuItem("CG/S28/Build All (Profiles, Scene)")]
    static void BuildMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildAll();
    }

    [MenuItem("CG/S28/Preview Frames (PNG)")]
    static void PreviewMenu() => Preview();

    [MenuItem("CG/S28/Record Game View (PP off → on, mp4)")]
    static void RecordMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Record();
    }

    [MenuItem("CG/S28/Capture Profile Inspectors (PNG)")]
    static void InspectorMenu() => CaptureInspectors();

    static void BuildAll()
    {
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets", "S28");
        Directory.CreateDirectory(OutDir);
        BuildProfile();
        BuildLocalProfile();
        BuildScene();
        AssetDatabase.SaveAssets();
    }

    // ───────────────────────── S28_Profile (장면 전체) ─────────────────────────
    static void BuildProfile()
    {
        var p = NewProfile(ProfilePath);

        // 반딧불이 빛나 보이게
        var bloom = Add<Bloom>(p);
        bloom.threshold.Override(1f);
        bloom.intensity.Override(1f);
        bloom.scatter.Override(0.7f);
        bloom.tint.Override(Color.white);

        // 밤 분위기
        Add<Tonemapping>(p).mode.Override(TonemappingMode.ACES);
        var ca = Add<ColorAdjustments>(p);
        ca.contrast.Override(15f);
        ca.colorFilter.Override(Hdr(200, 220, 255));
        ca.saturation.Override(-15f);
        ca.postExposure.Override(0.5f);   // 슬라이드: 장면이 너무 어두우면 0.5

        // 시선을 정자로
        var vig = Add<Vignette>(p);
        vig.color.Override(Color.black);
        vig.center.Override(new Vector2(0.5f, 0.5f));
        vig.intensity.Override(0.35f);
        vig.smoothness.Override(0.4f);
        vig.rounded.Override(false);

        // 더 많은 효과
        var dof = Add<DepthOfField>(p);
        dof.mode.Override(DepthOfFieldMode.Gaussian);
        dof.gaussianStart.Override(8f);
        dof.gaussianEnd.Override(20f);
        dof.gaussianMaxRadius.Override(1f);

        var wb = Add<WhiteBalance>(p);
        wb.temperature.Override(-20f);
        wb.tint.Override(0f);

        var st = Add<SplitToning>(p);
        st.shadows.Override(Ldr(70, 110, 160));
        st.highlights.Override(Ldr(255, 170, 90));
        st.balance.Override(0f);

        var fg = Add<FilmGrain>(p);
        fg.type.Override(FilmGrainLookup.Medium1);
        fg.intensity.Override(0.3f);
        fg.response.Override(0.8f);

        Add<ChromaticAberration>(p).intensity.Override(0.2f);

        var mb = Add<MotionBlur>(p);
        mb.mode.Override(MotionBlurMode.CameraOnly);
        mb.intensity.Override(0.4f);
        mb.clamp.Override(0.05f);

        Save(p);
        Debug.Log("[S28] S28_Profile 완료");
    }

    // ───────────────────────── S28_Local_Profile (정자 안) ─────────────────────────
    static void BuildLocalProfile()
    {
        var p = NewProfile(LocalProfilePath);
        var ca = Add<ColorAdjustments>(p);
        ca.colorFilter.Override(Hdr(255, 210, 170));
        ca.postExposure.Override(0.3f);
        Save(p);
        Debug.Log("[S28] S28_Local_Profile 완료");
    }

    // ───────────────────────── 씬: S27 씬을 S28_Landscape로 ─────────────────────────
    static void BuildScene()
    {
        if (File.Exists(ScenePath)) AssetDatabase.DeleteAsset(ScenePath);
        AssetDatabase.CopyAsset(SrcScene, ScenePath);   // File > Save As
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var roots = scene.GetRootGameObjects();

        // Global Volume > Profile = S28_Profile
        var gv = roots.First(g => g.name == "Global Volume").GetComponent<Volume>();
        gv.enabled = true;
        gv.isGlobal = true;
        gv.weight = 1f;
        gv.priority = 0f;
        gv.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);

        // Pavilion Volume: Volume > Box Volume 과 같은 구성, 초록 상자가 정자 전체를 감싸게
        var pb = PavilionBounds(roots);
        var pv = new GameObject("Pavilion Volume");
        pv.transform.position = pb.center;
        var box = pv.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = pb.size;
        var lv = pv.AddComponent<Volume>();
        lv.isGlobal = false;
        lv.blendDistance = 3f;
        lv.priority = 1f;
        lv.weight = 1f;
        lv.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(LocalProfilePath);

        // Game 뷰는 Main Camera로 본다 (S27의 ShotCamera는 꺼 둠)
        foreach (var c in roots.SelectMany(g => g.GetComponentsInChildren<Camera>(true)))
            if (c.name == "ShotCamera") c.gameObject.SetActive(false);
        var main = roots.SelectMany(g => g.GetComponentsInChildren<Camera>(true)).First(c => c.CompareTag("MainCamera"));
        var data = main.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        data.allowHDROutput = true;
        main.allowHDR = true;

        // 시작 위치: 정자 밖에서 정자를 바라봄
        var walker = main.transform.parent;
        PoseWalker(walker, main.transform, pb, 0f);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[S28] 씬 생성 완료: {ScenePath} pavilion={pb}");
    }

    static Bounds PavilionBounds(GameObject[] roots)
    {
        var pav = roots.FirstOrDefault(g => g.name == "Pavilion");
        if (pav == null)
        {
            Debug.LogWarning("[S28] Pavilion을 찾지 못함");
            return new Bounds(new Vector3(0, 2, 0), new Vector3(6, 4, 6));
        }
        var rs = pav.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // 카메라 경로: t=0 정자 밖 → t=1 정자 안
    static readonly Vector3 ApproachDir = new Vector3(-0.35f, 0f, -1f).normalized;

    static void PoseWalker(Transform walker, Transform cam, Bounds pb, float t)
    {
        float r = Mathf.Max(pb.extents.x, pb.extents.z);
        float floorY = FloorY(pb);
        var target = new Vector3(pb.center.x, floorY + 1.1f, pb.center.z);
        float dist = Mathf.Lerp(r + 1.5f, r * 0.35f, Smooth(t));
        var eye = target + ApproachDir * dist;
        eye.y = floorY + 1.6f;
        // 걷는 동안 살짝 옆으로 흔들리며 고개를 돌림 (Motion Blur가 보이도록)
        float yawWobble = Mathf.Sin(t * Mathf.PI) * 8f;
        walker.position = eye - Vector3.up * cam.localPosition.y;
        var look = Quaternion.LookRotation(target - eye);
        walker.rotation = Quaternion.Euler(0f, look.eulerAngles.y + yawWobble, 0f);
        cam.localRotation = Quaternion.Euler(look.eulerAngles.x, 0f, 0f);
    }

    static float s_FloorY = float.NaN;
    static float FloorY(Bounds pb)
    {
        if (!float.IsNaN(s_FloorY)) return s_FloorY;
        // S27과 같은 방식: 정자 폭 절반 이상을 덮는 얇은 판 중 가장 높은 윗면 (아래 1/3)
        float y = pb.min.y;
        var pav = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == "Pavilion");
        if (pav != null)
            foreach (var r in pav.GetComponentsInChildren<Renderer>())
            {
                var b = r.bounds;
                bool wide = b.size.x > pb.size.x * 0.5f && b.size.z > pb.size.z * 0.5f;
                bool low = b.max.y < pb.min.y + pb.size.y * 0.33f;
                if (wide && low && b.size.y < 1.0f) y = Mathf.Max(y, b.max.y);
            }
        return s_FloorY = y;
    }

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    // ───────────────────────── 미리보기 (PNG) ─────────────────────────
    static void Preview()
    {
        if (SceneManager.GetActiveScene().path != ScenePath)
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        s_FloorY = float.NaN;
        Directory.CreateDirectory(OutDir);
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        var main = roots.SelectMany(g => g.GetComponentsInChildren<Camera>(true)).First(c => c.CompareTag("MainCamera"));
        var pb = PavilionBounds(roots);
        var walker = main.transform.parent;
        var data = main.GetUniversalAdditionalCameraData();
        var p0 = walker.position; var r0 = walker.rotation; var c0 = main.transform.localRotation;

        var rt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
        var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
        foreach (var (name, t, pp) in new[] { ("out_off", 0f, false), ("out_on", 0f, true), ("mid_on", 0.6f, true), ("in_on", 1f, true) })
        {
            PoseWalker(walker, main.transform, pb, t);
            data.renderPostProcessing = pp;
            main.targetTexture = rt;
            main.Render();
            main.targetTexture = null;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(OutDir, $"preview_{name}.png"), tex.EncodeToPNG());
        }
        data.renderPostProcessing = true;
        walker.SetPositionAndRotation(p0, r0);
        main.transform.localRotation = c0;
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
        Debug.Log("[S28] 미리보기 저장: " + Path.GetFullPath(OutDir));
    }

    // ───────────────────────── 녹화 (Recorder, Game 뷰) ─────────────────────────
    static void Record()
    {
        if (SceneManager.GetActiveScene().path != ScenePath)
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Directory.CreateDirectory(OutDir);
        SessionState.SetBool(RecordingKey, true);
        EditorApplication.isPlaying = true;
    }

    static RecorderController s_Controller;
    static Camera s_Cam;
    static Transform s_Walker;
    static Bounds s_Pb;

    static void OnPlayModeChanged(PlayModeStateChange s)
    {
        if (s != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(RecordingKey, false)) return;
        SessionState.SetBool(RecordingKey, false);

        s_FloorY = float.NaN;
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        s_Cam = roots.SelectMany(g => g.GetComponentsInChildren<Camera>(true)).First(c => c.CompareTag("MainCamera"));
        s_Walker = s_Cam.transform.parent;
        s_Pb = PavilionBounds(roots);
        // 녹화 중에는 스크립트로 카메라를 움직임
        if (s_Walker.TryGetComponent<SceneWalker>(out var sw)) sw.enabled = false;
        if (s_Walker.TryGetComponent<CharacterController>(out var cc)) cc.enabled = false;
        PoseWalker(s_Walker, s_Cam.transform, s_Pb, 0f);
        s_Cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;

        var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "S28 Game View";
        movie.Enabled = true;
        movie.EncoderSettings = new CoreEncoderSettings
        {
            Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High
        };
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1920, OutputHeight = 1080 };
        movie.AudioInputSettings.PreserveAudio = false;
        movie.OutputFile = Path.GetFullPath(Path.Combine(OutDir, "S28_GameView"));
        settings.AddRecorderSettings(movie);
        settings.FrameRatePlayback = FrameRatePlayback.Constant;
        settings.FrameRate = 30;
        settings.CapFrameRate = true;
        settings.SetRecordModeToTimeInterval(RecStart, RecStart + RecLength);
        s_Controller = new RecorderController(settings);
        s_Controller.PrepareRecording();
        s_Controller.StartRecording();
        EditorApplication.update += DriveRecording;
        Debug.Log($"[S28] 녹화 시작 ({RecStart}~{RecStart + RecLength}초)");
    }

    static void DriveRecording()
    {
        if (!EditorApplication.isPlaying) { EditorApplication.update -= DriveRecording; return; }
        float t = Time.time - RecStart;
        s_Cam.GetUniversalAdditionalCameraData().renderPostProcessing = t >= PpOnAt;
        PoseWalker(s_Walker, s_Cam.transform, s_Pb, (t - WalkAt) / (RecLength - WalkAt - 0.5f));

        if (s_Controller == null || s_Controller.IsRecording() || Time.time < RecStart + RecLength + 0.5f) return;
        EditorApplication.update -= DriveRecording;
        s_Controller = null;
        Debug.Log("[S28] 녹화 완료: " + Path.GetFullPath(Path.Combine(OutDir, "S28_GameView.mp4")));
        EditorApplication.isPlaying = false;
    }

    // ───────────────────────── Inspector 캡처 ─────────────────────────
    static void CaptureInspectors()
    {
        Directory.CreateDirectory(OutDir);
        var inspType = typeof(Editor).Assembly.GetType("UnityEditor.InspectorWindow");
        var win = (EditorWindow)ScriptableObject.CreateInstance(inspType);
        win.titleContent = new GUIContent("S28 Inspector");
        win.ShowUtility();
        float ppp = EditorGUIUtility.pixelsPerPoint;
        float maxH = Screen.currentResolution.height / ppp - 140f;
        win.position = new Rect(80, 60, 520, Mathf.Min(1100f, maxH));

        var jobs = new (string file, string path)[] { ("S28_Profile", ProfilePath), ("S28_Local_Profile", LocalProfilePath) };
        int job = 0, frames = 0, page = 0;
        float prevOffset = -1f;
        void Tick()
        {
            if (job >= jobs.Length)
            {
                EditorApplication.update -= Tick;
                win.Close();
                Debug.Log("[S28] Inspector 캡처 완료: " + Path.GetFullPath(OutDir));
                return;
            }
            if (frames == 0)
            {
                Selection.activeObject = AssetDatabase.LoadAssetAtPath<VolumeProfile>(jobs[job].path);
                ExpandAll(Selection.activeObject as VolumeProfile);
                page = 0; prevOffset = -1f;
            }
            frames++;
            win.Repaint();
            if (frames < 40) return;

            var sv = win.rootVisualElement.Query<ScrollView>().ToList().OrderByDescending(s => s.worldBound.height).FirstOrDefault();
            float offset = sv != null ? sv.scrollOffset.y : 0f;
            if (frames % 20 != 0) return;
            if (Mathf.Approximately(offset, prevOffset)) { job++; frames = 0; return; }   // 더 내려갈 곳 없음
            prevOffset = offset;
            Shot(win, $"Inspector_{jobs[job].file}_{++page}.png");
            if (sv == null) { job++; frames = 0; return; }
            sv.scrollOffset = new Vector2(0, offset + sv.contentViewport.layout.height - 40f);
        }
        EditorApplication.update += Tick;
    }

    static void ExpandAll(VolumeProfile p)
    {
        if (p == null) return;
        // URP의 Volume 컴포넌트 접힘 상태(EditorPrefs)를 모두 펼침으로
        foreach (var c in p.components)
        {
            var f = typeof(VolumeComponent).GetField("m_Expanded", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            f?.SetValue(c, true);
        }
    }

    static void Shot(EditorWindow win, string file)
    {
        float ppp = EditorGUIUtility.pixelsPerPoint;
        var r = win.position;
        int w = Mathf.RoundToInt(r.width * ppp), h = Mathf.RoundToInt(r.height * ppp);
        var px = InternalEditorUtility.ReadScreenPixel(r.position, w, h);
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(Path.Combine(OutDir, file), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    // ───────────────────────── helpers ─────────────────────────
    static VolumeProfile NewProfile(string path)
    {
        if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
        var p = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(p, path);
        return p;
    }

    // Inspector의 Add Override와 같은 동작: 컴포넌트를 Profile 에셋 안에 서브 에셋으로 넣음
    static T Add<T>(VolumeProfile p) where T : VolumeComponent
    {
        var c = p.Add<T>(false);
        c.name = typeof(T).Name;
        c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(c, p);
        return c;
    }

    static void Save(VolumeProfile p)
    {
        foreach (var c in p.components) EditorUtility.SetDirty(c);
        EditorUtility.SetDirty(p);
        AssetDatabase.SaveAssets();
    }

    // 색 고르기 창의 0~255 값. HDR 색 칸은 선형 공간에 저장됨
    static Color Ldr(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);
    static Color Hdr(int r, int g, int b) => Ldr(r, g, b).linear;
}
