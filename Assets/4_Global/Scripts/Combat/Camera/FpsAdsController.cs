using System;
using System.Collections.Generic;
using Settings;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>1인칭 정조준(ADS) 입력 전환 방식.</summary>
public enum EAdsInputMode
{
    Toggle,
    Hold
}

/// <summary>로컬 플레이어의 3인칭(TPS) ↔ 1인칭 정조준(FPS ADS) 시점 전환, 각도 동기화, 로컬 몸체 숨김 및 1인칭 반동 배율을 제어한다.</summary>
[DefaultExecutionOrder(-95)]
[DisallowMultipleComponent]
[RequireComponent(typeof(CinemachineCamera))]
public class FpsAdsController : MonoBehaviour
{
    // ***************************************************************
    // Types
    // ***************************************************************

    /// <summary>로컬 몸체 및 1인칭 뷰모델 숨김·그림자 복원용 렌더러 원본 상태 기록.</summary>
    private struct BodyRendererRecord
    {
        public Renderer Renderer;
        public bool OriginalEnabled;
        public ShadowCastingMode OriginalShadowMode;
    }

    // ***************************************************************
    // Constants
    // ***************************************************************

    private const float BodyHideBlendThreshold = 0.35f; // 카메라가 몸체 근처로 진입할 때 숨김을 전환하는 블렌드 임계값
    private const float KickbackEpsilon = 0.00001f; // Z축 후퇴 반동을 0으로 스냅할 임계값 (미터)

    // ***************************************************************
    // Fields
    // ***************************************************************

    /// <summary>일반 3인칭 플레이에 사용하는 시네머신 카메라.</summary>
    [Header("카메라 참조")]
    [SerializeField] private CinemachineCamera tpsCamera;

    /// <summary>1인칭 정조준에 사용하는 전용 시네머신 카메라.</summary>
    [SerializeField] private CinemachineCamera fpsAdsCamera;

    /// <summary>사망 및 관전 상태를 조회하기 위한 씬 데스캠 컨트롤러.</summary>
    [SerializeField] private DeathCamController deathCamController;

    /// <summary>1인칭 정조준 중 숨길 화면 중앙 크로스헤어 오브젝트.</summary>
    [Header("UI 참조")]
    [SerializeField] private GameObject crosshairObject;

    /// <summary>1인칭 정조준 중 <see cref="crosshairObject"/>를 숨길지 여부.</summary>
    [SerializeField] private bool hideCrosshairInAds = true;

    /// <summary>스코프 정조준 시 표시할 전체 화면 스코프 오버레이 루트 오브젝트.</summary>
    [SerializeField] private GameObject scopeOverlayObject;

    /// <summary>무기별 스코프 레티클 스프라이트를 교체 적용할 메인 스코프 이미지.</summary>
    [SerializeField] private Image scopeOverlayImage;

    /// <summary>1인칭 블렌드 중 스코프 오버레이와 손 숨김을 활성화할 블렌드 임계값 (0.5~1).</summary>
    [Range(0.5f, 1f)]
    [SerializeField] private float scopeOverlayBlendThreshold = 0.9f;

    /// <summary>마우스 우클릭 1인칭 정조준 전환 방식 (토글 또는 홀드).</summary>
    [Header("전환 및 시야각 설정")]
    [SerializeField] private EAdsInputMode inputMode = EAdsInputMode.Toggle;

    /// <summary>1인칭 정조준 기본 수직 시야각 (도 단위).</summary>
    [Range(10f, 90f)]
    [SerializeField] private float adsFov = 32f;

    /// <summary>1인칭 정조준 시 근거리 총기 클리핑을 방지하는 카메라 Near Clip Plane (미터).</summary>
    [Range(0.005f, 0.1f)]
    [SerializeField] private float adsNearClipPlane = 0.01f;

    /// <summary>일반 1인칭(FPS) 기본 수직 시야각 (도 단위).</summary>
    [Header("일반 1인칭 (FPS) 설정")]
    [Range(40f, 110f)]
    [SerializeField] private float fpsFov = 65f;

    /// <summary>1인칭 눈 앵커에 더할 로컬 위치 오프셋 (수평 시점 기준, 미터).</summary>
    [SerializeField] private Vector3 fpsEyeLocalOffset = new Vector3(0f, 0.04f, 0.02f);

    /// <summary>일반 1인칭(FPS)에서 총기 <c>AdsCameraAnchor</c>를 카메라 기준으로 배치할 위치 오프셋 (미터).</summary>
    [SerializeField] private Vector3 fpsWeaponLocalOffset = new Vector3(0.09f, -0.075f, 0.12f);

    /// <summary>일반 1인칭(FPS)에서 총기 <c>AdsCameraAnchor</c>에 적용할 추가 로컬 회전 오일러 각도 (도 단위).</summary>
    [SerializeField] private Vector3 fpsWeaponLocalRotation = new Vector3(1.5f, -3.5f, 0f);

    /// <summary>일반 1인칭(FPS)에서 <c>AdsCameraAnchor</c>가 없는 무기(근접·투척·맨손)의 손 피벗 카메라 기준 위치 오프셋 (미터).</summary>
    [SerializeField] private Vector3 fpsUnarmedHandsLocalOffset = new Vector3(0f, -0.14f, 0.06f);

    /// <summary>일반 1인칭(FPS)에서 <c>AdsCameraAnchor</c>가 없는 무기(근접·투척·맨손)의 손 피벗 추가 로컬 회전 오일러 각도 (도 단위).</summary>
    [SerializeField] private Vector3 fpsUnarmedHandsLocalRotation = Vector3.zero;

    /// <summary>일반 1인칭(FPS)과 1인칭 정조준(ADS) 사이의 전환 보간 속도.</summary>
    [Min(1f)]
    [SerializeField] private float fpsToAdsBlendSpeed = 14f;

    /// <summary>일반 1인칭(FPS) 비정조준 발사 시 회전 반동 배율.</summary>
    [Range(0f, 1.5f)]
    [SerializeField] private float fpsHipfireRecoilMultiplier = 1f;

    /// <summary>일반 1인칭(FPS) 비정조준 발사 시 미세 펄스 셰이크 배율.</summary>
    [Range(0f, 1.5f)]
    [SerializeField] private float fpsHipfireShakeMultiplier = 1f;

    /// <summary>비활성 대기 상태에서 <see cref="fpsAdsCamera"/>에 적용할 우선순위.</summary>
    [Header("카메라 우선순위")]
    [SerializeField] private int inactiveAdsPriority = 0;

    /// <summary>1인칭 정조준 활성화 상태에서 <see cref="fpsAdsCamera"/>에 적용할 우선순위.</summary>
    [SerializeField] private int activeAdsPriority = 5;

    /// <summary>1인칭 정조준 시 3인칭 회전 반동에 곱하는 배율.</summary>
    [Header("1인칭 반동 배율")]
    [Range(0f, 1f)]
    [SerializeField] private float adsRecoilMultiplier = 0.3f;

    /// <summary>1인칭 정조준 시 3인칭 미세 펄스 셰이크에 곱하는 배율.</summary>
    [Range(0f, 1f)]
    [SerializeField] private float adsShakeMultiplier = 0.3f;

    /// <summary>1인칭 정조준 발사 시 총기가 카메라 뒤쪽(-Z)으로 밀리는 기본 거리 (미터).</summary>
    [Header("1인칭 총기 Z축 반동")]
    [Min(0f)]
    [SerializeField] private float adsWeaponKickZ = 0.018f;

    /// <summary>연사 시 누적 가능한 총기 Z축 최대 후퇴 거리 (미터).</summary>
    [Min(0f)]
    [SerializeField] private float adsWeaponMaxKickZ = 0.04f;

    /// <summary>총기 Z축 반동이 목표 후퇴 거리로 튕기는 반응 속도.</summary>
    [Min(0.01f)]
    [SerializeField] private float adsWeaponKickSnappiness = 35f;

    /// <summary>총기 Z축 반동이 원래 조준 위치로 복귀하는 속도.</summary>
    [Min(0.01f)]
    [SerializeField] private float adsWeaponKickReturnSpeed = 14f;

    /// <summary><see cref="tpsCamera"/>의 3인칭 공전 추적 컴포넌트.</summary>
    private CinemachineOrbitalFollow _tpsOrbitalFollow;

    /// <summary><see cref="tpsCamera"/>의 마우스 시점 입력 컨트롤러.</summary>
    private CinemachineInputAxisController _tpsInputAxisController;

    /// <summary><see cref="tpsCamera"/>의 반동/셰이크 확장 컴포넌트.</summary>
    private CinemachineWeaponFeedback _tpsWeaponFeedback;

    /// <summary><see cref="fpsAdsCamera"/>의 1인칭 팬/틸트 회전 컴포넌트.</summary>
    private CinemachinePanTilt _fpsPanTilt;

    /// <summary><see cref="fpsAdsCamera"/>의 마우스 시점 입력 컨트롤러.</summary>
    private CinemachineInputAxisController _fpsInputAxisController;

    /// <summary><see cref="fpsAdsCamera"/>의 반동/셰이크 확장 컴포넌트.</summary>
    private CinemachineWeaponFeedback _fpsWeaponFeedback;

    /// <summary>1인칭 카메라가 위치 추적으로 사용하는 로컬 전용 눈 높이 앵커.</summary>
    private Transform _fpsEyeAnchor;

    /// <summary>현재 바인딩된 로컬 소유자 플레이어 컨트롤러.</summary>
    private PlayerController _localPlayer;

    /// <summary>현재 바인딩된 로컬 소유자 플레이어 애니메이터.</summary>
    private PlayerAnim _localPlayerAnim;

    /// <summary>로컬 1인칭 숨김 대상으로 수집된 몸체 렌더러 목록.</summary>
    private readonly List<BodyRendererRecord> _bodyRenderers = new(4);

    /// <summary>1인칭 정조준 중 함께 숨겨진 등뒤 부착물(연료통 등) 렌더러 목록.</summary>
    private readonly List<BodyRendererRecord> _backAttachmentRenderers = new(4);

    /// <summary>스코프 정조준 중 숨겨진 1인칭 손·무기 렌더러 목록.</summary>
    private readonly List<BodyRendererRecord> _handsRenderers = new(16);

    /// <summary>1인칭 정조준 중 자체 그림자 투사를 꺼둔 손·무기 렌더러 목록.</summary>
    private readonly List<BodyRendererRecord> _viewmodelShadowRenderers = new(16);

    /// <summary><see cref="_fpsInputAxisController"/>의 원본 축별 감도 배열.</summary>
    private float[] _baseFpsAxisGains;

    /// <summary><see cref="_tpsInputAxisController"/>의 원본 축별 감도 배열.</summary>
    private float[] _baseTpsAxisGains;

    /// <summary><see cref="_tpsInputAxisController"/> 각 축이 줌이 아닌 시점 회전 축인지 여부.</summary>
    private bool[] _tpsAxisIsLook;

    /// <summary>현재 1인칭 정조준에 적용 중인 무기 스코프 감도 배율.</summary>
    private float _currentScopeSensitivityScale = 1f;

    /// <summary><see cref="scopeOverlayImage"/>의 기본 스코프 레티클 스프라이트.</summary>
    private Sprite _defaultScopeSprite;

    /// <summary>현재 일반 1인칭(FPS) 시점 모드가 활성화되어 있는지 여부.</summary>
    private bool _isFpsView;

    /// <summary>현재 1인칭 정조준 모드가 활성화되어 있는지 여부.</summary>
    private bool _isAdsActive;

    /// <summary>일반 1인칭(0)과 1인칭 정조준(1) 사이의 현재 전환 가중치.</summary>
    private float _adsBlend;

    /// <summary>현재 마우스 시점 회전 입력이 허용되어 있는지 여부.</summary>
    private bool _isCameraInputAllowed = true;

    /// <summary>로컬 몸체 렌더러가 현재 비활성화되어 숨겨져 있는지 여부.</summary>
    private bool _isBodyHidden;

    /// <summary>스코프 정조준 중 손·무기 렌더러가 숨겨져 있는지 여부.</summary>
    private bool _isHandsHidden;

    /// <summary>1인칭 정조준 중 손·무기 자체 그림자 투사가 꺼져 있는지 여부.</summary>
    private bool _isViewmodelShadowsSuppressed;

    /// <summary>현재 스코프 UI 오버레이가 표시 중인지 여부.</summary>
    private bool _isScopeOverlayActive;

    /// <summary>3인칭 <see cref="CinemachineRotationComposer"/> 화면 오프셋으로 인한 실제 피치와 오빗 수직 축의 차이 (도 단위).</summary>
    private float _tpsComposerPitchDelta;

    /// <summary><see cref="_tpsComposerPitchDelta"/>가 측정되었는지 여부.</summary>
    private bool _hasTpsComposerPitchDelta;

    /// <summary>1인칭 총기 Z축 후퇴 반동의 목표 거리 (미터).</summary>
    private float _targetWeaponKickZ;

    /// <summary>현재 프레임에 적용 중인 1인칭 총기 Z축 후퇴 반동 거리 (미터).</summary>
    private float _currentWeaponKickZ;

    /// <summary>재장전·드로우 중 기준 자세 유지에 사용하는 캐시된 <c>AdsCameraAnchor</c> 트랜스폼.</summary>
    private Transform _cachedAnchorTransform;

    /// <summary>캐시된 <c>AdsCameraAnchor</c>의 <c>AimPivot</c> 로컬 위치.</summary>
    private Vector3 _cachedAnchorLocalPosInPivot;

    /// <summary>캐시된 <c>AdsCameraAnchor</c>의 <c>AimPivot</c> 로컬 회전.</summary>
    private Quaternion _cachedAnchorLocalRotInPivot = Quaternion.identity;

    // ***************************************************************
    // Properties
    // ***************************************************************

    /// <summary>현재 설정된 1인칭 정조준 입력 전환 방식.</summary>
    public EAdsInputMode InputMode => inputMode;

    /// <summary>일반 1인칭(FPS) 시점 모드가 활성화되어 있는지 여부.</summary>
    public bool IsFpsView => _isFpsView;

    /// <summary>1인칭 정조준 모드가 활성화되어 있는지 여부.</summary>
    public bool IsAdsActive => _isAdsActive;

    /// <summary>일반 1인칭(FPS) 또는 1인칭 정조준(ADS) 시점이 활성화되어 있는지 여부.</summary>
    public bool IsFirstPersonActive => _isFpsView || _isAdsActive;

    /// <summary>스코프 UI 오버레이가 현재 활성화되어 있는지 여부.</summary>
    public bool IsScopeOverlayActive => _isScopeOverlayActive;

    /// <summary>1인칭 카메라 눈 앵커의 현재 월드 좌표.</summary>
    public Vector3 FpsEyePosition => _fpsEyeAnchor != null
        ? _fpsEyeAnchor.position
        : (_localPlayer != null ? _localPlayer.GetCameraTargetPosition() : transform.position);

    /// <summary>일반 3인칭 플레이용 <see cref="CinemachineCamera"/> 참조.</summary>
    public CinemachineCamera TpsCamera => tpsCamera;

    /// <summary>1인칭 정조준 전용 <see cref="CinemachineCamera"/> 참조.</summary>
    public CinemachineCamera FpsAdsCamera => fpsAdsCamera;

    /// <summary>1인칭 카메라의 현재 수평 시점 각도 (도 단위).</summary>
    public float CurrentAimYaw => _fpsPanTilt != null
        ? _fpsPanTilt.PanAxis.Value
        : (Camera.main != null ? Camera.main.transform.eulerAngles.y : 0f);

    /// <summary>1인칭 카메라의 현재 수직 조준 피치 각도 (도 단위).</summary>
    public float CurrentAimPitch => _fpsPanTilt != null ? _fpsPanTilt.TiltAxis.Value : 0f;

    // ***************************************************************
    // MonoBehaviour
    // ***************************************************************

    private void Awake()
    {
        if (fpsAdsCamera == null)
        {
            fpsAdsCamera = GetComponent<CinemachineCamera>();
        }

        if (deathCamController == null)
        {
            deathCamController = FindAnyObjectByType<DeathCamController>(FindObjectsInactive.Include);
        }

        if (fpsAdsCamera != null)
        {
            _fpsPanTilt = fpsAdsCamera.GetComponent<CinemachinePanTilt>();
            _fpsInputAxisController = fpsAdsCamera.GetComponent<CinemachineInputAxisController>();
            _fpsWeaponFeedback = fpsAdsCamera.GetComponent<CinemachineWeaponFeedback>();
            if (_fpsWeaponFeedback == null)
            {
                _fpsWeaponFeedback = fpsAdsCamera.gameObject.AddComponent<CinemachineWeaponFeedback>();
            }

            fpsAdsCamera.Priority = new PrioritySettings
            {
                Enabled = true,
                Value = inactiveAdsPriority
            };
        }

        if (_fpsInputAxisController != null)
        {
            var controllers = _fpsInputAxisController.Controllers;
            _baseFpsAxisGains = new float[controllers.Count];
            for (int i = 0; i < controllers.Count; i++)
            {
                _baseFpsAxisGains[i] = controllers[i].Input.Gain;
            }
            _fpsInputAxisController.enabled = false;
        }

        if (scopeOverlayImage != null)
        {
            _defaultScopeSprite = scopeOverlayImage.sprite;
        }
        SetScopeOverlayVisible(false);

        if (tpsCamera != null)
        {
            BindTpsCamera(tpsCamera);
        }

        _fpsEyeAnchor = new GameObject("FpsAdsEyeAnchor").transform;
    }

    private void OnEnable()
    {
        CinemachineCore.CameraUpdatedEvent.AddListener(HandleCameraUpdated);
        GameSettings.MouseSensitivityChanged += HandleMouseSensitivityChanged;
        ApplyTpsSensitivityMultiplier(GameSettings.MouseSensitivityMultiplier);
        ApplyFpsSensitivityMultiplier(_currentScopeSensitivityScale);
    }

    private void OnDisable()
    {
        CinemachineCore.CameraUpdatedEvent.RemoveListener(HandleCameraUpdated);
        GameSettings.MouseSensitivityChanged -= HandleMouseSensitivityChanged;
        _targetWeaponKickZ = 0f;
        _currentWeaponKickZ = 0f;
        RestoreAxisGains();
        SetScopeOverlayVisible(false);
        SetViewmodelShadowsSuppressed(false);
        SetHandsHidden(false);
        SetBodyHidden(false);
    }

    private void LateUpdate()
    {
        if (_localPlayer == null || _fpsEyeAnchor == null) return;

        Vector3 eyePos = _localPlayer.GetCameraTargetPosition();
        if (IsFirstPersonActive && fpsEyeLocalOffset.sqrMagnitude > 0.000001f)
        {
            Quaternion yawRot = Quaternion.Euler(0f, CurrentAimYaw, 0f);
            eyePos += yawRot * fpsEyeLocalOffset;
        }
        _fpsEyeAnchor.SetPositionAndRotation(eyePos, Quaternion.identity);

        float dt = Time.deltaTime;
        if (dt > 0f)
        {
            if (_isFpsView)
            {
                float targetBlend = _isAdsActive ? 1f : 0f;
                float blendLerp = 1f - Mathf.Exp(-fpsToAdsBlendSpeed * dt);
                _adsBlend = Mathf.Lerp(_adsBlend, targetBlend, blendLerp);
                if (Mathf.Abs(_adsBlend - targetBlend) < 0.001f)
                {
                    _adsBlend = targetBlend;
                }
            }

            if (_targetWeaponKickZ > 0f)
            {
                float returnLerp = 1f - Mathf.Exp(-adsWeaponKickReturnSpeed * dt);
                _targetWeaponKickZ = Mathf.Lerp(_targetWeaponKickZ, 0f, returnLerp);
                if (_targetWeaponKickZ < KickbackEpsilon)
                {
                    _targetWeaponKickZ = 0f;
                }
            }

            if (_currentWeaponKickZ > 0f || _targetWeaponKickZ > 0f)
            {
                float snapLerp = 1f - Mathf.Exp(-adsWeaponKickSnappiness * dt);
                _currentWeaponKickZ = Mathf.Lerp(_currentWeaponKickZ, _targetWeaponKickZ, snapLerp);
                if (_targetWeaponKickZ <= 0f && _currentWeaponKickZ < KickbackEpsilon)
                {
                    _currentWeaponKickZ = 0f;
                }
            }
        }

        if (IsFirstPersonActive && fpsAdsCamera != null)
        {
            WeaponDataSO weaponData = _localPlayer.CurrentEquippedWeaponData;
            float targetAdsFov = weaponData != null && weaponData.AdsFovOverride > 0f
                ? weaponData.AdsFovOverride
                : adsFov;
            float targetFov = _isFpsView
                ? Mathf.Lerp(fpsFov, targetAdsFov, _adsBlend)
                : targetAdsFov;
            LensSettings lens = fpsAdsCamera.Lens;
            if (!Mathf.Approximately(lens.FieldOfView, targetFov)
                || !Mathf.Approximately(lens.NearClipPlane, adsNearClipPlane))
            {
                lens.FieldOfView = targetFov;
                lens.NearClipPlane = adsNearClipPlane;
                fpsAdsCamera.Lens = lens;
            }
        }
    }

    private void OnDestroy()
    {
        CinemachineCore.CameraUpdatedEvent.RemoveListener(HandleCameraUpdated);
        GameSettings.MouseSensitivityChanged -= HandleMouseSensitivityChanged;
        RestoreAxisGains();
        SetScopeOverlayVisible(false);
        SetViewmodelShadowsSuppressed(false);
        SetHandsHidden(false);
        SetBodyHidden(false);
        _bodyRenderers.Clear();
        _handsRenderers.Clear();
        _viewmodelShadowRenderers.Clear();

        if (_fpsEyeAnchor != null)
        {
            Destroy(_fpsEyeAnchor.gameObject);
            _fpsEyeAnchor = null;
        }
    }

    // ***************************************************************
    // Public Control API
    // ***************************************************************

    /// <summary>3인칭 기본 카메라 참조와 하위 시네머신 컴포넌트를 연결한다.</summary>
    public void BindTpsCamera(CinemachineCamera cam)
    {
        if (cam == null || cam == fpsAdsCamera) return;

        CinemachineInputAxisController nextAxis = cam.GetComponent<CinemachineInputAxisController>();
        bool isNewAxis = nextAxis != _tpsInputAxisController;

        if (isNewAxis && _tpsInputAxisController != null && _baseTpsAxisGains != null)
        {
            ApplyTpsSensitivityMultiplier(1f);
        }

        tpsCamera = cam;
        _tpsOrbitalFollow = tpsCamera.GetComponent<CinemachineOrbitalFollow>();
        _tpsInputAxisController = nextAxis;
        _tpsWeaponFeedback = tpsCamera.GetComponent<CinemachineWeaponFeedback>();

        if (isNewAxis && _tpsInputAxisController != null)
        {
            var controllers = _tpsInputAxisController.Controllers;
            _baseTpsAxisGains = new float[controllers.Count];
            _tpsAxisIsLook = new bool[controllers.Count];
            for (int i = 0; i < controllers.Count; i++)
            {
                _baseTpsAxisGains[i] = controllers[i].Input.Gain;
                string axisName = controllers[i].Name ?? string.Empty;
                _tpsAxisIsLook[i] = axisName.IndexOf("Scale", StringComparison.OrdinalIgnoreCase) < 0;
            }
        }

        ApplyTpsSensitivityMultiplier(GameSettings.MouseSensitivityMultiplier);
    }

    /// <summary>로컬 소유자 플레이어와 몸체 숨김 대상 렌더러를 바인딩한다.</summary>
    public void BindLocalPlayer(PlayerController localPlayer, CinemachineCamera activeTpsCamera)
    {
        SetViewmodelShadowsSuppressed(false);
        SetHandsHidden(false);
        SetBodyHidden(false);
        _bodyRenderers.Clear();

        _localPlayer = localPlayer;
        _localPlayerAnim = localPlayer != null ? localPlayer.GetComponent<PlayerAnim>() : null;
        _cachedAnchorTransform = null;

        if (activeTpsCamera != null)
        {
            BindTpsCamera(activeTpsCamera);
        }

        if (_localPlayer != null && _localPlayer.VisualRoot != null)
        {
            Transform handsRoot = _localPlayerAnim != null && _localPlayerAnim.HandScript != null
                ? _localPlayerAnim.HandScript.transform
                : null;

            Renderer[] renderers = _localPlayer.VisualRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                if (handsRoot != null && (r.transform == handsRoot || r.transform.IsChildOf(handsRoot))) continue;

                _bodyRenderers.Add(new BodyRendererRecord
                {
                    Renderer = r,
                    OriginalEnabled = r.enabled,
                    OriginalShadowMode = r.shadowCastingMode
                });
            }
        }

        ForceExitAds();
    }

    /// <summary>로컬 소유자 플레이어 바인딩을 해제하고 카메라 및 가시성을 원복한다.</summary>
    public void UnbindLocalPlayer(PlayerController localPlayer)
    {
        if (localPlayer != null && _localPlayer != localPlayer) return;

        ForceExitAds();
        _localPlayer = null;
        _localPlayerAnim = null;
        _cachedAnchorTransform = null;
        _bodyRenderers.Clear();
    }

    /// <summary>일반 3인칭(TPS)과 일반 1인칭(FPS) 기본 시점을 전환한다. 정조준(ADS) 중에는 무시한다.</summary>
    public void ToggleFpsView()
    {
        if (_isAdsActive || _localPlayer == null || fpsAdsCamera == null) return;
        if (deathCamController != null && deathCamController.IsDeathCamActive) return;

        if (_isFpsView)
        {
            _isFpsView = false;
            _adsBlend = 0f;
            DeactivateFirstPersonCamera();
            return;
        }

        _isFpsView = true;
        _adsBlend = 0f;
        ActivateFirstPersonCamera(fpsFov, 1f);
    }

    /// <summary>현재 활성화된 카메라(TPS 또는 1인칭)의 마우스 시점 회전 입력을 켜거나 끈다.</summary>
    public void SetCameraInputEnabled(bool enabled)
    {
        _isCameraInputAllowed = enabled;
        bool isDeathCamActive = deathCamController != null && deathCamController.IsDeathCamActive;
        bool allowLook = enabled && !isDeathCamActive;

        if (_fpsInputAxisController != null)
        {
            _fpsInputAxisController.enabled = allowLook && IsFirstPersonActive;
        }

        if (_tpsInputAxisController != null)
        {
            _tpsInputAxisController.enabled = allowLook && !IsFirstPersonActive;
        }
    }

    /// <summary>일반 1인칭(FPS)에서 <paramref name="weaponData"/>에 적용되는 전방(+Z) 오프셋 거리를 반환한다.</summary>
    public float GetCurrentWeaponForwardOffset(WeaponDataSO weaponData)
    {
        float adjustmentZ = weaponData != null ? weaponData.FpsWeaponOffsetAdjustment.z : 0f;
        return fpsWeaponLocalOffset.z + adjustmentZ;
    }

    /// <summary>현재 시점 각도를 유지한 채 1인칭 정조준(ADS) 모드로 진입한다.</summary>
    public void EnterAds(WeaponDataSO weaponData)
    {
        if (_isAdsActive || _localPlayer == null || fpsAdsCamera == null) return;
        if (deathCamController != null && deathCamController.IsDeathCamActive) return;

        float targetAdsFov = weaponData != null && weaponData.AdsFovOverride > 0f
            ? weaponData.AdsFovOverride
            : adsFov;
        float sensitivityScale = weaponData != null && weaponData.UsesScopeOverlay
            ? weaponData.ScopeSensitivityMultiplier
            : 1f;

        if (_isFpsView)
        {
            _fpsWeaponFeedback?.ResetFeedback(includeExplosionShake: false);
            _targetWeaponKickZ = 0f;
            _currentWeaponKickZ = 0f;
            ApplyFpsSensitivityMultiplier(sensitivityScale);
        }
        else
        {
            _adsBlend = 1f;
            ActivateFirstPersonCamera(targetAdsFov, sensitivityScale);
        }

        if (scopeOverlayImage != null && weaponData != null && weaponData.UsesScopeOverlay)
        {
            scopeOverlayImage.sprite = weaponData.ScopeOverlaySprite != null
                ? weaponData.ScopeOverlaySprite
                : _defaultScopeSprite;
        }

        if (hideCrosshairInAds && crosshairObject != null)
        {
            crosshairObject.SetActive(false);
        }

        _isAdsActive = true;
    }

    /// <summary>1인칭 정조준을 종료하고 원래 기본 시점(FPS 또는 TPS)으로 복귀한다.</summary>
    public void ExitAds()
    {
        if (!_isAdsActive) return;

        _fpsWeaponFeedback?.ResetFeedback(includeExplosionShake: false);
        _targetWeaponKickZ = 0f;
        _currentWeaponKickZ = 0f;
        _isAdsActive = false;

        SetScopeOverlayVisible(false);
        SetHandsHidden(false);
        ApplyFpsSensitivityMultiplier(1f);

        bool isDeathCamActive = deathCamController != null && deathCamController.IsDeathCamActive;
        if (!isDeathCamActive && hideCrosshairInAds && crosshairObject != null)
        {
            crosshairObject.SetActive(true);
        }

        if (_isFpsView)
        {
            if (_fpsInputAxisController != null)
            {
                _fpsInputAxisController.enabled = _isCameraInputAllowed && !isDeathCamActive;
            }
            return;
        }

        DeactivateFirstPersonCamera();
    }

    /// <summary>사망·리스폰·매치 종료 시 1인칭(FPS 및 ADS) 상태와 로컬 몸체 가시성을 즉시 원복한다.</summary>
    public void ForceExitAds()
    {
        bool wasFirstPerson = IsFirstPersonActive;
        _isAdsActive = false;
        _isFpsView = false;
        _adsBlend = 0f;

        if (wasFirstPerson)
        {
            DeactivateFirstPersonCamera();
        }
        else
        {
            _fpsWeaponFeedback?.ResetFeedback();

            if (_fpsInputAxisController != null)
            {
                _fpsInputAxisController.enabled = false;
            }

            if (fpsAdsCamera != null)
            {
                fpsAdsCamera.Priority = new PrioritySettings
                {
                    Enabled = true,
                    Value = inactiveAdsPriority
                };
            }
        }

        _targetWeaponKickZ = 0f;
        _currentWeaponKickZ = 0f;
        ApplyFpsSensitivityMultiplier(1f);
        SetScopeOverlayVisible(false);
        SetViewmodelShadowsSuppressed(false);
        SetHandsHidden(false);
        SetBodyHidden(false);

        bool isDeathCamActive = deathCamController != null && deathCamController.IsDeathCamActive;
        if (!isDeathCamActive && hideCrosshairInAds && crosshairObject != null)
        {
            crosshairObject.SetActive(true);
        }
    }

    /// <summary>현재 1인칭 모드(FPS 또는 ADS) 배율을 적용해 <paramref name="weaponData"/> 발사 반동, 미세 펄스 셰이크 및 총기 Z축 후퇴 반동을 실행한다.</summary>
    public void ApplyWeaponFeedback(WeaponDataSO weaponData)
    {
        if (!IsFirstPersonActive || weaponData == null) return;

        float recoilMult = _isAdsActive ? adsRecoilMultiplier : fpsHipfireRecoilMultiplier;
        float shakeMult = _isAdsActive ? adsShakeMultiplier : fpsHipfireShakeMultiplier;
        _fpsWeaponFeedback?.ApplyWeaponFeedback(weaponData, recoilMult, shakeMult);

        float kickAmount = weaponData.AdsKickbackZOverride > 0f
            ? weaponData.AdsKickbackZOverride
            : adsWeaponKickZ;
        if (kickAmount > 0f && adsWeaponMaxKickZ > 0f)
        {
            _targetWeaponKickZ = Mathf.Min(_targetWeaponKickZ + kickAmount, adsWeaponMaxKickZ);
        }
    }

    /// <summary>1인칭 정조준 카메라에 총기 반동과 독립적으로 합산되는 폭발 진동을 적용한다.</summary>
    public void ApplyExplosionShake(float intensity, float duration)
    {
        _fpsWeaponFeedback?.ApplyExplosionShake(intensity, duration);
    }

    // ***************************************************************
    // Event Handlers
    // ***************************************************************

    /// <summary><see cref="CinemachineBrain"/> 갱신 직후 로컬 몸체 가시성과 총기 조준기 정중앙 정렬을 반영한다.</summary>
    private void HandleCameraUpdated(CinemachineBrain brain)
    {
        if (_localPlayer == null || !_localPlayer.IsOwner || fpsAdsCamera == null) return;

        if (_localPlayer.IsDead || (deathCamController != null && deathCamController.IsDeathCamActive))
        {
            SetScopeOverlayVisible(false);
            SetViewmodelShadowsSuppressed(false);
            SetHandsHidden(false);
            SetBodyHidden(false);
            return;
        }

        bool isBlendingToFps = brain != null && brain.IsBlending && brain.ActiveBlend != null
            && brain.ActiveBlend.CamB == (ICinemachineCamera)fpsAdsCamera;
        bool isBlendingFromFps = brain != null && brain.IsBlending && brain.ActiveBlend != null
            && brain.ActiveBlend.CamA == (ICinemachineCamera)fpsAdsCamera;

        WeaponDataSO weaponData = _localPlayer.CurrentEquippedWeaponData;
        bool shouldHideBody;
        bool shouldShowScope = false;
        float alignWeight;

        if (IsFirstPersonActive)
        {
            float blendWeight = isBlendingToFps ? brain.ActiveBlend.BlendWeight : 1f;
            float effectiveAdsWeight = _isFpsView ? (_adsBlend * blendWeight) : (_isAdsActive ? blendWeight : 0f);
            shouldHideBody = blendWeight >= BodyHideBlendThreshold;
            shouldShowScope = _isAdsActive && weaponData != null && weaponData.UsesScopeOverlay && effectiveAdsWeight >= scopeOverlayBlendThreshold;
            alignWeight = Mathf.SmoothStep(0f, 1f, blendWeight);
        }
        else if (isBlendingFromFps)
        {
            float blendWeight = brain.ActiveBlend.BlendWeight;
            shouldHideBody = blendWeight < BodyHideBlendThreshold;
            alignWeight = Mathf.SmoothStep(0f, 1f, 1f - blendWeight);
        }
        else
        {
            shouldHideBody = false;
            alignWeight = 0f;
        }

        SetBodyHidden(shouldHideBody);
        SetViewmodelShadowsSuppressed(shouldHideBody);
        SetHandsHidden(shouldShowScope);
        SetScopeOverlayVisible(shouldShowScope);

        if (alignWeight <= 0.0001f || _localPlayer.IsRagdollIdle) return;

        Transform aimPivot = _localPlayer.AimPitchTarget;
        if (aimPivot == null) return;

        Quaternion camRot = fpsAdsCamera.State.GetFinalOrientation();
        Vector3 camPos = fpsAdsCamera.State.GetFinalPosition();
        float wallTuckAngle = _localPlayer.CurrentWallTuckAngle * (1f - _adsBlend);
        Quaternion wallTuckRot = wallTuckAngle > 0.001f
            ? Quaternion.Euler(-wallTuckAngle, 0f, 0f)
            : Quaternion.identity;

        Vector3 originalPivotPos = aimPivot.position;
        Quaternion originalPivotRot = aimPivot.rotation;
        Vector3 alignedPivotPos;
        Quaternion alignedPivotRot;

        Transform adsAnchor = _localPlayerAnim != null ? _localPlayerAnim.CurrentAdsCameraAnchor : null;
        bool isPlayingHandAction = !_isAdsActive
            && _localPlayerAnim != null
            && (_localPlayerAnim.IsReloadAnimationActive
                || _localPlayerAnim.IsDrawAnimationActive
                || _localPlayerAnim.IsSwappingWeapon);

        if (adsAnchor != null)
        {
            Vector3 adsLocalOffset = weaponData != null ? weaponData.AdsAnchorLocalOffset : Vector3.zero;
            Vector3 adsLocalRotOffset = weaponData != null ? weaponData.AdsAnchorLocalRotationOffset : Vector3.zero;
            Vector3 hipfireCamOffset = fpsWeaponLocalOffset
                + (weaponData != null ? weaponData.FpsWeaponOffsetAdjustment : Vector3.zero);
            Vector3 hipfireCamRot = fpsWeaponLocalRotation
                + (weaponData != null ? weaponData.FpsWeaponRotationAdjustment : Vector3.zero);

            Vector3 desiredAnchorCamPos = Vector3.Lerp(hipfireCamOffset, Vector3.zero, _adsBlend);
            Quaternion desiredAnchorCamRot = Quaternion.Slerp(Quaternion.Euler(hipfireCamRot), Quaternion.identity, _adsBlend);

            Vector3 targetAnchorWorldPos = camPos + camRot * desiredAnchorCamPos;
            Quaternion targetAnchorWorldRot = camRot * desiredAnchorCamRot * wallTuckRot;
            Vector3 pullbackOffset = _currentWeaponKickZ > 0f
                ? (camRot * Vector3.forward) * (_currentWeaponKickZ * alignWeight)
                : Vector3.zero;

            if (isPlayingHandAction)
            {
                if (_cachedAnchorTransform == adsAnchor)
                {
                    alignedPivotRot = targetAnchorWorldRot * Quaternion.Inverse(_cachedAnchorLocalRotInPivot);
                    Vector3 rotatedLocalAnchor = alignedPivotRot * Vector3.Scale(_cachedAnchorLocalPosInPivot, aimPivot.lossyScale);
                    alignedPivotPos = targetAnchorWorldPos - rotatedLocalAnchor - pullbackOffset;
                }
                else
                {
                    alignedPivotPos = camPos + camRot * fpsUnarmedHandsLocalOffset - pullbackOffset;
                    alignedPivotRot = camRot * Quaternion.Euler(fpsUnarmedHandsLocalRotation) * wallTuckRot;
                }
            }
            else
            {
                Vector3 anchorWorldPos = adsAnchor.TransformPoint(adsLocalOffset);
                Quaternion anchorWorldRot = adsAnchor.rotation * Quaternion.Euler(adsLocalRotOffset);

                _cachedAnchorTransform = adsAnchor;
                _cachedAnchorLocalPosInPivot = aimPivot.InverseTransformPoint(anchorWorldPos);
                _cachedAnchorLocalRotInPivot = Quaternion.Inverse(originalPivotRot) * anchorWorldRot;

                Quaternion rotDelta = targetAnchorWorldRot * Quaternion.Inverse(anchorWorldRot);
                alignedPivotRot = rotDelta * originalPivotRot;
                Vector3 rotatedAnchorOffset = rotDelta * (anchorWorldPos - originalPivotPos);
                alignedPivotPos = targetAnchorWorldPos - rotatedAnchorOffset - pullbackOffset;
            }
        }
        else
        {
            _cachedAnchorTransform = null;
            alignedPivotPos = camPos + camRot * fpsUnarmedHandsLocalOffset;
            alignedPivotRot = camRot * Quaternion.Euler(fpsUnarmedHandsLocalRotation) * wallTuckRot;
        }

        if (alignWeight >= 0.999f)
        {
            aimPivot.SetPositionAndRotation(alignedPivotPos, alignedPivotRot);
        }
        else
        {
            aimPivot.SetPositionAndRotation(
                Vector3.Lerp(originalPivotPos, alignedPivotPos, alignWeight),
                Quaternion.Slerp(originalPivotRot, alignedPivotRot, alignWeight));
        }
    }

    // ***************************************************************
    // Helpers
    // ***************************************************************

    /// <summary>현재 3인칭 시점 각도를 1인칭 카메라에 동기화하고 1인칭 카메라 우선순위와 입력을 활성화한다.</summary>
    private void ActivateFirstPersonCamera(float initialFov, float sensitivityScale)
    {
        if (_tpsWeaponFeedback == null && tpsCamera != null)
        {
            _tpsWeaponFeedback = tpsCamera.GetComponent<CinemachineWeaponFeedback>();
        }
        _tpsWeaponFeedback?.ResetFeedback(includeExplosionShake: false);
        _fpsWeaponFeedback?.ResetFeedback(includeExplosionShake: false);
        _targetWeaponKickZ = 0f;
        _currentWeaponKickZ = 0f;

        Camera mainCamera = Camera.main;
        Vector3 lookForward = mainCamera != null
            ? mainCamera.transform.forward
            : (tpsCamera != null ? tpsCamera.transform.forward : _localPlayer.transform.forward);

        float horizontalMag = new Vector2(lookForward.x, lookForward.z).magnitude;
        float exactYaw = Mathf.DeltaAngle(0f, Mathf.Atan2(lookForward.x, lookForward.z) * Mathf.Rad2Deg);
        float exactPitch = horizontalMag > 0.0001f || Mathf.Abs(lookForward.y) > 0.0001f
            ? -Mathf.Atan2(lookForward.y, horizontalMag) * Mathf.Rad2Deg
            : 0f;

        if (_tpsOrbitalFollow != null)
        {
            CinemachineBrain brain = mainCamera != null ? mainCamera.GetComponent<CinemachineBrain>() : null;
            bool isBlendingFromFps = brain != null && brain.IsBlending && brain.ActiveBlend != null
                && brain.ActiveBlend.CamA == (ICinemachineCamera)fpsAdsCamera;
            if (!isBlendingFromFps || !_hasTpsComposerPitchDelta)
            {
                _tpsComposerPitchDelta = exactPitch - _tpsOrbitalFollow.VerticalAxis.Value;
                _hasTpsComposerPitchDelta = true;
            }
        }

        if (_fpsEyeAnchor != null)
        {
            Vector3 eyePos = _localPlayer.GetCameraTargetPosition();
            if (fpsEyeLocalOffset.sqrMagnitude > 0.000001f)
            {
                eyePos += Quaternion.Euler(0f, exactYaw, 0f) * fpsEyeLocalOffset;
            }
            _fpsEyeAnchor.SetPositionAndRotation(eyePos, Quaternion.identity);
        }

        if (_fpsPanTilt != null)
        {
            _fpsPanTilt.PanAxis.Value = _fpsPanTilt.PanAxis.ClampValue(exactYaw);
            _fpsPanTilt.TiltAxis.Value = _fpsPanTilt.TiltAxis.ClampValue(exactPitch);
        }

        LensSettings lens = fpsAdsCamera.Lens;
        lens.FieldOfView = initialFov;
        lens.NearClipPlane = adsNearClipPlane;
        fpsAdsCamera.Lens = lens;

        fpsAdsCamera.Follow = _fpsEyeAnchor;
        fpsAdsCamera.LookAt = null;
        fpsAdsCamera.Priority = new PrioritySettings
        {
            Enabled = true,
            Value = activeAdsPriority
        };

        if (_tpsInputAxisController != null)
        {
            _tpsInputAxisController.enabled = false;
        }

        if (_fpsInputAxisController != null)
        {
            ApplyFpsSensitivityMultiplier(sensitivityScale);
            _fpsInputAxisController.enabled = _isCameraInputAllowed;
        }
    }

    /// <summary>1인칭 시점 각도를 3인칭 카메라에 동기화하고 1인칭 카메라 우선순위와 입력을 비활성화한다.</summary>
    private void DeactivateFirstPersonCamera()
    {
        _fpsWeaponFeedback?.ResetFeedback(includeExplosionShake: false);
        _targetWeaponKickZ = 0f;
        _currentWeaponKickZ = 0f;

        if (_tpsOrbitalFollow != null)
        {
            float yaw = CurrentAimYaw;
            float pitch = CurrentAimPitch;
            float targetVertical = _hasTpsComposerPitchDelta ? pitch - _tpsComposerPitchDelta : pitch;

            _tpsOrbitalFollow.HorizontalAxis.Value = _tpsOrbitalFollow.HorizontalAxis.ClampValue(yaw);
            _tpsOrbitalFollow.VerticalAxis.Value = _tpsOrbitalFollow.VerticalAxis.ClampValue(targetVertical);
        }

        ApplyFpsSensitivityMultiplier(1f);

        if (_fpsInputAxisController != null)
        {
            _fpsInputAxisController.enabled = false;
        }

        if (fpsAdsCamera != null)
        {
            fpsAdsCamera.Priority = new PrioritySettings
            {
                Enabled = true,
                Value = inactiveAdsPriority
            };
        }

        bool isDeathCamActive = deathCamController != null && deathCamController.IsDeathCamActive;
        if (!isDeathCamActive && _tpsInputAxisController != null)
        {
            _tpsInputAxisController.enabled = _isCameraInputAllowed;
        }
    }

    /// <summary>로컬 소유자 몸체 렌더러를 그림자까지 포함해 숨기거나 원본 활성 상태로 복원한다.</summary>
    private void SetBodyHidden(bool hidden)
    {
        if (_isBodyHidden == hidden) return;
        _isBodyHidden = hidden;

        for (int i = 0; i < _bodyRenderers.Count; i++)
        {
            BodyRendererRecord record = _bodyRenderers[i];
            if (record.Renderer == null) continue;

            record.Renderer.enabled = !hidden && record.OriginalEnabled;
        }

        if (hidden)
        {
            _backAttachmentRenderers.Clear();
            GameObject backAttachment = _localPlayerAnim != null ? _localPlayerAnim.CurrentBackAttachment : null;
            if (backAttachment != null)
            {
                Renderer[] attachRenderers = backAttachment.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < attachRenderers.Length; i++)
                {
                    Renderer r = attachRenderers[i];
                    if (r == null) continue;

                    _backAttachmentRenderers.Add(new BodyRendererRecord
                    {
                        Renderer = r,
                        OriginalEnabled = r.enabled,
                        OriginalShadowMode = r.shadowCastingMode
                    });
                    r.enabled = false;
                }
            }
            return;
        }

        for (int i = 0; i < _backAttachmentRenderers.Count; i++)
        {
            BodyRendererRecord record = _backAttachmentRenderers[i];
            if (record.Renderer == null) continue;

            record.Renderer.enabled = record.OriginalEnabled;
        }
        _backAttachmentRenderers.Clear();
    }

    /// <summary>1인칭 정조준 중 손·장착 무기의 자체 그림자 투사를 끄거나 원본 모드로 복원한다.</summary>
    private void SetViewmodelShadowsSuppressed(bool suppressed)
    {
        if (_isViewmodelShadowsSuppressed == suppressed) return;
        _isViewmodelShadowsSuppressed = suppressed;

        if (suppressed)
        {
            _viewmodelShadowRenderers.Clear();
            Transform handsRoot = _localPlayerAnim != null && _localPlayerAnim.HandScript != null
                ? _localPlayerAnim.HandScript.transform
                : null;
            if (handsRoot == null) return;

            Renderer[] renderers = handsRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;

                _viewmodelShadowRenderers.Add(new BodyRendererRecord
                {
                    Renderer = r,
                    OriginalEnabled = r.enabled,
                    OriginalShadowMode = r.shadowCastingMode
                });
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            return;
        }

        for (int i = 0; i < _viewmodelShadowRenderers.Count; i++)
        {
            BodyRendererRecord record = _viewmodelShadowRenderers[i];
            if (record.Renderer == null) continue;

            record.Renderer.shadowCastingMode = record.OriginalShadowMode;
        }
        _viewmodelShadowRenderers.Clear();
    }

    /// <summary>스코프 정조준 중 1인칭 손·장착 무기 렌더러를 숨기거나 원본 활성 상태로 복원한다.</summary>
    private void SetHandsHidden(bool hidden)
    {
        if (_isHandsHidden == hidden) return;
        _isHandsHidden = hidden;

        if (hidden)
        {
            _handsRenderers.Clear();
            Transform handsRoot = _localPlayerAnim != null && _localPlayerAnim.HandScript != null
                ? _localPlayerAnim.HandScript.transform
                : null;
            if (handsRoot == null) return;

            Renderer[] renderers = handsRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;

                _handsRenderers.Add(new BodyRendererRecord
                {
                    Renderer = r,
                    OriginalEnabled = r.enabled,
                    OriginalShadowMode = r.shadowCastingMode
                });
                r.enabled = false;
            }
            return;
        }

        for (int i = 0; i < _handsRenderers.Count; i++)
        {
            BodyRendererRecord record = _handsRenderers[i];
            if (record.Renderer == null) continue;

            record.Renderer.enabled = record.OriginalEnabled;
        }
        _handsRenderers.Clear();
    }

    /// <summary>스코프 UI 오버레이 루트 오브젝트의 활성 상태를 전환한다.</summary>
    private void SetScopeOverlayVisible(bool visible)
    {
        _isScopeOverlayActive = visible;
        if (scopeOverlayObject != null && scopeOverlayObject.activeSelf != visible)
        {
            scopeOverlayObject.SetActive(visible);
        }
    }

    /// <summary>사용자 마우스 감도 설정 변경 시 3인칭과 1인칭 시점 축 감도를 즉시 갱신한다.</summary>
    private void HandleMouseSensitivityChanged(float sensitivity)
    {
        ApplyTpsSensitivityMultiplier(GameSettings.MouseSensitivityMultiplier);
        ApplyFpsSensitivityMultiplier(_currentScopeSensitivityScale);
    }

    /// <summary>1인칭 카메라 입력 축 감도에 스코프 배율 <paramref name="scopeMultiplier"/>와 사용자 감도 배율을 적용한다.</summary>
    private void ApplyFpsSensitivityMultiplier(float scopeMultiplier)
    {
        _currentScopeSensitivityScale = Mathf.Clamp(scopeMultiplier, 0.05f, 1f);
        if (_fpsInputAxisController == null || _baseFpsAxisGains == null) return;

        var controllers = _fpsInputAxisController.Controllers;
        int count = Mathf.Min(controllers.Count, _baseFpsAxisGains.Length);
        float totalScale = _currentScopeSensitivityScale * GameSettings.MouseSensitivityMultiplier;
        for (int i = 0; i < count; i++)
        {
            controllers[i].Input.Gain = _baseFpsAxisGains[i] * totalScale;
        }
    }

    /// <summary>3인칭 카메라 시점 회전 축에 <paramref name="multiplier"/> 배율을 적용한다.</summary>
    private void ApplyTpsSensitivityMultiplier(float multiplier)
    {
        if (_tpsInputAxisController == null || _baseTpsAxisGains == null || _tpsAxisIsLook == null) return;

        var controllers = _tpsInputAxisController.Controllers;
        int count = Mathf.Min(controllers.Count, _baseTpsAxisGains.Length);
        for (int i = 0; i < count; i++)
        {
            if (!_tpsAxisIsLook[i]) continue;
            controllers[i].Input.Gain = _baseTpsAxisGains[i] * multiplier;
        }
    }

    /// <summary>3인칭·1인칭 입력 축의 감도를 초기 원본값으로 복원한다.</summary>
    private void RestoreAxisGains()
    {
        _currentScopeSensitivityScale = 1f;
        ApplyTpsSensitivityMultiplier(1f);

        if (_fpsInputAxisController == null || _baseFpsAxisGains == null) return;

        var controllers = _fpsInputAxisController.Controllers;
        int count = Mathf.Min(controllers.Count, _baseFpsAxisGains.Length);
        for (int i = 0; i < count; i++)
        {
            controllers[i].Input.Gain = _baseFpsAxisGains[i];
        }
    }
}
