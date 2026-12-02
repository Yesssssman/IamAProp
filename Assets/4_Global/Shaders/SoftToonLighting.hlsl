#ifndef SOFT_TOON_LIGHTING_INCLUDED
#define SOFT_TOON_LIGHTING_INCLUDED

// RenderStyleConfigSO에서 Shader.SetGlobal*로 주입하는 전역 툰 음영 파라미터.
float _GlobalToonOverride;
float4 _GlobalToonShadowColor;
float _GlobalToonShadowThreshold;
float _GlobalToonShadowSmoothness;
float _GlobalToonAmbientStrength;

// 젤다(BotW)풍 3단 셀 셰이딩 + 선명한 림 라이트/스페큘러 계산 함수.
float3 ComputeSoftToonCore(
    float3 baseColor,
    float3 normalWS,
    float3 positionWS,
    float3 viewDirWS,
    float2 screenUV,
    float3 shadowColor,
    float shadowThreshold,
    float shadowSmoothness,
    float ambientStrength,
    float4 rimColor,
    float rimPower,
    float rimSmoothness,
    float4 specularColor,
    float specularSmoothness)
{
#if !defined(SHADERGRAPH_PREVIEW)
    if (_GlobalToonOverride > 0.5)
    {
        shadowColor = _GlobalToonShadowColor.rgb;
        shadowThreshold = _GlobalToonShadowThreshold;
        shadowSmoothness = _GlobalToonShadowSmoothness;
        ambientStrength = _GlobalToonAmbientStrength;
    }
#endif

    float3 n = normalize(normalWS);
    float3 v = normalize(viewDirWS);
    float halfSmooth = max(shadowSmoothness * 0.5, 0.002);

#if defined(SHADERGRAPH_PREVIEW) || !defined(UNLIT_REALTIME_LIGHTING)
    // 셰이더 그래프 및 머티리얼 프리뷰용 가상 주광원
    float3 mainDir = normalize(float3(0.5, 0.7, 0.5));
    float3 mainCol = float3(1.0, 0.96, 0.88);
    float mainAtten = 1.0;
    float3 ambient = float3(0.35, 0.38, 0.48) * ambientStrength;
#else
    float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
    Light mainLight = GetMainLight(shadowCoord, positionWS, half4(1.0, 1.0, 1.0, 1.0));
    float3 mainDir = mainLight.direction;
    float3 mainCol = mainLight.color;
    float mainAtten = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
    float3 ambient = SampleSH(n) * ambientStrength;
#endif

    // 드리워지는 그림자 경계 툰화 (태양과 거의 평행한 그레이징/역광 면의 섀도우맵 톱니 방지)
    float ndotl = dot(n, mainDir);
    float castShadowGate = smoothstep(-0.05, 0.12, ndotl);
    float toonShadowAtten = lerp(1.0, smoothstep(0.35, 0.55, mainAtten), castShadowGate);

    // 3단 셀 명암: 그림자 -> 중간톤 밴드 -> 밝은 햇빛면
    float rawLit = smoothstep(shadowThreshold - halfSmooth, shadowThreshold + halfSmooth, ndotl) * toonShadowAtten;
    float midThreshold = shadowThreshold + 0.35;
    float highlightBand = smoothstep(midThreshold - halfSmooth, midThreshold + halfSmooth, ndotl) * toonShadowAtten;

    float3 deepShadowCol = shadowColor * mainCol;
    float3 midToneCol = lerp(deepShadowCol, mainCol, 0.72);
    float3 brightLitCol = mainCol * 1.03;

    float3 mainLighting = lerp(deepShadowCol, midToneCol, rawLit);
    mainLighting = lerp(mainLighting, brightLitCol, highlightBand);

    // 윗면 화사함 + 아랫면 깊이감의 회화적 수직 색조 보정
    float skyUp = saturate(n.y * 0.5 + 0.5);
    float3 painterTint = lerp(shadowColor * 0.85 + 0.15, float3(1.04, 1.03, 1.0), skyUp);
    mainLighting *= lerp(float3(1.0, 1.0, 1.0), painterTint, 0.35);

    // 셀 경계가 뭉개지지 않도록 환경광을 절제해 합성
    float3 ambientAdd = ambient * (0.25 + 0.35 * (1.0 - rawLit));

    // 칼같이 끊어지는 셀 스페큘러 하이라이트 (SpecularColor.a로 강도 제어)
    float3 halfVec = normalize(mainDir + v);
    float ndoth = saturate(dot(n, halfVec));
    float specThreshold = lerp(0.90, 0.992, saturate(specularSmoothness));
    float specMask = smoothstep(specThreshold - 0.008, specThreshold + 0.008, ndoth) * rawLit;
    float3 specular = specularColor.rgb * (specularColor.a * specMask) * mainCol;

    // 젤다풍 선명한 프레넬 림 라이트 (빛이 닿는 가장자리에만 또렷하게 표시)
    float fresnel = 1.0 - saturate(dot(n, v));
    float rimHalf = max(rimSmoothness * 0.5, 0.005);
    float rimMask = smoothstep(0.5 - rimHalf, 0.5 + rimHalf, pow(fresnel, max(rimPower, 0.25)));
    float rimLightGate = smoothstep(-0.15, 0.25, ndotl) * toonShadowAtten;
    float3 rim = rimColor.rgb * (rimColor.a * rimMask * rimLightGate) * mainCol;

    // 추가 광원 셀 셰이딩 (Forward 및 Forward+ 클러스터 루프 지원)
    float3 additionalLighting = float3(0.0, 0.0, 0.0);
#if !defined(SHADERGRAPH_PREVIEW) && defined(UNLIT_REALTIME_LIGHTING) && defined(_ADDITIONAL_LIGHTS)
    InputData inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.normalizedScreenSpaceUV = screenUV;

    uint pixelLightCount = GetAdditionalLightsCount();

    #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0u; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        Light addLight = GetAdditionalLight(lightIndex, positionWS, half4(1.0, 1.0, 1.0, 1.0));
        float addRamp = smoothstep(shadowThreshold - halfSmooth, shadowThreshold + halfSmooth, dot(n, addLight.direction));
        additionalLighting += addLight.color * (addRamp * addLight.distanceAttenuation * addLight.shadowAttenuation);
    }
    #endif

    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light addLight = GetAdditionalLight(lightIndex, positionWS, half4(1.0, 1.0, 1.0, 1.0));
        float addRamp = smoothstep(shadowThreshold - halfSmooth, shadowThreshold + halfSmooth, dot(n, addLight.direction));
        additionalLighting += addLight.color * (addRamp * addLight.distanceAttenuation * addLight.shadowAttenuation);
    LIGHT_LOOP_END
#endif

    float3 finalColor = baseColor * (mainLighting + additionalLighting + ambientAdd) + specular + rim;

    // URP 씬 안개(Fog) 적용
#if !defined(SHADERGRAPH_PREVIEW) && defined(UNLIT_REALTIME_LIGHTING) && (defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2))
    float clipZ = TransformWorldToHClip(positionWS).z;
    finalColor = MixFog(finalColor, ComputeFogFactor(clipZ));
#endif

    return finalColor;
}

// Shader Graph Custom Function 노드용 float 정밀도 진입점.
void SoftToonLighting_float(
    float3 BaseColor,
    float3 NormalWS,
    float3 PositionWS,
    float3 ViewDirWS,
    float2 ScreenUV,
    float3 ShadowColor,
    float ShadowThreshold,
    float ShadowSmoothness,
    float AmbientStrength,
    float4 RimColor,
    float RimPower,
    float RimSmoothness,
    float4 SpecularColor,
    float SpecularSmoothness,
    out float3 OutColor)
{
    OutColor = ComputeSoftToonCore(
        BaseColor, NormalWS, PositionWS, ViewDirWS, ScreenUV,
        ShadowColor, ShadowThreshold, ShadowSmoothness, AmbientStrength,
        RimColor, RimPower, RimSmoothness, SpecularColor, SpecularSmoothness);
}

// Shader Graph Custom Function 노드용 half 정밀도 진입점.
void SoftToonLighting_half(
    half3 BaseColor,
    half3 NormalWS,
    half3 PositionWS,
    half3 ViewDirWS,
    half2 ScreenUV,
    half3 ShadowColor,
    half ShadowThreshold,
    half ShadowSmoothness,
    half AmbientStrength,
    half4 RimColor,
    half RimPower,
    half RimSmoothness,
    half4 SpecularColor,
    half SpecularSmoothness,
    out half3 OutColor)
{
    OutColor = (half3)ComputeSoftToonCore(
        (float3)BaseColor, (float3)NormalWS, (float3)PositionWS, (float3)ViewDirWS, (float2)ScreenUV,
        (float3)ShadowColor, (float)ShadowThreshold, (float)ShadowSmoothness, (float)AmbientStrength,
        (float4)RimColor, (float)RimPower, (float)RimSmoothness, (float4)SpecularColor, (float)SpecularSmoothness);
}

#endif
