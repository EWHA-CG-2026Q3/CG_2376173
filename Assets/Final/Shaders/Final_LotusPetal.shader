// [기말] ⑤ 조명 1: 연꽃잎 셰이더 (Phong + 높이 2단계 색 + 투과광 + 림)
// 바탕: Phong 반사 모델 = Ambient + Diffuse(N·L) + Specular(R·V)^n  (S20 Phong 단계)
// 수업 것과 다른 점
//  1) 높이에 따라 색을 나눔: 물체 공간 y가 낮은 안쪽(밑동·연밥)은 노랑, 높은 꽃잎 끝은 분홍
//     (중간 코멘트 반영: 연등이 하얀 덩어리로 보임 → 꽃잎 끝 분홍, 안쪽 노랑)
//  2) 확산광에 wrap 값을 더해 빛을 등진 꽃잎 안쪽도 검게 죽지 않게 함 (wrap 0이면 기본 Phong)
//  3) 얇은 꽃잎 뒤에서 오는 빛(연등 속 불빛)이 꽃잎을 뚫고 나오는 투과광(translucency)을 더함
//  4) 주광원만 쓰던 것을 추가 광원(Point Light)까지 반복문으로 더함
//  5) 시선과 normal이 비스듬할수록 밝아지는 림으로 꽃잎 윤곽을 살림
Shader "CG/Final_LotusPetal"
{
    Properties
    {
        [Header(Color)]
        _InnerColor ("Inner Color (밑동)", Color) = (1, 0.82, 0.38, 1)
        _TipColor ("Tip Color (꽃잎 끝)", Color) = (1, 0.42, 0.62, 1)
        _HeightMin ("Height: 노랑 끝 (물체 공간 y)", Float) = 0.04
        _HeightMax ("Height: 분홍 시작 (물체 공간 y)", Float) = 0.17
        _Ambient ("Ambient", Color) = (0.26, 0.24, 0.34, 1)

        [Header(Diffuse Specular)]
        _Wrap ("Diffuse Wrap (0 = 기본 Phong)", Range(0, 1)) = 0.35
        _Shininess ("Phong Shininess", Range(1, 256)) = 32
        _SpecStrength ("Specular Strength", Range(0, 1)) = 0.2

        [Header(Translucency)]
        _TransColor ("Translucency Color", Color) = (1, 0.6, 0.45, 1)
        _TransDistortion ("Distortion", Range(0, 1)) = 0.35
        _TransPower ("Power", Range(1, 16)) = 3
        _TransStrength ("Strength", Range(0, 4)) = 1.2

        [Header(Rim)]
        _RimColor ("Rim Color", Color) = (1, 0.65, 0.85, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 3
        _RimStrength ("Rim Strength", Range(0, 2)) = 0.35

        [Header(Emission)]
        _Emission ("Self Glow", Range(0, 3)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off   // 꽃잎은 얇은 면 한 장이라 양면을 그림

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _InnerColor, _TipColor, _Ambient, _TransColor, _RimColor;
            float _HeightMin, _HeightMax, _Wrap, _Shininess, _SpecStrength;
            float _TransDistortion, _TransPower, _TransStrength, _RimPower, _RimStrength, _Emission;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                float  fog        : TEXCOORD3;
                float  heightOS   : TEXCOORD4;   // 물체 공간 높이: 연꽃이 떠다니거나 연등이 기울어도 색이 꽃에 붙어 있음
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = input.uv;
                o.heightOS = input.positionOS.y;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // 빛 하나가 꽃잎에 주는 색: Phong 확산 + Phong 반사 + 투과
            float3 Shade(float3 base, float3 N, float3 V, float3 L, float3 lightColor, float thin)
            {
                float diffuse = saturate((dot(N, L) + _Wrap) / (1 + _Wrap));   // wrap 0이면 max(0, N·L)
                float3 R = reflect(-L, N);                                    // Phong: 빛의 반사 방향
                float spec = pow(max(0, dot(R, V)), _Shininess) * _SpecStrength;
                // 투과: 빛이 꽃잎 뒤에 있을 때, normal 쪽으로 살짝 휜 빛 방향의 반대쪽에서 볼수록 밝음
                float3 Lt = normalize(L + N * _TransDistortion);
                float trans = pow(saturate(dot(V, -Lt)), _TransPower) * _TransStrength * thin;
                return lightColor * (base * diffuse + spec + base * _TransColor.rgb * trans);
            }

            float4 frag(Varyings input, bool isFront : SV_IsFrontFace) : SV_Target
            {
                float3 N = normalize(input.normalWS);
                N = isFront ? N : -N;                       // 뒷면을 볼 때는 normal을 뒤집음
                float3 V = normalize(GetCameraPositionWS() - input.positionWS);

                // 높이로 두 단계 색: 낮은 안쪽 노랑 → 높은 꽃잎 끝 분홍
                float g = smoothstep(_HeightMin, _HeightMax, input.heightOS);
                float3 base = lerp(_InnerColor.rgb, _TipColor.rgb, g);
                float thin = lerp(0.5, 1.2, input.uv.y);    // 끝으로 갈수록 얇아 빛이 잘 비침

                Light mainLight = GetMainLight();
                float3 color = base * _Ambient.rgb;
                color += Shade(base, N, V, mainLight.direction, mainLight.color, thin);

                // 추가 광원 (연등 속 불빛, 석등 불빛, 화로)
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light l = GetAdditionalLight(lightIndex, input.positionWS);
                    color += Shade(base, N, V, l.direction, l.color * l.distanceAttenuation, thin);
                LIGHT_LOOP_END

                // 림: 윤곽이 배경과 구분되게
                float rim = pow(1 - saturate(dot(N, V)), _RimPower) * _RimStrength;
                color += _RimColor.rgb * rim;
                color += base * _Emission;

                color = MixFog(color, input.fog);
                return float4(color, 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
