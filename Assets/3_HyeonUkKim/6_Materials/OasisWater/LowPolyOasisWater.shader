Shader "IamAProp/Environment/LowPolyOasisWater"
{
    Properties
    {
        _ShallowColor ("얕은 물 색상", Color) = (0.35, 0.72, 0.87, 0.90)
        _DeepColor ("깊은 물 색상", Color) = (0.21, 0.54, 0.75, 0.94)
        _CrestColor ("파도 마루 하이라이트", Color) = (0.68, 0.89, 0.98, 1.0)
        _FoamColor ("가장자리 거품 색상", Color) = (0.88, 0.96, 1.0, 1.0)
        _WaveSpeed ("파도 속도", Range(0.0, 4.0)) = 1.25
        _WaveAmplitude ("파도 높이", Range(0.0, 0.5)) = 0.14
        _WaveFrequency ("파도 빈도", Range(0.1, 3.0)) = 0.75
        _SpecularPower ("반사광 날카로움", Range(4.0, 128.0)) = 32.0
        _SpecularIntensity ("반사광 강도", Range(0.0, 2.0)) = 0.55
        _FresnelPower ("프레넬 강도", Range(0.5, 8.0)) = 3.0
        _FresnelIntensity ("프레넬 반사량", Range(0.0, 1.0)) = 0.35
        _RimFoamWidth ("외곽 거품 폭", Range(0.0, 0.3)) = 0.08
        _InnerFoamRadius ("중앙 기단 거품 반경", Range(0.0, 0.5)) = 0.33
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float2 uv          : TEXCOORD1;
                float  waveHeight  : TEXCOORD2;
                float  fogFactor   : TEXCOORD3;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _CrestColor;
                half4 _FoamColor;
                float _WaveSpeed;
                float _WaveAmplitude;
                float _WaveFrequency;
                float _SpecularPower;
                float _SpecularIntensity;
                float _FresnelPower;
                float _FresnelIntensity;
                float _RimFoamWidth;
                float _InnerFoamRadius;
            CBUFFER_END

            // 다방향 사인파와 미세 위상 편차를 합성해 각진 로우폴리 파도 높이를 계산한다.
            float ComputeWave(float2 xz, float t)
            {
                float f = _WaveFrequency;
                float jitter = sin(xz.x * 3.17 + xz.y * 2.41) * 0.55;
                float w1 = sin(xz.x * f * 1.35 + xz.y * f * 0.55 + t * 1.45 + jitter);
                float w2 = cos(xz.x * f * 0.65 - xz.y * f * 1.45 + t * 1.15 - jitter * 0.7);
                float w3 = sin((xz.x - xz.y) * f * 1.10 + t * 1.85) * 0.65;
                float w4 = cos((xz.x + xz.y) * f * 1.75 - t * 0.95) * 0.45;
                return (w1 + w2 + w3 + w4) * 0.42;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float t = _Time.y * _WaveSpeed;

                // 외곽 테두리와 중앙 기단 경계는 진폭을 완화해 석조 벽 관통을 방지한다.
                float radial = length(IN.uv * 2.0 - 1.0);
                float outerDamp = 1.0 - smoothstep(0.86, 1.0, radial);
                float innerDamp = smoothstep(0.28, 0.40, radial);
                float wave = ComputeWave(posWS.xz, t);
                posWS.y += wave * _WaveAmplitude * outerDamp * innerDamp;

                OUT.positionWS = posWS;
                OUT.positionHCS = TransformWorldToHClip(posWS);
                OUT.uv = IN.uv;
                OUT.waveHeight = wave;
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // 삼각형 단위의 평면 법선을 계산해 각진 로우폴리 수면을 만든다.
                float3 dpdx = ddx(IN.positionWS);
                float3 dpdy = ddy(IN.positionWS);
                float3 normalWS = normalize(cross(dpdx, dpdy));
                if (normalWS.y < 0.0)
                {
                    normalWS = -normalWS;
                }

                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                Light mainLight = GetMainLight();
                float3 lightDir = normalize(mainLight.direction);

                // 깊이 및 파도 높이에 따른 기본 수면 색조 보간
                float radial = length(IN.uv * 2.0 - 1.0);
                float shallowMask = smoothstep(0.35, 0.95, radial);
                half3 baseCol = lerp(_DeepColor.rgb, _ShallowColor.rgb, shallowMask);

                float crestMask = saturate(IN.waveHeight * 0.75 + 0.35);
                baseCol = lerp(baseCol, _CrestColor.rgb, crestMask * 0.32);

                // 각진 삼각형 면별 대비가 또렷하게 살아나는 태양광 음영 및 반사광 계산
                float ndotl = saturate(dot(normalWS, lightDir));
                float facetShade = lerp(0.62, 1.28, pow(ndotl, 1.25));
                // 기울어진 파도 면 자체의 각도 대비를 더해 저폴리 삼각형 결을 선명하게 강조한다.
                float tiltAccent = saturate((1.0 - normalWS.y) * 3.8);
                half3 litCol = baseCol * facetShade * lerp(half3(1.0, 1.0, 1.0), mainLight.color, 0.45);
                litCol = lerp(litCol, _CrestColor.rgb * 1.06, tiltAccent * 0.38);

                float3 halfVec = normalize(lightDir + viewDirWS);
                float spec = pow(saturate(dot(normalWS, halfVec)), _SpecularPower) * _SpecularIntensity;
                float fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), _FresnelPower) * _FresnelIntensity;

                half3 finalCol = litCol + _CrestColor.rgb * (spec + fresnel);

                // 외곽 테두리 및 중앙 기단 경계 거품 라인
                float waveJitter = IN.waveHeight * 0.025;
                float outerFoam = smoothstep(1.0 - _RimFoamWidth + waveJitter, 1.0, radial);
                float innerFoam = 1.0 - smoothstep(_InnerFoamRadius - 0.04, _InnerFoamRadius + 0.05 + waveJitter, radial);
                float foamMask = saturate(max(outerFoam, innerFoam * 0.85)) * 0.65;
                finalCol = lerp(finalCol, _FoamColor.rgb, foamMask);

                finalCol = MixFog(finalCol, IN.fogFactor);
                half alpha = lerp(_DeepColor.a, _ShallowColor.a, shallowMask);
                alpha = saturate(alpha + foamMask * 0.15 + fresnel * 0.15);

                return half4(finalCol, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
