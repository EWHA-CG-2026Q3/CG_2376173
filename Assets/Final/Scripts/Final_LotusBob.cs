// 연꽃과 연잎이 수면에 맞춰 흔들리고, 연꽃이 가장 깊이 가라앉는 순간 그 자리에 파문을 일으킨다.
// - 코멘트 반영: 연꽃·연잎이 물 위에 가만히 떠 있어 어색함 → 송이마다 다른 주기로 오르내리고 천천히 돎
// - [기말] 심화: VFX — 파문 이펙트(Final_LotusRipple.vfx)에 위치·크기·색을 담은 이벤트를 보냄
// LotusGarden(연꽃 Lotus_*, 연잎 LotusLeaf_*의 부모)에 붙인다. Play 중에만 움직인다.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.VFX;

public class Final_LotusBob : MonoBehaviour
{
    [Header("흔들림")]
    [SerializeField] float lotusAmplitude = 0.025f;          // 연꽃이 오르내리는 폭 (m)
    [SerializeField] float leafAmplitude = 0.012f;           // 연잎은 더 작게
    [SerializeField] Vector2 periodRange = new Vector2(2.8f, 4.8f);   // 한 번 오르내리는 시간 (초)
    [SerializeField] Vector2 spinRange = new Vector2(1f, 5f);         // 천천히 도는 빠르기 (도/초)
    [SerializeField] float tiltDeg = 2.5f;                   // 오르내릴 때 살짝 기우는 각도
    [SerializeField] float driftRadius = 0.12f;              // 제자리에서 맴도는 반지름 (m)
    [SerializeField] int randomSeed = 29;

    [Header("파문 (VFX)")]
    [SerializeField] VisualEffect rippleVfx;
    [SerializeField] string rippleEvent = "OnRipple";
    [SerializeField] float waterY = 0.05f;                   // 수면 높이 (Mid_Pond 위)
    [SerializeField] float rippleSize = 1.2f;                // 연꽃 크기 1일 때 파문이 퍼지는 지름 (m)
    [SerializeField] Color rippleColor = new Color(0.55f, 0.85f, 0.95f, 1f);   // 기본: 청록빛
    [SerializeField] Color lanternColor = new Color(1f, 0.55f, 0.75f, 1f);     // 연등 가까이: 분홍빛
    [SerializeField] Transform[] lanterns;                   // 연등 불빛 (가까울수록 파문이 분홍으로)
    [SerializeField] float lanternRadius = 3.5f;

    class Item
    {
        public Transform t;
        public Vector3 basePos;
        public Quaternion baseRot;
        public float amp, period, phase, spin, driftSpeed, scale;
        public bool lotus;
        public float prevVelocity;
    }

    readonly List<Item> items = new List<Item>();
    VFXEventAttribute attr;
    int eventId;

    void Start()
    {
        var rng = new System.Random(randomSeed);
        float R(Vector2 r) => Mathf.Lerp(r.x, r.y, (float)rng.NextDouble());

        foreach (Transform c in transform)
        {
            bool lotus = c.name.StartsWith("Lotus_");
            bool leaf = c.name.StartsWith("LotusLeaf_");
            if ((!lotus && !leaf) || !c.gameObject.activeSelf) continue;   // 다리 자리에 숨긴 것은 건너뜀
            items.Add(new Item
            {
                t = c,
                basePos = c.localPosition,
                baseRot = c.localRotation,
                lotus = lotus,
                amp = lotus ? lotusAmplitude : leafAmplitude,
                period = R(periodRange),
                phase = (float)rng.NextDouble() * Mathf.PI * 2f,
                spin = R(spinRange) * (rng.NextDouble() < 0.5 ? -1f : 1f),
                driftSpeed = R(new Vector2(0.05f, 0.15f)),
                scale = c.localScale.x,
                prevVelocity = 0f,
            });
        }

        if (rippleVfx != null)
        {
            attr = rippleVfx.CreateVFXEventAttribute();
            eventId = Shader.PropertyToID(rippleEvent);
        }
    }

    void Update()
    {
        float time = Time.time;
        foreach (var it in items)
        {
            // 높이: y = A·sin(ωt + φ), 속도: y' = A·ω·cos(ωt + φ)
            float w = 2f * Mathf.PI / it.period;
            float s = Mathf.Sin(w * time + it.phase);
            float velocity = Mathf.Cos(w * time + it.phase);

            // 제자리 맴돌기: 작은 원을 따라 아주 천천히 이동
            float da = it.driftSpeed * time + it.phase;
            Vector3 drift = new Vector3(Mathf.Cos(da), 0f, Mathf.Sin(da)) * (driftRadius * (it.lotus ? 1f : 0.5f));

            it.t.localPosition = it.basePos + drift + Vector3.up * (it.amp * s);
            // 가라앉을 때 앞으로, 떠오를 때 뒤로 살짝 기울고, 위에서 보면 천천히 돎
            Quaternion bob = Quaternion.Euler(tiltDeg * velocity, it.spin * time, tiltDeg * 0.6f * s);
            it.t.localRotation = bob * it.baseRot;

            // 가장 깊이 가라앉은 순간 = 속도가 음수(내려감)에서 양수(올라감)로 바뀌는 순간 → 파문 하나
            if (it.lotus && it.prevVelocity < 0f && velocity >= 0f) EmitRipple(it);
            it.prevVelocity = velocity;
        }
    }

    void EmitRipple(Item it)
    {
        if (rippleVfx == null || attr == null) return;
        Vector3 p = it.t.position;
        p.y = waterY;

        // 가장 가까운 연등까지의 거리로 색을 섞음: 가까울수록 분홍
        float near = 0f;
        if (lanterns != null)
            foreach (var l in lanterns)
                if (l != null)
                {
                    Vector3 d = l.position - p; d.y *= 0.5f;
                    near = Mathf.Max(near, 1f - d.magnitude / lanternRadius);
                }
        Color c = Color.Lerp(rippleColor, lanternColor, Mathf.Clamp01(near));

        attr.SetVector3("position", p);
        attr.SetFloat("size", rippleSize * it.scale);
        attr.SetVector3("color", new Vector3(c.r, c.g, c.b));
        rippleVfx.SendEvent(eventId, attr);
    }

    void OnDisable()
    {
        foreach (var it in items)
        {
            if (it.t == null) continue;
            it.t.localPosition = it.basePos;
            it.t.localRotation = it.baseRot;
        }
    }
}
