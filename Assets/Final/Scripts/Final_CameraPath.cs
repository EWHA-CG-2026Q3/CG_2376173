// [기말] ⑥ 카메라 경로: Spline을 따라 움직이며 요구 항목을 차례로 비추는 카메라
// - 위치: SplineContainer의 곡선을 시간에 따라 따라감 (처음·끝 easeSeconds초만 가감속, 나머지는 일정한 속도)
// - 시선: 제어점마다 바라볼 지점(lookTargets)을 두고, 제어점 사이에서는 부드럽게 넘어감
// Play 중 C 키로 걷기 카메라 ↔ 경로 카메라를 바꾼다. playOnStart를 켜면 시작하자마자 경로를 탄다.
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Splines;

[RequireComponent(typeof(Camera))]
public class Final_CameraPath : MonoBehaviour
{
    [SerializeField] SplineContainer path;
    [SerializeField] Vector3[] lookTargets;          // 제어점 수와 같게: i번째 제어점에서 바라볼 월드 위치
    [SerializeField] float duration = 75f;           // 경로 끝까지 걸리는 시간 (초)
    [SerializeField] float easeSeconds = 1.5f;       // 출발·도착 때 속도가 0에서 최고까지 오르는 시간
    [SerializeField] bool loop = true;
    [SerializeField] bool playOnStart = false;
    [SerializeField] Camera walkerCamera;            // 경로를 탈 때 끄는 걷기 카메라

    Camera cam;
    float t;            // 경로 위의 진행도 0~1
    bool active;

    void Awake() => cam = GetComponent<Camera>();

    void Start() => SetActive(playOnStart);

    void SetActive(bool on)
    {
        active = on;
        cam.enabled = on;
        var listener = GetComponent<AudioListener>();
        if (listener != null) listener.enabled = on;
        if (walkerCamera != null)
        {
            walkerCamera.enabled = !on;
            var wl = walkerCamera.GetComponent<AudioListener>();
            if (wl != null) wl.enabled = !on;
        }
        if (on) t = 0f;
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame) SetActive(!active);
        if (!active || path == null) return;

        t += Time.deltaTime / duration;
        if (t > 1f) t = loop ? t - 1f : 1f;
        Place(t);
    }

    public void Place(float progress)
    {
        // 사다리꼴 속도: 처음 r 구간에서 속도를 0→최고로 올리고, 끝 r 구간에서 내림, 가운데는 일정
        // (전에는 smoothstep이라 전체의 1/4 가까이를 느리게 출발해 초반이 답답했음)
        float r = Mathf.Clamp(easeSeconds / Mathf.Max(duration, 0.01f), 0f, 0.5f);
        float s = Trapezoid(progress, r);
        Vector3 pos = path.EvaluatePosition(s);

        Vector3 look = pos + (Vector3)path.EvaluateTangent(s);
        int n = lookTargets != null ? Mathf.Min(lookTargets.Length, path.Spline.Count) : 0;
        if (n >= 2)
        {
            // 진행도 s가 어느 제어점 사이인지 찾아(제어점 i의 진행도 = 곡선 길이 비율),
            // 두 제어점의 바라볼 지점을 smoothstep으로 섞음
            int i = 0;
            while (i < n - 2 && KnotT(i + 1) <= s) i++;
            float a = KnotT(i), b = KnotT(i + 1);
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, s));
            look = Vector3.Lerp(lookTargets[i], lookTargets[i + 1], k);
        }
        transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
    }

    static float Trapezoid(float p, float r)
    {
        if (r <= 0f) return p;
        float v = 1f / (1f - r);                       // 가운데 일정 속도
        if (p < r) return v * p * p / (2f * r);
        if (p > 1f - r) { float q = 1f - p; return 1f - v * q * q / (2f * r); }
        return v * (p - r * 0.5f);
    }

    // i번째 제어점이 경로 전체 길이의 어디쯤(0~1)에 있는지
    float KnotT(int i) => path.Spline.ConvertIndexUnit(i, PathIndexUnit.Knot, PathIndexUnit.Normalized);
}
