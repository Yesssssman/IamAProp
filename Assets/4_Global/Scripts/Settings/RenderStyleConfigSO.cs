using System;
using UnityEngine;

namespace Settings
{
    /// <summary>런타임 툰/실사화 모드 전환에 사용할 셰이더와 대상 머티리얼 목록을 보관한다.</summary>
    [CreateAssetMenu(fileName = "RenderStyleConfig", menuName = "IamAProp/Settings/Render Style Config")]
    public class RenderStyleConfigSO : ScriptableObject
    {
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

        /// <summary>툰 모드용 셰이더 (<c>SG_SoftToon</c>).</summary>
        [SerializeField] private Shader toonShader;

        /// <summary>실사화 모드용 셰이더 (<c>Universal Render Pipeline/Lit</c>).</summary>
        [SerializeField] private Shader realisticShader;

        /// <summary>런타임에 셰이더를 전환할 게임 머티리얼 배열.</summary>
        [SerializeField] private MaterialEntry[] materials;

        /// <summary>툰 모드용 셰이더.</summary>
        public Shader ToonShader => toonShader;

        /// <summary>실사화 모드용 셰이더.</summary>
        public Shader RealisticShader => realisticShader;

        /// <summary>전환 대상 머티리얼 항목 목록.</summary>
        public MaterialEntry[] Materials => materials;
    }
}
