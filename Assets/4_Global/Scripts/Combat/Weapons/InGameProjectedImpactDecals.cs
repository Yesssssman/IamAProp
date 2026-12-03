using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
[RequireComponent(typeof(ProjectedImpactDecals))]
public sealed class InGameProjectedImpactDecals : MonoBehaviour
{
    private const int SurfaceMask = (1 << 0) | (1 << 3) | (1 << 6) | (1 << 7) | (1 << 8);
    private const float SurfaceProbeDistance = 0.03f;
    private static readonly Dictionary<Scene, InGameProjectedImpactDecals> ByScene = new();

    [Tooltip("Optional pipeline override for decal preview scenes.")]
    [SerializeField] private UniversalRenderPipelineAsset decalPipeline;
    [SerializeField] private Transform deeperProjectionRoot;
    [SerializeField, Min(ProjectedImpactDecals.DefaultProjectionDepth)] private float deeperProjectionDepth = 0.65f;

    private Scene _scene;
    private ProjectedImpactDecals _decals;
    private RenderPipelineAsset _previousPipeline;
    private bool _pipelineApplied;

    public static InGameProjectedImpactDecals ForScene(Scene scene)
    {
        ByScene.TryGetValue(scene, out InGameProjectedImpactDecals decals);
        return decals;
    }

    private void OnEnable()
    {
        if ((Application.isMobilePlatform && !Application.isEditor)
            || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            return;

        _scene = gameObject.scene;
        _decals = GetComponent<ProjectedImpactDecals>();
        ByScene[_scene] = this;

        if (decalPipeline == null) return;

        _previousPipeline = QualitySettings.renderPipeline;
        QualitySettings.renderPipeline = decalPipeline;
        _pipelineApplied = true;
    }

    private void OnDisable()
    {
        if (ForScene(_scene) == this)
            ByScene.Remove(_scene);

        if (_pipelineApplied && QualitySettings.renderPipeline == decalPipeline)
            QualitySettings.renderPipeline = _previousPipeline;

        _pipelineApplied = false;
        _decals = null;
    }

    public void PlayImpact(Vector3 point, Vector3 normal)
    {
        if (_decals == null) return;

        // Keep the server impact pose and use the local probe to identify its receiver.
        Transform anchor = null;
        float depth = ProjectedImpactDecals.DefaultProjectionDepth;
        if (_scene.GetPhysicsScene().Raycast(point + normal * SurfaceProbeDistance, -normal,
            out RaycastHit surface, SurfaceProbeDistance * 2f, SurfaceMask, QueryTriggerInteraction.Ignore)
            && surface.collider.gameObject.scene == _scene
            && Vector3.Dot(surface.normal, normal) >= 0.6f)
        {
            NetworkHingedPortal portal = surface.collider.GetComponentInParent<NetworkHingedPortal>();
            if (portal != null) anchor = portal.transform;

            if (deeperProjectionRoot != null && surface.collider.transform.IsChildOf(deeperProjectionRoot))
                depth = deeperProjectionDepth;
        }

        _decals.TryPlay(point, normal, anchor, depth);
    }
}
