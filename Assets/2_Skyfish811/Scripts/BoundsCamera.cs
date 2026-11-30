using UnityEngine;

public class BoundsCamera : MonoBehaviour
{
    [SerializeField, Min(1f)]
    private float _padding = 1.25f;

    [SerializeField, Min(0.1f)]
    private float _cameraDistance = 3f;

    private Camera _camera;
    public void FitModel(GameObject model)
    {
        if (model == null)
            return;

        if (_camera == null)
            _camera = GetComponent<Camera>();

        Renderer[] renderers =
            model.GetComponentsInChildren<Renderer>();

        Bounds bounds = default;
        bool initialized = false;

        foreach (Renderer renderer in renderers)
        {
            if (!renderer.enabled)
                continue;

            if (!(renderer is MeshRenderer) &&
                !(renderer is SkinnedMeshRenderer))
                continue;

            // 전체 모델의 Bounds 계산
            if (!initialized)
            {
                bounds = renderer.bounds;
                initialized = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        if (!initialized)
            return;

        // 모델을 감싸는 구의 반지름
        float radius = bounds.extents.magnitude;

        // 카메라 거리 계산
        float distance = Mathf.Max(
            _cameraDistance,
            radius + _camera.nearClipPlane + 0.1f
        );

        // 모델 중심을 기준으로 카메라 배치
        transform.position =
            bounds.center - transform.forward * distance;

        // 모델 크기에 맞게 촬영 범위 조절
        _camera.orthographicSize = Mathf.Max(
            0.01f,
            radius * _padding /
            Mathf.Min(1f, _camera.aspect)
        );

        _camera.farClipPlane = Mathf.Max(
            _camera.farClipPlane,
            distance + radius + 0.1f
        );
    }



}
