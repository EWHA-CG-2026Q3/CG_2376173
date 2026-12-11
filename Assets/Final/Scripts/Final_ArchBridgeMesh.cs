// [기말] ⑥ 곡면 메시: 아치 다리
// 다리의 높이 곡선은 3차 베지어 곡선 B(u)로 정하고, 폭은 양 끝으로 갈수록 벌어지며(flare),
// 상판은 가운데가 볼록하게(camber) 휜다. 이 단면(cross-section)을 u를 따라 이어 붙여(loft) 곡면을 만든다.
// 수업(S23 BilinearPatch)은 네 꼭짓점을 직선으로 보간한 패치였고, 여기서는
// 베지어 곡선 + 단면 이어 붙이기로 계산을 바꿨다. 제어값을 바꾸면 Inspector에서 바로 형태가 바뀐다.
using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class Final_ArchBridgeMesh : MonoBehaviour
{
    [Header("곡선 (베지어 제어점)")]
    [SerializeField] float span = 7f;                          // 다리 길이 (z 방향)
    [SerializeField] float archHeight = 1.1f;                  // 제어점 P1, P2의 높이
    [SerializeField, Range(0.05f, 0.45f)] float tension = 0.28f;   // P1, P2가 양 끝에서 얼마나 안쪽에 있는지

    [Header("단면")]
    [SerializeField] float width = 1.6f;
    [SerializeField, Range(0f, 1f)] float flare = 0.35f;       // 끝으로 갈수록 폭이 넓어지는 비율
    [SerializeField] float camber = 0.04f;                     // 상판 가운데가 솟는 높이
    [SerializeField] float thickness = 0.22f;                  // 가운데에서의 상판 두께
    [SerializeField] float footDepth = 0.35f;                  // 양 끝이 물속으로 내려가는 깊이
    [SerializeField] float railHeight = 0.28f;
    [SerializeField] float railWidth = 0.14f;

    [Header("분할")]
    [SerializeField, Range(4, 64)] int lengthSegments = 32;
    [SerializeField, Range(1, 16)] int deckSegments = 6;
    [SerializeField] float uvScale = 1f;

    Mesh mesh;
    bool dirty = true;

    void OnEnable() => Build();
    void OnValidate() => dirty = true;
    void Update() { if (dirty) Build(); }
    void OnDisable() { if (mesh != null) DestroyImmediate(mesh); }

    public float Span => span;
    public float Width => width;

    // 3차 베지어: P0=(0,0), P1=(tension·span, h), P2=((1-tension)·span, h), P3=(span, 0) — (z, y) 평면
    Vector2 Bezier(float u)
    {
        Vector2 p0 = new Vector2(0, 0), p1 = new Vector2(tension * span, archHeight);
        Vector2 p2 = new Vector2((1 - tension) * span, archHeight), p3 = new Vector2(span, 0);
        float s = 1 - u;
        return s * s * s * p0 + 3 * s * s * u * p1 + 3 * s * u * u * p2 + u * u * u * p3;
    }

    // 상판 위의 한 점: 다리 길이 방향 u(0~1), 폭 방향 x(-1~1)
    public Vector3 DeckPoint(float u, float x)
    {
        Vector2 b = Bezier(u);
        float hw = HalfWidth(u) - railWidth;
        return new Vector3(x * hw, b.y + camber * (1 - x * x), b.x);
    }

    float HalfWidth(float u) => width * 0.5f * (1 + flare * (1 - Mathf.Sin(Mathf.PI * u)));

    // u에서의 단면 (x, y) 점들. 왼쪽 아래 → 왼쪽 난간 → 상판 → 오른쪽 난간 → 오른쪽 아래 → 바닥
    List<Vector2> Section(float u)
    {
        float top = Bezier(u).y;
        float hw = HalfWidth(u);
        // 바닥: 양 끝은 물속(-footDepth), 가운데는 상판 바로 아래 → 아치 모양으로 뚫린 아랫면
        // sin(π)가 -0.00000009처럼 아주 작은 음수가 되면 제곱근이 NaN이 되므로 0 아래를 막음
        float bottom = Mathf.Lerp(-footDepth, top - thickness, Mathf.Sqrt(Mathf.Max(0f, Mathf.Sin(Mathf.PI * u))));
        var s = new List<Vector2>
        {
            new Vector2(-hw, bottom),
            new Vector2(-hw, top + railHeight),
            new Vector2(-hw + railWidth, top + railHeight),
            new Vector2(-hw + railWidth, top),
        };
        for (int j = 1; j < deckSegments; j++)
        {
            float x = -1 + 2f * j / deckSegments;
            Vector3 p = DeckPoint(u, x);
            s.Add(new Vector2(p.x, p.y));
        }
        s.Add(new Vector2(hw - railWidth, top));
        s.Add(new Vector2(hw - railWidth, top + railHeight));
        s.Add(new Vector2(hw, top + railHeight));
        s.Add(new Vector2(hw, bottom));
        s.Add(new Vector2(-hw, bottom));   // 바닥을 지나 처음으로 돌아옴 (닫힌 단면)
        return s;
    }

    public void Build()
    {
        dirty = false;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        var sections = new List<Vector2>[lengthSegments + 1];
        var zs = new float[lengthSegments + 1];
        var arc = new float[lengthSegments + 1];   // 다리 위를 걸은 거리 (UV의 u)
        for (int k = 0; k <= lengthSegments; k++)
        {
            float u = (float)k / lengthSegments;
            sections[k] = Section(u);
            zs[k] = Bezier(u).x;
            if (k > 0) arc[k] = arc[k - 1] + Vector2.Distance(Bezier(u), Bezier((float)(k - 1) / lengthSegments));
        }

        // 단면의 변 하나마다 길이 방향 띠를 만든다. 띠끼리는 정점을 나눠 난간 모서리가 각지게,
        // 띠 안에서는 정점을 공유해 길이 방향으로는 부드럽게 휘어 보이게 한다.
        int edges = sections[0].Count - 1;
        for (int e = 0; e < edges; e++)
        {
            int first = verts.Count;
            for (int k = 0; k <= lengthSegments; k++)
            {
                Vector2 a = sections[k][e], b = sections[k][e + 1];
                float len = Vector2.Distance(a, b);
                verts.Add(new Vector3(a.x, a.y, zs[k]));
                verts.Add(new Vector3(b.x, b.y, zs[k]));
                uvs.Add(new Vector2(arc[k], 0) * uvScale);
                uvs.Add(new Vector2(arc[k], len) * uvScale);
            }
            for (int k = 0; k < lengthSegments; k++)
            {
                int a = first + k * 2, b = a + 1, c = a + 3, d = a + 2;
                tris.AddRange(new[] { a, c, b, a, d, c });
            }
        }

        Cap(verts, uvs, tris, sections[0], 0f, false);
        Cap(verts, uvs, tris, sections[lengthSegments], span, true);

        if (mesh == null) mesh = new Mesh { name = "Final_ArchBridge", hideFlags = HideFlags.DontSave };
        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh = mesh;
        var col = GetComponent<MeshCollider>();
        if (col != null) col.sharedMesh = mesh;
    }

    // 양 끝 마구리: 몸통 사각형 1장 + 난간 사각형 2장
    void Cap(List<Vector3> verts, List<Vector2> uvs, List<int> tris, List<Vector2> s, float z, bool front)
    {
        Vector2 lb = s[0], lt = s[1], lr = s[2], li = s[3];
        int n = s.Count;
        Vector2 rb = s[n - 2], rt = s[n - 3], rr = s[n - 4], ri = s[n - 5];
        void Q(Vector2 a, Vector2 b, Vector2 c, Vector2 d)   // a b c d: -x쪽 아래부터 반시계 (−z쪽에서 볼 때)
        {
            int i = verts.Count;
            Vector2[] p = front ? new[] { b, a, d, c } : new[] { a, b, c, d };
            foreach (var q in p) { verts.Add(new Vector3(q.x, q.y, z)); uvs.Add(q * uvScale); }
            tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
        }
        Q(lb, rb, new Vector2(rb.x, ri.y), new Vector2(lb.x, li.y));   // 몸통 (상판 높이까지)
        Q(new Vector2(lb.x, li.y), li, lr, lt);                         // 왼쪽 난간
        Q(ri, new Vector2(rb.x, ri.y), rt, rr);                         // 오른쪽 난간
    }
}
