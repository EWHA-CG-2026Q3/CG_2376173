using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.ProBuilder;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;
using UnityEngine.SceneManagement;
using Math = UnityEngine.ProBuilder.Math;
using Object = UnityEngine.Object;

[InitializeOnLoad]
static class S26_SceneBuilder
{
    const string Dir = "Assets/S26";
    const string PBScenePath = Dir + "/S26_ProBuilder.unity";
    const string LandScenePath = Dir + "/S26_Landscape.unity";
    const string SrcLandscape = S25_SceneBuilder.ScenePath;
    const string ShotDir = "S26_Screenshots";
    const string RebuildFlag = ShotDir + "/.rebuild";

    static S26_SceneBuilder()
    {
        EditorApplication.delayCall += AutoBuild;
    }

    static void AutoBuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        bool flag = File.Exists(RebuildFlag);
        if (File.Exists(PBScenePath) && File.Exists(LandScenePath) && !flag) return;
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
            {
                Debug.LogWarning("[S26] 저장되지 않은 씬이 있어 자동 생성을 건너뜀 — CG > S26 메뉴를 사용하세요.");
                return;
            }
        if (flag) File.Delete(RebuildFlag);
        BuildLandscape(flag);
        BuildProBuilder();
        FrameSceneView();
    }

    [MenuItem("CG/S26/Build ProBuilder Scene")]
    static void BuildProBuilderMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildProBuilder();
        FrameSceneView();
    }

    static void BuildProBuilder()
    {
        EnsureFolder();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        var matShape = LitMat("Mat_S26_Shape", new Color(0.78f, 0.78f, 0.80f), 0.3f);
        var matDiamond = LitMat("Mat_S26_Diamond", new Color(0.55f, 0.80f, 0.95f), 0.8f);
        var matRoof = LitMat("Mat_S26_Roof", new Color(0.70f, 0.20f, 0.15f), 0.2f);
        var matWall = LitMat("Mat_S26_Wall", new Color(0.93f, 0.86f, 0.70f), 0.1f);
        var matCup = LitMat("Mat_S26_Cup", new Color(0.95f, 0.95f, 0.92f), 0.6f);
        AssetDatabase.SaveAssets();

        Pyramid(new Vector3(-3f, 0.5f, 0f), matShape);
        Diamond(new Vector3(-1f, 1.3f, 0f), matDiamond);
        House(new Vector3(1f, 0.5f, 0f), matRoof, matWall);
        Cup(new Vector3(3f, 0.56f, 0f), matCup);

        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";
        floor.transform.localScale = new Vector3(1.2f, 1f, 0.6f);
        floor.GetComponent<Renderer>().sharedMaterial = LitMat("Mat_S26_Floor", new Color(0.35f, 0.37f, 0.40f), 0.1f);

        var cam = Camera.main;
        cam.transform.position = new Vector3(0f, 3.2f, -7.5f);
        cam.transform.LookAt(new Vector3(0f, 0.7f, 0f));

        EditorSceneManager.SaveScene(scene, PBScenePath);
        Debug.Log("[S26] ProBuilder 씬 생성 완료: " + PBScenePath);
    }

    static ProBuilderMesh Pyramid(Vector3 pos, Material mat)
    {
        var pb = NewCube("PB_Pyramid", pos, mat);
        int[] top = Indexes(pb, p => p.y > 0.25f);
        pb.MergeVertices(top, false);
        pb.RemoveDegenerateTriangles();
        Finish(pb);
        return pb;
    }

    static ProBuilderMesh Diamond(Vector3 pos, Material mat)
    {
        var pb = NewCube("PB_Diamond", pos, mat);
        pb.TranslateVertices(new[] { FaceWhere(pb, Vector3.up) }, Vector3.down * 0.8f);
        Finish(pb);
        pb.TranslateVertices(Enumerable.Range(0, pb.vertexCount).ToArray(), Vector3.up * 0.4f);
        Finish(pb);

        var topFace = FaceWhere(pb, Vector3.up);
        pb.Extrude(new[] { topFace }, ExtrudeMethod.FaceNormal, 0.5f);
        Finish(pb);
        pb.MergeVertices(Indexes(pb, p => p.y > 0.5f), false);
        pb.RemoveDegenerateTriangles();
        Finish(pb);

        var bottomFace = FaceWhere(pb, Vector3.down);
        pb.Extrude(new[] { bottomFace }, ExtrudeMethod.FaceNormal, 0.8f);
        Finish(pb);
        pb.MergeVertices(Indexes(pb, p => p.y < -0.8f), false);
        pb.RemoveDegenerateTriangles();
        Finish(pb);
        return pb;
    }

    static ProBuilderMesh House(Vector3 pos, Material roof, Material wall)
    {
        var pb = NewCube("PB_House", pos, wall);
        var top = FaceWhere(pb, Vector3.up);
        pb.Extrude(new[] { top }, ExtrudeMethod.FaceNormal, 0.6f);
        Finish(pb);
        MoveShared(pb, top.distinctIndexes, p => new Vector3(p.x * 0.02f, p.y, p.z));
        Finish(pb);
        pb.WeldVertices(Indexes(pb, p => p.y > 1.0f), 0.05f);
        pb.RemoveDegenerateTriangles();
        Finish(pb);

        var roofFaces = pb.faces.Where(f => { var n = Math.Normal(pb, f); return n.y > 0.2f && Mathf.Abs(n.x) > 0.2f; }).ToList();
        pb.SetMaterial(pb.faces, wall);
        pb.SetMaterial(roofFaces, roof);
        Finish(pb);
        return pb;
    }

    static ProBuilderMesh Cup(Vector3 pos, Material mat)
    {
        const float R = 0.5f, H = 1f;
        var pb = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 24, R, H, 0, -1);
        Setup(pb, "PB_Cup", pos, mat);

        var top = FacesWhere(pb, Vector3.up, H * 0.5f);
        Inset(pb, top, 0.84f);
        pb.Extrude(top, ExtrudeMethod.FaceNormal, 0f);
        MoveShared(pb, Distinct(top), p => p + Vector3.down * (H - 0.12f));
        Finish(pb);

        var bottom = FacesWhere(pb, Vector3.down, -H * 0.5f);
        Inset(pb, bottom, 0.8f);
        pb.Extrude(bottom, ExtrudeMethod.FaceNormal, 0.06f);
        Finish(pb);

        BevelLoop(pb, p => Mathf.Abs(p.y - H * 0.5f) < 1e-3f && Radius(p) > R * 0.95f, 0.012f);
        BevelLoop(pb, p => Mathf.Abs(p.y - H * 0.5f) < 1e-3f && Mathf.Abs(Radius(p) - R * 0.84f) < 1e-3f, 0.012f);
        BevelLoop(pb, p => Mathf.Abs(p.y + H * 0.5f + 0.06f) < 1e-3f && Radius(p) > R * 0.75f, 0.012f);

        float yMin = pb.positions.Min(p => p.y);
        var floorFaces = pb.faces.Where(f => Math.Normal(pb, f).y < -0.9f && Center(pb, f).y < yMin + 1e-3f).ToList();
        pb.DeleteFaces(floorFaces);
        Finish(pb);
        FillHoles(pb);

        foreach (var f in pb.faces)
        {
            var n = Math.Normal(pb, f);
            var c = Center(pb, f);
            f.smoothingGroup = 0;
            if (Mathf.Abs(n.y) > 0.2f) continue;
            var radial = new Vector3(c.x, 0, c.z).normalized;
            f.smoothingGroup = Vector3.Dot(n, radial) > 0 ? 1 : 2;
        }
        Finish(pb);
        return pb;
    }

    [MenuItem("CG/S26/Build Landscape Scene")]
    static void BuildLandscapeMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildLandscape();
    }

    static void BuildLandscape() => BuildLandscape(false);

    static void BuildLandscape(bool rebuildS25)
    {
        EnsureFolder();
        if (rebuildS25 || !File.Exists(SrcLandscape)) S25_SceneBuilder.Build();
        if (File.Exists(LandScenePath)) AssetDatabase.DeleteAsset(LandScenePath);
        AssetDatabase.CopyAsset(SrcLandscape, LandScenePath);
        var scene = EditorSceneManager.OpenScene(LandScenePath, OpenSceneMode.Single);

        var old = FindInScene(scene, "FireBowl");
        if (old == null) { Debug.LogError("[S26] FireBowl을 찾지 못함"); return; }
        LogHierarchy(old, "");

        Renderer bowlR = old.GetComponentsInChildren<MeshRenderer>(true)
            .Where(r => r.GetComponent<MeshFilter>() && r.GetComponent<MeshFilter>().sharedMesh && r.GetComponent<MeshFilter>().sharedMesh.name.Contains("Cylinder"))
            .OrderByDescending(r => r.bounds.size.x).FirstOrDefault()
            ?? old.GetComponentInChildren<MeshRenderer>(true);
        Bounds bb = bowlR.bounds;
        float ground = bb.min.y;
        Material metal = bowlR.sharedMaterial;
        var dark = LitMat("Mat_S26_FireBowlInner", new Color(0.08f, 0.06f, 0.05f), 0.15f);

        float R = bb.extents.x * 1.1f, H = bb.size.y * 1.4f;
        var pb = FireBowl(R, H, metal, dark);
        Vector3 bowlCenter = new Vector3(bb.center.x, ground + H * 0.45f + H * 0.5f, bb.center.z);
        pb.transform.position = bowlCenter;
        float childLift = (bowlCenter.y + H * 0.5f - 0.015f) - bb.max.y;
        bb.center = bowlCenter;
        bb.extents = new Vector3(R, H * 0.5f, R);

        float legH = bb.min.y - ground + H * 0.15f;
        var parts = new List<ProBuilderMesh> { pb };
        for (int i = 0; i < 3; i++)
        {
            float a = (90f + i * 120f) * Mathf.Deg2Rad;
            var leg = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(R * 0.14f, legH, R * 0.14f));
            Setup(leg, "PB_Leg" + i, Vector3.zero, metal);
            leg.transform.position = new Vector3(bb.center.x + Mathf.Cos(a) * R * 0.62f,
                                                 ground + legH * 0.5f,
                                                 bb.center.z + Mathf.Sin(a) * R * 0.62f);
            leg.transform.rotation = Quaternion.AngleAxis(-12f, new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)));
            parts.Add(leg);
        }
        CombineMeshes.Combine(parts, pb);
        foreach (var p in parts) if (p != pb) Object.DestroyImmediate(p.gameObject);
        Finish(pb);

        pb.transform.SetParent(old.parent, true);
        foreach (Transform child in old.Cast<Transform>().ToList())
        {
            var mf = child.GetComponent<MeshFilter>();
            bool isBowlPart = child == bowlR.transform || child.name.StartsWith("Leg") ||
                              (mf && mf.sharedMesh && mf.sharedMesh.name.Contains("Cylinder"));
            if (isBowlPart) continue;
            child.SetParent(pb.transform, true);
            child.position += Vector3.up * childLift;
        }
        old.gameObject.SetActive(false);

        Vector3 c = pb.transform.position;
        float d = Mathf.Max(R, H) * 6.0f;
        foreach (var name in new[] { "ShotCamera" })
        {
            var t = FindInScene(scene, name);
            if (t == null) continue;
            t.gameObject.SetActive(true);
            t.position = c + new Vector3(-d * 0.55f, d * 0.55f, -d * 0.85f);
            t.LookAt(c + Vector3.down * H * 0.2f);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[S26] Landscape 씬 생성 완료: {LandScenePath} (R={R:F2}, H={H:F2}, ground={ground:F2})");
    }

    static ProBuilderMesh FireBowl(float R, float H, Material metal, Material dark)
    {
        var pb = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 20, R, H, 0, -1);
        Setup(pb, "PB_FireBowl", Vector3.zero, metal);

        var vertical = UniqueEdges(pb, (a, b) => Mathf.Abs(a.y - b.y) > H * 0.9f);
        pb.Connect(vertical);
        Finish(pb);
        MoveShared(pb, Indexes(pb, p => Mathf.Abs(p.y) < 1e-3f), p => new Vector3(p.x * 1.18f, p.y, p.z * 1.18f));
        MoveShared(pb, Indexes(pb, p => p.y < -H * 0.49f), p => new Vector3(p.x * 0.7f, p.y, p.z * 0.7f));
        Finish(pb);

        var top = FacesWhere(pb, Vector3.up, H * 0.5f);
        Inset(pb, top, 0.86f);
        pb.Extrude(top, ExtrudeMethod.FaceNormal, 0f);
        MoveShared(pb, Distinct(top), p => new Vector3(p.x * 0.85f, p.y - H * 0.7f, p.z * 0.85f));
        Finish(pb);
        var innerFloor = top.ToList();

        BevelLoop(pb, p => Mathf.Abs(p.y - H * 0.5f) < 1e-3f && Radius(p) > R * 0.95f, R * 0.03f);
        BevelLoop(pb, p => Mathf.Abs(p.y - H * 0.5f) < 1e-3f && Mathf.Abs(Radius(p) - R * 0.86f) < 1e-3f, R * 0.03f);

        var inner = new List<Face>();
        foreach (var f in pb.faces)
        {
            var n = Math.Normal(pb, f);
            var c = Center(pb, f);
            var radial = new Vector3(c.x, 0, c.z).normalized;
            f.smoothingGroup = 0;
            bool isInnerFloor = innerFloor.Contains(f) || (n.y > 0.9f && c.y < H * 0.1f && Radius(c) < R);
            if (Mathf.Abs(n.y) < 0.75f && radial.sqrMagnitude > 0.1f)
            {
                bool outward = Vector3.Dot(n, radial) > 0;
                f.smoothingGroup = outward ? 1 : 2;
                if (!outward) inner.Add(f);
            }
            if (isInnerFloor) inner.Add(f);
        }
        pb.SetMaterial(pb.faces, metal);
        pb.SetMaterial(inner, dark);
        Finish(pb);
        return pb;
    }

    [MenuItem("CG/S26/Frame Scene View (Shaded Wireframe)")]
    static void FrameSceneView()
    {
        if (SceneManager.GetActiveScene().path != PBScenePath)
            EditorSceneManager.OpenScene(PBScenePath, OpenSceneMode.Single);
        var sv = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
        sv.cameraMode = SceneView.GetBuiltinCameraMode(DrawCameraMode.TexturedWire);
        sv.in2DMode = false;
        sv.orthographic = false;
        Selection.activeObject = null;
        sv.LookAt(new Vector3(0f, 0.75f, 0f), Quaternion.Euler(22f, -18f, 0f), 4.1f, false, true);
        sv.Repaint();
        sv.Focus();
    }

    [MenuItem("CG/S26/Capture Game View")]
    static void CaptureGameView()
    {
        if (SceneManager.GetActiveScene().path != LandScenePath)
            EditorSceneManager.OpenScene(LandScenePath, OpenSceneMode.Single);
        var shot = GameObject.Find("ShotCamera");
        var cam = shot ? shot.GetComponent<Camera>() : Camera.main;
        Directory.CreateDirectory(ShotDir);
        const int w = 1920, h = 1080;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        File.WriteAllBytes(Path.Combine(ShotDir, "S26_Landscape_GameView.png"), tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Debug.Log("[S26] Game 뷰 캡처 저장: " + Path.GetFullPath(ShotDir));
    }

    static ProBuilderMesh NewCube(string name, Vector3 pos, Material mat)
    {
        var pb = ShapeGenerator.GenerateCube(PivotLocation.Center, Vector3.one);
        Setup(pb, name, pos, mat);
        return pb;
    }

    static void Setup(ProBuilderMesh pb, string name, Vector3 pos, Material mat)
    {
        pb.gameObject.name = name;
        pb.transform.position = pos;
        pb.SetMaterial(pb.faces, mat);
        Finish(pb);
    }

    static void Finish(ProBuilderMesh pb)
    {
        pb.ToMesh();
        pb.Refresh();
        pb.Optimize();
    }

    static Vector3 Center(ProBuilderMesh pb, Face f)
    {
        var pos = pb.positions;
        Vector3 c = Vector3.zero;
        foreach (int i in f.distinctIndexes) c += pos[i];
        return c / f.distinctIndexes.Count;
    }

    static float Radius(Vector3 p) => new Vector2(p.x, p.z).magnitude;

    static Face FaceWhere(ProBuilderMesh pb, Vector3 normal) =>
        pb.faces.OrderByDescending(f => Vector3.Dot(Math.Normal(pb, f), normal)).First();

    static Face[] FacesWhere(ProBuilderMesh pb, Vector3 normal, float y) =>
        pb.faces.Where(f => Vector3.Dot(Math.Normal(pb, f), normal) > 0.99f && Mathf.Abs(Center(pb, f).y - y) < 1e-3f).ToArray();

    static int[] Indexes(ProBuilderMesh pb, Func<Vector3, bool> pred)
    {
        var pos = pb.positions;
        return Enumerable.Range(0, pos.Count).Where(i => pred(pos[i])).ToArray();
    }

    static int[] Distinct(IEnumerable<Face> faces) => faces.SelectMany(f => f.distinctIndexes).Distinct().ToArray();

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

    static void Inset(ProBuilderMesh pb, Face[] faces, float scale)
    {
        pb.Extrude(faces, ExtrudeMethod.FaceNormal, 0f);
        Finish(pb);
        var idx = Distinct(faces);
        var pos = pb.positions;
        Vector3 c = Vector3.zero;
        foreach (int i in idx) c += pos[i];
        c /= idx.Length;
        MoveShared(pb, idx, p => c + (p - c) * scale);
        Finish(pb);
    }

    static List<Edge> UniqueEdges(ProBuilderMesh pb, Func<Vector3, Vector3, bool> pred)
    {
        var pos = pb.positions;
        var seen = new HashSet<string>();
        var list = new List<Edge>();
        foreach (var f in pb.faces)
            foreach (var e in f.edges)
            {
                Vector3 a = pos[e.a], b = pos[e.b];
                if (!pred(a, b)) continue;
                string ka = Key(a), kb = Key(b);
                string k = string.CompareOrdinal(ka, kb) < 0 ? ka + kb : kb + ka;
                if (seen.Add(k)) list.Add(e);
            }
        return list;
    }

    static string Key(Vector3 p) => $"{Mathf.RoundToInt(p.x * 1e4f)},{Mathf.RoundToInt(p.y * 1e4f)},{Mathf.RoundToInt(p.z * 1e4f)}|";

    static void BevelLoop(ProBuilderMesh pb, Func<Vector3, bool> onLoop, float amount)
    {
        var edges = UniqueEdges(pb, (a, b) => onLoop(a) && onLoop(b));
        if (edges.Count == 0) { Debug.LogWarning("[S26] Bevel할 모서리를 찾지 못함: " + pb.name); return; }
        Bevel.BevelEdges(pb, edges, amount);
        Finish(pb);
    }

    static void FillHoles(ProBuilderMesh pb)
    {
        var pos = pb.positions;
        var count = new Dictionary<string, int>();
        var edgeOf = new Dictionary<string, Edge>();
        foreach (var f in pb.faces)
            foreach (var e in f.edges)
            {
                string ka = Key(pos[e.a]), kb = Key(pos[e.b]);
                string k = string.CompareOrdinal(ka, kb) < 0 ? ka + kb : kb + ka;
                count[k] = count.TryGetValue(k, out int c) ? c + 1 : 1;
                edgeOf[k] = e;
            }
        var holeIdx = count.Where(kv => kv.Value == 1).SelectMany(kv => new[] { edgeOf[kv.Key].a, edgeOf[kv.Key].b }).Distinct().ToList();
        if (holeIdx.Count < 3) { Debug.LogWarning("[S26] 구멍을 찾지 못함: " + pb.name); return; }
        var face = pb.CreatePolygon(holeIdx, true);
        if (face == null) { Debug.LogWarning("[S26] Fill Hole 실패: " + pb.name); return; }
        if (Math.Normal(pb, face).y > 0) face.Reverse();
        Finish(pb);
    }

    static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets", "S26");
    }

    static Material LitMat(string name, Color color, float smooth)
    {
        EnsureFolder();
        string path = Dir + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smooth);
        UnityEditor.EditorUtility.SetDirty(mat);
        return mat;
    }

    static Transform FindInScene(Scene scene, string name)
    {
        foreach (var r in scene.GetRootGameObjects())
            foreach (var t in r.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
        return null;
    }

    static void LogHierarchy(Transform t, string indent)
    {
        var r = t.GetComponent<Renderer>();
        Debug.Log($"[S26] {indent}{t.name} pos={t.position} scale={t.lossyScale} " +
                  (r ? $"bounds={r.bounds.center}/{r.bounds.size} mat={(r.sharedMaterial ? r.sharedMaterial.name : "-")}" : ""));
        foreach (Transform c in t) LogHierarchy(c, indent + "  ");
    }
}
