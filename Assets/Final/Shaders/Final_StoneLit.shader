// [기말] ⑤ 조명 2: 돌 셰이더 (노멀맵 + 반구 환경광 + 여러 광원 Blinn-Phong)
// 바탕: S20 Blinn-Phong (CG/S20_PhongStep10_BlinnPhong), S17 텍스처 샘플링
// 수업 것과 다른 점
//  1) Normal Map을 접선 공간(TBN)에서 월드로 바꿔 빛 계산에 쓰는 normal을 픽셀마다 바꿈 (돌 표면의 요철)
//  2) 한 가지 숫자였던 Ambient를 하늘색/땅색 반구 환경광으로 바꿈: 위를 보는 면은 밤하늘의 푸른빛, 아래를 보는 면은 어두운 물빛
//  3) Occlusion Map으로 홈 안쪽의 환경광을 줄임
//  4) 주광원(달빛)만 쓰던 것을 추가 광원(석등, 연등 불빛)까지 반복문으로 더함 → 차가운 달빛과 따뜻한 불빛이 섞임
Shader "CG/Final_StoneLit"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [Normal] _NormalMap ("Normal Map", 2D) = "bump" {}
        _NormalStrength ("Normal Strength", Range(0, 2)) = 1
        _OcclusionMap ("Occlusion Map", 2D) = "white" {}
        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1

        [Header(Hemisphere Ambient)]
        _SkyAmbient ("Sky Ambient (위)", Color) = (0.30, 0.34, 0.50, 1)
        _GroundAmbient ("Ground Ambient (아래)", Color) = (0.10, 0.10, 0.12, 1)

        [Header(Specular)]
        _Shininess ("Shininess", Range(1, 256)) = 24
        _SpecStrength ("Specular Strength", Range(0, 1)) = 0.12
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);      SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap);    SAMPLER(sampler_NormalMap);
            TEXTURE2D(_OcclusionMap); SAMPLER(sampler_OcclusionMap);

            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST, _BaseColor, _SkyAmbient, _GroundAmbient;
            float _NormalStrength, _OcclusionStrength, _Shininess, _SpecStrength;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 tangentWS  : TEXCOORD2;   // w: 종법선 방향 부호
                float2 uv         : TEXCOORD3;
                float  fog        : TEXCOORD4;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.tangentWS = float4(TransformObjectToWorldDir(input.tangentOS.xyz),
                                     input.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // 빛 하나의 확산 + 반사 (Blinn-Phong)
            float3 Direct(float3 albedo, float3 N, float3 V, float3 L, float3 lightColor)
            {
                float diffuse = max(0, dot(N, L));
                float3 H = normalize(L + V);
                float spec = pow(max(0, dot(N, H)), _Shininess) * _SpecStrength * step(0, dot(N, L));
                return lightColor * (albedo * diffuse + spec);
            }

            float4 frag(Varyings input) : SV_Target
            {
                float3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;

                // Normal Map: 텍스처의 (x, y, z)는 접선 공간 → T, B, N 축으로 월드 방향을 만듦
                float3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv), _NormalStrength);
                float3 Nv = normalize(input.normalWS);
                float3 T = normalize(input.tangentWS.xyz);
                float3 B = cross(Nv, T) * input.tangentWS.w;
                float3 N = normalize(nTS.x * T + nTS.y * B + nTS.z * Nv);

                float ao = lerp(1, SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, input.uv).g, _OcclusionStrength);
                float3 V = normalize(GetCameraPositionWS() - input.positionWS);

                // 반구 환경광: N.y가 1(위)이면 하늘색, -1(아래)이면 땅색
                float3 ambient = lerp(_GroundAmbient.rgb, _SkyAmbient.rgb, N.y * 0.5 + 0.5);
                float3 color = albedo * ambient * ao;

                Light mainLight = GetMainLight();
                color += Direct(albedo, N, V, mainLight.direction, mainLight.color) * lerp(1, ao, 0.5);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light l = GetAdditionalLight(lightIndex, input.positionWS);
                    color += Direct(albedo, N, V, l.direction, l.color * l.distanceAttenuation) * lerp(1, ao, 0.5);
                LIGHT_LOOP_END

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
