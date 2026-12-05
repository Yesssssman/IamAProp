using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

/// <summary>소유자 및 원격 프록시의 무기 장착, 재장전, 총기 프레임 동기화를 담당하는 플레이어 애니메이터.</summary>
[RequireComponent(typeof(PlayerController))]
[RequireComponent(typeof(PlayerWeaponInventory))]
public class PlayerAnim : PropAnimBase
{
    // ***************************************************************
    // Constants
    // ***************************************************************

    private const float DefaultHandShotFrames = 17f; // 손 발사 클립 기본 총 프레임 수
    private const float DefaultWeaponShotFrames = 9f; // 총기 발사 클립 기본 총 프레임 수

    // ***************************************************************
    // Fields
    // ***************************************************************

    /// <summary>로컬 소유자 탄피 오브젝트 풀의 최대 크기.</summary>
    [Header("탄피 풀 설정")]
    [Min(1)]
    [SerializeField] private int casingPoolSize = 30;

    /// <summary>무기 보유 현황과 현재 장착 상태를 제공하는 인벤토리 컴포넌트.</summary>
    private PlayerWeaponInventory _weaponInventory;

    /// <summary>서버 피격 이벤트와 사망 상태를 조회하는 체력 컴포넌트.</summary>
    private PlayerHealth _playerHealth;

    /// <summary>몸통 애니메이션 이벤트의 이동/점프 사운드를 제어하는 컴포넌트.</summary>
    private StepSoundTest _stepSound;

    /// <summary>이 오브젝트에 마지막으로 적용된 장착 무기 스냅샷.</summary>
    private EquippedWeaponState _appliedEquippedState;

    /// <summary>최초 1회 장착 무기 동기화가 적용되었는지 여부.</summary>
    private bool _hasAppliedEquippedState;

    /// <summary>소유자 클라이언트의 예측 탄약 수를 제공하는 무기 컨트롤러 컴포넌트.</summary>
    private PlayerWeaponController _weaponController;

    /// <summary>현재 적용된 무기의 <see cref="WeaponDataSO"/> 에셋.</summary>
    private WeaponDataSO _appliedWeaponData;

    /// <summary>현재 오른손에 장착된 무기의 <see cref="Animator"/> 컴포넌트.</summary>
    private Animator _weaponAnimator;

    /// <summary>현재 장착 무기 애니메이터에 전용 <c>Draw</c> 상태가 존재하는지 여부.</summary>
    private bool _hasWeaponDrawState;

    /// <summary>현재 오른손에 장착된 무기 인스턴스.</summary>
    private GameObject _currentWeaponObject;

    /// <summary>현재 장착 무기 인스턴스의 <see cref="GunScript"/>. 총기가 아니면 null.</summary>
    private GunScript _currentGun;

    /// <summary>현재 장착 무기 프리팹의 1인칭 정조준 기준 앵커 트랜스폼.</summary>
    private Transform _currentAdsCameraAnchor;

    /// <summary>현재 장착 무기 프리팹의 총구 기준 트랜스폼.</summary>
    private Transform _currentMuzzlePoint;

    /// <summary>현재 장착 무기 프리팹의 탄피 배출 기준 트랜스폼.</summary>
    private Transform _currentCasingEjectPoint;

    /// <summary>화염방사기 연료통 등 등뒤 부착물을 달 몸통 소켓(<c>Chest</c> 본).</summary>
    private Transform _backAttachmentSocket;

    /// <summary>현재 등뒤 소켓에 장착된 연료통/백팩 인스턴스.</summary>
    private GameObject _currentBackAttachment;

    /// <summary>현재 장착 화염방사기 총구(<c>MuzzlePoint</c>)에 생성된 화염 파티클 시스템.</summary>
    private ParticleSystem _currentFlameStreamVfx;

    /// <summary>현재 화염 스트림 파티클이 분사 활성 상태인지 여부.</summary>
    private bool _isFlameStreamActive;

    /// <summary>로컬 소유자 화면에서만 재사용하는 물리 탄피 링 버퍼 풀.</summary>
    private EjectedCasing[] _casingPool;

    /// <summary>현재 <see cref="_casingPool"/>을 프리워밍한 원본 탄피 프리팹.</summary>
    private EjectedCasing _casingPoolPrefab;

    /// <summary>다음 탄피를 꺼낼 <see cref="_casingPool"/> 링 버퍼 인덱스.</summary>
    private int _casingPoolCursor;

    /// <summary>무기 교체 애니메이션 진입 직후 <c>isWeaponSwap</c>을 초기화하기 위한 대기 플래그.</summary>
    private bool _pendingWeaponSwapReset;

    /// <summary>재장전 애니메이션 진입 직후 <c>isReload</c>를 초기화하기 위한 대기 플래그.</summary>
    private bool _pendingReloadReset;

    /// <summary>사망 HideMode 포즈와 애니메이터 비활성화가 적용된 상태인지 여부.</summary>
    private bool _isDeadVisualApplied;

    /// <summary>손 오버라이드 컨트롤러 갱신에 재사용하는 클립 매핑 버퍼.</summary>
    private readonly List<KeyValuePair<AnimationClip, AnimationClip>> _handOverrideBuffer = new(16);

    /// <summary>단검 드로우 애니메이션 상태(<c>Knife_Draw</c>) 해시.</summary>
    private static readonly int KnifeDrawState = Animator.StringToHash("Knife_Draw");

    /// <summary>권총 드로우 애니메이션 상태(<c>M1911_Draw</c>) 해시.</summary>
    private static readonly int M1911DrawState = Animator.StringToHash("M1911_Draw");

    /// <summary>소총 드로우 애니메이션 상태(<c>AK_Draw</c>) 해시.</summary>
    private static readonly int AkDrawState = Animator.StringToHash("AK_Draw");

    /// <summary>수류탄 드로우 애니메이션 상태(<c>Grenade_Draw</c>) 해시.</summary>
    private static readonly int GrenadeDrawState = Animator.StringToHash("Grenade_Draw");

    /// <summary>수류탄 투척 애니메이션 상태(<c>Grenade_Throw</c>) 해시.</summary>
    private static readonly int GrenadeThrowState = Animator.StringToHash("Grenade_Throw");

    /// <summary>손 애니메이터 수류탄 조준 홀드 파라미터(<c>isGrenadeAiming</c>) 해시.</summary>
    private static readonly int IsGrenadeAimingParam = Animator.StringToHash("isGrenadeAiming");

    /// <summary>단검 1타 공격 애니메이션 상태(<c>Knife_Swing</c>) 해시.</summary>
    private static readonly int KnifeSwingState = Animator.StringToHash("Knife_Swing");

    /// <summary>단검 2타 공격 애니메이션 상태(<c>Knife_Swing2</c>) 해시.</summary>
    private static readonly int KnifeSwing2State = Animator.StringToHash("Knife_Swing2");

    /// <summary>단검 우클릭 찌르기 공격 애니메이션 상태(<c>Knife_Stab</c>) 해시.</summary>
    private static readonly int KnifeStabState = Animator.StringToHash("Knife_Stab");

    /// <summary>권총 발사 애니메이션 상태(<c>M1911_Shot</c>) 해시.</summary>
    private static readonly int M1911ShotState = Animator.StringToHash("M1911_Shot");

    /// <summary>소총 발사 애니메이션 상태(<c>AK_Shot</c>) 해시.</summary>
    private static readonly int AkShotState = Animator.StringToHash("AK_Shot");

    /// <summary>권총 재장전 애니메이션 상태(<c>M1911_Reload</c>) 해시.</summary>
    private static readonly int M1911ReloadState = Animator.StringToHash("M1911_Reload");

    /// <summary>소총 재장전 애니메이션 상태(<c>AK_Reload</c>) 해시.</summary>
    private static readonly int AkReloadState = Animator.StringToHash("AK_Reload");

    /// <summary>샷건 1발 장전 시작 애니메이션 상태(<c>Shotgun_Reload_Start</c>) 해시.</summary>
    private static readonly int ShotgunReloadStartState = Animator.StringToHash("Shotgun_Reload_Start");

    /// <summary>샷건 1발 장전 반복 애니메이션 상태(<c>Shotgun_Reload_Loop</c>) 해시.</summary>
    private static readonly int ShotgunReloadLoopState = Animator.StringToHash("Shotgun_Reload_Loop");

    /// <summary>샷건 1발 장전 마무리 애니메이션 상태(<c>Shotgun_Reload_Finish</c>) 해시.</summary>
    private static readonly int ShotgunReloadFinishState = Animator.StringToHash("Shotgun_Reload_Finish");

    /// <summary>손 애니메이터 1발 장전 모드 파라미터(<c>useShellReload</c>) 해시.</summary>
    private static readonly int UseShellReloadParam = Animator.StringToHash("useShellReload");

    /// <summary>손 애니메이터 1발 장전 루프 유지 파라미터(<c>isReloadingLoop</c>) 해시.</summary>
    private static readonly int IsReloadingLoopParam = Animator.StringToHash("isReloadingLoop");

    /// <summary>총기 기본 대기 애니메이션 상태(<c>Idle</c>) 해시.</summary>
    private static readonly int WeaponIdleState = Animator.StringToHash("Idle");

    /// <summary>총기 발사 애니메이션 상태(<c>Shot</c>) 해시.</summary>
    private static readonly int WeaponShotState = Animator.StringToHash("Shot");

    /// <summary>총기 재장전 애니메이션 상태(<c>Reload</c>) 해시.</summary>
    private static readonly int WeaponReloadState = Animator.StringToHash("Reload");

    /// <summary>총기 드로우 애니메이션 상태(<c>Draw</c>) 해시.</summary>
    private static readonly int WeaponDrawState = Animator.StringToHash("Draw");

    /// <summary>총기 1발 장전 시작 애니메이션 상태(<c>ReloadStart</c>) 해시.</summary>
    private static readonly int WeaponReloadStartState = Animator.StringToHash("ReloadStart");

    /// <summary>총기 1발 장전 반복 애니메이션 상태(<c>ReloadLoop</c>) 해시.</summary>
    private static readonly int WeaponReloadLoopState = Animator.StringToHash("ReloadLoop");

    /// <summary>총기 1발 장전 마무리 애니메이션 상태(<c>ReloadFinish</c>) 해시.</summary>
    private static readonly int WeaponReloadFinishState = Animator.StringToHash("ReloadFinish");

    // ***************************************************************
    // Properties
    // ***************************************************************

    /// <inheritdoc/>
    public override EWeaponType CurrentWeaponType =>
        _weaponInventory != null ? (EWeaponType)_weaponInventory.ActiveSlot : EWeaponType.Hide;

    /// <inheritdoc/>
    public override bool IsSwappingWeapon
    {
        get
        {
            if (_pendingWeaponSwapReset) return true;
            if (handAnimator == null) return false;

            int currentHash = handAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash;
            int nextHash = handAnimator.IsInTransition(0) ? handAnimator.GetNextAnimatorStateInfo(0).shortNameHash : 0;
            return currentHash == KnifeDrawState || currentHash == M1911DrawState || currentHash == AkDrawState || currentHash == GrenadeDrawState
                || nextHash == KnifeDrawState || nextHash == M1911DrawState || nextHash == AkDrawState || nextHash == GrenadeDrawState;
        }
    }

    /// <summary>손 애니메이터가 현재 장착 무기의 재장전 상태를 재생 중이거나 진입 전이 중인지 여부.</summary>
    public bool IsReloadAnimationActive
    {
        get
        {
            if (handAnimator == null || _weaponInventory == null || _appliedWeaponData == null || !_appliedWeaponData.UsesAmmo)
            {
                return false;
            }

            int activeHash = handAnimator.IsInTransition(0)
                ? handAnimator.GetNextAnimatorStateInfo(0).shortNameHash
                : handAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash;

            if (_appliedWeaponData.IsShellReload)
            {
                return activeHash == ShotgunReloadStartState
                    || activeHash == ShotgunReloadLoopState
                    || activeHash == ShotgunReloadFinishState;
            }

            int expectedHash = _weaponInventory.ActiveSlot switch
            {
                EWeaponSlotType.Secondary => M1911ReloadState,
                EWeaponSlotType.Primary => AkReloadState,
                _ => 0
            };
            return expectedHash != 0 && activeHash == expectedHash;
        }
    }

    /// <summary>샷건 1발 장전 중단 요청 후 루프가 끝나 사격 가능한 상태에 도달했는지 여부.</summary>
    public bool CanFireAfterShellReloadCancel
    {
        get
        {
            if (handAnimator == null) return true;
            if (_pendingReloadReset) return false;

            int currentHash = handAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash;
            int nextHash = handAnimator.IsInTransition(0) ? handAnimator.GetNextAnimatorStateInfo(0).shortNameHash : 0;
            bool inStartOrLoop = currentHash == ShotgunReloadStartState
                || currentHash == ShotgunReloadLoopState
                || nextHash == ShotgunReloadStartState
                || nextHash == ShotgunReloadLoopState;
            return !inStartOrLoop;
        }
    }

    /// <summary>손 애니메이터가 현재 장착 무기의 드로우 상태를 재생 중인지 여부.</summary>
    public bool IsDrawAnimationActive
    {
        get
        {
            if (handAnimator == null || _weaponInventory == null || _appliedWeaponData == null || !_appliedWeaponData.UsesAmmo)
            {
                return false;
            }

            int expectedHash = _weaponInventory.ActiveSlot switch
            {
                EWeaponSlotType.Secondary => M1911DrawState,
                EWeaponSlotType.Primary => AkDrawState,
                _ => 0
            };
            if (expectedHash == 0) return false;

            return !handAnimator.IsInTransition(0)
                && handAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash == expectedHash;
        }
    }

    /// <summary>현재 장착된 무기 인스턴스 오브젝트.</summary>
    public GameObject CurrentWeaponObject => _currentWeaponObject;

    /// <summary>현재 장착된 무기의 1인칭 정조준 기준 앵커(<c>AdsCameraAnchor</c>) 트랜스폼.</summary>
    public Transform CurrentAdsCameraAnchor => _currentAdsCameraAnchor;

    /// <summary>현재 장착된 무기의 총구(<c>MuzzlePoint</c>) 트랜스폼.</summary>
    public Transform CurrentMuzzlePoint => _currentMuzzlePoint;

    /// <summary>현재 등뒤 소켓에 장착된 연료통 등 백팩 인스턴스.</summary>
    public GameObject CurrentBackAttachment => _currentBackAttachment;

    // ***************************************************************
    // MonoBehaviour
    // ***************************************************************

    protected override void Awake()
    {
        base.Awake();
        _weaponInventory = GetComponent<PlayerWeaponInventory>();
        _weaponController = GetComponent<PlayerWeaponController>();
        _playerHealth = GetComponent<PlayerHealth>();
        _stepSound = bodyAnimator != null
            ? bodyAnimator.GetComponent<StepSoundTest>()
            : GetComponentInChildren<StepSoundTest>(true);

        if (bodyAnimator != null)
        {
            if (bodyAnimator.isHuman)
            {
                _backAttachmentSocket = bodyAnimator.GetBoneTransform(HumanBodyBones.Chest);
                if (_backAttachmentSocket == null)
                {
                    _backAttachmentSocket = bodyAnimator.GetBoneTransform(HumanBodyBones.Spine);
                }
            }

            if (_backAttachmentSocket == null)
            {
                Transform handsRoot = handScript != null ? handScript.transform : null;
                foreach (Transform child in bodyAnimator.GetComponentsInChildren<Transform>(true))
                {
                    if (child == bodyAnimator.transform) continue;
                    if (handsRoot != null && (child == handsRoot || child.IsChildOf(handsRoot))) continue;
                    if (child.name == "Chest")
                    {
                        _backAttachmentSocket = child;
                        break;
                    }
                    if (_backAttachmentSocket == null && child.name == "Spine")
                    {
                        _backAttachmentSocket = child;
                    }
                }
            }
        }
    }

    protected override void Update()
    {
        base.Update();

        if (!IsSpawned || bodyAnimator == null || _propEntity == null || handAnimator == null) return;
        if (_isDeadVisualApplied || _propEntity.IsDead || !bodyAnimator.enabled || !handAnimator.enabled) return;

        int currentHash = handAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash;
        int nextHash = handAnimator.IsInTransition(0) ? handAnimator.GetNextAnimatorStateInfo(0).shortNameHash : 0;

        // 드로우 애니메이션 진입이 확인되면 플래그를 내려 반복 전이를 방지한다.
        if (_pendingWeaponSwapReset
            && (currentHash == KnifeDrawState || currentHash == M1911DrawState || currentHash == AkDrawState || currentHash == GrenadeDrawState
                || nextHash == KnifeDrawState || nextHash == M1911DrawState || nextHash == AkDrawState || nextHash == GrenadeDrawState))
        {
            handAnimator.SetBool(IsWeaponSwap, false);
            if (IsOwner)
            {
                bodyAnimator.SetBool(IsWeaponSwap, false);
            }
            _pendingWeaponSwapReset = false;
        }

        // 재장전 애니메이션 진입이 확인되면 플래그를 내려 반복 전이를 방지한다.
        if (_pendingReloadReset
            && (currentHash == M1911ReloadState || currentHash == AkReloadState || currentHash == ShotgunReloadStartState
                || nextHash == M1911ReloadState || nextHash == AkReloadState || nextHash == ShotgunReloadStartState))
        {
            handAnimator.SetBool(IsReload, false);
            if (IsOwner)
            {
                bodyAnimator.SetBool(IsReload, false);
            }
            _pendingReloadReset = false;
        }

        // 샷건 1발 장전 구간을 벗어나면 왼손 산탄 오브젝트가 남아 있지 않도록 숨긴다.
        if (_appliedWeaponData != null
            && _appliedWeaponData.IsShellReload
            && currentHash != ShotgunReloadStartState
            && currentHash != ShotgunReloadLoopState
            && nextHash != ShotgunReloadStartState
            && nextHash != ShotgunReloadLoopState)
        {
            HideLeftHandItem();
        }

        // 손 애니메이터의 발사, 재장전 및 드로우 프레임에 맞춰 총기 애니메이터를 동기화한다.
        if (_weaponAnimator == null || _weaponAnimator.runtimeAnimatorController == null) return;

        bool useNextState = nextHash == M1911ShotState
            || nextHash == AkShotState
            || nextHash == M1911ReloadState
            || nextHash == AkReloadState
            || nextHash == ShotgunReloadStartState
            || nextHash == ShotgunReloadLoopState
            || nextHash == ShotgunReloadFinishState
            || nextHash == M1911DrawState
            || nextHash == AkDrawState;
        AnimatorStateInfo activeHandState = useNextState
            ? handAnimator.GetNextAnimatorStateInfo(0)
            : handAnimator.GetCurrentAnimatorStateInfo(0);
        int activeHash = activeHandState.shortNameHash;

        if (activeHash == M1911ShotState || activeHash == AkShotState)
        {
            bool isExitingShot = !useNextState && handAnimator.IsInTransition(0);
            float normalizedTime = isExitingShot ? 1f : Mathf.Clamp01(activeHandState.normalizedTime);
            float handShotFrames = _appliedWeaponData != null && _appliedWeaponData.HandShotFrames > 0f
                ? _appliedWeaponData.HandShotFrames
                : DefaultHandShotFrames;
            float weaponShotFrames = _appliedWeaponData != null && _appliedWeaponData.WeaponShotFrames > 0f
                ? _appliedWeaponData.WeaponShotFrames
                : DefaultWeaponShotFrames;
            float handFrame = normalizedTime * handShotFrames;
            if (handFrame < weaponShotFrames)
            {
                _weaponAnimator.SetBool(IsAttack, true);
                _weaponAnimator.SetBool(IsReload, false);
                _weaponAnimator.Play(WeaponShotState, 0, handFrame / weaponShotFrames);
            }
            else
            {
                _weaponAnimator.SetBool(IsAttack, false);
                _weaponAnimator.Play(WeaponIdleState, 0, 0f);
            }
            return;
        }

        if (_appliedWeaponData != null
            && (activeHash == M1911ReloadState || activeHash == AkReloadState)
            && _appliedWeaponData.HandReloadTotalFrames > 0f
            && _appliedWeaponData.WeaponReloadTotalFrames > 0f)
        {
            float handFrame = Mathf.Clamp01(activeHandState.normalizedTime) * _appliedWeaponData.HandReloadTotalFrames;
            float weaponFrame = handFrame - _appliedWeaponData.WeaponReloadStartFrame;
            if (weaponFrame >= 0f && weaponFrame < _appliedWeaponData.WeaponReloadTotalFrames)
            {
                _weaponAnimator.SetBool(IsReload, true);
                _weaponAnimator.SetBool(IsAttack, false);
                _weaponAnimator.Play(WeaponReloadState, 0, weaponFrame / _appliedWeaponData.WeaponReloadTotalFrames);
            }
            else
            {
                _weaponAnimator.SetBool(IsReload, false);
                _weaponAnimator.Play(WeaponIdleState, 0, 0f);
            }
            return;
        }

        if (activeHash == ShotgunReloadStartState
            || activeHash == ShotgunReloadLoopState
            || activeHash == ShotgunReloadFinishState)
        {
            int weaponState = activeHash == ShotgunReloadStartState
                ? WeaponReloadStartState
                : (activeHash == ShotgunReloadLoopState ? WeaponReloadLoopState : WeaponReloadFinishState);
            float normalizedTime = activeHash == ShotgunReloadLoopState
                ? Mathf.Repeat(activeHandState.normalizedTime, 1f)
                : Mathf.Clamp01(activeHandState.normalizedTime);
            _weaponAnimator.SetBool(IsAttack, false);
            _weaponAnimator.SetBool(IsReload, true);
            if (_weaponAnimator.HasState(0, weaponState))
            {
                _weaponAnimator.Play(weaponState, 0, normalizedTime);
            }
            return;
        }

        if (_appliedWeaponData != null
            && (activeHash == M1911DrawState || activeHash == AkDrawState)
            && _appliedWeaponData.HandDrawTotalFrames > 0f
            && _appliedWeaponData.WeaponDrawTotalFrames > 0f)
        {
            float handFrame = Mathf.Clamp01(activeHandState.normalizedTime) * _appliedWeaponData.HandDrawTotalFrames;
            float weaponFrame = handFrame - _appliedWeaponData.WeaponDrawStartFrame;
            if (weaponFrame >= 0f && weaponFrame < _appliedWeaponData.WeaponDrawTotalFrames)
            {
                int drawState = _hasWeaponDrawState ? WeaponDrawState : WeaponReloadState;
                _weaponAnimator.SetBool(IsReload, !_hasWeaponDrawState);
                _weaponAnimator.SetBool(IsAttack, false);
                _weaponAnimator.Play(drawState, 0, weaponFrame / _appliedWeaponData.WeaponDrawTotalFrames);
            }
            else
            {
                _weaponAnimator.SetBool(IsReload, false);
                _weaponAnimator.Play(WeaponIdleState, 0, 0f);
            }
            return;
        }

        _weaponAnimator.SetBool(IsAttack, false);
        _weaponAnimator.SetBool(IsReload, false);
        if (_weaponAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash != WeaponIdleState)
        {
            _weaponAnimator.Play(WeaponIdleState, 0, 0f);
        }
    }

    protected override void OnDestroy()
    {
        ClearLocalCasingPool();
        base.OnDestroy();
    }

    // ***************************************************************
    // NetworkBehaviour
    // ***************************************************************

    public override void OnStartServer()
    {
        if (_playerHealth != null)
        {
            _playerHealth.OnDamaged += HandleServerDamaged;
        }
    }

    public override void OnStopServer()
    {
        if (_playerHealth != null)
        {
            _playerHealth.OnDamaged -= HandleServerDamaged;
        }
    }

    public override void OnStartNetwork()
    {
        if (_weaponInventory != null)
        {
            _weaponInventory.OnEquippedWeaponChanged += HandleEquippedWeaponChanged;
            HandleEquippedWeaponChanged(_weaponInventory.EquippedState);
        }

        if (_playerHealth != null && _playerHealth.IsDead)
        {
            EnterDeathHidePose();
        }
    }

    public override void OnStopNetwork()
    {
        if (_weaponInventory != null)
        {
            _weaponInventory.OnEquippedWeaponChanged -= HandleEquippedWeaponChanged;
        }

        _hasAppliedEquippedState = false;
        _appliedEquippedState = default;
        _appliedWeaponData = null;
        _isDeadVisualApplied = false;
    }

    public override void OnStartClient()
    {
        if (IsOwner && _appliedWeaponData != null && _appliedWeaponData.CasingPrefab != null)
        {
            EnsureLocalCasingPool(_appliedWeaponData.CasingPrefab);
        }
    }

    public override void OnStopClient()
    {
        ClearLocalCasingPool();
    }

    // ***************************************************************
    // Public Control API
    // ***************************************************************

    /// <inheritdoc/>
    public override void SetAttackState(bool attacking)
    {
        if (!IsOwner || bodyAnimator == null || !bodyAnimator.enabled) return;
        if (_playerHealth != null && _playerHealth.IsDead) return;

        bool canAttack = attacking && CurrentWeaponType != EWeaponType.Hide;
        bodyAnimator.SetBool(IsAttack, canAttack);

        if (handAnimator != null && handAnimator.enabled)
        {
            handAnimator.SetBool(IsAttack, canAttack);
        }

        if (_weaponAnimator != null && _weaponAnimator.runtimeAnimatorController != null)
        {
            _weaponAnimator.SetBool(IsAttack, canAttack);
        }
    }

    /// <inheritdoc/>
    public override void TriggerAttack(int attackVariant = 0)
    {
        if (handAnimator == null || !handAnimator.enabled || _weaponInventory == null) return;
        if (_playerHealth != null && _playerHealth.IsDead) return;
        if (_appliedWeaponData != null && _appliedWeaponData.IsFlameStream) return;

        EWeaponSlotType activeSlot = _weaponInventory.ActiveSlot;
        int shotState = activeSlot switch
        {
            EWeaponSlotType.Melee => attackVariant switch
            {
                1 => KnifeSwing2State,
                2 => KnifeStabState,
                _ => KnifeSwingState
            },
            EWeaponSlotType.Secondary => M1911ShotState,
            EWeaponSlotType.Primary => AkShotState,
            EWeaponSlotType.Throwable => GrenadeThrowState,
            _ => 0
        };
        if (shotState == 0) return;

        handAnimator.SetBool(IsAttack, false);
        if (activeSlot == EWeaponSlotType.Throwable)
        {
            handAnimator.SetBool(IsGrenadeAimingParam, false);
        }
        if (activeSlot == EWeaponSlotType.Melee)
        {
            handAnimator.CrossFadeInFixedTime(shotState, 0.05f, 0, 0f);
        }
        else if (handAnimator.HasState(0, shotState))
        {
            handAnimator.Play(shotState, 0, 0f);
        }

        if (_weaponAnimator != null && _weaponAnimator.runtimeAnimatorController != null)
        {
            _weaponAnimator.SetBool(IsAttack, true);
            _weaponAnimator.SetBool(IsReload, false);
            _weaponAnimator.Play(WeaponShotState, 0, 0f);
        }

        if (_currentGun != null)
        {
            // 남은 탄약 수는 소유자의 예측 값만 전달하고, 원격 프록시는 알리지 않는다.
            _currentGun.Fire(IsOwner && _weaponController != null ? _weaponController.CurrentAmmo : (int?)null);
        }
    }

    /// <summary>로컬 소유자 탄피 오브젝트 풀의 최대 크기.</summary>
    public int CasingPoolSize
    {
        get => casingPoolSize;
        set => casingPoolSize = Mathf.Max(1, value);
    }

    /// <summary>로컬 소유자 클라이언트에서만 현재 장착 무기의 <c>CasingEjectPoint</c>에서 물리 탄피 1개를 배출한다.</summary>
    public void EmitWeaponCasing()
    {
        if (!IsOwner || _isDeadVisualApplied || _currentCasingEjectPoint == null || _appliedWeaponData == null) return;

        EjectedCasing prefab = _appliedWeaponData.CasingPrefab;
        if (prefab == null) return;

        EnsureLocalCasingPool(prefab);
        if (_casingPool == null || _casingPool.Length == 0) return;

        int slot = _casingPoolCursor;
        _casingPoolCursor = (_casingPoolCursor + 1) % _casingPool.Length;

        EjectedCasing casing = _casingPool[slot];
        if (casing == null)
        {
            casing = Instantiate(prefab);
            casing.gameObject.SetActive(false);
            _casingPool[slot] = casing;
        }

        Vector3 inheritedVelocity = _propEntity != null ? _propEntity.PlanarVelocity : Vector3.zero;
        casing.Launch(_currentCasingEjectPoint.position, _currentCasingEjectPoint.rotation, inheritedVelocity);
    }

    /// <inheritdoc/>
    public override void SetWeaponMode(EWeaponType weaponType)
    {
        if (!IsOwner || _weaponInventory == null) return;
        if (_playerHealth != null && _playerHealth.IsDead) return;

        _weaponInventory.TrySelectSlot((EWeaponSlotType)weaponType);
    }

    /// <inheritdoc/>
    public override void RequestReload()
    {
        if (!IsOwner || handAnimator == null || !handAnimator.enabled || _weaponInventory == null) return;
        if (_playerHealth != null && _playerHealth.IsDead) return;
        if (_appliedWeaponData == null || !_appliedWeaponData.UsesAmmo) return;

        EWeaponSlotType activeSlot = _weaponInventory.ActiveSlot;
        if (activeSlot != EWeaponSlotType.Secondary && activeSlot != EWeaponSlotType.Primary) return;
        if (_pendingReloadReset || _pendingWeaponSwapReset) return;

        int currentHash = handAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash;
        int nextHash = handAnimator.IsInTransition(0) ? handAnimator.GetNextAnimatorStateInfo(0).shortNameHash : 0;
        if (currentHash == M1911ReloadState || currentHash == AkReloadState
            || currentHash == ShotgunReloadStartState || currentHash == ShotgunReloadLoopState || currentHash == ShotgunReloadFinishState
            || currentHash == M1911DrawState || currentHash == AkDrawState
            || nextHash == M1911ReloadState || nextHash == AkReloadState
            || nextHash == ShotgunReloadStartState || nextHash == ShotgunReloadLoopState || nextHash == ShotgunReloadFinishState
            || nextHash == M1911DrawState || nextHash == AkDrawState)
        {
            return;
        }

        bool isShellReload = _appliedWeaponData.IsShellReload;
        bodyAnimator.SetBool(IsReload, true);
        handAnimator.SetBool(UseShellReloadParam, isShellReload);
        handAnimator.SetBool(IsReloadingLoopParam, isShellReload);
        handAnimator.SetBool(IsAttack, false);
        handAnimator.SetBool(IsReload, true);
        if (_weaponAnimator != null && _weaponAnimator.runtimeAnimatorController != null)
        {
            _weaponAnimator.SetBool(IsReload, true);
        }
        _pendingReloadReset = true;

        if (IsServerInitialized)
        {
            BroadcastReloadObserversRpc();
        }
        else
        {
            RequestReloadServerRpc();
        }
    }

    /// <summary>샷건 1발 장전 루프를 종료해 마무리(<c>Finish</c>) 또는 사격 복귀로 전이한다.</summary>
    public void EndShellReload(bool interruptForFire)
    {
        if (handAnimator == null || !handAnimator.enabled) return;

        handAnimator.SetBool(IsReloadingLoopParam, false);
        handAnimator.SetBool(IsAttack, interruptForFire);

        if (!IsOwner) return;

        if (IsServerInitialized)
        {
            BroadcastEndShellReloadObserversRpc(interruptForFire);
        }
        else
        {
            RequestEndShellReloadServerRpc(interruptForFire);
        }
    }

    /// <summary>수류탄 조준 홀드 애니메이션 상태를 설정하고 원격 클라이언트에 동기화한다.</summary>
    public void SetGrenadeAiming(bool isAiming)
    {
        if (handAnimator == null || !handAnimator.enabled) return;

        bool wasAiming = handAnimator.GetBool(IsGrenadeAimingParam);
        bool active = isAiming
            && !(_playerHealth != null && _playerHealth.IsDead)
            && _weaponInventory != null
            && _weaponInventory.ActiveSlot == EWeaponSlotType.Throwable;
        handAnimator.SetBool(IsGrenadeAimingParam, active);

        if (active && !wasAiming)
        {
            _weaponController?.PlayThrowableAimSound();
        }

        if (!IsOwner || !IsSpawned) return;

        if (IsServerInitialized)
        {
            BroadcastGrenadeAimingObserversRpc(active);
        }
        else
        {
            RequestGrenadeAimingServerRpc(active);
        }
    }

    /// <summary>화염방사기 총구 화염 스트림 파티클의 분사 활성 상태를 전환한다.</summary>
    public void SetFlameStreamActive(bool active)
    {
        _isFlameStreamActive = active;
        if (_currentFlameStreamVfx == null) return;

        bool canEmit = active && !_isDeadVisualApplied && !(_playerHealth != null && _playerHealth.IsDead);
        if (canEmit)
        {
            if (!_currentFlameStreamVfx.isEmitting)
            {
                _currentFlameStreamVfx.Play(true);
            }
        }
        else
        {
            _currentFlameStreamVfx.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    /// <summary>왼손에 생성된 탄창 또는 산탄 오브젝트를 숨긴다.</summary>
    public void HideLeftHandItem()
    {
        if (handScript == null) return;

        GameObject leftItem = handScript.GetLeftHandItem();
        if (leftItem != null && leftItem.activeSelf)
        {
            leftItem.SetActive(false);
        }
    }

    /// <inheritdoc/>
    public override void EnterDeathHidePose()
    {
        if (_isDeadVisualApplied) return;

        _isDeadVisualApplied = true;
        _isFlameStreamActive = false;
        _pendingWeaponSwapReset = false;
        _pendingReloadReset = false;
        _currentMoveX = 0f;
        _currentMoveZ = 0f;
        _currentHandMoveX = 0f;

        ClearEquippedWeaponObjects();

        // 다리와 손이 완전히 숨겨진 HideMode 포즈를 1회 평가한 뒤 Animator를 꺼 물리가 우선되도록 고정한다.
        if (bodyAnimator != null)
        {
            bodyAnimator.enabled = true;
            if (_bodyWeaponControllers != null && _bodyWeaponControllers.Length > 0 && _bodyWeaponControllers[0] != null)
            {
                bodyAnimator.runtimeAnimatorController = _bodyWeaponControllers[0];
            }

            bodyAnimator.SetFloat(MoveX, 0f);
            bodyAnimator.SetFloat(MoveZ, 0f);
            bodyAnimator.SetInteger(WeaponMode, (int)EWeaponType.Hide);
            bodyAnimator.SetBool(IsAir, false);
            bodyAnimator.SetBool(IsJumped, false);
            bodyAnimator.SetBool(IsAttack, false);
            bodyAnimator.SetBool(IsReload, false);
            bodyAnimator.SetBool(IsWeaponSwap, false);
            bodyAnimator.ResetTrigger(Hit);
            bodyAnimator.Play(UnArmedBlendState, 0, 0f);
            if (bodyAnimator.layerCount > 1)
            {
                bodyAnimator.Play(HitEmptyState, 1, 0f);
            }
            bodyAnimator.Update(0f);
            bodyAnimator.enabled = false;
        }

        if (handAnimator != null)
        {
            handAnimator.enabled = true;
            handAnimator.SetFloat(MoveX, 0f);
            handAnimator.SetInteger(WeaponMode, (int)EWeaponType.Hide);
            handAnimator.SetBool(IsAir, false);
            handAnimator.SetBool(IsJumped, false);
            handAnimator.SetBool(IsAttack, false);
            handAnimator.SetBool(IsReload, false);
            handAnimator.SetBool(IsReloadingLoopParam, false);
            handAnimator.SetBool(IsGrenadeAimingParam, false);
            handAnimator.SetBool(IsWeaponSwap, false);
            handAnimator.Play(HandIdleState, 0, 0f);
            handAnimator.Update(0f);
            handAnimator.enabled = false;
        }
    }

    /// <inheritdoc/>
    public override void ExitDeathHidePose()
    {
        if (!_isDeadVisualApplied) return;

        _isDeadVisualApplied = false;

        if (bodyAnimator != null)
        {
            bodyAnimator.enabled = true;
        }

        if (handAnimator != null)
        {
            handAnimator.enabled = true;
        }

        if (_weaponInventory != null)
        {
            _hasAppliedEquippedState = false;
            HandleEquippedWeaponChanged(_weaponInventory.EquippedState);
        }
    }

    // ***************************************************************
    // Network RPCs
    // ***************************************************************

    /// <summary>소유자 클라이언트의 재장전 요청을 서버를 통해 다른 관전자에게 전달한다.</summary>
    [ServerRpc]
    private void RequestReloadServerRpc()
    {
        if (_playerHealth != null && _playerHealth.IsDead) return;
        BroadcastReloadObserversRpc();
    }

    /// <summary>원격 프록시 클라이언트의 손 재장전 애니메이션을 트리거한다.</summary>
    [ObserversRpc(ExcludeOwner = true)]
    private void BroadcastReloadObserversRpc()
    {
        if (_isDeadVisualApplied || (_playerHealth != null && _playerHealth.IsDead)) return;
        if (handAnimator == null || !handAnimator.enabled) return;

        bool isShellReload = _appliedWeaponData != null && _appliedWeaponData.IsShellReload;
        handAnimator.SetBool(UseShellReloadParam, isShellReload);
        handAnimator.SetBool(IsReloadingLoopParam, isShellReload);
        handAnimator.SetBool(IsAttack, false);
        handAnimator.SetBool(IsReload, true);
        if (_weaponAnimator != null && _weaponAnimator.runtimeAnimatorController != null)
        {
            _weaponAnimator.SetBool(IsReload, true);
        }
        _pendingReloadReset = true;
    }

    /// <summary>소유자 클라이언트의 샷건 루프 재장전 종료를 서버를 통해 다른 관전자에게 전달한다.</summary>
    [ServerRpc]
    private void RequestEndShellReloadServerRpc(bool interruptForFire)
    {
        if (_playerHealth != null && _playerHealth.IsDead) return;
        BroadcastEndShellReloadObserversRpc(interruptForFire);
    }

    /// <summary>원격 프록시 클라이언트의 샷건 루프 재장전을 종료한다.</summary>
    [ObserversRpc(ExcludeOwner = true)]
    private void BroadcastEndShellReloadObserversRpc(bool interruptForFire)
    {
        if (_isDeadVisualApplied || (_playerHealth != null && _playerHealth.IsDead)) return;
        if (handAnimator == null || !handAnimator.enabled) return;

        handAnimator.SetBool(IsReloadingLoopParam, false);
        handAnimator.SetBool(IsAttack, interruptForFire);
    }

    /// <summary>소유자 클라이언트의 수류탄 조준 홀드 상태를 서버를 통해 원격 관전자에게 전달한다.</summary>
    [ServerRpc]
    private void RequestGrenadeAimingServerRpc(bool isAiming)
    {
        if (_playerHealth != null && _playerHealth.IsDead) return;
        BroadcastGrenadeAimingObserversRpc(isAiming);
    }

    /// <summary>원격 프록시 클라이언트의 수류탄 조준 홀드 파라미터를 갱신한다.</summary>
    [ObserversRpc(ExcludeOwner = true)]
    private void BroadcastGrenadeAimingObserversRpc(bool isAiming)
    {
        if (_isDeadVisualApplied || (_playerHealth != null && _playerHealth.IsDead)) return;
        if (handAnimator == null || !handAnimator.enabled) return;

        bool wasAiming = handAnimator.GetBool(IsGrenadeAimingParam);
        handAnimator.SetBool(IsGrenadeAimingParam, isAiming);
        if (isAiming && !wasAiming)
        {
            _weaponController?.PlayThrowableAimSound();
        }
    }

    /// <summary>서버가 결정한 <paramref name="hitIndex"/>로 모든 클라이언트의 피격 애니메이션을 재생한다.</summary>
    [ObserversRpc]
    private void PlayHitObserversRpc(int hitIndex)
    {
        if (_isDeadVisualApplied || (_playerHealth != null && _playerHealth.IsDead)) return;
        TriggerHit(hitIndex);
    }

    // ***************************************************************
    // Event Handlers
    // ***************************************************************

    /// <summary>서버 피격 이벤트 수신 시 숨김/사망 상태를 제외하고 모든 클라이언트에 랜덤 피격 모션을 전파한다.</summary>
    private void HandleServerDamaged(float damage, NetworkConnection attacker)
    {
        bool isHidden = _propEntity != null && _propEntity.IsRagdollIdle;
        bool isDead = _playerHealth != null && _playerHealth.IsDead;
        if (isHidden || isDead) return;

        int hitIndex = UnityEngine.Random.Range(0, HitClipCount);
        PlayHitObserversRpc(hitIndex);
    }

    /// <summary>장착 무기 변경 시 무기 오브젝트, 손 오버라이드 클립 및 몸통/손 애니메이터를 갱신한다.</summary>
    private void HandleEquippedWeaponChanged(EquippedWeaponState newState)
    {
        if (_hasAppliedEquippedState && _appliedEquippedState == newState) return;

        bool hadPrevious = _hasAppliedEquippedState;
        EWeaponSlotType previousSlot = _appliedEquippedState.Slot;
        _hasAppliedEquippedState = true;
        _appliedEquippedState = newState;

        int slotIndex = (int)newState.Slot;
        WeaponDataSO weaponData = newState.Slot != EWeaponSlotType.Unarmed && _weaponInventory != null
            ? _weaponInventory.GetWeaponDataById(newState.WeaponId)
            : null;
        _appliedWeaponData = weaponData;

        if (_isDeadVisualApplied || (_playerHealth != null && _playerHealth.IsDead))
        {
            ClearEquippedWeaponObjects();
            return;
        }

        bool wasAir = bodyAnimator != null && bodyAnimator.GetBool(IsAir);
        bool wasJumped = bodyAnimator != null && bodyAnimator.GetBool(IsJumped);

        if (bodyAnimator != null)
        {
            int bodyControllerIndex = slotIndex;
            if (newState.Slot != EWeaponSlotType.Unarmed && weaponData != null)
            {
                bodyControllerIndex = weaponData.UsesAimLocomotion
                    ? (int)EWeaponSlotType.Primary
                    : (int)EWeaponSlotType.Melee;
            }

            if (_bodyWeaponControllers != null
                && bodyControllerIndex >= 0
                && bodyControllerIndex < _bodyWeaponControllers.Length
                && _bodyWeaponControllers[bodyControllerIndex] != null
                && bodyAnimator.runtimeAnimatorController != _bodyWeaponControllers[bodyControllerIndex])
            {
                if (wasAir && wasJumped)
                {
                    _stepSound?.SuppressJumpSound(0.25f);
                }

                bodyAnimator.runtimeAnimatorController = _bodyWeaponControllers[bodyControllerIndex];
            }

            bodyAnimator.SetFloat(MoveX, _currentMoveX);
            bodyAnimator.SetFloat(MoveZ, _currentMoveZ);
            bodyAnimator.SetBool(IsAir, wasAir);
            bodyAnimator.SetBool(IsJumped, wasJumped);
            bodyAnimator.SetInteger(WeaponMode, slotIndex);
            bodyAnimator.SetBool(IsReload, false);
        }

        // 같은 슬롯의 다른 무기(예: AK ↔ M4)를 장착할 때 손 오버라이드 클립을 동적으로 교체한다.
        if (handAnimator != null && _handOverrideController != null && weaponData != null && propData != null)
        {
            WeaponSlotBaseHandClips[] slotBases = propData.SlotBaseHandClips;
            if (slotBases != null && slotIndex >= 0 && slotIndex < slotBases.Length)
            {
                WeaponSlotBaseHandClips baseClips = slotBases[slotIndex];
                _handOverrideBuffer.Clear();
                _handOverrideController.GetOverrides(_handOverrideBuffer);

                bool modified = false;
                for (int i = 0; i < _handOverrideBuffer.Count; i++)
                {
                    AnimationClip baseClip = _handOverrideBuffer[i].Key;
                    AnimationClip targetClip = null;

                    if (baseClip == baseClips.drawClip && weaponData.HandDrawClip != null)
                    {
                        targetClip = weaponData.HandDrawClip;
                    }
                    else if (baseClip == baseClips.idleClip && weaponData.HandIdleClip != null)
                    {
                        targetClip = weaponData.HandIdleClip;
                    }
                    else if (baseClip == baseClips.attackClip && weaponData.HandAttackClip != null)
                    {
                        targetClip = weaponData.HandAttackClip;
                    }
                    else if (baseClip == baseClips.secondaryAttackClip && weaponData.HandSecondaryAttackClip != null)
                    {
                        targetClip = weaponData.HandSecondaryAttackClip;
                    }
                    else if (baseClip == baseClips.heavyAttackClip && weaponData.HandHeavyAttackClip != null)
                    {
                        targetClip = weaponData.HandHeavyAttackClip;
                    }
                    else if (baseClip == baseClips.reloadClip && weaponData.HandReloadClip != null)
                    {
                        targetClip = weaponData.HandReloadClip;
                    }
                    else if (baseClip == baseClips.reloadStartClip && weaponData.HandReloadStartClip != null)
                    {
                        targetClip = weaponData.HandReloadStartClip;
                    }
                    else if (baseClip == baseClips.reloadLoopClip && weaponData.HandReloadLoopClip != null)
                    {
                        targetClip = weaponData.HandReloadLoopClip;
                    }
                    else if (baseClip == baseClips.reloadFinishClip && weaponData.HandReloadFinishClip != null)
                    {
                        targetClip = weaponData.HandReloadFinishClip;
                    }
                    else if (baseClip == baseClips.grenadeAimClip && weaponData.HandGrenadeAimClip != null)
                    {
                        targetClip = weaponData.HandGrenadeAimClip;
                    }

                    if (targetClip != null)
                    {
                        targetClip = propData.GetHandClip(targetClip);
                    }

                    if (targetClip != null && _handOverrideBuffer[i].Value != targetClip)
                    {
                        _handOverrideBuffer[i] = new KeyValuePair<AnimationClip, AnimationClip>(baseClip, targetClip);
                        modified = true;
                    }
                }

                if (modified)
                {
                    _handOverrideController.ApplyOverrides(_handOverrideBuffer);
                }
            }
        }

        if (handScript != null)
        {
            ClearEquippedWeaponObjects();

            if (weaponData != null && propData != null)
            {
                handScript.SetOffset(propData.GetHandOffset(weaponData));
            }

            if (weaponData != null && weaponData.EquippedPrefab != null)
            {
                GameObject weaponObject = Instantiate(weaponData.EquippedPrefab);
                foreach (Collider weaponCollider in weaponObject.GetComponentsInChildren<Collider>(true))
                {
                    weaponCollider.enabled = false;
                }

                handScript.SetRightHandItem(weaponObject);
                weaponObject.transform.SetLocalPositionAndRotation(
                    weaponData.GripPosition,
                    Quaternion.Euler(weaponData.GripRotation));
                weaponObject.transform.localScale = weaponData.GripScale;

                _currentWeaponObject = weaponObject;
                _currentAdsCameraAnchor = weaponObject.transform.Find("AdsCameraAnchor");
                _currentMuzzlePoint = weaponObject.transform.Find("MuzzlePoint");
                _currentCasingEjectPoint = weaponObject.transform.Find("CasingEjectPoint");

                if (weaponData.FlameStreamVfxPrefab != null)
                {
                    Transform vfxParent = _currentMuzzlePoint != null ? _currentMuzzlePoint : weaponObject.transform;
                    GameObject flameVfxObj = Instantiate(weaponData.FlameStreamVfxPrefab, vfxParent, false);
                    flameVfxObj.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    flameVfxObj.transform.localScale = Vector3.one;

                    ParticleSystem flameVfx = flameVfxObj.GetComponentInChildren<ParticleSystem>(true);
                    if (flameVfx != null)
                    {
                        flameVfx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        _currentFlameStreamVfx = flameVfx;

                        if (_isFlameStreamActive)
                        {
                            _currentFlameStreamVfx.Play(true);
                        }
                    }
                }

                if (weaponData.BackAttachmentPrefab != null && _backAttachmentSocket != null)
                {
                    GameObject backAttachment = Instantiate(weaponData.BackAttachmentPrefab, _backAttachmentSocket, false);
                    PropBoneOffset backOffset = propData != null
                        ? propData.BackAttachmentOffset
                        : PropBoneOffset.Default;
                    backAttachment.transform.SetLocalPositionAndRotation(
                        backOffset.position,
                        Quaternion.Euler(backOffset.rotation));
                    backAttachment.transform.localScale = backOffset.scale;

                    Collider[] backColliders = backAttachment.GetComponentsInChildren<Collider>(true);
                    for (int i = 0; i < backColliders.Length; i++)
                    {
                        backColliders[i].enabled = false;
                    }

                    _currentBackAttachment = backAttachment;
                }

                if (IsOwner && weaponData.CasingPrefab != null)
                {
                    EnsureLocalCasingPool(weaponData.CasingPrefab);
                }

                GunScript gun = weaponObject.GetComponent<GunScript>();
                if (gun != null && weaponData.HandReloadClip != null)
                {
                    AnimationEvent equipEvent = Array.Find(
                        weaponData.HandReloadClip.events,
                        evt => evt.functionName == nameof(HandScript.EquipMagazineToGun));
                    if (equipEvent != null)
                    {
                        weaponData.HandReloadClip.SampleAnimation(handScript.gameObject, equipEvent.time);
                    }

                    GameObject magazine = Instantiate(gun.GetMagazine(), handScript.GetLeftHand(), true);
                    magazine.SetActive(false);
                    handScript.SetLeftHandItem(magazine);

                    if (handAnimator != null)
                    {
                        handAnimator.Update(0f);
                    }
                }
                else if (weaponData.IsShellReload && weaponData.HandReloadLoopClip != null)
                {
                    Transform shellSource = weaponObject.transform.Find("BenelliM4_Bullet");
                    if (shellSource != null)
                    {
                        GameObject shell = Instantiate(shellSource.gameObject, handScript.GetLeftHand(), false);
                        shell.transform.SetLocalPositionAndRotation(
                            weaponData.ShellGripPosition,
                            Quaternion.Euler(weaponData.ShellGripRotation));
                        shell.transform.localScale = weaponData.ShellGripScale;
                        shell.SetActive(false);
                        handScript.SetLeftHandItem(shell);
                        shellSource.gameObject.SetActive(false);
                    }
                }

                _currentGun = gun;
                if (gun != null && IsOwner)
                {
                    gun.SetLoadedAmmo(_weaponInventory.GetSlotState(newState.Slot).CurrentAmmo);
                }

                _weaponAnimator = weaponObject.GetComponent<Animator>();
                if (_weaponAnimator != null)
                {
                    if (weaponData.WeaponAnimController != null
                        && _weaponAnimator.runtimeAnimatorController != weaponData.WeaponAnimController)
                    {
                        _weaponAnimator.runtimeAnimatorController = weaponData.WeaponAnimController;
                    }

                    if (_weaponAnimator.runtimeAnimatorController != null)
                    {
                        _weaponAnimator.Rebind();
                        _hasWeaponDrawState = _weaponAnimator.HasState(0, WeaponDrawState);
                        _weaponAnimator.SetBool(IsAttack, false);
                        _weaponAnimator.SetBool(IsReload, false);
                        _weaponAnimator.Play(WeaponIdleState, 0, 0f);
                        _weaponAnimator.Update(0f);
                    }
                }
            }
        }

        if (handAnimator == null) return;

        handAnimator.SetFloat(MoveX, _currentHandMoveX);
        handAnimator.SetBool(IsAir, wasAir);
        handAnimator.SetBool(IsJumped, wasJumped);
        handAnimator.SetInteger(WeaponMode, slotIndex);
        handAnimator.SetBool(UseShellReloadParam, weaponData != null && weaponData.IsShellReload);
        handAnimator.SetBool(IsReloadingLoopParam, false);
        handAnimator.SetBool(IsGrenadeAimingParam, false);
        handAnimator.SetBool(IsReload, false);
        _pendingReloadReset = false;

        if (newState.Slot == EWeaponSlotType.Unarmed)
        {
            if (IsOwner && bodyAnimator != null)
            {
                bodyAnimator.SetBool(IsAttack, false);
                bodyAnimator.SetBool(IsWeaponSwap, false);
            }
            handAnimator.SetBool(IsAttack, false);
            handAnimator.SetBool(IsWeaponSwap, false);
            _pendingWeaponSwapReset = false;
        }
        else
        {
            // Unity Animator는 상태 진입 첫 프레임의 0초 이벤트(GripWithLeftHand 등)를 새 본 포즈 적용 전에 발화할 수 있어 드로우 0프레임 포즈를 선반영한다.
            if (handScript != null && weaponData != null && weaponData.HandDrawClip != null)
            {
                weaponData.HandDrawClip.SampleAnimation(handScript.gameObject, 0f);
            }

            // 무기 교체 및 줍기 직후 손 드로우 애니메이션 상태로 전이하도록 트리거 플래그를 설정한다.
            if (IsOwner && bodyAnimator != null)
            {
                bodyAnimator.SetBool(IsWeaponSwap, true);
            }
            handAnimator.SetBool(IsWeaponSwap, true);
            _pendingWeaponSwapReset = true;

            if (hadPrevious && previousSlot == newState.Slot)
            {
                int drawStateHash = newState.Slot switch
                {
                    EWeaponSlotType.Melee => KnifeDrawState,
                    EWeaponSlotType.Secondary => M1911DrawState,
                    EWeaponSlotType.Primary => AkDrawState,
                    EWeaponSlotType.Throwable => GrenadeDrawState,
                    _ => 0
                };
                if (drawStateHash != 0 && handAnimator.HasState(0, drawStateHash))
                {
                    handAnimator.Play(drawStateHash, 0, 0f);
                }
            }
        }
    }

    // ***************************************************************
    // Helpers
    // ***************************************************************

    /// <summary>양손에 장착된 무기 및 탄창 오브젝트, 등뒤 부착물, 무기 애니메이터 참조, 손 오프셋을 정리한다.</summary>
    private void ClearEquippedWeaponObjects()
    {
        if (_currentFlameStreamVfx != null)
        {
            _currentFlameStreamVfx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _currentFlameStreamVfx = null;
        }

        if (_currentBackAttachment != null)
        {
            _currentBackAttachment.SetActive(false);
            Destroy(_currentBackAttachment);
            _currentBackAttachment = null;
        }

        if (_weaponAnimator != null && _weaponAnimator.runtimeAnimatorController != null)
        {
            _weaponAnimator.SetBool(IsAttack, false);
            _weaponAnimator.SetBool(IsReload, false);
        }
        _weaponAnimator = null;
        _hasWeaponDrawState = false;
        _currentWeaponObject = null;
        _currentGun = null;
        _currentAdsCameraAnchor = null;
        _currentMuzzlePoint = null;
        _currentCasingEjectPoint = null;

        if (handScript == null) return;

        handScript.ResetGrip();
        handScript.SetOffset(default);

        GameObject prevLeft = handScript.GetLeftHandItem();
        if (prevLeft != null)
        {
            prevLeft.SetActive(false);
            Destroy(prevLeft);
        }

        GameObject prevRight = handScript.GetRightHandItem();
        if (prevRight != null)
        {
            prevRight.SetActive(false);
            Destroy(prevRight);
        }
    }

    /// <summary>로컬 소유자용 물리 탄피 풀을 <see cref="casingPoolSize"/>만큼 비활성 상태로 미리 생성한다.</summary>
    private void EnsureLocalCasingPool(EjectedCasing prefab)
    {
        int targetSize = Mathf.Max(1, casingPoolSize);
        if (_casingPool != null && _casingPool.Length == targetSize && _casingPoolPrefab == prefab)
        {
            return;
        }

        ClearLocalCasingPool();
        _casingPool = new EjectedCasing[targetSize];
        _casingPoolPrefab = prefab;
        _casingPoolCursor = 0;

        for (int i = 0; i < targetSize; i++)
        {
            EjectedCasing instance = Instantiate(prefab);
            instance.gameObject.SetActive(false);
            _casingPool[i] = instance;
        }
    }

    /// <summary>로컬 소유자용 물리 탄피 오브젝트 풀의 모든 인스턴스를 정리한다.</summary>
    private void ClearLocalCasingPool()
    {
        if (_casingPool != null)
        {
            for (int i = 0; i < _casingPool.Length; i++)
            {
                if (_casingPool[i] != null)
                {
                    Destroy(_casingPool[i].gameObject);
                    _casingPool[i] = null;
                }
            }
            _casingPool = null;
        }
        _casingPoolPrefab = null;
        _casingPoolCursor = 0;
    }
}