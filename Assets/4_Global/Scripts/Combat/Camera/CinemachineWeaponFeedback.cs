using Unity.Cinemachine;
using UnityEngine;

/// <summary>무기 발사 시 <see cref="CinemachineOrbitalFollow"/> 또는 <see cref="CinemachinePanTilt"/> 축 임시 주입으로 반동·원점 복귀를 적용하고, 보정 채널에 미세 펄스 화면 흔들림을 더한다.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CinemachineCamera))]
public class CinemachineWeaponFeedback : CinemachineExtension
{
    // ***************************************************************
    // Constants
    // ***************************************************************

    private const float RecoilEpsilonSqr = 0.000001f; // 반동 오프셋을 0으로 스냅할 제곱 임계값
    private const float OverlappingShakeBoost = 0.25f; // 연사 중 기존 펄스와 겹칠 때 가산할 강도 비율
    private const float FallbackMaxPitch = 85f; // 축 추적 컴포넌트가 없을 때 사용할 수직 반동 안전 상한 (도 단위)

    // ***************************************************************
    // Fields
    // ***************************************************************

    /// <summary>무기 데이터 값이 비정상일 때 사용할 기본 반동 반응 속도.</summary>
    [Header("반동 기본 및 제한 설정")]
    [Min(0.01f)]
    [SerializeField] private float defaultSnappiness = 20f;

    /// <summary>무기 데이터 값이 비정상일 때 사용할 기본 원점 복귀 속도.</summary>
    [Min(0.01f)]
    [SerializeField] private float defaultReturnSpeed = 10f;

    /// <summary>연사 중 원점 복귀 감쇠를 보류할 무기 발사 간격 배율.</summary>
    [Min(0f)]
    [SerializeField] private float recoveryDelayMultiplier = 1.25f;

    /// <summary>연사 무기의 원점 복귀 감쇠 보류 최대 시간 (초 단위).</summary>
    [Min(0f)]
    [SerializeField] private float maxAutoRecoveryDelay = 0.15f;

    /// <summary>단발·반자동 무기의 원점 복귀 감쇠 보류 최대 시간 (초 단위).</summary>
    [Min(0f)]
    [SerializeField] private float maxSemiAutoRecoveryDelay = 0.08f;

    /// <summary>모든 무기 공통으로 제한할 좌우 반동 최대 절대 각도 (도 단위).</summary>
    [Min(0f)]
    [SerializeField] private float maxRecoilYawLimit = 8f;

    /// <summary>무기 데이터에 지속 시간이 없을 때 사용할 기본 펄스 지속 시간 (초 단위).</summary>
    [Header("미세 펄스 셰이크 설정")]
    [Min(0.005f)]
    [SerializeField] private float defaultShakeDuration = 0.05f;

    /// <summary>모든 무기의 펄스 셰이크 강도에 곱하는 전역 배율.</summary>
    [Min(0f)]
    [SerializeField] private float shakeStrengthMultiplier = 1f;

    /// <summary>기준 강도(1.0)일 때 카메라 로컬 축 위치 미세 진폭 (미터).</summary>
    [SerializeField] private Vector3 shakePositionAmplitude = new Vector3(0.012f, 0.016f, 0.02f);

    /// <summary>기준 강도(1.0)일 때 카메라 로컬 축 회전 미세 진폭 (도 단위: Pitch, Yaw, Roll).</summary>
    [SerializeField] private Vector3 shakeRotationAmplitude = new Vector3(0.45f, 0.3f, 0.35f);

    /// <summary>연사 시에도 초과하지 않는 카메라 로컬 위치 셰이크 최대 진폭 (미터).</summary>
    [SerializeField] private Vector3 maxShakePositionAmplitude = new Vector3(0.02f, 0.025f, 0.03f);

    /// <summary>연사 시에도 초과하지 않는 카메라 로컬 회전 셰이크 최대 진폭 (도 단위: Pitch, Yaw, Roll).</summary>
    [SerializeField] private Vector3 maxShakeRotationAmplitude = new Vector3(0.8f, 0.55f, 0.65f);

    /// <summary>연사 중 중첩 펄스의 최대 강도 상한.</summary>
    [Min(0f)]
    [SerializeField] private float maxShakeIntensity = 1.5f;

    /// <summary>폭발 진동 기준 강도(1.0)일 때 카메라 로컬 축 위치 진폭 (미터).</summary>
    [Header("폭발 카메라 진동 설정")]
    [SerializeField] private Vector3 explosionShakePositionAmplitude = new Vector3(0.08f, 0.09f, 0.06f);

    /// <summary>폭발 진동 기준 강도(1.0)일 때 카메라 로컬 축 회전 진폭 (도 단위: Pitch, Yaw, Roll).</summary>
    [SerializeField] private Vector3 explosionShakeRotationAmplitude = new Vector3(2.2f, 1.6f, 2.8f);

    /// <summary>폭발 진동 퍼린 노이즈 진동 주파수 (Hz).</summary>
    [Min(1f)]
    [SerializeField] private float explosionShakeFrequency = 24f;

    /// <summary>연속 폭발 중첩 시 폭발 진동 최대 강도 상한.</summary>
    [Min(0f)]
    [SerializeField] private float maxExplosionShakeIntensity = 1.6f;

    /// <summary>같은 카메라에 부착된 오빗 추적 컴포넌트 참조.</summary>
    private CinemachineOrbitalFollow _orbitalFollow;

    /// <summary>같은 카메라에 부착된 1인칭 팬/틸트 회전 컴포넌트 참조.</summary>
    private CinemachinePanTilt _panTilt;

    /// <summary>파이프라인 전처리에서 백업한 순수 마우스 기준 수평 축 각도 (도 단위).</summary>
    private float _savedHorizontalAxisValue;

    /// <summary>파이프라인 전처리에서 백업한 순수 마우스 기준 수직 축 각도 (도 단위).</summary>
    private float _savedVerticalAxisValue;

    /// <summary>직전 프레임에 기록된 순수 마우스 기준 수직 축 각도 (도 단위).</summary>
    private float _lastBaseVerticalAxisValue;

    /// <summary><see cref="_lastBaseVerticalAxisValue"/>가 초기화되었는지 여부.</summary>
    private bool _hasLastBaseVerticalAxis;

    /// <summary>현재 파이프라인 틱에서 <see cref="_orbitalFollow"/> 축에 반동이 임시 주입된 상태인지 여부.</summary>
    private bool _isAxisInjected;

    /// <summary>반동이 도달하려는 목표 오프셋 (x: 좌우 Yaw 도, y: 상하 Pitch 도).</summary>
    private Vector2 _targetRecoilOffset;

    /// <summary>현재 프레임에 카메라에 적용 중인 반동 오프셋 (x: 좌우 Yaw 도, y: 상하 Pitch 도).</summary>
    private Vector2 _currentRecoilOffset;

    /// <summary>현재 연사 세션 동안 기준 축에 편입된 순수 좌우 반동 누적량 (도 단위).</summary>
    private float _committedRecoilYaw;

    /// <summary>최근 발사 무기의 반동 반응 속도.</summary>
    private float _activeSnappiness = 20f;

    /// <summary>최근 발사 무기의 원점 복귀 속도.</summary>
    private float _activeReturnSpeed = 10f;

    /// <summary>원점 복귀 감쇠 시작까지 남은 유예 시간 (초 단위).</summary>
    private float _recoveryDelayRemaining;

    /// <summary>현재 진행 중인 미세 펄스 셰이크의 총 지속 시간 (초 단위).</summary>
    private float _shakeDuration = 0.05f;

    /// <summary>현재 진행 중인 미세 펄스 셰이크의 남은 시간 (초 단위).</summary>
    private float _shakeTimeRemaining;

    /// <summary>현재 진행 중인 미세 펄스 셰이크의 유효 강도.</summary>
    private float _activeShakeIntensity;

    /// <summary>현재 펄스의 카메라 로컬 위치 진동 방향 가중치.</summary>
    private Vector3 _shakePositionDir;

    /// <summary>현재 펄스의 카메라 로컬 회전 진동 방향 가중치.</summary>
    private Vector3 _shakeRotationDir;

    /// <summary>현재 진행 중인 폭발 진동의 총 지속 시간 (초 단위).</summary>
    private float _explosionShakeDuration;

    /// <summary>현재 진행 중인 폭발 진동의 남은 시간 (초 단위).</summary>
    private float _explosionShakeTimeRemaining;

    /// <summary>현재 진행 중인 폭발 진동의 유효 강도.</summary>
    private float _explosionShakeIntensity;

    /// <summary>폭발 진동 퍼린 노이즈 샘플링 시작 시드.</summary>
    private float _explosionShakeSeed;

    // ***************************************************************
    // Properties
    // ***************************************************************

    /// <summary>현재 적용 중인 반동 오프셋 (x: Yaw 도, y: Pitch 도).</summary>
    public Vector2 CurrentRecoilOffset => _currentRecoilOffset;

    // ***************************************************************
    // MonoBehaviour
    // ***************************************************************

    protected override void Awake()
    {
        base.Awake();
        _orbitalFollow = GetComponent<CinemachineOrbitalFollow>();
        _panTilt = GetComponent<CinemachinePanTilt>();
    }

    private void OnDisable()
    {
        RestoreInjectedAxes();
    }

    protected override void OnDestroy()
    {
        RestoreInjectedAxes();
        base.OnDestroy();
    }

    // ***************************************************************
    // Public Control API
    // ***************************************************************

    /// <summary><paramref name="weaponData"/>의 수치에 <paramref name="recoilScale"/>과 <paramref name="shakeScale"/>을 적용해 1발 발사 반동과 미세 펄스 셰이크를 누적한다.</summary>
    public void ApplyWeaponFeedback(WeaponDataSO weaponData, float recoilScale = 1f, float shakeScale = 1f)
    {
        if (weaponData == null) return;

        float safeRecoilScale = Mathf.Max(0f, recoilScale);
        float safeShakeScale = Mathf.Max(0f, shakeScale);
        float scaledRecoilPitch = weaponData.RecoilPitch * safeRecoilScale;
        float scaledYawMin = weaponData.RecoilYawMin * safeRecoilScale;
        float scaledYawMax = weaponData.RecoilYawMax * safeRecoilScale;

        bool hasRecoil = scaledRecoilPitch > 0f
            || !Mathf.Approximately(scaledYawMin, 0f)
            || !Mathf.Approximately(scaledYawMax, 0f);

        if (hasRecoil)
        {
            _activeSnappiness = weaponData.RecoilSnappiness > 0f ? weaponData.RecoilSnappiness : defaultSnappiness;
            _activeReturnSpeed = weaponData.RecoilReturnSpeed > 0f ? weaponData.RecoilReturnSpeed : defaultReturnSpeed;
            float maxDelay = weaponData.IsAutomatic ? maxAutoRecoveryDelay : maxSemiAutoRecoveryDelay;
            _recoveryDelayRemaining = Mathf.Min(weaponData.AttackCooldown * recoveryDelayMultiplier, maxDelay);

            float yawMin = Mathf.Min(scaledYawMin, scaledYawMax);
            float yawMax = Mathf.Max(scaledYawMin, scaledYawMax);
            float yawKick = Random.Range(yawMin, yawMax);

            float baseMaxYaw = weaponData.MaxRecoilYaw > 0f
                ? Mathf.Min(weaponData.MaxRecoilYaw, maxRecoilYawLimit)
                : maxRecoilYawLimit;
            float effectiveMaxYaw = baseMaxYaw * safeRecoilScale;

            if (_orbitalFollow == null && _panTilt == null)
            {
                _orbitalFollow = GetComponent<CinemachineOrbitalFollow>();
                _panTilt = GetComponent<CinemachinePanTilt>();
            }

            if (_orbitalFollow != null || _panTilt != null)
            {
                bool hasPendingOffset = _currentRecoilOffset.sqrMagnitude > 0f;
                float committedYaw = hasPendingOffset ? _currentRecoilOffset.x : 0f;
                float committedPitch = hasPendingOffset ? _currentRecoilOffset.y : 0f;

                float baseVertical;
                float minVerticalRange;

                if (_orbitalFollow != null)
                {
                    float oldHoriz = _isAxisInjected ? _savedHorizontalAxisValue : _orbitalFollow.HorizontalAxis.Value;
                    float oldVert = _isAxisInjected ? _savedVerticalAxisValue : _orbitalFollow.VerticalAxis.Value;
                    float newHoriz = hasPendingOffset
                        ? _orbitalFollow.HorizontalAxis.ClampValue(oldHoriz + committedYaw)
                        : oldHoriz;
                    float newVert = hasPendingOffset
                        ? _orbitalFollow.VerticalAxis.ClampValue(oldVert - committedPitch)
                        : oldVert;

                    if (hasPendingOffset)
                    {
                        if (_isAxisInjected)
                        {
                            _savedHorizontalAxisValue = newHoriz;
                            _savedVerticalAxisValue = newVert;
                        }
                        else
                        {
                            _orbitalFollow.HorizontalAxis.Value = newHoriz;
                            _orbitalFollow.VerticalAxis.Value = newVert;
                        }

                        if (_hasLastBaseVerticalAxis)
                        {
                            _lastBaseVerticalAxisValue += newVert - oldVert;
                        }
                    }

                    baseVertical = newVert;
                    minVerticalRange = _orbitalFollow.VerticalAxis.Range.x;
                }
                else
                {
                    float oldHoriz = _isAxisInjected ? _savedHorizontalAxisValue : _panTilt.PanAxis.Value;
                    float oldVert = _isAxisInjected ? _savedVerticalAxisValue : _panTilt.TiltAxis.Value;
                    float newHoriz = hasPendingOffset
                        ? _panTilt.PanAxis.ClampValue(oldHoriz + committedYaw)
                        : oldHoriz;
                    float newVert = hasPendingOffset
                        ? _panTilt.TiltAxis.ClampValue(oldVert - committedPitch)
                        : oldVert;

                    if (hasPendingOffset)
                    {
                        if (_isAxisInjected)
                        {
                            _savedHorizontalAxisValue = newHoriz;
                            _savedVerticalAxisValue = newVert;
                        }
                        else
                        {
                            _panTilt.PanAxis.Value = newHoriz;
                            _panTilt.TiltAxis.Value = newVert;
                        }

                        if (_hasLastBaseVerticalAxis)
                        {
                            _lastBaseVerticalAxisValue += newVert - oldVert;
                        }
                    }

                    baseVertical = newVert;
                    minVerticalRange = _panTilt.TiltAxis.Range.x;
                }

                _committedRecoilYaw = Mathf.Clamp(_committedRecoilYaw + committedYaw, -effectiveMaxYaw, effectiveMaxYaw);
                float targetTotalYaw = Mathf.Clamp(_committedRecoilYaw + yawKick, -effectiveMaxYaw, effectiveMaxYaw);
                float clampedYawKick = targetTotalYaw - _committedRecoilYaw;
                float maxAllowedRecoilY = Mathf.Max(0f, baseVertical - minVerticalRange);

                _currentRecoilOffset = Vector2.zero;
                _targetRecoilOffset = new Vector2(clampedYawKick, Mathf.Min(scaledRecoilPitch, maxAllowedRecoilY));
            }
            else
            {
                _targetRecoilOffset.y = Mathf.Clamp(_targetRecoilOffset.y + scaledRecoilPitch, -FallbackMaxPitch, FallbackMaxPitch);
                _targetRecoilOffset.x = Mathf.Clamp(_targetRecoilOffset.x + yawKick, -effectiveMaxYaw, effectiveMaxYaw);
            }
        }

        float incomingShake = weaponData.ShakeIntensity * shakeStrengthMultiplier * safeShakeScale;
        if (incomingShake > 0f && maxShakeIntensity > 0f)
        {
            float duration = weaponData.ShakeDuration > 0f ? weaponData.ShakeDuration : defaultShakeDuration;
            float remainingRatio = _shakeDuration > 0f ? Mathf.Clamp01(_shakeTimeRemaining / _shakeDuration) : 0f;
            float residualIntensity = _activeShakeIntensity * remainingRatio;

            _activeShakeIntensity = Mathf.Min(
                Mathf.Max(incomingShake, residualIntensity + incomingShake * OverlappingShakeBoost),
                maxShakeIntensity);
            _shakeDuration = Mathf.Max(0.005f, duration);
            _shakeTimeRemaining = _shakeDuration;

            _shakePositionDir = new Vector3(
                Random.Range(-1f, 1f),
                Random.Range(-1f, 0.5f),
                -1f);
            _shakeRotationDir = new Vector3(
                Random.Range(-1f, -0.4f),
                Random.Range(-1f, 1f),
                Random.Range(-1f, 1f));
        }
    }

    /// <summary>마우스 입력 및 총기 반동/펄스 셰이크와 독립된 채널로 폭발 카메라 진동을 추가한다.</summary>
    public void ApplyExplosionShake(float intensity, float duration)
    {
        if (intensity <= 0f || duration <= 0f || maxExplosionShakeIntensity <= 0f) return;

        float remainingRatio = _explosionShakeDuration > 0f
            ? Mathf.Clamp01(_explosionShakeTimeRemaining / _explosionShakeDuration)
            : 0f;
        float residualIntensity = _explosionShakeIntensity * remainingRatio * remainingRatio;

        _explosionShakeIntensity = Mathf.Min(
            Mathf.Max(intensity, residualIntensity + intensity * 0.35f),
            maxExplosionShakeIntensity);
        _explosionShakeDuration = Mathf.Max(0.05f, Mathf.Max(_explosionShakeTimeRemaining, duration));
        _explosionShakeTimeRemaining = _explosionShakeDuration;
        _explosionShakeSeed = Random.Range(0f, 100f);
    }

    /// <summary>진행 중인 반동 오프셋과 셰이크 상태를 즉시 초기화한다.</summary>
    public void ResetFeedback(bool includeExplosionShake = true)
    {
        RestoreInjectedAxes();
        _hasLastBaseVerticalAxis = false;
        _recoveryDelayRemaining = 0f;
        _targetRecoilOffset = Vector2.zero;
        _currentRecoilOffset = Vector2.zero;
        _committedRecoilYaw = 0f;
        _shakeTimeRemaining = 0f;
        _activeShakeIntensity = 0f;
        _shakePositionDir = Vector3.zero;
        _shakeRotationDir = Vector3.zero;

        if (includeExplosionShake)
        {
            _explosionShakeTimeRemaining = 0f;
            _explosionShakeDuration = 0f;
            _explosionShakeIntensity = 0f;
        }
    }

    // ***************************************************************
    // CinemachineExtension
    // ***************************************************************

    public override void PrePipelineMutateCameraStateCallback(
        CinemachineVirtualCameraBase vcam,
        ref CameraState curState,
        float deltaTime)
    {
        if (!Application.isPlaying) return;

        if (deltaTime < 0f)
        {
            ResetFeedback();
            return;
        }

        if (_orbitalFollow == null && _panTilt == null && vcam != null)
        {
            _orbitalFollow = vcam.GetComponent<CinemachineOrbitalFollow>();
            _panTilt = vcam.GetComponent<CinemachinePanTilt>();
        }

        if (_orbitalFollow != null)
        {
            float currentBaseVertical = _orbitalFollow.VerticalAxis.Value;
            if (_hasLastBaseVerticalAxis)
            {
                float userDownDelta = currentBaseVertical - _lastBaseVerticalAxisValue;
                if (userDownDelta > 0f && _currentRecoilOffset.y > 0f)
                {
                    float absorbed = Mathf.Min(userDownDelta, _currentRecoilOffset.y);
                    _currentRecoilOffset.y = Mathf.Max(0f, _currentRecoilOffset.y - absorbed);
                    _targetRecoilOffset.y = Mathf.Max(0f, _targetRecoilOffset.y - absorbed);
                    currentBaseVertical = _orbitalFollow.VerticalAxis.ClampValue(currentBaseVertical - absorbed);
                    _orbitalFollow.VerticalAxis.Value = currentBaseVertical;
                }
            }
            _lastBaseVerticalAxisValue = currentBaseVertical;
            _hasLastBaseVerticalAxis = true;
        }
        else if (_panTilt != null)
        {
            float currentBaseVertical = _panTilt.TiltAxis.Value;
            if (_hasLastBaseVerticalAxis)
            {
                float userDownDelta = currentBaseVertical - _lastBaseVerticalAxisValue;
                if (userDownDelta > 0f && _currentRecoilOffset.y > 0f)
                {
                    float absorbed = Mathf.Min(userDownDelta, _currentRecoilOffset.y);
                    _currentRecoilOffset.y = Mathf.Max(0f, _currentRecoilOffset.y - absorbed);
                    _targetRecoilOffset.y = Mathf.Max(0f, _targetRecoilOffset.y - absorbed);
                    currentBaseVertical = _panTilt.TiltAxis.ClampValue(currentBaseVertical - absorbed);
                    _panTilt.TiltAxis.Value = currentBaseVertical;
                }
            }
            _lastBaseVerticalAxisValue = currentBaseVertical;
            _hasLastBaseVerticalAxis = true;
        }

        if (deltaTime > 0f)
        {
            if (_recoveryDelayRemaining > 0f)
            {
                _recoveryDelayRemaining = Mathf.Max(0f, _recoveryDelayRemaining - deltaTime);
            }
            else if (_targetRecoilOffset.sqrMagnitude > 0f)
            {
                float returnLerp = 1f - Mathf.Exp(-_activeReturnSpeed * deltaTime);
                _targetRecoilOffset = Vector2.Lerp(_targetRecoilOffset, Vector2.zero, returnLerp);
                if (_targetRecoilOffset.sqrMagnitude < RecoilEpsilonSqr)
                {
                    _targetRecoilOffset = Vector2.zero;
                }
            }

            if (_currentRecoilOffset.sqrMagnitude > 0f || _targetRecoilOffset.sqrMagnitude > 0f)
            {
                float snapLerp = 1f - Mathf.Exp(-_activeSnappiness * deltaTime);
                _currentRecoilOffset = Vector2.Lerp(_currentRecoilOffset, _targetRecoilOffset, snapLerp);
                if (_targetRecoilOffset == Vector2.zero && _currentRecoilOffset.sqrMagnitude < RecoilEpsilonSqr)
                {
                    _currentRecoilOffset = Vector2.zero;
                }
            }
        }

        if (_currentRecoilOffset.sqrMagnitude <= 0f)
        {
            if (_targetRecoilOffset.sqrMagnitude <= 0f)
            {
                _committedRecoilYaw = 0f;
            }
            return;
        }

        if (_orbitalFollow != null)
        {
            _savedHorizontalAxisValue = _orbitalFollow.HorizontalAxis.Value;
            _savedVerticalAxisValue = _orbitalFollow.VerticalAxis.Value;
            _orbitalFollow.HorizontalAxis.Value = _orbitalFollow.HorizontalAxis.ClampValue(_savedHorizontalAxisValue + _currentRecoilOffset.x);
            _orbitalFollow.VerticalAxis.Value = _orbitalFollow.VerticalAxis.ClampValue(_savedVerticalAxisValue - _currentRecoilOffset.y);
            _isAxisInjected = true;
        }
        else if (_panTilt != null)
        {
            _savedHorizontalAxisValue = _panTilt.PanAxis.Value;
            _savedVerticalAxisValue = _panTilt.TiltAxis.Value;
            _panTilt.PanAxis.Value = _panTilt.PanAxis.ClampValue(_savedHorizontalAxisValue + _currentRecoilOffset.x);
            _panTilt.TiltAxis.Value = _panTilt.TiltAxis.ClampValue(_savedVerticalAxisValue - _currentRecoilOffset.y);
            _isAxisInjected = true;
        }
    }

    protected override void PostPipelineStageCallback(
        CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage,
        ref CameraState state,
        float deltaTime)
    {
        if (!Application.isPlaying) return;

        if (stage == CinemachineCore.Stage.Finalize)
        {
            RestoreInjectedAxes();
            return;
        }

        if (stage != CinemachineCore.Stage.Noise || deltaTime < 0f) return;

        bool hasFallbackRecoil = !_isAxisInjected && _orbitalFollow == null && _panTilt == null && _currentRecoilOffset.sqrMagnitude > 0f;
        bool hasWeaponShake = false;
        bool hasExplosionShake = false;
        Vector3 shakeLocalPos = Vector3.zero;
        Vector3 shakeEuler = Vector3.zero;
        Vector3 explosionLocalPos = Vector3.zero;
        Vector3 explosionEuler = Vector3.zero;

        if (_shakeTimeRemaining > 0f && _shakeDuration > 0f && _activeShakeIntensity > 0f)
        {
            if (deltaTime > 0f)
            {
                _shakeTimeRemaining = Mathf.Max(0f, _shakeTimeRemaining - deltaTime);
            }

            float normalizedTime = 1f - (_shakeTimeRemaining / _shakeDuration);
            float decay = 1f - normalizedTime;
            float pulse = decay * decay * Mathf.Cos(normalizedTime * Mathf.PI * 1.5f);
            float scaledPulse = _activeShakeIntensity * pulse;

            Vector3 rawPos = Vector3.Scale(_shakePositionDir, shakePositionAmplitude) * scaledPulse;
            shakeLocalPos = new Vector3(
                Mathf.Clamp(rawPos.x, -maxShakePositionAmplitude.x, maxShakePositionAmplitude.x),
                Mathf.Clamp(rawPos.y, -maxShakePositionAmplitude.y, maxShakePositionAmplitude.y),
                Mathf.Clamp(rawPos.z, -maxShakePositionAmplitude.z, maxShakePositionAmplitude.z));

            Vector3 rawRot = Vector3.Scale(_shakeRotationDir, shakeRotationAmplitude) * scaledPulse;
            shakeEuler = new Vector3(
                Mathf.Clamp(rawRot.x, -maxShakeRotationAmplitude.x, maxShakeRotationAmplitude.x),
                Mathf.Clamp(rawRot.y, -maxShakeRotationAmplitude.y, maxShakeRotationAmplitude.y),
                Mathf.Clamp(rawRot.z, -maxShakeRotationAmplitude.z, maxShakeRotationAmplitude.z));

            hasWeaponShake = true;

            if (_shakeTimeRemaining <= 0f)
            {
                _activeShakeIntensity = 0f;
            }
        }

        if (_explosionShakeTimeRemaining > 0f && _explosionShakeDuration > 0f && _explosionShakeIntensity > 0f)
        {
            if (deltaTime > 0f)
            {
                _explosionShakeTimeRemaining = Mathf.Max(0f, _explosionShakeTimeRemaining - deltaTime);
            }

            float normalizedTime = 1f - (_explosionShakeTimeRemaining / _explosionShakeDuration);
            float envelope = (1f - normalizedTime) * (1f - normalizedTime);
            float sampleTime = _explosionShakeSeed + normalizedTime * _explosionShakeDuration * explosionShakeFrequency;

            Vector3 posNoise = new Vector3(
                Mathf.PerlinNoise(sampleTime, 0.13f) * 2f - 1f,
                Mathf.PerlinNoise(sampleTime, 1.37f) * 2f - 1f,
                Mathf.PerlinNoise(sampleTime, 2.71f) * 2f - 1f);
            Vector3 rotNoise = new Vector3(
                Mathf.PerlinNoise(sampleTime, 4.19f) * 2f - 1f,
                Mathf.PerlinNoise(sampleTime, 5.53f) * 2f - 1f,
                Mathf.PerlinNoise(sampleTime, 6.89f) * 2f - 1f);

            float weight = _explosionShakeIntensity * envelope;
            explosionLocalPos = Vector3.Scale(posNoise, explosionShakePositionAmplitude) * weight;
            explosionEuler = Vector3.Scale(rotNoise, explosionShakeRotationAmplitude) * weight;
            hasExplosionShake = true;

            if (_explosionShakeTimeRemaining <= 0f)
            {
                _explosionShakeIntensity = 0f;
            }
        }

        if (!hasFallbackRecoil && !hasWeaponShake && !hasExplosionShake) return;

        Quaternion recoilRotation = hasFallbackRecoil
            ? Quaternion.Euler(-_currentRecoilOffset.y, _currentRecoilOffset.x, 0f)
            : Quaternion.identity;
        Quaternion weaponShakeRotation = hasWeaponShake
            ? Quaternion.Euler(shakeEuler)
            : Quaternion.identity;
        Quaternion explosionShakeRotation = hasExplosionShake
            ? Quaternion.Euler(explosionEuler)
            : Quaternion.identity;

        state.OrientationCorrection = state.OrientationCorrection * recoilRotation * weaponShakeRotation * explosionShakeRotation;

        if (hasWeaponShake || hasExplosionShake)
        {
            state.PositionCorrection += state.RawOrientation * (shakeLocalPos + explosionLocalPos);
        }
    }

    // ***************************************************************
    // Helpers
    // ***************************************************************

    /// <summary>파이프라인 전처리에서 임시 주입한 카메라 축 값을 순수 기준값으로 복원한다.</summary>
    private void RestoreInjectedAxes()
    {
        if (!_isAxisInjected) return;

        if (_orbitalFollow != null)
        {
            _orbitalFollow.HorizontalAxis.Value = _savedHorizontalAxisValue;
            _orbitalFollow.VerticalAxis.Value = _savedVerticalAxisValue;
        }
        else if (_panTilt != null)
        {
            _panTilt.PanAxis.Value = _savedHorizontalAxisValue;
            _panTilt.TiltAxis.Value = _savedVerticalAxisValue;
        }
        _isAxisInjected = false;
    }
}
