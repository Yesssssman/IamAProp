using FishNet.Object;
using FishNet.Object.Prediction;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using UnityEngine;

/// <summary>프롭 동작 상태.</summary>
public enum EPlayerState
{
    Idle,
    Attack,
    Air,
    Die
}

/// <summary>FishNet CSP 기반 <see cref="Rigidbody"/> 이동, 예측/재조정 및 래그돌 대기 상태를 처리하는 프롭 베이스.</summary>
[RequireComponent(typeof(Rigidbody))]
public abstract class PropControllerBase : NetworkBehaviour, IPropEntity
{
    // ***************************************************************
    // Fields
    // ***************************************************************

    /// <summary>이 프롭의 이동, 물리 및 애니메이션 클립 설정 데이터.</summary>
    [Header("프롭 데이터")]
    [SerializeField] protected PropDataSO propData;

    /// <summary>발밑 바닥 체크 구체를 캐스팅하는 기준점.</summary>
    [Header("바닥 체크")]
    [SerializeField] private Transform _groundCheck;

    /// <summary>로코모션(이동·점프·경사면 판정) 중 활성화하는 전체 콜라이더 (비워두면 자동 탐색).</summary>
    [Header("콜라이더 설정")]
    [SerializeField] private Collider locomotionCollider;

    /// <summary>맨손 정지·사망 래그돌 중 활성화하는 몸체 전용 콜라이더 (비워두면 로코모션 콜라이더 공용).</summary>
    [SerializeField] private Collider ragdollCollider;

    /// <summary>1D 상하 조준(Pitch) X축 회전을 적용할 피벗 트랜스폼.</summary>
    [Header("상하 조준 (Pitch)")]
    [SerializeField] protected Transform aimPitchTarget;

    /// <summary>상하 조준 시 허용하는 최소(위쪽) 피치 각도 (도 단위).</summary>
    [SerializeField] private float minAimPitch = -60f;

    /// <summary>상하 조준 시 허용하는 최대(아래쪽) 피치 각도 (도 단위).</summary>
    [SerializeField] private float maxAimPitch = 60f;

    /// <summary>상하 조준 피치 각도 보간 속력.</summary>
    [SerializeField] private float aimPitchLerpSpeed = 20f;

    /// <summary>총기 피격 사망 시 피격 방향으로 가하는 넉백 임펄스 크기.</summary>
    [Header("사망 래그돌 설정")]
    [Min(0f)]
    [SerializeField] private float gunDeathForce = 20f;

    /// <summary>근접 무기 피격 사망 시 타격 방향으로 가하는 넉백 임펄스 크기.</summary>
    [Min(0f)]
    [SerializeField] private float meleeDeathForce = 15f;

    /// <summary>사망 시 위쪽으로 띄우는 상방 임펄스 크기.</summary>
    [Min(0f)]
    [SerializeField] private float deathUpwardForce = 6f;

    /// <summary>피격 지점이 없을 때 시체가 굴러가도록 가하는 회전 토크 크기.</summary>
    [Min(0f)]
    [SerializeField] private float deathTorque = 6f;

    /// <summary>직전 물리 틱의 바닥 접촉 여부.</summary>
    public bool _wasGrounded;

    /// <summary>현재 물리 틱의 바닥 접촉 여부.</summary>
    public bool _isGrounded;

    /// <summary>프롭 물리 <see cref="Rigidbody"/> 컴포넌트.</summary>
    protected Rigidbody _rb;

    /// <summary>래그돌 상태 바닥 체크에 사용하는 프롭 콜라이더.</summary>
    protected Collider _bodyCollider;

    /// <summary>애니메이션 제어 인터페이스 참조.</summary>
    protected IPropAnimController _propAnim;

    /// <summary>체력 및 사망 상태를 제공하는 컴포넌트.</summary>
    protected PlayerHealth _playerHealth;

    /// <summary>이동, 점프 및 착지 사운드를 재생하는 하위 오디오 컴포넌트.</summary>
    protected StepSoundTest _stepSound;

    /// <summary>현재 프롭 동작 상태.</summary>
    protected EPlayerState _EplayerState;

    /// <summary>현재 루트 <see cref="Rigidbody"/> 회전 제약이 해제된 맨손 쓰러짐 대기 상태 여부.</summary>
    protected bool _isRagdollIdle;

    /// <summary>현재 사망 래그돌 상태가 활성화되었는지 여부.</summary>
    protected bool _isDead;

    /// <summary>원격 클라이언트에 동기화되는 목표 상하 조준 각도 (도 단위).</summary>
    private readonly SyncVar<float> _syncedAimPitch = new();

    /// <summary>이번 사망에서 피격 넉백 임펄스를 이미 적용했는지 여부.</summary>
    private bool _hasAppliedDeathImpulse;

    /// <summary>이번 사망 이후 서버의 사망 Reconcile 상태를 최소 1회 수신했는지 여부.</summary>
    private bool _hasReceivedDeadReconcile;

    /// <summary>현재 시뮬레이션된 월드 공간 평면 이동 속도 벡터 (초당 월드 단위).</summary>
    private Vector3 _planarVelocity;

    /// <summary>현재 시뮬레이션된 평면 이동 속력 (초당 월드 단위).</summary>
    private float _currentPlanarSpeed;

    /// <summary>마지막 시뮬레이션 또는 리컨실 틱에 적용된 평면 최대 이동속도 (초당 월드 단위).</summary>
    private float _appliedMoveSpeed;

    /// <summary><see cref="_appliedMoveSpeed"/>가 최소 1회 이상 갱신되었는지 여부.</summary>
    private bool _hasAppliedMoveSpeed;

    /// <summary>현재 물리 틱의 사격(조준) 상태 활성화 여부.</summary>
    private bool _isFiring;

    /// <summary><see cref="Mathf.SmoothDampAngle"/> 내부 회전 각속도 상태값.</summary>
    private float _turnSmoothVelocity;

    /// <summary>현재 프레임에 보간 적용된 상하 조준 각도 (도 단위).</summary>
    private float _currentAimPitch;

    /// <summary>서버에 마지막으로 전송한 상하 조준 각도 (도 단위).</summary>
    private float _lastSentAimPitch;

    /// <summary><see cref="aimPitchTarget"/>의 초기 로컬 위치.</summary>
    private Vector3 _aimPitchInitialLocalPosition;

    /// <summary><see cref="aimPitchTarget"/>의 초기 로컬 회전값.</summary>
    private Quaternion _aimPitchInitialLocalRotation = Quaternion.identity;

    /// <summary>원격 클라이언트가 미래 틱 예측에 재사용할 직전 수신 입력 데이터.</summary>
    private PlayerInputData _lastCreatedInput;

    /// <summary>직전 시뮬레이션 틱 시작 시점의 <see cref="Rigidbody"/> 월드 위치.</summary>
    private Vector3 _lastTickPosition;

    /// <summary>스폰 또는 리스폰 이후 바닥에 최소 1회 접지되었는지 여부.</summary>
    private bool _hasGroundedOnce;

    /// <summary>공중 체류 중 기록된 최대 하강 속력 (m/s).</summary>
    private float _peakFallSpeed;

    /// <summary>경사면 정지 유지를 위해 중력을 차단 중인지 여부.</summary>
    private bool _isSlopeHolding;

    /// <summary>래그돌·사망 상태에서 복원할 바디 콜라이더 원본 물리 머티리얼.</summary>
    private PhysicsMaterial _ragdollPhysicsMaterial;

    /// <summary>이동 전 급경사 진입 검사 결과를 저장하는 재사용 버퍼.</summary>
    private readonly RaycastHit[] _slopeSweepHits = new RaycastHit[8];

    /// <summary>래그돌 기립 시 지형·벽 겹침 해소에 재사용하는 콜라이더 버퍼.</summary>
    private readonly Collider[] _standupOverlapBuffer = new Collider[16];

    /// <summary><see cref="PropDataSO.MovementPhysicsMaterial"/>가 비어 있을 때 사용하는 공용 무마찰 물리 머티리얼.</summary>
    private static PhysicsMaterial _fallbackMovePhysicsMaterial;

    private const float DefaultRotationSmoothTime = 0.1f;
    private const float DefaultJumpForce = 12f;
    private const float DefaultDirectionalJumpForce = 6f;
    private const float DefaultDirectionalJumpThresholdSqr = 0.0001f;
    private const float DefaultPushForce = 2.5f;
    private const float DefaultStationaryPushMultiplier = 0.5f;
    private const float DefaultMovingPushMultiplier = 1f;
    private const float DefaultRagdollToppleSpeed = 3.5f;
    private const float DefaultDownwardForce = 0.5f;
    private const float DefaultCheckRadius = 0.2f;
    private const float DefaultLinearDamping = 1f;
    private const int DefaultGroundLayerMask = 1 << 3;
    private const int StandupStaticObstacleLayerMask = (1 << 0) | (1 << 3) | (1 << 8); // Default, Ground, Wall
    private const int MaxStandupDepenetrationIterations = 3; // 래그돌 기립 시 지형 겹침 해소 최대 반복 횟수
    private const float GroundedMaxRiseSpeed = 0.1f; // 바닥으로 판정하는 최대 상승 속도 (m/s)
    private const float MinLandingFallSpeed = 1.5f; // 착지 사운드를 재생할 최소 공중 하강 속력 (m/s)
    private const float RagdollMomentumThresholdSqr = 0.01f; // 쓰러짐 시 이동 관성으로 인정할 최소 수평 속력 제곱
    private const float MinMomentumPushScale = 0.5f; // 관성 쓰러짐 시 최소 힘 배율
    private const float MaxMomentumPushScale = 1.5f; // 관성 쓰러짐 시 최대 힘 배율
    private const float DefaultMaxSlopeAngle = 55f; // PropData 미할당 시 등반·정지 가능한 기본 최대 경사각 (도)
    private const float SlopeAngleEpsilon = 0.05f; // 경계 경사각 부동소수점 오차 허용치 (도)
    private const float SteepSlopeMinNormalY = 0.01f; // 경사면으로 판정할 최소 상향 법선 Y 성분 (수직 벽·천장 제외)
    private const float SteepSlopeSweepSkin = 0.02f; // 이동 방향 경사 선행 탐색 여유 거리 (미터)
    private const float SlopeCastLift = 0.08f; // 콜라이더 바닥 기준 경사면 탐색 캐스트 시작 상방 오프셋 (미터)
    private const float SlopeCastSkinDistance = 0.05f; // 경사면 접지 판정 허용 여유 거리 (미터)
    private const float SlopeHoldMaxGap = 0.035f; // 지상 경사 밀착 제어를 적용할 최대 바닥 간격 (미터)
    private const float GroundSnapGapThreshold = 0.002f; // 지면 밀착 하향 보정을 적용할 최소 바닥 틈 (미터)
    private const float GroundSnapMaxSpeed = 2f; // 경사 끝·요철에서 지면 밀착 보정 최대 하강 속력 (m/s)
    private const float RotationApplyThresholdDeg = 0.01f; // MoveRotation 호출을 생략할 최소 회전 오차 (도)

    // ***************************************************************
    // Properties
    // ***************************************************************

    /// <inheritdoc/>
    public EPropType PropType => propData != null ? propData.PropType : EPropType.Banana;

    /// <inheritdoc/>
    public PropDataSO PropData => propData;

    /// <inheritdoc/>
    public Vector3 PlanarVelocity => _planarVelocity;

    /// <inheritdoc/>
    public float MoveSpeed => _hasAppliedMoveSpeed ? _appliedMoveSpeed : GetCurrentMoveSpeed();

    /// <inheritdoc/>
    public float PlanarSpeedRatio
    {
        get
        {
            float maxSpeed = MoveSpeed;
            if (maxSpeed <= 0f) return 0f;
            return Mathf.Clamp01(_currentPlanarSpeed / maxSpeed);
        }
    }

    /// <inheritdoc/>
    public bool IsGrounded => _isGrounded;

    /// <inheritdoc/>
    public bool IsRagdollIdle => _isRagdollIdle;

    /// <inheritdoc/>
    public bool IsFiring => _isFiring;

    /// <inheritdoc/>
    public bool IsDead => _isDead || (_playerHealth != null && _playerHealth.IsDead);

    /// <summary>현재 활성 상태(로코모션 또는 래그돌)에 대응하는 바디 콜라이더.</summary>
    public Collider ActiveCollider
    {
        get
        {
            if ((_isDead || _isRagdollIdle) && ragdollCollider != null)
            {
                return ragdollCollider;
            }

            return locomotionCollider != null ? locomotionCollider : _bodyCollider;
        }
    }

    /// <summary>1D 상하 조준(Pitch) 회전을 적용하는 피벗 트랜스폼.</summary>
    public Transform AimPitchTarget => aimPitchTarget;

    /// <summary>상하 조준 최소 피치 각도 (도 단위).</summary>
    protected float MinAimPitch => minAimPitch;

    /// <summary>상하 조준 최대 피치 각도 (도 단위).</summary>
    protected float MaxAimPitch => maxAimPitch;

    /// <summary>현재 프레임에 보간 적용된 상하 조준 각도 (도 단위).</summary>
    protected float CurrentAimPitch => _currentAimPitch;

    /// <summary>현재 프롭의 회전 감쇠 시간 (초 단위).</summary>
    protected float RotationSmoothTime => propData != null ? propData.RotationSmoothTime : DefaultRotationSmoothTime;

    /// <summary>현재 프롭의 점프 수직 임펄스 크기.</summary>
    protected float JumpForce => propData != null ? propData.JumpForce : DefaultJumpForce;

    /// <summary>이동 중 점프 시 이동 방향으로 가하는 수평 도약 임펄스 크기.</summary>
    protected float DirectionalJumpForce => propData != null ? propData.DirectionalJumpForce : DefaultDirectionalJumpForce;

    /// <summary>이동 중 점프로 판정할 틱 간 수평 변위 제곱 임계값 (제곱 미터).</summary>
    protected float DirectionalJumpThresholdSqr => propData != null ? propData.DirectionalJumpThresholdSqr : DefaultDirectionalJumpThresholdSqr;

    /// <summary>현재 프롭의 쓰러짐 수평 임펄스 크기.</summary>
    protected float PushForce => propData != null ? propData.PushForce : DefaultPushForce;

    /// <summary>정지 상태 쓰러짐 시 <see cref="PushForce"/>에 곱하는 배율.</summary>
    protected float StationaryPushMultiplier => propData != null ? propData.StationaryPushMultiplier : DefaultStationaryPushMultiplier;

    /// <summary>이동 중 쓰러짐 시 <see cref="PushForce"/>에 곱하는 배율.</summary>
    protected float MovingPushMultiplier => propData != null ? propData.MovingPushMultiplier : DefaultMovingPushMultiplier;

    /// <summary>현재 프롭의 쓰러짐 각속도 토크 크기.</summary>
    protected float RagdollToppleSpeed => propData != null ? propData.RagdollToppleSpeed : DefaultRagdollToppleSpeed;

    /// <summary>현재 프롭의 쓰러짐 하향 힘 크기.</summary>
    protected float DownwardForce => propData != null ? propData.DownwardForce : DefaultDownwardForce;

    /// <summary>바닥 체크 구체 반지름 (월드 단위).</summary>
    protected float CheckRadius => propData != null ? propData.GroundCheckRadius : DefaultCheckRadius;

    /// <summary>바닥으로 판정할 물리 레이어 마스크.</summary>
    protected LayerMask GroundLayer => propData != null ? propData.GroundLayer : DefaultGroundLayerMask;

    /// <summary>등반·정지 가능한 최대 경사각 (도 단위).</summary>
    protected float MaxSlopeAngle => propData != null ? propData.MaxSlopeAngle : DefaultMaxSlopeAngle;

    /// <summary>공중·래그돌 상태에서 적용할 <see cref="Rigidbody"/> 선형 감쇠.</summary>
    protected float RigidbodyLinearDamping => propData != null ? propData.RigidbodyLinearDamping : DefaultLinearDamping;

    // ***************************************************************
    // MonoBehaviour
    // ***************************************************************

    protected virtual void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        if (_rb != null)
        {
            if (propData != null)
            {
                _rb.mass = propData.RigidbodyMass;
                _rb.linearDamping = propData.RigidbodyLinearDamping;
                _rb.angularDamping = propData.RigidbodyAngularDamping;
            }
            _rb.constraints = RigidbodyConstraints.FreezeRotation;
            _lastTickPosition = _rb.position;
        }

        if (locomotionCollider == null)
        {
            locomotionCollider = GetComponent<Collider>();
            if (locomotionCollider == null)
            {
                locomotionCollider = GetComponentInChildren<Collider>();
            }
        }

        _bodyCollider = locomotionCollider;
        Collider materialSource = ragdollCollider != null ? ragdollCollider : _bodyCollider;
        if (materialSource != null)
        {
            _ragdollPhysicsMaterial = materialSource.sharedMaterial;
        }
        ApplyColliderState(useRagdollCollider: false);
        _propAnim = GetComponent<IPropAnimController>();
        _playerHealth = GetComponent<PlayerHealth>();
        _stepSound = GetComponentInChildren<StepSoundTest>(true);
        _EplayerState = EPlayerState.Idle;

        if (_groundCheck == null)
        {
            _groundCheck = transform.Find("GroundCheck");
        }

        if (aimPitchTarget == null)
        {
            HandScript hand = GetComponentInChildren<HandScript>(true);
            if (hand != null)
            {
                aimPitchTarget = hand.transform.parent != null && hand.transform.parent.name == "AimPivot"
                    ? hand.transform.parent
                    : hand.transform;
            }
        }

        if (aimPitchTarget != null)
        {
            _aimPitchInitialLocalPosition = aimPitchTarget.localPosition;
            _aimPitchInitialLocalRotation = aimPitchTarget.localRotation;
        }

        OnPropAwake();
    }

    protected virtual void LateUpdate()
    {
        if (!IsSpawned) return;

        if (IsDead)
        {
            _currentAimPitch = 0f;
            if (aimPitchTarget != null)
            {
                aimPitchTarget.localPosition = _aimPitchInitialLocalPosition;
                aimPitchTarget.localRotation = _aimPitchInitialLocalRotation;
            }
            return;
        }

        float targetPitch;
        if (IsOwner)
        {
            targetPitch = Mathf.Clamp(ComputeOwnerTargetAimPitch(), minAimPitch, maxAimPitch);
            if (Mathf.Abs(targetPitch - _lastSentAimPitch) >= 0.1f
                || (Mathf.Approximately(targetPitch, 0f) && !Mathf.Approximately(_lastSentAimPitch, 0f)))
            {
                _lastSentAimPitch = targetPitch;
                if (IsServerInitialized)
                {
                    _syncedAimPitch.Value = targetPitch;
                }
                else
                {
                    SetAimPitchServerRpc(targetPitch);
                }
            }
        }
        else
        {
            targetPitch = _syncedAimPitch.Value;
        }

        _currentAimPitch = Mathf.Lerp(_currentAimPitch, targetPitch, Time.deltaTime * aimPitchLerpSpeed);
        if (aimPitchTarget != null)
        {
            aimPitchTarget.localPosition = _aimPitchInitialLocalPosition;
            aimPitchTarget.localRotation = _aimPitchInitialLocalRotation * Quaternion.Euler(_currentAimPitch, 0f, 0f);
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (_groundCheck == null) return;
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(_groundCheck.position, CheckRadius);
    }

    // ***************************************************************
    // NetworkBehaviour
    // ***************************************************************

    public override void OnStartNetwork()
    {
        _hasGroundedOnce = false;
        _peakFallSpeed = 0f;
        _isSlopeHolding = false;
        ApplyColliderState(useRagdollCollider: false);

        if (_rb != null)
        {
            _rb.useGravity = true;
            _rb.linearDamping = RigidbodyLinearDamping;
            _lastTickPosition = _rb.position;
        }

        if (_playerHealth != null)
        {
            _playerHealth.OnDeathEffectsTriggered += HandleDeathEffectsTriggered;
            _playerHealth.OnDeadStateChanged += HandleDeadStateChanged;
            if (_playerHealth.IsDead)
            {
                EnterDeathRagdoll(default, applyImpulse: false);
            }
        }

        if (base.TimeManager != null)
        {
            base.TimeManager.OnTick += TimeManager_OnTick;
            base.TimeManager.OnPostTick += TimeManager_OnPostTick;
            // base.TimeManager.OnPrePhysicsSimulation += OnPrePhysicsSimulation;
        }
    }

    public override void OnStopNetwork()
    {
        _lastCreatedInput = default;
        _isDead = false;
        _hasAppliedDeathImpulse = false;
        _hasReceivedDeadReconcile = false;
        _appliedMoveSpeed = 0f;
        _hasAppliedMoveSpeed = false;
        _hasGroundedOnce = false;
        _peakFallSpeed = 0f;
        _isSlopeHolding = false;
        ApplyColliderState(useRagdollCollider: false);

        if (_rb != null)
        {
            _rb.useGravity = true;
            _rb.linearDamping = RigidbodyLinearDamping;
        }

        if (_playerHealth != null)
        {
            _playerHealth.OnDeathEffectsTriggered -= HandleDeathEffectsTriggered;
            _playerHealth.OnDeadStateChanged -= HandleDeadStateChanged;
        }

        if (base.TimeManager != null)
        {
            base.TimeManager.OnTick -= TimeManager_OnTick;
            base.TimeManager.OnPostTick -= TimeManager_OnPostTick;
            // base.TimeManager.OnPrePhysicsSimulation -= OnPrePhysicsSimulation;
        }
    }

    public override void CreateReconcile()
    {
        if (_rb == null) return;

        PlayerReconcileData rd = new PlayerReconcileData(
            _rb.position,
            _rb.rotation,
            _rb.linearVelocity,
            _rb.angularVelocity,
            _planarVelocity,
            _currentPlanarSpeed,
            _isGrounded,
            _wasGrounded,
            _isRagdollIdle,
            IsDead,
            _isFiring,
            _turnSmoothVelocity,
            _lastTickPosition,
            MoveSpeed,
            _isSlopeHolding);
        PerformReconcile(rd);
    }

    // ***************************************************************
    // Public Control API
    // ***************************************************************

    /// <summary>현재 무기 슬롯 및 하이드 모드에 해당하는 평면 이동속도를 반환한다.</summary>
    public float GetCurrentMoveSpeed()
    {
        return GetMoveSpeed(GetCurrentWeaponSlot());
    }

    /// <summary>지정한 <paramref name="slot"/>과 사격 상태에 해당하는 평면 이동속도를 반환한다.</summary>
    public float GetMoveSpeed(EWeaponSlotType slot, bool isPrimaryFiring = false)
    {
        return propData != null
            ? propData.GetMoveSpeed(slot, isPrimaryFiring)
            : PropMoveSpeedSettings.Default.GetSpeed(slot, isPrimaryFiring);
    }

    /// <summary>사망 즉시 HideMode 래그돌로 전환하고 필요 시 피격 방향 넉백 임펄스를 적용한다.</summary>
    public void EnterDeathRagdoll(in DamageHitInfo hitInfo, bool applyImpulse)
    {
        bool wasDead = _isDead;
        _isDead = true;
        _isRagdollIdle = true;
        _EplayerState = EPlayerState.Die;
        _isFiring = false;
        _planarVelocity = Vector3.zero;
        _currentPlanarSpeed = 0f;
        _turnSmoothVelocity = 0f;
        _currentAimPitch = 0f;
        _lastSentAimPitch = 0f;
        _hasGroundedOnce = false;
        _peakFallSpeed = 0f;
        _isSlopeHolding = false;

        if (aimPitchTarget != null)
        {
            aimPitchTarget.localPosition = _aimPitchInitialLocalPosition;
            aimPitchTarget.localRotation = _aimPitchInitialLocalRotation;
        }

        _propAnim?.EnterDeathHidePose();
        ApplyColliderState(useRagdollCollider: true);

        if (_rb != null)
        {
            _rb.useGravity = true;
            _rb.linearDamping = RigidbodyLinearDamping;
            _rb.constraints = RigidbodyConstraints.None;
        }

        if (!wasDead)
        {
            OnRagdollStateChanged(true);
            OnDeathEntered();
        }

        if (!applyImpulse || _hasAppliedDeathImpulse || _hasReceivedDeadReconcile || _rb == null || _rb.isKinematic)
        {
            return;
        }

        _hasAppliedDeathImpulse = true;

        Vector3 hitDir = hitInfo.HitDirection.sqrMagnitude > 0.0001f
            ? hitInfo.HitDirection.normalized
            : -transform.forward;
        // 큰 프롭이 작은 프롭을 내려다보며 공격할 때 하향 성분이 상방 힘을 상쇄해 바닥에 박히지 않도록 보정한다.
        if (hitDir.y < 0f)
        {
            Vector3 horizontalHitDir = new Vector3(hitDir.x, 0f, hitDir.z);
            if (horizontalHitDir.sqrMagnitude > 0.0001f)
            {
                hitDir = horizontalHitDir.normalized;
            }
        }

        float knockbackForce = hitInfo.IsMelee ? meleeDeathForce : gunDeathForce;
        Vector3 impulse = hitDir * knockbackForce + Vector3.up * deathUpwardForce;

        if (hitInfo.HasHitPoint)
        {
            _rb.AddForceAtPosition(impulse, hitInfo.HitPoint, ForceMode.Impulse);
        }
        else
        {
            _rb.AddForce(impulse, ForceMode.Impulse);
            if (deathTorque > 0f)
            {
                Vector3 horizontalDir = new Vector3(hitDir.x, 0f, hitDir.z);
                Vector3 torqueAxis = horizontalDir.sqrMagnitude > 0.0001f
                    ? Vector3.Cross(Vector3.up, horizontalDir.normalized)
                    : transform.right;
                _rb.AddTorque(torqueAxis * deathTorque, ForceMode.Impulse);
            }
        }
    }

    /// <summary>리스폰 또는 라운드 초기화 시 사망 래그돌과 물리 제약을 정상 상태로 원복한다.</summary>
    public void ResetDeathState()
    {
        _isDead = false;
        _isRagdollIdle = false;
        _hasAppliedDeathImpulse = false;
        _hasReceivedDeadReconcile = false;
        _EplayerState = EPlayerState.Idle;
        _isFiring = false;
        _planarVelocity = Vector3.zero;
        _currentPlanarSpeed = 0f;
        _turnSmoothVelocity = 0f;
        _currentAimPitch = 0f;
        _lastSentAimPitch = 0f;
        _hasGroundedOnce = false;
        _peakFallSpeed = 0f;
        _isSlopeHolding = false;
        ApplyColliderState(useRagdollCollider: false);

        if (_rb != null)
        {
            float currentYaw = _rb.rotation.eulerAngles.y;
            _rb.useGravity = true;
            _rb.linearDamping = RigidbodyLinearDamping;
            _rb.constraints = RigidbodyConstraints.FreezeRotation;
            if (!_rb.isKinematic)
            {
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
            }
            Quaternion uprightRotation = Quaternion.Euler(0f, currentYaw, 0f);
            transform.rotation = uprightRotation;
            _rb.rotation = uprightRotation;
            _lastTickPosition = _rb.position;
        }

        _propAnim?.ExitDeathHidePose();
        OnRagdollStateChanged(false);
        OnDeathReset();
    }

    // ***************************************************************
    // Extension Hooks
    // ***************************************************************

    /// <summary>현재 활성화된 무기 슬롯 모드를 반환한다.</summary>
    protected virtual EWeaponSlotType GetCurrentWeaponSlot()
    {
        return _propAnim != null ? (EWeaponSlotType)_propAnim.CurrentWeaponType : EWeaponSlotType.Unarmed;
    }

    /// <summary>서버 기준 주무기 슬롯의 사격 쿨다운이 활성 상태인지 반환한다.</summary>
    protected virtual bool IsServerPrimaryFiring() => false;

    /// <summary>네트워크 틱마다 소유자가 전송할 입력 데이터를 수집한다.</summary>
    protected virtual PlayerInputData CollectTickInput() => default;

    /// <summary>소유자 클라이언트의 현재 프레임 목표 상하 조준 각도(도 단위)를 계산한다.</summary>
    protected virtual float ComputeOwnerTargetAimPitch() => 0f;

    /// <summary>기본 컴포넌트 캐싱 이후 하위 클래스 초기화를 수행한다.</summary>
    protected virtual void OnPropAwake() { }

    /// <summary>공중에서 바닥에 착지한 틱에 호출된다.</summary>
    protected virtual void OnLanded() { }

    /// <summary>점프 임펄스를 적용한 틱에 호출된다.</summary>
    protected virtual void OnJumped() { }

    /// <summary>사망 상태에 최초 진입할 때 호출된다.</summary>
    protected virtual void OnDeathEntered() { }

    /// <summary>사망 상태가 해제되어 원복될 때 호출된다.</summary>
    protected virtual void OnDeathReset() { }

    /// <summary>맨손 정지 쓰러짐 대기 상태 진입 가능 여부를 판정한다.</summary>
    protected virtual bool CanEnterRagdollIdle(in PlayerInputData inputData, Vector3 inputDirection)
    {
        return _propAnim != null
            && _propAnim.CurrentWeaponType == EWeaponType.Hide
            && inputDirection.magnitude < 0.1f
            && (_isGrounded || _isRagdollIdle)
            && !inputData.JumpRequested;
    }

    /// <summary>쓰러짐 대기 상태가 전환될 때 호출된다.</summary>
    protected virtual void OnRagdollStateChanged(bool isRagdoll) { }

    // ***************************************************************
    // Tick & Prediction
    // ***************************************************************

    private void OnPrePhysicsSimulation(float delta)
    {
        PlayerInputData inputData = IsOwner ? CollectTickInput() : default;
        PerformReplicate(inputData);
    }

    /// <summary>네트워크 틱마다 입력을 수집해 예측 시뮬레이션을 실행한다.</summary>
    private void TimeManager_OnTick()
    {
        PlayerInputData inputData = IsOwner ? CollectTickInput() : default;
        PerformReplicate(inputData);
    }

    /// <summary>물리 시뮬레이션이 완료된 틱 후반에 서버/로컬 상태 스냅샷을 기록한다.</summary>
    private void TimeManager_OnPostTick()
    {
        CreateReconcile();
    }

    /// <summary>틱 입력과 <see cref="NetworkBehaviour.TimeManager"/>의 <c>TickDelta</c>로 <see cref="Rigidbody"/> 이동 및 점프를 시뮬레이션한다.</summary>
    [Replicate]
    private void PerformReplicate(PlayerInputData rd, ReplicateState state = ReplicateState.Invalid, Channel channel = Channel.Unreliable)
    {
        if (_rb == null) return;

        Vector3 currentTickPosition = _rb.position;

        if (IsDead)
        {
            _isDead = true;
            _isRagdollIdle = true;
            _isSlopeHolding = false;
            _EplayerState = EPlayerState.Die;
            _isFiring = false;
            _planarVelocity = Vector3.zero;
            _currentPlanarSpeed = 0f;
            _turnSmoothVelocity = 0f;
            _rb.useGravity = true;
            _rb.linearDamping = RigidbodyLinearDamping;
            ApplyColliderState(useRagdollCollider: true);
            if (_rb.constraints != RigidbodyConstraints.None)
            {
                _rb.constraints = RigidbodyConstraints.None;
            }
            _lastTickPosition = currentTickPosition;
            return;
        }

        float delta = (float)base.TimeManager.TickDelta;

        bool hasInputWeaponSlot = state.ContainsCreated() || state.ContainsReplayed();
        if (!IsServerStarted && !IsOwner)
        {
            if (state.ContainsCreated())
            {
                _lastCreatedInput = rd;
            }
            else if (state.IsFuture()
                && _lastCreatedInput.GetTick() != 0
                && rd.GetTick() > _lastCreatedInput.GetTick()
                && rd.GetTick() - _lastCreatedInput.GetTick() <= 1)
            {
                uint currentTick = rd.GetTick();
                rd = _lastCreatedInput;
                rd.JumpRequested = false;
                rd.SetTick(currentTick);
                hasInputWeaponSlot = true;
            }
        }

        EWeaponSlotType activeSlot = IsServerInitialized || !hasInputWeaponSlot
            ? GetCurrentWeaponSlot()
            : rd.WeaponSlot;
        bool isPrimaryFiring = activeSlot == EWeaponSlotType.Primary
            && ((hasInputWeaponSlot && rd.IsPrimaryFiring) || (IsServerInitialized && IsServerPrimaryFiring()));
        float moveSpeed = GetMoveSpeed(activeSlot, isPrimaryFiring);
        _appliedMoveSpeed = moveSpeed;
        _hasAppliedMoveSpeed = true;

        float slopeAngleLimit = MaxSlopeAngle + SlopeAngleEpsilon;
        bool hasStandableGround = false;
        Vector3 standableGroundNormal = Vector3.up;
        bool hasSteepGround = false;
        Vector3 steepGroundNormal = Vector3.zero;
        float standableGroundGap = float.MaxValue;
        Vector3 lossyScale = transform.lossyScale;
        Vector3 absScale = new Vector3(Mathf.Abs(lossyScale.x), Mathf.Abs(lossyScale.y), Mathf.Abs(lossyScale.z));
        if (!_isRagdollIdle)
        {
            float castDistance = SlopeCastLift + SlopeCastSkinDistance;
            bool hitGround;
            RaycastHit groundHit;

            if (_bodyCollider is BoxCollider boxCollider)
            {
                Vector3 halfExtents = Vector3.Scale(boxCollider.size * 0.5f, absScale);
                float slabHalfY = Mathf.Min(halfExtents.y, 0.05f);
                Vector3 castHalfExtents = new Vector3(
                    Mathf.Max(0.01f, halfExtents.x - 0.01f),
                    slabHalfY,
                    Mathf.Max(0.01f, halfExtents.z - 0.01f));
                Vector3 localCenter = Vector3.Scale(boxCollider.center, lossyScale);
                Vector3 localOrigin = new Vector3(
                    localCenter.x,
                    localCenter.y - halfExtents.y + slabHalfY + SlopeCastLift,
                    localCenter.z);
                Vector3 castOrigin = _rb.position + _rb.rotation * localOrigin;
                hitGround = Physics.BoxCast(
                    castOrigin,
                    castHalfExtents,
                    Vector3.down,
                    out groundHit,
                    _rb.rotation,
                    castDistance,
                    GroundLayer,
                    QueryTriggerInteraction.Ignore);
            }
            else if (_bodyCollider is CapsuleCollider capsuleCollider)
            {
                float xzScale = Mathf.Max(absScale.x, absScale.z);
                float scaledRadius = capsuleCollider.radius * xzScale;
                float scaledHeight = Mathf.Max(capsuleCollider.height * absScale.y, scaledRadius * 2f);
                float castRadius = Mathf.Max(0.01f, scaledRadius - 0.005f);
                Vector3 localCenter = Vector3.Scale(capsuleCollider.center, lossyScale);
                Vector3 localOrigin = new Vector3(
                    localCenter.x,
                    localCenter.y - scaledHeight * 0.5f + castRadius + SlopeCastLift,
                    localCenter.z);
                Vector3 castOrigin = _rb.position + _rb.rotation * localOrigin;
                hitGround = Physics.SphereCast(
                    castOrigin,
                    castRadius,
                    Vector3.down,
                    out groundHit,
                    castDistance,
                    GroundLayer,
                    QueryTriggerInteraction.Ignore);
            }
            else
            {
                float fallbackRadius = Mathf.Min(CheckRadius, 0.1f);
                Vector3 castOrigin = _rb.position + Vector3.up * (fallbackRadius + SlopeCastLift);
                hitGround = Physics.SphereCast(
                    castOrigin,
                    fallbackRadius,
                    Vector3.down,
                    out groundHit,
                    castDistance,
                    GroundLayer,
                    QueryTriggerInteraction.Ignore);
            }

            bool usedFallbackRay = false;
            float fallbackRayHalfHeight = 0f;
            if (hitGround && groundHit.distance <= 0f)
            {
                Vector3 rayStart = _bodyCollider != null
                    ? _bodyCollider.bounds.center
                    : _rb.position + Vector3.up * 0.25f;
                fallbackRayHalfHeight = _bodyCollider != null ? _bodyCollider.bounds.extents.y : 0.25f;
                hitGround = Physics.Raycast(
                    rayStart,
                    Vector3.down,
                    out groundHit,
                    fallbackRayHalfHeight + SlopeCastSkinDistance,
                    GroundLayer,
                    QueryTriggerInteraction.Ignore);
                usedFallbackRay = true;
            }

            if (hitGround && groundHit.distance > 0f && groundHit.normal.y > 0f)
            {
                float slopeAngle = Vector3.Angle(groundHit.normal, Vector3.up);
                if (slopeAngle <= slopeAngleLimit)
                {
                    hasStandableGround = true;
                    standableGroundNormal = groundHit.normal;
                    standableGroundGap = usedFallbackRay
                        ? Mathf.Max(0f, groundHit.distance - fallbackRayHalfHeight)
                        : groundHit.distance - SlopeCastLift;
                }
                else
                {
                    hasSteepGround = true;
                    steepGroundNormal = groundHit.normal;
                }
            }
        }

        bool wasGroundedBeforeTick = _wasGrounded;
        bool wasOnStandableGround = _isSlopeHolding;
        if (_groundCheck != null)
        {
            if (_isRagdollIdle)
            {
                _isGrounded = Physics.CheckSphere(_groundCheck.position, CheckRadius, GroundLayer);
                Collider activeCollider = ActiveCollider;
                if (!_isGrounded && activeCollider != null && activeCollider.enabled)
                {
                    Bounds bounds = activeCollider.bounds;
                    Vector3 bottomCenter = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                    _isGrounded = Physics.CheckSphere(bottomCenter, CheckRadius, GroundLayer);
                }
            }
            else
            {
                _isGrounded = hasStandableGround
                    || (!hasSteepGround && Physics.CheckSphere(_groundCheck.position, CheckRadius, GroundLayer));
            }

            // 공중·점프 직후 상승 중에는 발밑 체크 구체가 아직 바닥에 걸쳐 있어도 착지로 보지 않는다.
            if (!wasGroundedBeforeTick || !wasOnStandableGround)
            {
                float riseSpeed = hasStandableGround
                    ? Vector3.Dot(_rb.linearVelocity, standableGroundNormal)
                    : _rb.linearVelocity.y;
                _isGrounded &= riseSpeed <= GroundedMaxRiseSpeed;
            }
        }

        if (!_isGrounded)
        {
            float fallSpeed = -_rb.linearVelocity.y;
            if (fallSpeed > _peakFallSpeed)
            {
                _peakFallSpeed = fallSpeed;
            }
        }

        if (!_wasGrounded && _isGrounded)
        {
            bool shouldPlayLandingSound = _hasGroundedOnce && _peakFallSpeed >= MinLandingFallSpeed;
            _EplayerState = EPlayerState.Idle;
            _propAnim?.SetJumpState(false, false);
            OnLanded();

            if (shouldPlayLandingSound && !state.ContainsReplayed())
            {
                if (IsOwner && (PredictionManager == null || !PredictionManager.IsReconciling))
                {
                    _stepSound?.PlayLandingSound();
                }

                if (IsServerInitialized)
                {
                    PlayLandingSoundObserversRpc();
                }
            }
        }

        if (_isGrounded)
        {
            _hasGroundedOnce = true;
            _peakFallSpeed = 0f;
        }

        _wasGrounded = _isGrounded;

        Vector3 inputDirection = new Vector3(rd.MoveInput.x, 0f, rd.MoveInput.y).normalized;
        bool isMoving = inputDirection.magnitude >= 0.1f;
        bool isFiring = rd.IsFiring && (_propAnim == null || _propAnim.CurrentWeaponType != EWeaponType.Hide);
        _isFiring = isFiring;
        Vector3 horizontalVelocity = Vector3.zero;
        float currentRotationY = _rb.rotation.eulerAngles.y;
        bool shouldRagdoll = state.ContainsCreated()
            ? CanEnterRagdollIdle(rd, inputDirection)
            : _isRagdollIdle;

        if (shouldRagdoll)
        {
            if (!_isRagdollIdle)
            {
                _isRagdollIdle = true;
                _rb.useGravity = true;
                _rb.linearDamping = RigidbodyLinearDamping;
                _rb.constraints = RigidbodyConstraints.None;
                ApplyColliderState(useRagdollCollider: true);

                Vector3 horizontalMomentum = new Vector3(_planarVelocity.x, 0f, _planarVelocity.z);
                if (horizontalMomentum.sqrMagnitude < RagdollMomentumThresholdSqr)
                {
                    horizontalMomentum = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);
                }

                Vector3 pushDirection;
                float pushMagnitude;

                if (horizontalMomentum.sqrMagnitude >= RagdollMomentumThresholdSqr)
                {
                    float momentumSpeed = horizontalMomentum.magnitude;
                    pushDirection = horizontalMomentum / momentumSpeed;
                    float speedScale = moveSpeed > 0f
                        ? Mathf.Clamp(momentumSpeed / moveSpeed, MinMomentumPushScale, MaxMomentumPushScale)
                        : 1f;
                    pushMagnitude = PushForce * MovingPushMultiplier * speedScale;
                }
                else
                {
                    pushDirection = Quaternion.Euler(0f, currentRotationY, 0f) * Vector3.forward;
                    pushMagnitude = PushForce * StationaryPushMultiplier;
                }

                Vector3 finalForce = (pushDirection * pushMagnitude) + (Vector3.down * DownwardForce);
                Vector3 torqueAxis = Vector3.Cross(Vector3.up, pushDirection);

                if (!_rb.isKinematic)
                {
                    _rb.linearVelocity = Vector3.zero;
                    _rb.AddForce(finalForce, ForceMode.Impulse);
                    _rb.AddTorque(torqueAxis * RagdollToppleSpeed);
                }
                OnRagdollStateChanged(true);
            }
        }
        else if (_isRagdollIdle)
        {
            _isRagdollIdle = false;
            _rb.constraints = RigidbodyConstraints.FreezeRotation;
            ApplyColliderState(useRagdollCollider: false);
            if (!_rb.isKinematic)
            {
                _rb.angularVelocity = Vector3.zero;
            }

            Quaternion uprightRotation = Quaternion.Euler(0f, currentRotationY, 0f);
            _rb.rotation = uprightRotation;

            // 래그돌 콜라이더에서 큰 로코모션 콜라이더로 기립 전환 시 바닥·벽 겹침을 해소한다.
            if (locomotionCollider != null && locomotionCollider.enabled)
            {
                Vector3 standPos = _rb.position;
                int obstacleMask = StandupStaticObstacleLayerMask | GroundLayer;
                bool hasOverlapBounds = false;
                Vector3 localCenter = Vector3.zero;
                Vector3 overlapHalfExtents = Vector3.zero;

                if (locomotionCollider is BoxCollider standBox)
                {
                    localCenter = Vector3.Scale(standBox.center, lossyScale);
                    overlapHalfExtents = Vector3.Scale(standBox.size * 0.5f, absScale);
                    hasOverlapBounds = true;
                }
                else if (locomotionCollider is CapsuleCollider standCapsule)
                {
                    float xzScale = Mathf.Max(absScale.x, absScale.z);
                    float r = standCapsule.radius * xzScale;
                    float h = Mathf.Max(standCapsule.height * absScale.y, r * 2f);
                    localCenter = Vector3.Scale(standCapsule.center, lossyScale);
                    overlapHalfExtents = new Vector3(r, h * 0.5f, r);
                    hasOverlapBounds = true;
                }

                if (hasOverlapBounds)
                {
                    Vector3 totalAdjustment = Vector3.zero;
                    for (int iter = 0; iter < MaxStandupDepenetrationIterations; iter++)
                    {
                        Vector3 worldCenter = standPos + uprightRotation * localCenter;
                        int hitCount = Physics.OverlapBoxNonAlloc(
                            worldCenter,
                            overlapHalfExtents,
                            _standupOverlapBuffer,
                            uprightRotation,
                            obstacleMask,
                            QueryTriggerInteraction.Ignore);

                        Vector3 iterOffset = Vector3.zero;
                        for (int i = 0; i < hitCount; i++)
                        {
                            Collider other = _standupOverlapBuffer[i];
                            if (other == null || other.transform.IsChildOf(transform)) continue;

                            if (Physics.ComputePenetration(
                                locomotionCollider,
                                standPos,
                                uprightRotation,
                                other,
                                other.transform.position,
                                other.transform.rotation,
                                out Vector3 sepDir,
                                out float sepDist) && sepDist > 0.0001f)
                            {
                                iterOffset += sepDir * sepDist;
                            }
                        }

                        if (iterOffset.sqrMagnitude <= 0.000001f) break;
                        standPos += iterOffset;
                        totalAdjustment += iterOffset;
                    }

                    if (totalAdjustment.sqrMagnitude > 0.000001f)
                    {
                        _rb.position = standPos;
                        transform.position = standPos;
                    }
                }
            }

            OnRagdollStateChanged(false);
        }
        else if (!_rb.isKinematic && _rb.angularVelocity.sqrMagnitude > 0f)
        {
            _rb.angularVelocity = Vector3.zero;
        }

        bool isOnStandableGround = !shouldRagdoll
            && !_isRagdollIdle
            && !rd.JumpRequested
            && _isGrounded
            && wasGroundedBeforeTick
            && hasStandableGround
            && standableGroundGap <= SlopeHoldMaxGap;
        _isSlopeHolding = isOnStandableGround;
        _rb.useGravity = !isOnStandableGround;
        _rb.linearDamping = isOnStandableGround ? 0f : RigidbodyLinearDamping;

        float moveAngle = Mathf.Atan2(inputDirection.x, inputDirection.z) * Mathf.Rad2Deg + rd.CameraYaw;

        if (isFiring || isMoving)
        {
            float targetAngle = isFiring ? rd.AimYaw : moveAngle;
            if (Mathf.Abs(Mathf.DeltaAngle(currentRotationY, targetAngle)) > RotationApplyThresholdDeg)
            {
                currentRotationY = Mathf.SmoothDampAngle(
                    currentRotationY,
                    targetAngle,
                    ref _turnSmoothVelocity,
                    RotationSmoothTime,
                    Mathf.Infinity,
                    delta);

                _rb.MoveRotation(Quaternion.Euler(0f, currentRotationY, 0f));
            }
            else
            {
                _turnSmoothVelocity = 0f;
            }
        }

        if (!_isRagdollIdle && !_rb.isKinematic)
        {
            Vector3 moveDirection = Vector3.zero;
            bool hasUpcomingRamp = false;
            Vector3 travelNormal = standableGroundNormal;

            if (isMoving)
            {
                moveDirection = (Quaternion.Euler(0f, moveAngle, 0f) * Vector3.forward).normalized;
                bool hasBlockedSlopeNormal = false;
                Vector3 firstBlockedOutDir = Vector3.zero;

                // 발밑이 등반 불가 급경사인 경우 오르막 방향 이동 성분을 제거한다.
                if (hasSteepGround)
                {
                    Vector3 outDir = new Vector3(steepGroundNormal.x, 0f, steepGroundNormal.z);
                    if (outDir.sqrMagnitude > 0.0001f)
                    {
                        outDir.Normalize();
                        float intoSlope = Vector3.Dot(moveDirection, outDir);
                        if (intoSlope < 0f)
                        {
                            moveDirection -= outDir * intoSlope;
                            firstBlockedOutDir = outDir;
                            hasBlockedSlopeNormal = true;
                        }
                    }
                }

                // 이동 방향 전방의 급경사 진입을 차단하고, 평지→완경사 진입 시 경사 법선을 선행 적용한다.
                float remainingDirMag = moveDirection.magnitude;
                if (remainingDirMag > 0.001f)
                {
                    Vector3 sweepDir = moveDirection / remainingDirMag;
                    float sweepDistance = remainingDirMag * moveSpeed * delta + SteepSlopeSweepSkin;
                    int sweepHitCount = 0;

                    if (_bodyCollider is BoxCollider boxCollider)
                    {
                        Vector3 halfExtents = Vector3.Scale(boxCollider.size * 0.5f, absScale);
                        Vector3 sweepHalfExtents = new Vector3(
                            Mathf.Max(0.01f, halfExtents.x - 0.005f),
                            Mathf.Max(0.01f, halfExtents.y - 0.01f),
                            Mathf.Max(0.01f, halfExtents.z - 0.005f));
                        Vector3 localCenter = Vector3.Scale(boxCollider.center, lossyScale);
                        Vector3 sweepOrigin = _rb.position + _rb.rotation * localCenter;
                        sweepHitCount = Physics.BoxCastNonAlloc(
                            sweepOrigin,
                            sweepHalfExtents,
                            sweepDir,
                            _slopeSweepHits,
                            _rb.rotation,
                            sweepDistance,
                            GroundLayer,
                            QueryTriggerInteraction.Ignore);
                    }
                    else if (_bodyCollider is CapsuleCollider capsuleCollider)
                    {
                        float xzScale = Mathf.Max(absScale.x, absScale.z);
                        float scaledRadius = capsuleCollider.radius * xzScale;
                        float scaledHeight = Mathf.Max(capsuleCollider.height * absScale.y, scaledRadius * 2f);
                        float sweepRadius = Mathf.Max(0.01f, scaledRadius - 0.005f);
                        float halfSegment = Mathf.Max(0f, scaledHeight * 0.5f - scaledRadius);
                        Vector3 localCenter = Vector3.Scale(capsuleCollider.center, lossyScale);
                        Vector3 p1 = _rb.position + _rb.rotation * (localCenter + Vector3.up * halfSegment);
                        Vector3 p2 = _rb.position + _rb.rotation * (localCenter - Vector3.up * halfSegment);
                        sweepHitCount = Physics.CapsuleCastNonAlloc(
                            p1,
                            p2,
                            sweepRadius,
                            sweepDir,
                            _slopeSweepHits,
                            sweepDistance,
                            GroundLayer,
                            QueryTriggerInteraction.Ignore);
                    }

                    float closestUpcomingRampDist = float.MaxValue;
                    for (int i = 0; i < sweepHitCount; i++)
                    {
                        RaycastHit hit = _slopeSweepHits[i];
                        if (hit.collider == null || hit.transform == null || hit.transform.IsChildOf(transform)) continue;
                        if (hit.normal.y <= SteepSlopeMinNormalY) continue;

                        float hitSlopeAngle = Vector3.Angle(hit.normal, Vector3.up);
                        Vector3 outDir = new Vector3(hit.normal.x, 0f, hit.normal.z);
                        if (outDir.sqrMagnitude <= 0.0001f) continue;

                        outDir.Normalize();
                        float intoSlope = Vector3.Dot(moveDirection, outDir);
                        if (intoSlope >= 0f) continue;

                        if (hitSlopeAngle > slopeAngleLimit)
                        {
                            if (hasBlockedSlopeNormal && Vector3.Dot(firstBlockedOutDir, outDir) < 0.99f)
                            {
                                moveDirection = Vector3.zero;
                                break;
                            }

                            moveDirection -= outDir * intoSlope;
                            firstBlockedOutDir = outDir;
                            hasBlockedSlopeNormal = true;
                        }
                        else if (isOnStandableGround
                            && hitSlopeAngle > 1f
                            && hit.normal.y < travelNormal.y
                            && hit.distance < closestUpcomingRampDist)
                        {
                            closestUpcomingRampDist = hit.distance;
                            travelNormal = hit.normal;
                            hasUpcomingRamp = true;
                        }
                    }
                }
            }

            if (isOnStandableGround)
            {
                Vector3 targetVelocity = Vector3.zero;
                if (isMoving && moveDirection.sqrMagnitude > 0.0001f)
                {
                    Vector3 slopeDir = Vector3.ProjectOnPlane(moveDirection, travelNormal);
                    if (slopeDir.sqrMagnitude > 0.0001f)
                    {
                        slopeDir.Normalize();
                    }
                    else
                    {
                        slopeDir = moveDirection.normalized;
                    }

                    float moveStrength = Mathf.Min(1f, moveDirection.magnitude);
                    targetVelocity = slopeDir * (moveSpeed * moveStrength);
                    horizontalVelocity = moveDirection * moveSpeed;
                }

                if (standableGroundGap > GroundSnapGapThreshold && !hasUpcomingRamp)
                {
                    float snapSpeed = Mathf.Min(standableGroundGap / delta, GroundSnapMaxSpeed);
                    targetVelocity.y -= snapSpeed;
                }

                _rb.linearVelocity = targetVelocity;
            }
            else
            {
                Vector3 currentVel = _rb.linearVelocity;
                Vector3 currentHoriz = new Vector3(currentVel.x, 0f, currentVel.z);

                if (hasSteepGround)
                {
                    Vector3 outDir = new Vector3(steepGroundNormal.x, 0f, steepGroundNormal.z);
                    if (outDir.sqrMagnitude > 0.0001f)
                    {
                        outDir.Normalize();
                        float velIntoSlope = Vector3.Dot(currentHoriz, outDir);
                        if (velIntoSlope < 0f)
                        {
                            currentHoriz -= outDir * velIntoSlope;
                        }
                    }
                }

                if (isMoving && moveDirection.sqrMagnitude > 0.0001f)
                {
                    float dirMag = moveDirection.magnitude;
                    float desiredSpeed = moveSpeed * Mathf.Min(1f, dirMag);
                    Vector3 desiredDir = moveDirection / dirMag;
                    float currentAlongMove = Vector3.Dot(currentHoriz, desiredDir);
                    float finalSpeed = !hasSteepGround && currentAlongMove > desiredSpeed
                        ? currentAlongMove
                        : desiredSpeed;
                    Vector3 targetHoriz = desiredDir * finalSpeed;
                    _rb.linearVelocity = new Vector3(targetHoriz.x, currentVel.y, targetHoriz.z);
                    horizontalVelocity = moveDirection * moveSpeed;
                }
                else if (hasSteepGround)
                {
                    _rb.linearVelocity = new Vector3(currentHoriz.x, currentVel.y, currentHoriz.z);
                }
            }
        }

        if (rd.JumpRequested && _isGrounded && !_rb.isKinematic)
        {
            Vector3 preJumpVel = _rb.linearVelocity;
            if (!Mathf.Approximately(preJumpVel.y, 0f))
            {
                _rb.linearVelocity = new Vector3(preJumpVel.x, 0f, preJumpVel.z);
            }

            Vector3 jumpImpulse = Vector3.up * JumpForce;
            Vector3 tickDisplacement = currentTickPosition - _lastTickPosition;
            tickDisplacement.y = 0f;
            if (tickDisplacement.sqrMagnitude > DirectionalJumpThresholdSqr && DirectionalJumpForce > 0f)
            {
                jumpImpulse += tickDisplacement.normalized * DirectionalJumpForce;
            }

            _rb.AddForce(jumpImpulse, ForceMode.Impulse);
            _isGrounded = false;
            _wasGrounded = false;
            _EplayerState = EPlayerState.Air;
            _propAnim?.SetJumpState(true, true);
            OnJumped();
        }

        _planarVelocity = horizontalVelocity;
        _currentPlanarSpeed = new Vector2(horizontalVelocity.x, horizontalVelocity.z).magnitude;
        _lastTickPosition = currentTickPosition;
    }

    /// <summary>서버에서 전송된 권위 상태 <paramref name="rd"/>로 <see cref="Rigidbody"/>와 이동 상태를 강제 덮어쓴다.</summary>
    [Reconcile]
    private void PerformReconcile(PlayerReconcileData rd, Channel channel = Channel.Unreliable)
    {
        if (_rb == null) return;

        // 사망 직후 지연 도착한 사망 이전 틱의 Reconcile은 무시하여 자세 롤백과 떨림을 방지한다.
        if (IsDead && !rd.IsDead) return;

        _isDead = rd.IsDead;
        if (_isDead)
        {
            _hasReceivedDeadReconcile = true;
            _EplayerState = EPlayerState.Die;
        }

        _isRagdollIdle = rd.IsRagdollIdle || _isDead;
        bool isRagdollPhysics = _isDead || _isRagdollIdle;
        _isSlopeHolding = !isRagdollPhysics && rd.IsSlopeHolding;
        _rb.useGravity = !_isSlopeHolding;
        _rb.linearDamping = _isSlopeHolding ? 0f : RigidbodyLinearDamping;
        _rb.constraints = isRagdollPhysics
            ? RigidbodyConstraints.None
            : RigidbodyConstraints.FreezeRotation;
        ApplyColliderState(isRagdollPhysics);

        transform.SetPositionAndRotation(rd.Position, rd.Rotation);
        _rb.position = rd.Position;
        _rb.rotation = rd.Rotation;
        if (!_rb.isKinematic)
        {
            _rb.linearVelocity = rd.Velocity;
            _rb.angularVelocity = isRagdollPhysics ? rd.AngularVelocity : Vector3.zero;
        }

        _isGrounded = rd.IsGrounded;
        _wasGrounded = rd.WasGrounded;
        _isFiring = !_isDead && rd.IsFiring;
        _turnSmoothVelocity = rd.TurnSmoothVelocity;
        _planarVelocity = _isDead ? Vector3.zero : rd.PlanarVelocity;
        _currentPlanarSpeed = _isDead ? 0f : rd.PlanarSpeed;
        _appliedMoveSpeed = rd.AppliedMoveSpeed;
        _hasAppliedMoveSpeed = true;
        _lastTickPosition = rd.LastTickPosition;
    }

    // ***************************************************************
    // Network RPCs
    // ***************************************************************

    /// <summary>소유자 클라이언트의 목표 상하 조준 각도를 서버 <see cref="_syncedAimPitch"/>에 반영한다.</summary>
    [ServerRpc]
    private void SetAimPitchServerRpc(float pitch, Channel channel = Channel.Unreliable)
    {
        if (IsDead) return;
        _syncedAimPitch.Value = Mathf.Clamp(pitch, minAimPitch, maxAimPitch);
    }

    /// <summary>원격 관전자 클라이언트에서 이 프롭의 3D 착지 사운드를 재생한다.</summary>
    [ObserversRpc(ExcludeOwner = true)]
    private void PlayLandingSoundObserversRpc()
    {
        if (IsDead) return;
        _stepSound?.PlayLandingSound();
    }

    // ***************************************************************
    // Event Handlers
    // ***************************************************************

    /// <summary>사망 연출 이벤트 수신 시 HideMode 래그돌과 피격 방향 임펄스를 적용한다.</summary>
    private void HandleDeathEffectsTriggered(DamageHitInfo hitInfo)
    {
        EnterDeathRagdoll(in hitInfo, applyImpulse: true);
    }

    /// <summary><see cref="PlayerHealth"/>의 사망 상태 동기화 변경에 따라 래그돌 진입 또는 원복을 처리한다.</summary>
    private void HandleDeadStateChanged(bool isDead)
    {
        if (isDead)
        {
            EnterDeathRagdoll(default, applyImpulse: false);
        }
        else
        {
            ResetDeathState();
        }
    }

    // ***************************************************************
    // Helpers
    // ***************************************************************

    /// <summary>래그돌 여부에 따라 로코모션·래그돌 콜라이더 활성화 상태와 물리 머티리얼을 전환한다.</summary>
    private void ApplyColliderState(bool useRagdollCollider)
    {
        bool hasSeparateRagdoll = locomotionCollider != null
            && ragdollCollider != null
            && ragdollCollider != locomotionCollider;

        if (hasSeparateRagdoll)
        {
            if (locomotionCollider.enabled == useRagdollCollider)
            {
                locomotionCollider.enabled = !useRagdollCollider;
            }

            if (ragdollCollider.enabled != useRagdollCollider)
            {
                ragdollCollider.enabled = useRagdollCollider;
            }
        }

        PhysicsMaterial moveMaterial = propData != null ? propData.MovementPhysicsMaterial : null;
        if (moveMaterial == null)
        {
            if (_fallbackMovePhysicsMaterial == null)
            {
                _fallbackMovePhysicsMaterial = new PhysicsMaterial("PropMoveFallback")
                {
                    dynamicFriction = 0f,
                    staticFriction = 0f,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Average
                };
            }
            moveMaterial = _fallbackMovePhysicsMaterial;
        }

        if (hasSeparateRagdoll)
        {
            if (locomotionCollider.sharedMaterial != moveMaterial)
            {
                locomotionCollider.sharedMaterial = moveMaterial;
            }

            if (ragdollCollider.sharedMaterial != _ragdollPhysicsMaterial)
            {
                ragdollCollider.sharedMaterial = _ragdollPhysicsMaterial;
            }
        }
        else if (_bodyCollider != null)
        {
            PhysicsMaterial target = useRagdollCollider ? _ragdollPhysicsMaterial : moveMaterial;
            if (_bodyCollider.sharedMaterial != target)
            {
                _bodyCollider.sharedMaterial = target;
            }
        }
    }
}
