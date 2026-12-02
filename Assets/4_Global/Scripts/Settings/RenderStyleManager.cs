using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Settings
{
    /// <summary><see cref="GameSettings.RenderMode"/>에 따라 런타임 머티리얼 셰이더를 툰/실사화 모드로 전환한다.</summary>
    public static class RenderStyleManager
    {
        // ***************************************************************
        // Constants
        // ***************************************************************

        private const string ConfigResourcePath = "RenderStyleConfig";

        private static readonly int SurfaceId = Shader.PropertyToID("_Surface");
        private static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
        private static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        private static readonly int SrcBlendAlphaId = Shader.PropertyToID("_SrcBlendAlpha");
        private static readonly int DstBlendAlphaId = Shader.PropertyToID("_DstBlendAlpha");
        private static readonly int ZWriteId = Shader.PropertyToID("_ZWrite");
        private static readonly int CullId = Shader.PropertyToID("_Cull");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        private static readonly int MetallicGlossMapId = Shader.PropertyToID("_MetallicGlossMap");

        /// <summary><c>URP/Lit</c>이 <c>_MetallicGlossMap</c>을 읽게 하는 키워드.</summary>
        private const string MetallicGlossMapKeyword = "_METALLICSPECGLOSSMAP";

        // ***************************************************************
        // Fields
        // ***************************************************************

        private static RenderStyleConfigSO _config;
        private static bool _initialized;

#if UNITY_EDITOR
        private struct MaterialSnapshot
        {
            public Material material;
            public Shader shader;
            public int renderQueue;
            public string renderTypeTag;
            public string[] keywords;
            public bool depthOnlyEnabled;
            public float smoothness;
        }

        private static MaterialSnapshot[] _editorSnapshots;
#endif

        // ***************************************************************
        // Initialization
        // ***************************************************************

#if UNITY_EDITOR
        [InitializeOnLoadMethod]
        private static void InitializeEditorGlobals()
        {
            EditorApplication.delayCall += () =>
            {
                RenderStyleConfigSO cfg = Resources.Load<RenderStyleConfigSO>(ConfigResourcePath);
                cfg?.ApplyGlobalToonSettings();
            };
        }
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            _config = Resources.Load<RenderStyleConfigSO>(ConfigResourcePath);
            if (_config == null)
            {
                Debug.LogWarning($"[RenderStyleManager] Resources/{ConfigResourcePath} 에셋을 찾지 못했습니다.");
                return;
            }

            if (!_initialized)
            {
                _initialized = true;
                GameSettings.RenderModeChanged += ApplyMode;
#if UNITY_EDITOR
                EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
#endif
            }

#if UNITY_EDITOR
            // 플레이 모드 중 런타임 머티리얼 수정이 디스크 .mat 에셋을 오염시키지 않도록 원본 스냅샷을 보관한다.
            if (_editorSnapshots == null && _config.Materials != null)
            {
                RenderStyleConfigSO.MaterialEntry[] entries = _config.Materials;
                _editorSnapshots = new MaterialSnapshot[entries.Length];
                for (int i = 0; i < entries.Length; i++)
                {
                    Material mat = entries[i].material;
                    if (mat == null) continue;

                    _editorSnapshots[i] = new MaterialSnapshot
                    {
                        material = mat,
                        shader = mat.shader,
                        renderQueue = mat.renderQueue,
                        renderTypeTag = mat.GetTag("RenderType", false, "Opaque"),
                        keywords = mat.shaderKeywords,
                        depthOnlyEnabled = mat.GetShaderPassEnabled("DepthOnly"),
                        smoothness = mat.HasProperty(SmoothnessId) ? mat.GetFloat(SmoothnessId) : 0f,
                    };
                }
            }
#endif

            _config.ApplyGlobalToonSettings();
            ApplyMode(GameSettings.RenderMode);
        }

        // ***************************************************************
        // Public API
        // ***************************************************************

        /// <summary>지정된 <paramref name="mode"/>에 맞춰 설정된 모든 머티리얼의 셰이더와 렌더 상태를 전환한다.</summary>
        public static void ApplyMode(ERenderMode mode)
        {
            if (_config == null)
            {
                _config = Resources.Load<RenderStyleConfigSO>(ConfigResourcePath);
                if (_config == null) return;
            }

            Shader targetShader = mode == ERenderMode.Toon ? _config.ToonShader : _config.RealisticShader;
            if (targetShader == null || _config.Materials == null) return;

            RenderStyleConfigSO.MaterialEntry[] entries = _config.Materials;
            for (int i = 0; i < entries.Length; i++)
            {
                RenderStyleConfigSO.MaterialEntry entry = entries[i];
                Material mat = entry.material;
                if (mat == null) continue;

                mat.shader = targetShader;

                if (mode == ERenderMode.Realistic)
                {
                    if (mat.HasProperty(SmoothnessId)) mat.SetFloat(SmoothnessId, entry.realisticSmoothness);
                    if (mat.HasProperty(MetallicId)) mat.SetFloat(MetallicId, 0f);

                    // 런타임 셰이더 교체 시 키워드가 다시 계산되지 않으므로 직접 켠다.
                    if (mat.HasProperty(MetallicGlossMapId) && mat.GetTexture(MetallicGlossMapId) != null)
                    {
                        mat.EnableKeyword(MetallicGlossMapKeyword);
                    }
                }
                else
                {
                    mat.DisableKeyword(MetallicGlossMapKeyword);
                }

                if (mat.HasProperty(SurfaceId)) mat.SetFloat(SurfaceId, entry.isTransparent ? 1f : 0f);
                if (mat.HasProperty(CullId)) mat.SetFloat(CullId, 2f);

                if (entry.isTransparent)
                {
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.SetOverrideTag("RenderType", "Transparent");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                    if (mat.HasProperty(SrcBlendId)) mat.SetFloat(SrcBlendId, (float)BlendMode.SrcAlpha);
                    if (mat.HasProperty(DstBlendId)) mat.SetFloat(DstBlendId, (float)BlendMode.OneMinusSrcAlpha);
                    if (mat.HasProperty(SrcBlendAlphaId)) mat.SetFloat(SrcBlendAlphaId, (float)BlendMode.One);
                    if (mat.HasProperty(DstBlendAlphaId)) mat.SetFloat(DstBlendAlphaId, (float)BlendMode.OneMinusSrcAlpha);
                    if (mat.HasProperty(ZWriteId)) mat.SetFloat(ZWriteId, 0f);
                    mat.SetShaderPassEnabled("DepthOnly", false);
                }
                else
                {
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.SetOverrideTag("RenderType", "Opaque");
                    mat.renderQueue = (int)RenderQueue.Geometry;
                    if (mat.HasProperty(SrcBlendId)) mat.SetFloat(SrcBlendId, (float)BlendMode.One);
                    if (mat.HasProperty(DstBlendId)) mat.SetFloat(DstBlendId, (float)BlendMode.Zero);
                    if (mat.HasProperty(SrcBlendAlphaId)) mat.SetFloat(SrcBlendAlphaId, (float)BlendMode.One);
                    if (mat.HasProperty(DstBlendAlphaId)) mat.SetFloat(DstBlendAlphaId, (float)BlendMode.Zero);
                    if (mat.HasProperty(ZWriteId)) mat.SetFloat(ZWriteId, 1f);
                    mat.SetShaderPassEnabled("DepthOnly", true);
                }
            }
        }

#if UNITY_EDITOR
        // ***************************************************************
        // Editor PlayMode Cleanup
        // ***************************************************************

        private static void HandlePlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingPlayMode || _editorSnapshots == null) return;

            for (int i = 0; i < _editorSnapshots.Length; i++)
            {
                MaterialSnapshot snap = _editorSnapshots[i];
                if (snap.material == null || snap.shader == null) continue;

                snap.material.shader = snap.shader;
                snap.material.shaderKeywords = snap.keywords;
                snap.material.SetOverrideTag("RenderType", snap.renderTypeTag);
                snap.material.renderQueue = snap.renderQueue;
                snap.material.SetShaderPassEnabled("DepthOnly", snap.depthOnlyEnabled);
                if (snap.material.HasProperty(SmoothnessId))
                {
                    snap.material.SetFloat(SmoothnessId, snap.smoothness);
                }

                bool isTransparent = snap.renderTypeTag == "Transparent";
                if (snap.material.HasProperty(SurfaceId)) snap.material.SetFloat(SurfaceId, isTransparent ? 1f : 0f);
                if (snap.material.HasProperty(ZWriteId)) snap.material.SetFloat(ZWriteId, isTransparent ? 0f : 1f);
                if (snap.material.HasProperty(SrcBlendId)) snap.material.SetFloat(SrcBlendId, (float)(isTransparent ? BlendMode.SrcAlpha : BlendMode.One));
                if (snap.material.HasProperty(DstBlendId)) snap.material.SetFloat(DstBlendId, (float)(isTransparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
                if (snap.material.HasProperty(SrcBlendAlphaId)) snap.material.SetFloat(SrcBlendAlphaId, (float)BlendMode.One);
                if (snap.material.HasProperty(DstBlendAlphaId)) snap.material.SetFloat(DstBlendAlphaId, (float)(isTransparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            }

            _editorSnapshots = null;
        }
#endif
    }
}
