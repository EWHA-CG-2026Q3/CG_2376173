// [기말] 코드 메시: 석등
// 하대석 → 간주석 → 상대석 → 화사석(창 뚫린 불집) → 옥개석(처마 + 지붕) → 보주를 아래에서 위로 쌓는다.
// 모든 면은 정점을 따로 가져(정점 분할) 모서리가 각지게 보이고, 면마다 UV를 직접 정한다.
// sides(각 수)와 rings(보주 단 수)를 Inspector에서 바꾸면 형태가 바뀐다.
using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class Final_StoneLanternMesh : MonoBehaviour
{
    [Header("개수")]
    [SerializeField, Range(3, 16)] int sides = 8;          // 몸통의 각 수 (8 = 팔각 석등)
    [SerializeField, Range(1, 6)] int finialRings = 3;     // 보주를 몇 단으로 깎을지
    [SerializeField, Range(1, 4)] int windowEvery = 2;     // 화사석 창: 몇 면마다 하나씩 뚫을지

    [Header("크기 (m)")]
    [SerializeField] float baseRadius = 0.42f;
    [SerializeField] float pillarRadius = 0.11f;
    [SerializeField] float pillarHeight = 0.75f;
    [SerializeField] float chamberRadius = 0.24f;
    [SerializeField] float chamberHeight = 0.34f;
    [SerializeField] float wallThickness = 0.05f;
    [SerializeField] float roofRadius = 0.46f;
    [SerializeField, Range(0.2f, 0.8f)] float windowWidth = 0.55f;   // 면 폭에 대한 창 폭 비율
    [SerializeField, Range(0.2f, 0.8f)] float windowHeight = 0.6f;

    [Header("UV")]
    [SerializeField] float uvScale = 1.5f;   // 1m에 텍스처가 몇 번 반복되는지

    readonly List<Vector3> v = new List<Vector3>();
    readonly List<Vector2> uv = new List<Vector2>();
    readonly List<int> tri = new List<int>();
    Mesh mesh;
    bool dirty = true;

    public float ChamberCenterY { get; private set; }   // 불빛을 둘 높이 (빌더가 씀)
    public int TriangleCount => tri.Count / 3;

    void OnEnable() => Build();
    void OnValidate() => dirty = true;
    void Update() { if (dirty) Build(); }
    void OnDisable() { if (mesh != null) DestroyImmediate(mesh); }

    public void Build()
    {
        dirty = false;
        v.Clear(); uv.Clear(); tri.Clear();
        float y = 0f;

        // 하대석: 아래가 넓고 위가 좁은 두 단
        y = Frustum(baseRadius, baseRadius * 0.92f, y, 0.12f, true, false);
        y = Frustum(baseRadius * 0.92f, pillarRadius * 1.6f, y, 0.08f, false, true);
        // 간주석: 가는 기둥
        y = Frustum(pillarRadius, pillarRadius * 0.9f, y, pillarHeight, false, false);
        // 상대석: 위로 벌어지는 받침
        y = Frustum(pillarRadius * 1.5f, chamberRadius * 1.25f, y, 0.1f, true, true);
        // 화사석: 창이 뚫린 불집
        ChamberCenterY = y + chamberHeight * 0.5f;
        y = Chamber(y);
        // 옥개석: 처마 판 + 지붕
        y = Frustum(chamberRadius * 1.1f, roofRadius, y, 0.05f, true, false);
        y = Frustum(roofRadius, roofRadius, y, 0.05f, false, false);
        y = Frustum(roofRadius, roofRadius * 0.12f, y, 0.26f, true, true);
        // 보주: 단마다 반지름이 원을 따라 변하는 작은 구슬
        Finial(y, roofRadius * 0.16f);

        if (mesh == null) mesh = new Mesh { name = "Final_StoneLantern", hideFlags = HideFlags.DontSave };
        mesh.Clear();
        mesh.SetVertices(v);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tri, 0);
        mesh.RecalculateNormals();    // 면마다 정점이 따로라 각진 normal이 나옴
        mesh.RecalculateTangents();   // Normal Map에 필요
        mesh.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh = mesh;
        var col = GetComponent<MeshCollider>();
        if (col != null) col.sharedMesh = mesh;
    }

    // 각 수 sides의 원 위 i번째 꼭짓점 방향
    Vector3 Dir(int i)
    {
        float a = 2f * Mathf.PI * i / sides + Mathf.PI / sides;   // 한 변이 정면을 보게 반 칸 돌림
        return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
    }

    // 원뿔대 한 단: 옆면 sides장 + 필요하면 위/아래 뚜껑. 다음 단이 시작할 높이를 돌려줌
    float Frustum(float r0, float r1, float y0, float h, bool capBottom, bool capTop)
    {
        float y1 = y0 + h;
        for (int i = 0; i < sides; i++)
        {
            Vector3 d0 = Dir(i), d1 = Dir(i + 1);
            Vector3 a = d0 * r0 + Vector3.up * y0, b = d1 * r0 + Vector3.up * y0;
            Vector3 c = d1 * r1 + Vector3.up * y1, e = d0 * r1 + Vector3.up * y1;
            float w0 = Vector3.Distance(a, b), w1 = Vector3.Distance(e, c);
            float slant = Vector3.Distance((a + b) * 0.5f, (e + c) * 0.5f);
            // 옆면 UV: 아랫변 폭과 윗변 폭을 실제 길이대로, 세로는 경사 길이
            Quad(a, b, c, e,
                 new Vector2(-w0 * 0.5f, y0), new Vector2(w0 * 0.5f, y0),
                 new Vector2(w1 * 0.5f, y0 + slant), new Vector2(-w1 * 0.5f, y0 + slant));
        }
        if (capBottom) Cap(r0, y0, false);
        if (capTop) Cap(r1, y1, true);
        return y1;
    }

    // 다각형 뚜껑: 가운데 점과 둘레를 잇는 부채꼴. UV는 위에서 내려다본 xz
    void Cap(float r, float y, bool up)
    {
        int c = Add(Vector3.up * y, Vector2.zero);
        int first = v.Count;
        for (int i = 0; i < sides; i++)
        {
            Vector3 p = Dir(i) * r + Vector3.up * y;
            Add(p, new Vector2(p.x, p.z));
        }
        for (int i = 0; i < sides; i++)
        {
            int a = first + i, b = first + (i + 1) % sides;
            if (up) tri.AddRange(new[] { c, b, a });
            else tri.AddRange(new[] { c, a, b });
        }
    }

    // 화사석: windowEvery면마다 창을 뚫는다. 창이 있는 면은 창틀 4장 + 안쪽 벽 + 두께면으로 만든다
    float Chamber(float y0)
    {
        float y1 = y0 + chamberHeight;
        float rIn = chamberRadius - wallThickness;
        for (int i = 0; i < sides; i++)
        {
            Vector3 d0 = Dir(i), d1 = Dir(i + 1);
            Vector3 oa = d0 * chamberRadius + Vector3.up * y0, ob = d1 * chamberRadius + Vector3.up * y0;
            Vector3 ia = d0 * rIn + Vector3.up * y0, ib = d1 * rIn + Vector3.up * y0;
            Vector3 up = Vector3.up * chamberHeight;
            bool window = i % windowEvery == 0;

            if (!window)
            {
                Wall(oa, ob, up, y0, false);
                Wall(ia, ib, up, y0, true);
                continue;
            }
            // 창의 네 모서리 비율 (면 안에서 u, v)
            float u0 = 0.5f - windowWidth * 0.5f, u1 = 0.5f + windowWidth * 0.5f;
            float v0 = 0.5f - windowHeight * 0.5f, v1 = 0.5f + windowHeight * 0.5f;
            Frame(oa, ob, up, u0, u1, v0, v1, y0, false);
            Frame(ia, ib, up, u0, u1, v0, v1, y0, true);
            // 창 둘레의 두께면 4장: 바깥 창 구멍과 안쪽 창 구멍을 잇는다
            Vector3 P(Vector3 a, Vector3 b, float u, float vv) => Vector3.Lerp(a, b, u) + up * vv;
            Vector3[] o = { P(oa, ob, u0, v0), P(oa, ob, u1, v0), P(oa, ob, u1, v1), P(oa, ob, u0, v1) };
            Vector3[] n = { P(ia, ib, u0, v0), P(ia, ib, u1, v0), P(ia, ib, u1, v1), P(ia, ib, u0, v1) };
            for (int k = 0; k < 4; k++)
            {
                int k1 = (k + 1) % 4;
                float len = Vector3.Distance(o[k], o[k1]);
                Quad(o[k], o[k1], n[k1], n[k],
                     new Vector2(0, 0), new Vector2(len, 0), new Vector2(len, wallThickness), new Vector2(0, wallThickness));
            }
        }
        return y1;
    }

    // 창 없는 벽 한 장 (inner면 안쪽을 보게 뒤집음)
    void Wall(Vector3 a, Vector3 b, Vector3 up, float y0, bool inner)
    {
        float w = Vector3.Distance(a, b);
        Vector2 ua = new Vector2(0, y0), ub = new Vector2(w, y0), uc = new Vector2(w, y0 + up.y), ud = new Vector2(0, y0 + up.y);
        if (inner) Quad(b, a, a + up, b + up, ub, ua, ud, uc);
        else Quad(a, b, b + up, a + up, ua, ub, uc, ud);
    }

    // 가운데에 구멍이 있는 벽: 구멍 둘레의 아래, 위, 왼쪽, 오른쪽 띠 4장
    void Frame(Vector3 a, Vector3 b, Vector3 up, float u0, float u1, float v0, float v1, float y0, bool inner)
    {
        float w = Vector3.Distance(a, b), h = up.y;
        void Q(float ua, float ub, float va, float vb)
        {
            Vector3 p0 = Vector3.Lerp(a, b, ua) + up * va, p1 = Vector3.Lerp(a, b, ub) + up * va;
            Vector3 p2 = Vector3.Lerp(a, b, ub) + up * vb, p3 = Vector3.Lerp(a, b, ua) + up * vb;
            Vector2 t0 = new Vector2(ua * w, y0 + va * h), t1 = new Vector2(ub * w, y0 + va * h);
            Vector2 t2 = new Vector2(ub * w, y0 + vb * h), t3 = new Vector2(ua * w, y0 + vb * h);
            if (inner) Quad(p1, p0, p3, p2, t1, t0, t3, t2);
            else Quad(p0, p1, p2, p3, t0, t1, t2, t3);
        }
        Q(0, 1, 0, v0);       // 아래 띠
        Q(0, 1, v1, 1);       // 위 띠
        Q(0, u0, v0, v1);     // 왼쪽 띠
        Q(u1, 1, v0, v1);     // 오른쪽 띠
    }

    // 보주: 반지름이 sin을 따라 0 → r → 0 으로 변하는 단을 쌓아 각진 구슬을 만든다
    void Finial(float y0, float r)
    {
        int n = finialRings + 1;
        float h = r * 2.2f;
        for (int k = 0; k < n; k++)
        {
            float t0 = (float)k / n, t1 = (float)(k + 1) / n;
            float r0 = r * Mathf.Sin(Mathf.PI * Mathf.Lerp(0.25f, 1f, t0));
            float r1 = r * Mathf.Sin(Mathf.PI * Mathf.Lerp(0.25f, 1f, t1));
            Frustum(Mathf.Max(r0, 0.01f), Mathf.Max(r1, 0.001f), y0 + h * t0, h / n, k == 0, false);
        }
    }

    int Add(Vector3 p, Vector2 t)
    {
        v.Add(p);
        uv.Add(t * uvScale);
        return v.Count - 1;
    }

    // 사각형 한 장 = 정점 4개(따로) + 삼각형 2개. a→b→c→d는 바깥에서 볼 때 반시계
    void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ta, Vector2 tb, Vector2 tc, Vector2 td)
    {
        int i = Add(a, ta); Add(b, tb); Add(c, tc); Add(d, td);
        tri.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
    }
}
