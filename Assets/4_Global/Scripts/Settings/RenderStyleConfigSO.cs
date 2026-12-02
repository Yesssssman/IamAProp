using System;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Settings
{
    /// <summary>런타임 툰/실사화 모드 전환에 사용할 셰이더, 대상 머티리얼 및 전역 툰 음영 파라미터를 보관한다.</summary>
    [CreateAssetMenu(fileName = "RenderStyleConfig", menuName = "IamAProp/Settings/Render Style Config")]
    public class RenderStyleConfigSO : ScriptableObject
    {
        // ***************************************************************
        // Shader Property IDs
        // ***************************************************************

        private static readonly int GlobalToonOverrideId = Shader.PropertyToID("_GlobalToonOverride");
        private static readonly int GlobalToonShadowColorId = Shader.PropertyToID("_GlobalToonShadowColor");
        private static readonly int GlobalToonShadowThresholdId = Shader.PropertyToID("_GlobalToonShadowThreshold");
        private static readonly int GlobalToonShadowSmoothnessId = Shader.PropertyToID("_GlobalToonShadowSmoothness");
        private static readonly int GlobalToonAmbientStrengthId = Shader.PropertyToID("_GlobalToonAmbientStrength");

        // ***************************************************************
        // Types
        // ***************************************************************

        /// <summary>렌더링 모드 전환 대상 머티리얼 항목.</summary>
        [Serializable]
        public struct MaterialEntry
        {
            /// <summary>셰이더를 전환할 머티리얼 에셋.</summary>
            public Material material;

            /// <summary>반투명 머티리얼 여부 (탄창 페이드 등).</summary>
            public bool isTransparent;

            /// <summary>실사화(<c>URP/Lit</c>) 모드 전환 시 적용할 <c>_Smoothness</c> 값.</summary>
            [Range(0f, 1f)]
            public float realisticSmoothness;
        }

        // ***************************************************************
        // Fields
        // ***************************************************************

        /// <summary>툰 모드용 셰이더 (<c>SG_SoftToon</c>).</summary>
        [Header("셰이더 참조")]
        [SerializeField] private Shader toonShader;

        /// <summary>실사화 모드용 셰이더 (<c>Universal Render Pipeline/Lit</c>).</summary>
        [SerializeField] private Shader realisticShader;

        /// <summary>켜면 아래 전역 툰 음영 설정을 모든 <c>SG_SoftToon</c> 오브젝트에 일괄 덮어쓴다.</summary>
        [Header("전역 툰 음영 설정 (모든 오브젝트 일괄 적용)")]
        [SerializeField] private bool useGlobalToonSettings = true;

        /// <summary>전체 오브젝트에 공통 적용할 툰 그림자 색조.</summary>
        [SerializeField] private Color globalShadowColor = new Color(0.651f, 0.620f, 0.761f, 1f);

        /// <summary>전체 오브젝트에 공통 적용할 툰 명암 경계 위치 (-1 ~ 1).</summary>
        [Range(-1f, 1f)]
        [SerializeField] private float globalShadowThreshold = -0.20f;

        /// <summary>전체 오브젝트에 공통 적용할 툰 명암 경계 부드러움.</summary>
        [Range(0.001f, 1f)]
        [SerializeField] private float globalShadowSmoothness = 0.03f;

        /// <summary>전체 오브젝트에 공통 적용할 환경광 반영 강도.</summary>
        [Range(0f, 2f)]
        [SerializeField] private float globalAmbientStrength = 0.45f;

        /// <summary>런타임에 셰이더를 전환할 게임 머티리얼 배열.</summary>
        [Header("전환 대상 머티리얼")]
        [SerializeField] private MaterialEntry[] materials;

        // ***************************************************************
        // Properties
        // ***************************************************************

        /// <summary>툰 모드용 셰이더.</summary>
        public Shader ToonShader => toonShader;

        /// <summary>실사화 모드용 셰이더.</summary>
        public Shader RealisticShader => realisticShader;

        /// <summary>전환 대상 머티리얼 항목 목록.</summary>
        public MaterialEntry[] Materials => materials;

        // ***************************************************************
        // Unity Callbacks
        // ***************************************************************

        private void OnValidate()
        {
            ApplyGlobalToonSettings();
#if UNITY_EDITOR
            SceneView.RepaintAll();
#endif
        }

        // ***************************************************************
        // Public API
        // ***************************************************************

        /// <summary>전역 툰 음영 파라미터를 GPU 글로벌 셰이더 변수에 반영한다.</summary>
        public void ApplyGlobalToonSettings()
        {
            Shader.SetGlobalFloat(GlobalToonOverrideId, useGlobalToonSettings ? 1f : 0f);
            Color gpuColor = QualitySettings.activeColorSpace == ColorSpace.Linear
                ? globalShadowColor.linear
                : globalShadowColor;
            Shader.SetGlobalColor(GlobalToonShadowColorId, gpuColor);
            Shader.SetGlobalFloat(GlobalToonShadowThresholdId, globalShadowThreshold);
            Shader.SetGlobalFloat(GlobalToonShadowSmoothnessId, globalShadowSmoothness);
            Shader.SetGlobalFloat(GlobalToonAmbientStrengthId, globalAmbientStrength);
        }
    }
}
