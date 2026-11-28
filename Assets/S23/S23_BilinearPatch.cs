using UnityEngine;

// 네 모서리(corner00~corner11)로 둘러싸인 면을 bilinear patch로 채우는 메시 생성기
// P(u,v) = (1-u)(1-v)·P00 + u(1-v)·P10 + (1-u)v·P01 + uv·P11
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class S23_BilinearPatch : MonoBehaviour
{
    [Header("네 모서리 (빈 GameObject)")]
    public Transform corner00; // u=0, v=0
    public Transform corner10; // u=1, v=0
    public Transform corner01; // u=0, v=1
    public Transform corner11; // u=1, v=1

    [Header("격자 칸 수 (u, v 방향 각각)")]
    [Range(1, 20)] public int uSegments = 6;
    [Range(1, 20)] public int vSegments = 6;

    Mesh mesh;

    void OnEnable()
    {
        mesh = new Mesh { name = "BilinearPatch" };
        mesh.hideFlags = HideFlags.DontSave;
        GetComponent<MeshFilter>().sharedMesh = mesh;
        BuildMesh();
    }

    void OnDisable()
    {
        if (mesh != null) DestroyImmediate(mesh);
    }

    void Update()
    {
        BuildMesh();
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.SceneView.RepaintAll();
#endif
    }

    // 선분 AB의 t 지점: (1-t)·A + t·B
    static Vector3 Lerp(Vector3 a, Vector3 b, float t) => (1 - t) * a + t * b;

    public void BuildMesh()
    {
        if (corner00 == null || corner10 == null || corner01 == null || corner11 == null) return;
        if (mesh == null) OnEnable();

        int uCount = uSegments + 1; // 칸 수 + 1 = 점 수
        int vCount = vSegments + 1;

        Vector3[] vertices = new Vector3[uCount * vCount];
        Vector2[] uv = new Vector2[vertices.Length];

        // ── 1단계: 점 찍기 ──
        for (int j = 0; j < vCount; j++)
        {
            float v = (float)j / vSegments;
            // 왼쪽 변·오른쪽 변의 v 지점 (L, R)
            Vector3 L = Lerp(corner00.position, corner01.position, v);
            Vector3 R = Lerp(corner10.position, corner11.position, v);

            for (int i = 0; i < uCount; i++)
            {
                float u = (float)i / uSegments;
                int index = j * uCount + i;

                // 선분 LR의 u 지점 = 곡면 위의 점 P(u,v)
                Vector3 worldPos = Lerp(L, R, u);

                vertices[index] = transform.InverseTransformPoint(worldPos); // 월드 → 로컬
                uv[index] = new Vector2(u, v);                               // (u,v)를 그대로 텍스처 좌표로
            }
        }

        // ── 2단계: 점 잇기 (칸 하나 → 삼각형 2개) ──
        int[] triangles = new int[uSegments * vSegments * 6];
        int t = 0;
        for (int j = 0; j < vSegments; j++)
        {
            for (int i = 0; i < uSegments; i++)
            {
                int a = j * uCount + i; // 왼쪽 아래
                int b = a + 1;          // 오른쪽 아래
                int c = a + uCount;     // 왼쪽 위
                int d = c + 1;          // 오른쪽 위

                triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
            }
        }

        // ── 3단계: Mesh에 반영 ──
        mesh.Clear();
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents(); // 노멀 맵을 쓰기 위해 탄젠트도 계산
        mesh.RecalculateBounds();
    }
}
