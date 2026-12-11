// [기말] 심화: VFX — 연꽃 파문 VFX Graph를 코드로 만드는 에디터 스크립트
// 메뉴: CG/Final/Make Lotus Ripple VFX  →  Assets/Final/VFX/Final_LotusRipple.vfx
//
// 그래프 구성 (VFX Graph 창에서 열어 보면 같은 모양)
//   [Event: OnRipple]  Final_LotusBob이 연꽃이 가장 낮게 내려간 순간 보냄 (position, size, color 실어 보냄)
//        ↓
//   [Initialize]  World 공간, 최대 256개
//        Inherit Source Position / Size / Color : 이벤트로 받은 값 그대로
//        Set Lifetime Random (1.8 ~ 2.6초)
//        Set Angle X = 90 : 세로로 서 있는 Quad를 눕혀 수면에 붙임
//        ↓
//   [Update]  나이 먹이기, 수명 끝나면 지우기 (블록 없음)
//        ↓
//   [Output Quad]  Additive, 양면, 파문 고리 텍스처
//        Multiply Size over Life (0.15 → 1) : 고리가 점점 퍼짐
//        Set Alpha over Life (0 → 0.85 → 0) : 나타났다 흐려짐
//
// 이 폴더의 asmdef 이름(Unity.Testing.VisualEffectGraph.EditorTests)은 VFX Graph 패키지가
// 내부 편집 API를 열어 준 이름이라, 이 이름이어야 그래프를 코드로 편집할 수 있음.
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.VFX;
using UnityEditor.VFX.Block;
using UnityEngine;
using UnityEngine.VFX;

static class Final_RippleVfxMaker
{
    public const string Path = "Assets/Final/VFX/Final_LotusRipple.vfx";
    const string RingTexPath = "Assets/Final/Textures/T_Final_RippleRing.png";

    [MenuItem("CG/Final/Make Lotus Ripple VFX")]
    public static void Make()
    {
        Directory.CreateDirectory("Assets/Final/VFX");
        if (File.Exists(Path)) AssetDatabase.DeleteAsset(Path);

        VisualEffectAssetEditorUtility.CreateNewAsset(Path);
        var resource = VisualEffectResource.GetResourceAtPath(Path);
        var graph = resource.GetOrCreateGraph();

        // ── 컨텍스트 4개 ──
        var evt = ScriptableObject.CreateInstance<VFXBasicEvent>();
        evt.SetSettingValue("eventName", "OnRipple");
        evt.position = new Vector2(0, -300);

        var init = ScriptableObject.CreateInstance<VFXBasicInitialize>();
        init.position = new Vector2(0, 0);
        var update = ScriptableObject.CreateInstance<VFXBasicUpdate>();
        update.position = new Vector2(0, 650);
        var output = ScriptableObject.CreateInstance<VFXPlanarPrimitiveOutput>();
        output.position = new Vector2(0, 950);

        graph.AddChild(evt);
        graph.AddChild(init);
        graph.AddChild(update);
        graph.AddChild(output);

        init.LinkFrom(evt);
        update.LinkFrom(init);
        output.LinkFrom(update);

        // ── 파티클 데이터: World 공간, 개수, 자동 경계 ──
        init.space = VFXSpace.World;
        var data = init.GetData();
        data.SetSettingValue("capacity", 256u);
        data.SetSettingValue("boundsMode", BoundsSettingMode.Automatic);

        // ── Initialize 블록 ──
        init.AddChild(Inherit("position"));
        init.AddChild(Inherit("size"));
        init.AddChild(Inherit("color"));

        var life = ScriptableObject.CreateInstance<SetAttribute>();
        life.SetSettingValue("attribute", "lifetime");
        life.SetSettingValue("Random", RandomMode.Uniform);
        init.AddChild(life);
        Slot(life, "A").value = 1.8f;
        Slot(life, "B").value = 2.6f;

        var angle = ScriptableObject.CreateInstance<SetAttribute>();
        angle.SetSettingValue("attribute", "angle");
        angle.SetSettingValue("channels", VariadicChannelOptions.X);
        init.AddChild(angle);
        angle.inputSlots[0].value = 90f;

        // ── Output 설정과 블록 ──
        output.SetSettingValue("primitiveType", VFXPrimitiveType.Quad);
        output.SetSettingValue("blendMode", VFXAbstractRenderedOutput.BlendMode.Additive);
        output.SetSettingValue("cullMode", VFXAbstractRenderedOutput.CullMode.Off);
        var ring = AssetDatabase.LoadAssetAtPath<Texture2D>(RingTexPath);
        if (ring != null) Slot(output, "mainTexture").value = ring;
        else Debug.LogWarning("[Final] 파문 고리 텍스처가 없음: 먼저 Build Final Scene 실행");

        var sizeLife = ScriptableObject.CreateInstance<AttributeFromCurve>();
        sizeLife.SetSettingValue("attribute", "size");
        sizeLife.SetSettingValue("Composition", AttributeCompositionMode.Multiply);
        output.AddChild(sizeLife);
        sizeLife.inputSlots[0].value = new AnimationCurve(
            new Keyframe(0f, 0.15f, 0f, 2.2f), new Keyframe(1f, 1f, 0.3f, 0f));

        var alphaLife = ScriptableObject.CreateInstance<AttributeFromCurve>();
        alphaLife.SetSettingValue("attribute", "alpha");
        output.AddChild(alphaLife);
        alphaLife.inputSlots[0].value = new AnimationCurve(
            new Keyframe(0f, 0f), new Keyframe(0.12f, 0.85f), new Keyframe(1f, 0f));

        // ── 저장하고 다시 불러오면 Unity가 그래프를 컴파일함 ──
        graph.SetExpressionGraphDirty();
        VFXGraph.explicitCompile = true;
        graph.CompileAndUpdateAsset(resource.asset);
        VFXGraph.explicitCompile = false;
        resource.WriteAssetWithSubAssets();
        AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceUpdate);
        Debug.Log("[Final] VFX 생성 완료: " + Path);
    }

    static SetAttribute Inherit(string attribute)
    {
        var b = ScriptableObject.CreateInstance<SetAttribute>();
        b.SetSettingValue("attribute", attribute);
        b.SetSettingValue("Source", SetAttribute.ValueSource.Source);
        return b;
    }

    static VFXSlot Slot(IVFXSlotContainer model, string name)
    {
        var s = model.inputSlots.FirstOrDefault(x => string.Equals(x.property.name, name, System.StringComparison.OrdinalIgnoreCase));
        if (s == null)
            throw new System.Exception($"[Final] {model.GetType().Name}에 '{name}' 슬롯이 없음: " +
                                       string.Join(", ", model.inputSlots.Select(x => x.property.name)));
        return s;
    }
}
