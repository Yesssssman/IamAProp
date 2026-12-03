using System;
using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class ProjectedImpactDecals : MonoBehaviour
{
    private const int Capacity = 64;
    public const float DefaultProjectionDepth = 0.15f;
    private const float FrontMargin = 0.012f;

    [Header("Rendering")]
    [SerializeField] private RenderingLayerMask receiverRenderingLayer;
    [SerializeField] private string[] receiverRoots;

    [Header("Decal")]
    [SerializeField] private DecalProjector decalPrefab;
    [SerializeField] private Material cooledMaterial;

    [SerializeField, Min(0f)]
    private float coolingDuration = 0.75f;

    private sealed class Slot
    {
        public DecalProjector Projector;

        public float CoolAt;
        public float Expires;
        public bool IsCooled;

        public bool FollowPortal;
        public Transform Portal;
        public Vector3 LocalPosition;
        public Quaternion LocalRotation;
    }

    private Slot[] _slots;
    private int _next;
    private uint _receiverMask;
    private Renderer[] _receivers;

    // 탄흔 생성 및 초기화
    public bool TryPlay(
        Vector3 point,
        Vector3 normal,
        Transform surfaceAnchor = null,
        float projectionDepth = DefaultProjectionDepth)
    {
        if (!HasActiveDecalFeature() ||
            decalPrefab == null ||
            decalPrefab.material == null ||
            cooledMaterial == null)
        {
            return false;
        }

        if (_slots == null && !Prepare())
            return false;

        // 풀에서 탄흔 가져오기
        Slot slot = _slots[_next];
        _next = (_next + 1) % _slots.Length;

        DecalProjector projector = slot.Projector;
        projector.gameObject.SetActive(false);

        // 프리팹 크기 및 투영 깊이 설정
        float depth = Mathf.Max(
            DefaultProjectionDepth, projectionDepth);

        projector.size = new Vector3(
            decalPrefab.size.x,
            decalPrefab.size.y,
            depth);

        projector.pivot = new Vector3(
            0f, 0f, depth * 0.5f);

        // 피격 표면에 맞게 위치 및 회전 설정
        Quaternion rotation =
            Quaternion.FromToRotation(Vector3.forward, -normal)
            * Quaternion.AngleAxis(
                UnityEngine.Random.Range(0f, 360f),
                Vector3.forward);

        projector.transform.SetPositionAndRotation(
            point + normal * FrontMargin,
            rotation);

        // 움직이는 표면 추적 설정
        slot.Portal = surfaceAnchor;
        slot.FollowPortal = surfaceAnchor != null;

        if (slot.FollowPortal)
        {
            slot.LocalPosition =
                slot.Portal.InverseTransformPoint(
                    projector.transform.position);

            slot.LocalRotation =
                Quaternion.Inverse(slot.Portal.rotation)
                * rotation;
        }

        // 냉각 및 수명 초기화
        float now = Time.time;

        slot.CoolAt = now + coolingDuration;
        slot.Expires = now + UnityEngine.Random.Range(3f, 4f);
        slot.IsCooled = false;

        // 프리팹의 기본 Material로 복원
        projector.material = decalPrefab.material;
        projector.enabled = true;
        projector.gameObject.SetActive(true);

        enabled = true;

        return true;
    }

    private static bool HasActiveDecalFeature()
    {
        if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset pipeline)
            return false;

        foreach (ScriptableRendererData renderer in pipeline.rendererDataList)
        {
            if (renderer == null) continue;

            foreach (ScriptableRendererFeature feature in renderer.rendererFeatures)
            {
                if (feature is DecalRendererFeature && feature.isActive)
                    return true;
            }
        }

        return false;
    }

    // 투영 대상 설정 및 오브젝트 풀 초기화
    private bool Prepare()
    {
        uint mask = receiverRenderingLayer;

        if (mask == 0 ||
            receiverRoots == null ||
            receiverRoots.Length == 0)
        {
            return false;
        }

        Scene scene = gameObject.scene;

        var receivers = new List<Renderer>();
        bool hasReceiver = false;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (Array.IndexOf(receiverRoots, root.name) < 0)
                continue;

            foreach (Renderer renderer in
                     root.GetComponentsInChildren<Renderer>(true))
            {
                // 일반 네트워크 오브젝트는 투영 대상에서 제외
                // 움직이는 문은 예외적으로 허용
                NetworkObject networkObject =
                    renderer.GetComponentInParent<NetworkObject>(true);

                if (networkObject != null &&
                    renderer.GetComponentInParent<NetworkHingedPortal>(true) == null)
                {
                    continue;
                }

                hasReceiver = true;

                if ((renderer.renderingLayerMask & mask) != 0)
                    continue;

                renderer.renderingLayerMask |= mask;
                receivers.Add(renderer);
            }
        }

        if (!hasReceiver)
            return false;

        _receiverMask = mask;
        _receivers = receivers.ToArray();

        // 프리팹 기반 오브젝트 풀 생성
        _slots = new Slot[Capacity];

        for (int i = 0; i < _slots.Length; i++)
        {
            DecalProjector projector =
                Instantiate(decalPrefab, transform);

            projector.gameObject.SetActive(false);
            projector.renderingLayerMask = mask;

            _slots[i] = new Slot
            {
                Projector = projector
            };
        }

        return true;
    }

    // 활성화된 탄흔 관리
    private void LateUpdate()
    {
        if (_slots == null)
            return;

        float now = Time.time;
        bool anyActive = false;

        foreach (Slot slot in _slots)
        {
            if (!slot.Projector.gameObject.activeSelf)
                continue;

            // 수명 종료 또는 추적 대상 소멸
            if (now >= slot.Expires ||
                (slot.FollowPortal &&
                 (slot.Portal == null ||
                  !slot.Portal.gameObject.activeInHierarchy)))
            {
                slot.Projector.gameObject.SetActive(false);
                slot.Portal = null;
                continue;
            }

            anyActive = true;

            // 움직이는 문 위치 및 회전 추적
            if (slot.FollowPortal)
            {
                slot.Projector.transform.SetPositionAndRotation(
                    slot.Portal.TransformPoint(slot.LocalPosition),
                    slot.Portal.rotation * slot.LocalRotation);
            }

            // 냉각 Material로 한 번만 변경
            if (!slot.IsCooled && now >= slot.CoolAt)
            {
                slot.Projector.material = cooledMaterial;
                slot.IsCooled = true;
            }
        }

        // 활성 탄흔이 없으면 업데이트 중지
        if (!anyActive)
            enabled = false;
    }

    // 변경했던 Rendering Layer 복원
    private void OnDestroy()
    {
        if (_receivers == null)
            return;

        foreach (Renderer receiver in _receivers)
        {
            if (receiver != null)
                receiver.renderingLayerMask &= ~_receiverMask;
        }
    }
}