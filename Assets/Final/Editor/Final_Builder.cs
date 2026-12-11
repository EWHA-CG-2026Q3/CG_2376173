// 기말 장면 빌더: 메뉴 CG > Final > Build Final Scene
// 1) Assets/Mid/Mid_LotusPavilion.unity 를 Assets/Final/Final_LotusPavilion.unity 로 복사해 연다 (이미 있으면 그대로 연다)
// 2) 돌·이끼·파문 텍스처를 코드로 만들고, 재질과 Final_Profile(포스트프로세싱)을 만든다
// 3) 석등, 아치 다리, 나룻배(ProBuilder), 데칼, 카메라 경로, 불빛, 이름표를 배치한다
// 다시 실행하면 "Final" 오브젝트를 지우고 새로 만든다 (직접 옮긴 위치는 덮어씀)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.ProBuilder;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;
using UnityEngine.VFX;
using Math = UnityEngine.ProBuilder.Math;
using Object = UnityEngine.Object;
using EditorUtility = UnityEditor.EditorUtility;

public static class Final_Builder
{
    const string Dir = "Assets/Final";
    const string MidScene = "Assets/Mid/Mid_LotusPavilion.unity";
    const string ScenePath = Dir + "/Final_LotusPavilion.unity";
    const string ProfilePath = Dir + "/Final_Profile.asset";
    const string TexDir = Dir + "/Textures";
    const string MatDir = Dir + "/Materials";
    const string RippleVfxPath = Dir + "/VFX/Final_LotusRipple.vfx";
    const string WoodTexPath = "Assets/ThirdParty/Pavilion/Textures/Wood_a.png";
    const float WaterY = 0.05f;

    [MenuItem("CG/Final/Build Final Scene")]
    static void BuildMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Build();
    }

    [MenuItem("CG/Final/Rebuild Profile Only")]
    static void ProfileMenu() => BuildProfile();

    static void Build()
    {
        Folder(Dir); Folder(TexDir); Folder(MatDir); Folder(Dir + "/VFX");
        if (!File.Exists(ScenePath)) AssetDatabase.CopyAsset(MidScene, ScenePath);
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        // ── 텍스처와 재질 ──
        var tex = BuildTextures();
        var mStone = StoneMat("Mat_Final_StoneLantern", tex, new Color(0.92f, 0.9f, 0.86f), 1.5f);
        var mBridge = BridgeMat(tex);
        var mPetal = PetalMat("Mat_Final_LotusPetal", 0f, 0.9f);
        var mLanternPetal = PetalMat("Mat_Final_LanternPetal", 0.05f, 0.7f);   // 속 불빛이 꽃잎을 뚫고 하얗게 날아가지 않게
        var mWood = WoodMat();
        var mMoss = MossMat(tex.moss);
        var mCore = CoreMat();

        // ── 포스트프로세싱 ──
        var profile = BuildProfile();
        var gv = Find(scene, "Global Volume");
        if (gv != null) gv.GetComponent<Volume>().sharedProfile = profile;
        SetupNightLighting(scene);

        // ── 다시 만들기: 이전 결과 지우기 ──
        var old = Find(scene, "Final");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var root = new GameObject("Final").transform;

        // ── 정자 계단 방향 찾기 ──
        Vector3 pavCenter = Vector3.zero, dir = Vector3.back, foot = new Vector3(0, 0, -4);
        var pav = Find(scene, "Pavilion");
        var stair = Find(scene, "Pavilion_Stair");
        if (pav != null && stair != null)
        {
            Bounds pb = GetBounds(pav), sb = GetBounds(stair);
            pavCenter = pb.center;
            Vector3 d = sb.center - pb.center; d.y = 0;
            dir = Mathf.Abs(d.x) > Mathf.Abs(d.z) ? new Vector3(Mathf.Sign(d.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(d.z));
            float reach = Vector3.Dot(sb.extents, new Vector3(Mathf.Abs(dir.x), 0, Mathf.Abs(dir.z)));
            foot = sb.center + dir * reach; foot.y = 0f;
            Debug.Log($"[Final] 계단 방향 {dir}, 계단 끝 {foot}, 정자 중심 {pavCenter}");
        }
        else Debug.LogWarning("[Final] Pavilion_Stair를 찾지 못해 -z 방향을 씀");
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        Quaternion faceOut = Quaternion.LookRotation(dir);

        // ── 아치 다리 (곡면 메시) ──
        var bridgeGo = new GameObject("Final_ArchBridge", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
        bridgeGo.transform.SetParent(root);
        bridgeGo.transform.SetPositionAndRotation(foot + dir * 0.05f, faceOut);
        bridgeGo.GetComponent<MeshRenderer>().sharedMaterial = mBridge;
        var bridge = bridgeGo.AddComponent<Final_ArchBridgeMesh>();
        bridge.Build();
        float span = bridge.Span;
        Vector3 BridgeAt(float u, float x) => bridgeGo.transform.TransformPoint(bridge.DeckPoint(u, x));
        Vector3 endCenter = foot + dir * (span + 0.05f);

        // ── 석등 두 기 (코드 메시 + 돌 셰이더) + 안쪽 불빛 → 다리로 들어오는 동선을 밝힘 ──
        float side = bridge.Width * 0.5f * 1.35f + 0.55f;
        var lanternL = StoneLantern(root, "Final_StoneLantern_L", endCenter + dir * 0.7f - right * side, faceOut, mStone, mCore);
        var lanternR = StoneLantern(root, "Final_StoneLantern_R", endCenter + dir * 0.7f + right * side, faceOut, mStone, mCore);

        // 디딤돌: 석등 사이에서 바깥으로 이어지는 넓적한 돌 (장식, 요구 항목 아님)
        var steps = new GameObject("Final_SteppingStones").transform; steps.SetParent(root);
        for (int i = 0; i < 4; i++)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            s.name = "Stone_" + i;
            s.transform.SetParent(steps);
            s.transform.position = endCenter + dir * (1.6f + i * 1.05f) + right * (i % 2 == 0 ? 0.25f : -0.25f) + Vector3.up * 0.06f;
            s.transform.localScale = new Vector3(0.75f - i * 0.04f, 0.06f, 0.62f - i * 0.03f);
            s.transform.rotation = Quaternion.Euler(0, 23f * i, 0);
            s.GetComponent<MeshRenderer>().sharedMaterial = mStone;
        }
        // 계단 발치 불빛 (코멘트 반영: 외부 계단이 어두움)
        PointLight(root, "Final_PathLight_Stair", foot + dir * 0.6f + Vector3.up * 0.5f, new Color(1f, 0.72f, 0.45f), 2.5f, 5f);

        // ── 나룻배 (ProBuilder) ──
        Vector3 boatPos = foot + dir * (span * 0.5f) + right * 3.6f + Vector3.up * 0.13f;
        var boat = Boat(boatPos, Quaternion.LookRotation(Quaternion.Euler(0, 35f, 0) * dir), mWood);
        boat.transform.SetParent(root);
        // 은은한 달빛 보조광: 배가 연등·석등 불빛에서 멀어 윤곽이 보이게 (배 위 등불은 장면이 밝아져 뺌)
        PointLight(boat.transform, "BoatFillLight", boatPos + Vector3.up * 2.5f - dir * 1.5f, new Color(0.6f, 0.7f, 1f), 1.2f, 5f);

        // ── 데칼: 다리 위 이끼 ──
        var decals = new GameObject("Final_MossDecals").transform; decals.SetParent(root);
        var d0 = MossDecal(decals, "Decal_Moss_0", BridgeAt(0.1f, -0.55f), 0.9f, 20f, mMoss);
        MossDecal(decals, "Decal_Moss_1", BridgeAt(0.52f, 0.5f), 0.7f, 140f, mMoss);
        MossDecal(decals, "Decal_Moss_2", BridgeAt(0.88f, -0.2f), 1.0f, 260f, mMoss);

        // ── 연못 위 연꽃: 다리 자리에 있는 것은 숨기고, 셰이더와 흔들림을 붙임 ──
        var garden = Find(scene, "LotusGarden");
        var lights = new[] { "LanternLight_1", "LanternLight_2", "LanternLight_3" }.Select(n => Find(scene, n)).Where(t => t != null).ToArray();
        Transform heroLotus = null;
        if (garden != null)
        {
            Vector3 heroSpot = foot + dir * (span * 0.45f) - right * 3.5f;
            float best = float.MaxValue;
            foreach (Transform c in garden)
            {
                c.gameObject.SetActive(true);
                Vector3 local = Quaternion.Inverse(faceOut) * (c.position - foot);
                bool onBridge = local.z > -0.6f && local.z < span + 1.4f && Mathf.Abs(local.x) < bridge.Width * 0.85f + 0.6f;
                bool onStones = local.z > span && local.z < span + 6f && Mathf.Abs(local.x) < side + 0.6f;
                if (onBridge || onStones) { c.gameObject.SetActive(false); continue; }
                if (!c.name.StartsWith("Lotus_")) continue;
                c.GetComponent<MeshRenderer>().sharedMaterial = mPetal;
                float dist = (c.position - heroSpot).sqrMagnitude;
                if (dist < best) { best = dist; heroLotus = c; }
            }
            var bob = garden.GetComponent<Final_LotusBob>();
            if (bob == null) bob = garden.gameObject.AddComponent<Final_LotusBob>();
            var vfxGo = new GameObject("Final_LotusRipple");
            vfxGo.transform.SetParent(root);
            vfxGo.transform.position = heroLotus != null ? new Vector3(heroLotus.position.x, WaterY, heroLotus.position.z) : Vector3.zero;
            var vfx = vfxGo.AddComponent<VisualEffect>();
            var vfxAsset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(RippleVfxPath);
            if (vfxAsset == null && EditorApplication.ExecuteMenuItem("CG/Final/Make Lotus Ripple VFX"))   // 없으면 코드로 만듦
                vfxAsset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(RippleVfxPath);
            if (vfxAsset != null) vfx.visualEffectAsset = vfxAsset;
            else Debug.LogWarning("[Final] " + RippleVfxPath + " 가 아직 없음: 안내서대로 만든 뒤 다시 Build 하거나 Final_LotusRipple에 직접 넣기");
            var so = new SerializedObject(bob);
            so.FindProperty("rippleVfx").objectReferenceValue = vfx;
            so.FindProperty("waterY").floatValue = WaterY;
            var lp = so.FindProperty("lanterns");
            lp.arraySize = lights.Length;
            for (int i = 0; i < lights.Length; i++) lp.GetArrayElementAtIndex(i).objectReferenceValue = lights[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            Label(vfxGo.transform, "[기말] 심화: VFX: 연꽃 파문", new Vector3(0, 0.9f, 0));
        }

        // ── 연등: 꽃잎 셰이더, 불규칙 궤도, 밝기 낮추기 (코멘트 반영) ──
        for (int i = 1; i <= 3; i++)
        {
            var l = Find(scene, "FloatingLotusLantern_" + i);
            if (l == null) continue;
            l.GetComponent<MeshRenderer>().sharedMaterial = mLanternPetal;
            var fl = l.GetComponent<Mid_FloatingLantern>();
            if (fl != null)
            {
                var so = new SerializedObject(fl);
                so.FindProperty("radiusWobble").floatValue = 1.4f;
                so.FindProperty("angleWobbleDeg").floatValue = 35f;
                so.FindProperty("wobbleSpeed").floatValue = 0.05f + 0.02f * i;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        foreach (var t in lights)
        {
            var li = t.GetComponent<Light>();
            if (li != null) { li.intensity = 4.5f; li.range = 12f; li.color = new Color(1f, 0.66f, 0.62f); }
        }

        // ── 카메라 경로 ──
        var constellation = Find(scene, "Constellation");
        Vector3 sky = (constellation != null ? constellation.position : Vector3.zero) + new Vector3(25f, 42f, 74f);
        Vector3 lotusPos = heroLotus != null ? heroLotus.position : foot - right * 3.5f;
        Vector3 inside = pavCenter; inside.y = 1.9f;
        var knots = new List<(Vector3 pos, Vector3 look)>
        {
            (endCenter + dir * 7f + right * 2.5f + Vector3.up * 2.4f, endCenter + Vector3.up * 0.8f),            // 멀리서 석등 두 기
            (endCenter + dir * 2.4f - right * 1.4f + Vector3.up * 1.3f, lanternL.position + Vector3.up * 1.2f), // 석등 가까이
            (BridgeAt(0.75f, 0) + right * 2.6f + Vector3.up * 1.2f, BridgeAt(0.5f, 0)),                           // 다리 옆: 곡면과 이끼 데칼
            (boatPos + (boatPos - BridgeAt(0.5f, 0)).normalized * -0.5f + Vector3.up * 1.8f + dir * 2f, boatPos),  // 나룻배
            (lotusPos + (dir + right * 0.3f).normalized * 2.2f + Vector3.up * 0.9f, lotusPos),                   // 낮게: 연꽃과 파문
            (foot + dir * 2.2f + Vector3.up * 1.8f, inside),                                                       // 계단 앞에서 정자 안으로
            (inside - dir * 0.2f + Vector3.up * 0.4f, inside - dir * 8f + Vector3.up * 0.8f),                     // 정자 안에서 도는 연등 쪽
            (pavCenter - dir * 9f + right * 4f + Vector3.up * 6f, sky),                                            // 높이 올라 북두칠성
            (endCenter + dir * 10f + Vector3.up * 5f, pavCenter + Vector3.up * 1.5f),                              // 장면 전체
        };
        var pathGo = new GameObject("Final_CameraPath");
        pathGo.transform.SetParent(root);
        var container = pathGo.AddComponent<SplineContainer>();
        var spline = new Spline();
        foreach (var k in knots) spline.Add(new BezierKnot((float3)k.pos), TangentMode.AutoSmooth);
        container.Spline = spline;

        var camGo = new GameObject("Final_PathCamera", typeof(Camera), typeof(AudioListener));
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(root);
        var cam = camGo.GetComponent<Camera>();
        var walkerCam = Find(scene, "SceneWalker")?.GetComponentInChildren<Camera>(true);
        if (walkerCam != null) cam.CopyFrom(walkerCam);   // 하늘색, Clear 방식 등 걷기 카메라와 같게
        camGo.transform.SetParent(root);
        cam.nearClipPlane = 0.05f; cam.farClipPlane = 400f; cam.fieldOfView = 55f;
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        cam.enabled = false;
        var cp = camGo.AddComponent<Final_CameraPath>();
        {
            var so = new SerializedObject(cp);
            so.FindProperty("path").objectReferenceValue = container;
            so.FindProperty("walkerCamera").objectReferenceValue = walkerCam;
            var lt = so.FindProperty("lookTargets");
            lt.arraySize = knots.Count;
            for (int i = 0; i < knots.Count; i++) lt.GetArrayElementAtIndex(i).vector3Value = knots[i].look;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        cp.Place(0f);

        // ── 이름표 ──
        var anyLotus = heroLotus;
        if (anyLotus != null) Label(anyLotus, "[중간] ① 반복문 메시: 연꽃", new Vector3(0, 0.55f, 0));
        if (lights.Length > 0) Label(lights[0], "[중간] ④ 변환: 행렬로 도는 연등", new Vector3(0, 0.6f, 0));
        if (lights.Length > 1) Label(lights[1], "[기말] ⑤ 조명 1: 연꽃잎 셰이더", new Vector3(0, 0.6f, 0));
        if (constellation != null) Label(constellation, "[중간] 추가 요소: ③ OpenGL 북두칠성", new Vector3(25f, 44f, 74f));
        Label(lanternL, "[기말] 코드 메시: 석등", new Vector3(0, 2.4f, 0));
        Label(lanternR, "[기말] ⑤ 조명 2: 돌 셰이더", new Vector3(0, 2.4f, 0));
        Label(boat.transform, "[기말] ProBuilder 메시: 나룻배", new Vector3(0, 0.8f, 0));
        Label(bridgeGo.transform, "[기말] ⑥ 곡면 메시: 아치 다리", faceOut * new Vector3(0, 2.2f, span * 0.5f));
        Label(pathGo.transform, "[기말] ⑥ 카메라 경로: C 키", knots[1].pos - pathGo.transform.position + Vector3.down * 0.3f);
        Label(d0, "[기말] 심화: 데칼: 다리 위 이끼", new Vector3(0, 0.6f, 0));
        if (gv != null) Label(gv, "[기말] 심화: 포스트프로세싱: Final_Profile", pavCenter - gv.position + new Vector3(0, 3.2f, 0));

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Final] 완료: {ScenePath} / 석등 삼각형 {lanternL.GetComponent<Final_StoneLanternMesh>().TriangleCount}개");
    }

    // 달빛과 환경광: 중간 장면의 Directional Light 색이 검정(0,0,0)이라 주광원이 꺼져 있었음
    static void SetupNightLighting(Scene scene)
    {
        var dl = Find(scene, "Directional Light");
        if (dl != null)
        {
            var l = dl.GetComponent<Light>();
            l.color = new Color(0.62f, 0.72f, 1f);      // 푸른 달빛
            l.intensity = 0.55f;
            dl.rotation = Quaternion.Euler(38f, -30f, 0f);   // 다리·석등 쪽(-z)에서 보이는 면이 밝게
        }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.16f, 0.20f, 0.36f);
        RenderSettings.ambientEquatorColor = new Color(0.10f, 0.12f, 0.17f);
        RenderSettings.ambientGroundColor = new Color(0.05f, 0.05f, 0.06f);
    }

    // ───────────────────────── 오브젝트 ─────────────────────────

    static Transform StoneLantern(Transform parent, string name, Vector3 pos, Quaternion rot, Material stone, Material core)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
        go.transform.SetParent(parent);
        go.transform.SetPositionAndRotation(pos, rot);
        go.GetComponent<MeshRenderer>().sharedMaterial = stone;
        var m = go.AddComponent<Final_StoneLanternMesh>();
        m.Build();
        go.GetComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
        // 화사석 안의 불씨와 불빛
        var flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        flame.name = "Flame";
        Object.DestroyImmediate(flame.GetComponent<Collider>());
        flame.transform.SetParent(go.transform);
        flame.transform.localPosition = Vector3.up * m.ChamberCenterY;
        flame.transform.localScale = Vector3.one * 0.09f;
        flame.GetComponent<MeshRenderer>().sharedMaterial = core;
        flame.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        PointLight(go.transform, "LanternLight", go.transform.position + Vector3.up * m.ChamberCenterY, new Color(1f, 0.7f, 0.42f), 3.5f, 7f);
        return go.transform;
    }

    static void PointLight(Transform parent, string name, Vector3 pos, Color c, float intensity, float range)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = c; l.intensity = intensity; l.range = range;
        l.shadows = LightShadows.None;
    }

    // 나룻배: 상자 → 앞면 밀어내기(뱃머리) → 뒷면 밀어내기(고물) → 윗면 Inset 후 아래로 밀어내기(속 파기)
    static ProBuilderMesh Boat(Vector3 pos, Quaternion rot, Material wood)
    {
        var pb = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(0.9f, 0.32f, 1.7f));
        pb.gameObject.name = "Final_Boat";
        pb.SetMaterial(pb.faces, wood);
        Finish(pb);

        // 1) 뱃머리: 앞면을 0.6 밀어내고, 그 면의 정점을 가운데로 모으며 들어 올림
        var bow = FaceWhere(pb, Vector3.forward);
        pb.Extrude(new[] { bow }, ExtrudeMethod.FaceNormal, 0.6f);
        Finish(pb);
        MoveShared(pb, bow.distinctIndexes, p => new Vector3(p.x * 0.1f, p.y + (p.y > 0 ? 0.14f : 0.06f), p.z));
        Finish(pb);

        // 2) 고물: 뒷면을 0.3 밀어내고 조금 좁히며 들어 올림
        var stern = FaceWhere(pb, Vector3.back);
        pb.Extrude(new[] { stern }, ExtrudeMethod.FaceNormal, 0.3f);
        Finish(pb);
        MoveShared(pb, stern.distinctIndexes, p => new Vector3(p.x * 0.62f, p.y + (p.y > 0 ? 0.07f : 0.04f), p.z));
        Finish(pb);

        // 3) 속 파기: 가운데 윗면을 안쪽으로 줄이고(Inset) 아래로 밀어냄
        var top = FaceWhere(pb, Vector3.up);
        pb.Extrude(new[] { top }, ExtrudeMethod.FaceNormal, 0f);
        Finish(pb);
        var idx = top.distinctIndexes.ToArray();
        Vector3 c = Vector3.zero; foreach (int i in idx) c += pb.positions[i]; c /= idx.Length;
        MoveShared(pb, idx, p => new Vector3(c.x + (p.x - c.x) * 0.82f, p.y, c.z + (p.z - c.z) * 0.88f));
        Finish(pb);
        pb.Extrude(new[] { top }, ExtrudeMethod.FaceNormal, 0f);
        Finish(pb);
        MoveShared(pb, top.distinctIndexes, p => p + Vector3.down * 0.24f);
        Finish(pb);

        // 4) 바닥을 좁혀 배 밑이 둥글게 모이도록
        var bottom = FaceWhere(pb, Vector3.down);
        MoveShared(pb, bottom.distinctIndexes, p => new Vector3(p.x * 0.6f, p.y - 0.04f, p.z));
        Finish(pb);

        pb.transform.SetPositionAndRotation(pos, rot);
        return pb;
    }

    static Transform MossDecal(Transform parent, string name, Vector3 surface, float size, float yaw, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = surface + Vector3.up * 0.25f;
        go.transform.rotation = Quaternion.Euler(90f, yaw, 0f);   // 위에서 아래로 투사
        var dp = go.AddComponent<DecalProjector>();
        dp.material = mat;
        dp.size = new Vector3(size, size * 0.8f, 0.6f);
        dp.pivot = new Vector3(0, 0, 0.3f);
        dp.fadeFactor = 0.9f;
        return go.transform;
    }

    static void Label(Transform t, string text, Vector3 offset)
    {
        var l = t.GetComponent<FinalLabel>();
        if (l == null) l = t.gameObject.AddComponent<FinalLabel>();
        var so = new SerializedObject(l);
        so.FindProperty("label").stringValue = text;
        so.FindProperty("offset").vector3Value = offset;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ───────────────────────── 텍스처 (코드로 생성) ─────────────────────────

    struct Tex { public Texture2D baseMap, normal, ao, moss, ripple; }

    static Tex BuildTextures()
    {
        const int N = 512;
        var h = new float[N, N];
        var col = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (float)x / N, v = (float)y / N;
                float big = TileFbm(u, v, 4f, 5, 11f);              // 큰 얼룩
                float grain = TileFbm(u, v, 32f, 3, 47f);           // 자잘한 알갱이
                float pits = Mathf.Clamp01((TileFbm(u, v, 18f, 2, 83f) - 0.62f) * 6f);   // 패인 자국
                float hh = big * 0.6f + grain * 0.4f - pits * 0.35f;
                h[x, y] = hh;
                float g = 0.36f + big * 0.22f + (grain - 0.5f) * 0.12f - pits * 0.12f;
                // 화강암처럼 밝고 어두운 점을 섞음
                float speck = TileFbm(u, v, 90f, 1, 131f);
                if (speck > 0.72f) g += 0.12f; else if (speck < 0.25f) g -= 0.08f;
                col[y * N + x] = new Color(g * 1.02f, g, g * 0.95f, 1);
            }
        var baseMap = SavePng("T_Final_Stone_Base", N, col, true, false, TextureWrapMode.Repeat);

        // 높이의 기울기로 normal을 만듦 (접선 공간: x=오른쪽, y=위쪽, z=면 밖)
        var nrm = new Color[N * N];
        var ao = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = h[(x + 1) % N, y] - h[(x - 1 + N) % N, y];
                float dy = h[x, (y + 1) % N] - h[x, (y - 1 + N) % N];
                Vector3 n = new Vector3(-dx * 6f, -dy * 6f, 1f).normalized;
                nrm[y * N + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1);
                // 주변보다 낮은 곳일수록 어둡게 (홈 안쪽은 환경광이 덜 닿음)
                float avg = 0f;
                for (int k = -3; k <= 3; k++) avg += h[(x + k + N) % N, y] + h[x, (y + k + N) % N];
                avg /= 14f;
                float a = Mathf.Clamp01(1f - Mathf.Max(0, avg - h[x, y]) * 5f);
                a = Mathf.Lerp(0.55f, 1f, a);
                ao[y * N + x] = new Color(a, a, a, 1);
            }
        var normal = SavePng("T_Final_Stone_Normal", N, nrm, false, true, TextureWrapMode.Repeat);
        var aoTex = SavePng("T_Final_Stone_AO", N, ao, false, false, TextureWrapMode.Repeat);

        // 이끼 데칼: 가운데가 진하고 가장자리로 갈수록 성기게 흩어짐
        const int M = 256;
        var moss = new Color[M * M];
        for (int y = 0; y < M; y++)
            for (int x = 0; x < M; x++)
            {
                float u = (float)x / M, v = (float)y / M;
                float r = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                float n = TileFbm(u, v, 6f, 5, 211f);
                float fine = TileFbm(u, v, 40f, 2, 307f);
                float a = Mathf.Clamp01((n * 1.4f - r * 0.95f + fine * 0.25f - 0.15f) * 3.5f);
                Color c = Color.Lerp(new Color(0.12f, 0.2f, 0.08f), new Color(0.32f, 0.42f, 0.16f), fine);
                c.a = a;
                moss[y * M + x] = c;
            }
        var mossTex = SavePng("T_Final_MossDecal", M, moss, true, false, TextureWrapMode.Clamp, true);

        // 파문 링: 바깥 고리 하나와 안쪽의 옅은 고리
        var ring = new Color[M * M];
        for (int y = 0; y < M; y++)
            for (int x = 0; x < M; x++)
            {
                float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f) / M, new Vector2(0.5f, 0.5f)) * 2f;
                float a = Mathf.Exp(-Mathf.Pow((r - 0.86f) / 0.05f, 2)) + 0.45f * Mathf.Exp(-Mathf.Pow((r - 0.62f) / 0.04f, 2));
                ring[y * M + x] = new Color(1, 1, 1, Mathf.Clamp01(a));
            }
        var ripple = SavePng("T_Final_RippleRing", M, ring, true, false, TextureWrapMode.Clamp, true);

        return new Tex { baseMap = baseMap, normal = normal, ao = aoTex, moss = mossTex, ripple = ripple };
    }

    // 이어 붙여도 이음매가 없는 fBm: 네 모서리에서 뽑은 노이즈를 u, v로 섞음
    static float TileFbm(float u, float v, float freq, int octaves, float seed)
    {
        float Sample(float x, float y)
        {
            float sum = 0, amp = 0.5f, f = freq, norm = 0;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Mathf.PerlinNoise(x * f + seed + o * 13.1f, y * f + seed * 0.7f + o * 7.3f);
                norm += amp; amp *= 0.5f; f *= 2f;
            }
            return sum / norm;
        }
        return Sample(u, v) * (1 - u) * (1 - v) + Sample(u - 1, v) * u * (1 - v)
             + Sample(u, v - 1) * (1 - u) * v + Sample(u - 1, v - 1) * u * v;
    }

    static Texture2D SavePng(string name, int size, Color[] px, bool srgb, bool normalMap, TextureWrapMode wrap, bool alpha = false)
    {
        string path = TexDir + "/" + name + ".png";
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false, !srgb);
        t.SetPixels(px);
        t.Apply();
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
        imp.sRGBTexture = srgb;
        imp.wrapMode = wrap;
        imp.alphaIsTransparency = alpha;
        imp.mipmapEnabled = true;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ───────────────────────── 재질 ─────────────────────────

    static Material Mat(string name, string shader)
    {
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var sh = Shader.Find(shader);
        if (sh == null) { Debug.LogError("[Final] 셰이더 없음: " + shader); sh = Shader.Find("Universal Render Pipeline/Lit"); }
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        else m.shader = sh;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material StoneMat(string name, Tex t, Color tint, float tiling)
    {
        var m = Mat(name, "CG/Final_StoneLit");
        m.SetTexture("_BaseMap", t.baseMap);
        m.SetTextureScale("_BaseMap", Vector2.one * tiling);
        m.SetTexture("_NormalMap", t.normal);
        m.SetTexture("_OcclusionMap", t.ao);
        m.SetColor("_BaseColor", tint);
        m.SetColor("_SkyAmbient", new Color(0.30f, 0.34f, 0.50f));
        m.SetColor("_GroundAmbient", new Color(0.10f, 0.10f, 0.12f));
        return m;
    }

    // 다리는 데칼(DBuffer)을 받아야 해서 URP Lit에 같은 돌 텍스처를 씀
    static Material BridgeMat(Tex t)
    {
        var m = Mat("Mat_Final_BridgeStone", "Universal Render Pipeline/Lit");
        m.SetTexture("_BaseMap", t.baseMap);
        m.SetColor("_BaseColor", new Color(0.82f, 0.82f, 0.86f));
        m.SetTexture("_BumpMap", t.normal);
        m.SetFloat("_BumpScale", 1f);
        m.EnableKeyword("_NORMALMAP");
        m.SetTexture("_OcclusionMap", t.ao);
        m.EnableKeyword("_OCCLUSIONMAP");
        m.SetFloat("_Smoothness", 0.25f);
        m.SetTextureScale("_BaseMap", Vector2.one * 0.8f);
        return m;
    }

    static Material PetalMat(string name, float emission, float trans)
    {
        var m = Mat(name, "CG/Final_LotusPetal");
        m.SetFloat("_Emission", emission);
        m.SetFloat("_TransStrength", trans);
        m.SetColor("_Ambient", new Color(0.26f, 0.24f, 0.34f));
        m.SetColor("_InnerColor", new Color(1f, 0.82f, 0.38f));   // 안쪽 노랑
        m.SetColor("_TipColor", new Color(1f, 0.42f, 0.62f));     // 꽃잎 끝 분홍
        m.SetFloat("_HeightMin", 0.04f);
        m.SetFloat("_HeightMax", 0.17f);
        m.SetFloat("_Wrap", 0.35f);
        m.SetFloat("_Shininess", 32f);
        m.SetFloat("_SpecStrength", 0.2f);
        return m;
    }

    static Material WoodMat()
    {
        var m = Mat("Mat_Final_BoatWood", "Universal Render Pipeline/Lit");
        var wood = AssetDatabase.LoadAssetAtPath<Texture2D>(WoodTexPath);
        if (wood != null) m.SetTexture("_BaseMap", wood);
        m.SetColor("_BaseColor", new Color(0.95f, 0.8f, 0.65f));
        m.SetFloat("_Smoothness", 0.2f);
        return m;
    }

    static Material MossMat(Texture2D moss)
    {
        var m = Mat("Mat_Final_MossDecal", "Shader Graphs/Decal");
        m.SetTexture("Base_Map", moss);
        return m;
    }

    static Material CoreMat()
    {
        var m = Mat("Mat_Final_LanternFlame", "Universal Render Pipeline/Unlit");
        m.SetColor("_BaseColor", new Color(1f, 0.75f, 0.45f) * 2.5f);
        return m;
    }

    // ───────────────────────── 포스트프로세싱 ─────────────────────────

    static VolumeProfile BuildProfile()
    {
        if (File.Exists(ProfilePath)) AssetDatabase.DeleteAsset(ProfilePath);
        var p = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(p, ProfilePath);

        // Bloom: 연등·석등 불빛만 은은하게 (채점 대상 아님, 중간보다 약하게)
        var bloom = Add<Bloom>(p);
        bloom.threshold.Override(1.1f);
        bloom.intensity.Override(0.7f);
        bloom.scatter.Override(0.6f);

        // 밤 연못 색: ACES로 밝은 불빛이 하얗게 날아가지 않게, 전체는 푸르게
        Add<Tonemapping>(p).mode.Override(TonemappingMode.Neutral);   // ACES는 밤 장면을 너무 어둡고 탁하게 만들어 Neutral로
        var ca = Add<ColorAdjustments>(p);
        ca.postExposure.Override(1.5f);   // 중간(1.4)과 비슷하게, ACES가 중간 밝기를 낮추는 만큼 보정
        ca.contrast.Override(4f);
        ca.colorFilter.Override(new Color(0.85f, 0.89f, 1f));
        ca.saturation.Override(0f);

        var wb = Add<WhiteBalance>(p);
        wb.temperature.Override(-6f);
        wb.tint.Override(2f);

        // 그림자는 남색·청록, 밝은 곳은 분홍빛 (코멘트: 남색과 청록 위에 연등 근처만 분홍)
        var st = Add<SplitToning>(p);
        st.shadows.Override(new Color(0.42f, 0.5f, 0.6f));
        st.highlights.Override(new Color(1f, 0.86f, 0.9f));
        st.balance.Override(0f);

        // 시선을 가운데(정자)로
        var vig = Add<Vignette>(p);
        vig.color.Override(new Color(0.02f, 0.03f, 0.08f));
        vig.intensity.Override(0.18f);
        vig.smoothness.Override(0.45f);

        // 먼 연못 가장자리를 흐리게
        var dof = Add<DepthOfField>(p);
        dof.mode.Override(DepthOfFieldMode.Gaussian);
        dof.gaussianStart.Override(30f);
        dof.gaussianEnd.Override(80f);
        dof.gaussianMaxRadius.Override(0.5f);

        foreach (var c in p.components) EditorUtility.SetDirty(c);
        EditorUtility.SetDirty(p);
        AssetDatabase.SaveAssets();
        return p;
    }

    static T Add<T>(VolumeProfile p) where T : VolumeComponent
    {
        var c = p.Add<T>(false);
        c.name = typeof(T).Name;
        c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(c, p);
        return c;
    }

    // ───────────────────────── 도우미 ─────────────────────────

    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        Folder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    static Transform Find(Scene scene, string name)
    {
        foreach (var r in scene.GetRootGameObjects())
            foreach (var t in r.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
        return null;
    }

    static Bounds GetBounds(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.one);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static void Finish(ProBuilderMesh pb)
    {
        pb.ToMesh();
        pb.Refresh();
        pb.Optimize();
    }

    static Face FaceWhere(ProBuilderMesh pb, Vector3 normal) =>
        pb.faces.OrderByDescending(f => Vector3.Dot(Math.Normal(pb, f), normal)).First();

    static void MoveShared(ProBuilderMesh pb, IEnumerable<int> indexes, Func<Vector3, Vector3> f)
    {
        var sel = new HashSet<int>(indexes);
        var pos = pb.positions.ToArray();
        foreach (var group in pb.sharedVertices)
        {
            if (!group.Any(sel.Contains)) continue;
            Vector3 np = f(pos[group[0]]);
            foreach (int i in group) pos[i] = np;
        }
        pb.positions = pos;
    }
}
