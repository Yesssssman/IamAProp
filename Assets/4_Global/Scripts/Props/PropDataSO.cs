using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>손의 기본 포즈에 더하는 오프셋 (손의 부모 로컬 공간).</summary>
[Serializable]
public struct HandOffset
{
    /// <summary>손 위치 오프셋 (로컬 단위).</summary>
    public Vector3 position;

    /// <summary>손 회전 오프셋 (오일러 각, 도 단위).</summary>
    public Vector3 rotation;
}

/// <summary>한 무기를 들고 있을 때 적용하는 손 오프셋.</summary>
[Serializable]
public struct WeaponHandOffset
{
    /// <summary>오프셋을 적용할 무기.</summary>
    public WeaponDataSO weapon;

    /// <summary>손 오프셋.</summary>
    public HandOffset offset;
}

/// <summary>프롭 몸통 본(Chest 본 등)에 부착하는 오브젝트의 로컬 오프셋.</summary>
[Serializable]
public struct PropBoneOffset
{
    /// <summary>본 기준 로컬 위치.</summary>
    public Vector3 position;

    /// <summary>본 기준 로컬 오일러 회전각 (도 단위).</summary>
    public Vector3 rotation;

    /// <summary>로컬 스케일.</summary>
    public Vector3 scale;

    /// <summary>기본 등뒤 부착물 오프셋.</summary>
    public static PropBoneOffset Default => new()
    {
        position = new Vector3(0f, -0.1f, -0.25f),
        rotation = Vector3.zero,
        scale = Vector3.one
    };
}

/// <summary>무기의 손 클립 대신 재생하는 프롭 전용 손 클립.</summary>
[Serializable]
public struct HandClipOverride
{
    /// <summary>무기에 등록된 손 클립.</summary>
    public AnimationClip original;

    /// <summary><see cref="original"/> 대신 재생하는 손 클립.</summary>
    public AnimationClip replacement;
}

/// <summary>개별 프롭의 이동, 물리, 래그돌 및 전용 애니메이션 클립 데이터를 정의한다.</summary>
[CreateAssetMenu(fileName = "PropData", menuName = "IamAProp/Prop Data")]
public class PropDataSO : ScriptableObject
{
    // ***************************************************************
    // Fields
    // ***************************************************************

    /// <summary>이 데이터가 나타내는 프롭 종류.</summary>
    [Header("식별 및 템플릿")]
    [SerializeField] private EPropType propType;

    /// <summary>모든 프롭이 공유하는 베이스 컨트롤러 및 무기 소켓 템플릿.</summary>
    [SerializeField] private PropTemplateSO propTemplate;

    /// <summary>이동 방향 회전 감쇠 시간 (초 단위).</summary>
    [Header("이동 및 점프 설정")]
    [SerializeField] private float rotationSmoothTime = 0.1f;

    /// <summary>점프 시 가하는 수직 임펄스 크기.</summary>
    [SerializeField] private float jumpForce = 12f;

    /// <summary>이동 중 점프 시 이동 방향으로 가하는 수평 도약 임펄스 크기.</summary>
    [Min(0f)]
    [SerializeField] private float directionalJumpForce = 6f;

    /// <summary>이동 중 점프로 판정할 틱 간 수평 변위 제곱 임계값 (제곱 미터).</summary>
    [Min(0f)]
    [SerializeField] private float directionalJumpThresholdSqr = 0.0001f;

    /// <summary>맨손 정지 쓰러짐 진입 시 수평으로 밀어내는 임펄스 크기.</summary>
    [Header("래그돌 및 물리 설정")]
    [SerializeField] private float pushForce = 2.5f;

    /// <summary>정지 상태에서 쓰러질 때 <see cref="pushForce"/>에 곱하는 배율.</summary>
    [SerializeField] private float stationaryPushMultiplier = 0.5f;

    /// <summary>이동 중 쓰러질 때 <see cref="pushForce"/>에 곱하는 배율.</summary>
    [SerializeField] private float movingPushMultiplier = 1f;

    /// <summary>맨손 정지 쓰러짐 진입 시 부여하는 초기 각속도 토크 크기.</summary>
    [SerializeField] private float ragdollToppleSpeed = 3.5f;

    /// <summary>맨손 정지 쓰러짐 진입 시 바닥 쪽으로 누르는 하향 힘 크기.</summary>
    [SerializeField] private float downwardForce = 0.5f;

    /// <summary>프롭 <see cref="Rigidbody"/> 질량.</summary>
    [SerializeField] private float rigidbodyMass = 3f;

    /// <summary>프롭 <see cref="Rigidbody"/> 선형 감쇠.</summary>
    [SerializeField] private float rigidbodyLinearDamping = 1f;

    /// <summary>프롭 <see cref="Rigidbody"/> 각감쇠.</summary>
    [SerializeField] private float rigidbodyAngularDamping = 0.1f;

    /// <summary>바닥 체크 구체의 반지름 (월드 단위).</summary>
    [Header("바닥 체크 설정")]
    [SerializeField] private float groundCheckRadius = 0.2f;

    /// <summary>바닥으로 판정할 물리 레이어 마스크.</summary>
    [SerializeField] private LayerMask groundLayer = 1 << 3;

    /// <summary>이 프롭 전용 몸통 애니메이션 클립 묶음.</summary>
    [Header("프롭 전용 애니메이션 클립")]
    [SerializeField] private PropBodyClips bodyClips;

    /// <summary>이 프롭 전용 비무장 손 애니메이션 클립 묶음.</summary>
    [SerializeField] private PropUnarmedHandClips unarmedHandClips;

    /// <summary>이 프롭에서 무기의 손 클립 대신 재생하는 손 클립 목록.</summary>
    [SerializeField] private HandClipOverride[] handClipOverrides;

    /// <summary>손 오프셋이 필요한 무기 목록. 목록에 없는 무기는 손을 기본 포즈에 둔다.</summary>
    [Header("무기별 손 오프셋")]
    [SerializeField] private WeaponHandOffset[] weaponHandOffsets;

    /// <summary>화염방사기 연료통 등 등뒤 부착물을 프롭 체형에 맞춰 배치할 오프셋.</summary>
    [Header("등뒤 부착물 오프셋")]
    [SerializeField] private PropBoneOffset backAttachmentOffset = PropBoneOffset.Default;

    /// <summary>몸통 <c>Chest</c> 본 아래에 두는 정적 프롭 메시의 로컬 오프셋.</summary>
    [Header("프롭 메시 오프셋")]
    [SerializeField] private PropBoneOffset propMeshOffset = new() { scale = Vector3.one };

    /// <summary><see cref="weaponHandOffsets"/>를 무기로 찾는 해시맵.</summary>
    private readonly Dictionary<WeaponDataSO, HandOffset> _handOffsets = new();

    // ***************************************************************
    // Properties
    // ***************************************************************

    /// <summary>프롭 종류.</summary>
    public EPropType PropType => propType;

    /// <summary>공유 프롭 템플릿.</summary>
    public PropTemplateSO PropTemplate => propTemplate;

    /// <summary>공유 템플릿의 모드별 평면 이동속도 설정.</summary>
    public PropMoveSpeedSettings MoveSpeeds =>
        propTemplate != null ? propTemplate.MoveSpeeds : PropMoveSpeedSettings.Default;

    /// <summary>공유 템플릿의 비래그돌 이동용 무마찰 물리 머티리얼.</summary>
    public PhysicsMaterial MovementPhysicsMaterial =>
        propTemplate != null ? propTemplate.MovementPhysicsMaterial : null;

    /// <summary>공유 템플릿의 등반·정지 가능한 최대 경사각 (도 단위).</summary>
    public float MaxSlopeAngle => propTemplate != null ? propTemplate.MaxSlopeAngle : 55f;

    /// <summary>기본(맨손 / 하이드 모드) 평면 이동 속력 (초당 월드 단위).</summary>
    public float MoveSpeed => GetMoveSpeed(EWeaponSlotType.Unarmed);

    /// <summary>이동 방향 회전 감쇠 시간 (초 단위).</summary>
    public float RotationSmoothTime => rotationSmoothTime;

    /// <summary>점프 수직 임펄스 크기.</summary>
    public float JumpForce => jumpForce;

    /// <summary>이동 중 점프 수평 도약 임펄스 크기.</summary>
    public float DirectionalJumpForce => directionalJumpForce;

    /// <summary>이동 중 점프 판정 수평 변위 제곱 임계값 (제곱 미터).</summary>
    public float DirectionalJumpThresholdSqr => directionalJumpThresholdSqr;

    /// <summary>쓰러짐 수평 임펄스 크기.</summary>
    public float PushForce => pushForce;

    /// <summary>정지 상태 쓰러짐 힘 배율.</summary>
    public float StationaryPushMultiplier => stationaryPushMultiplier;

    /// <summary>이동 중 쓰러짐 힘 배율.</summary>
    public float MovingPushMultiplier => movingPushMultiplier;

    /// <summary>쓰러짐 토크 크기.</summary>
    public float RagdollToppleSpeed => ragdollToppleSpeed;

    /// <summary>쓰러짐 하향 힘 크기.</summary>
    public float DownwardForce => downwardForce;

    /// <summary>프롭 <see cref="Rigidbody"/> 질량.</summary>
    public float RigidbodyMass => rigidbodyMass;

    /// <summary>프롭 <see cref="Rigidbody"/> 선형 감쇠.</summary>
    public float RigidbodyLinearDamping => rigidbodyLinearDamping;

    /// <summary>프롭 <see cref="Rigidbody"/> 각감쇠.</summary>
    public float RigidbodyAngularDamping => rigidbodyAngularDamping;

    /// <summary>바닥 체크 구체 반지름 (월드 단위).</summary>
    public float GroundCheckRadius => groundCheckRadius;

    /// <summary>바닥 판정 레이어 마스크.</summary>
    public LayerMask GroundLayer => groundLayer;

    /// <summary>공유 템플릿의 무기 소켓 설정 목록.</summary>
    public WeaponSocketConfig[] WeaponSockets =>
        propTemplate != null ? propTemplate.WeaponSockets : Array.Empty<WeaponSocketConfig>();

    /// <summary>공유 템플릿의 슬롯별 손 무기 오버라이드 기준 클립 목록.</summary>
    public WeaponSlotBaseHandClips[] SlotBaseHandClips =>
        propTemplate != null ? propTemplate.SlotBaseHandClips : Array.Empty<WeaponSlotBaseHandClips>();

    /// <summary>등뒤 부착물(연료통 등) 프롭별 로컬 오프셋.</summary>
    public PropBoneOffset BackAttachmentOffset => backAttachmentOffset;

    /// <summary>몸통 <c>Chest</c> 본 기준 정적 프롭 메시의 로컬 오프셋.</summary>
    public PropBoneOffset PropMeshOffset => propMeshOffset;

    // ***************************************************************
    // ScriptableObject
    // ***************************************************************

    private void OnEnable()
    {
        BuildHandOffsets();
    }

    private void OnValidate()
    {
        BuildHandOffsets();
    }

    // ***************************************************************
    // Public Control API
    // ***************************************************************

    /// <summary><paramref name="weapon"/>을 들 때의 손 오프셋을 반환한다. 등록되지 않은 무기는 0.</summary>
    public HandOffset GetHandOffset(WeaponDataSO weapon)
    {
        return weapon != null && _handOffsets.TryGetValue(weapon, out HandOffset offset) ? offset : default;
    }

    /// <summary><paramref name="propMesh"/>를 <see cref="PropMeshOffset"/> 위치에 둔다.</summary>
    public void ApplyPropMeshOffset(Transform propMesh)
    {
        propMesh.SetLocalPositionAndRotation(propMeshOffset.position, Quaternion.Euler(propMeshOffset.rotation));
        propMesh.localScale = propMeshOffset.scale;
    }

    /// <summary><paramref name="clip"/> 대신 재생할 프롭 전용 손 클립을 반환한다. 없으면 <paramref name="clip"/>.</summary>
    public AnimationClip GetHandClip(AnimationClip clip)
    {
        if (handClipOverrides == null) return clip;

        foreach (HandClipOverride handClipOverride in handClipOverrides)
        {
            if (handClipOverride.original == clip && handClipOverride.replacement != null)
            {
                return handClipOverride.replacement;
            }
        }

        return clip;
    }

    /// <summary><paramref name="slot"/>과 사격 상태에 해당하는 평면 이동속도를 반환한다.</summary>
    public float GetMoveSpeed(EWeaponSlotType slot, bool isPrimaryFiring = false)
    {
        return propTemplate != null
            ? propTemplate.GetMoveSpeed(slot, isPrimaryFiring)
            : PropMoveSpeedSettings.Default.GetSpeed(slot, isPrimaryFiring);
    }

    /// <summary>이 프롭의 몸통 클립이 매핑된 무기 모드별 <see cref="RuntimeAnimatorController"/> 배열을 생성한다.</summary>
    public RuntimeAnimatorController[] CreateBodyControllers()
    {
        return propTemplate != null
            ? propTemplate.CreateBodyControllers(bodyClips)
            : Array.Empty<RuntimeAnimatorController>();
    }

    /// <summary>이 프롭의 비무장 손 클립이 매핑된 <see cref="AnimatorOverrideController"/>를 생성한다.</summary>
    public AnimatorOverrideController CreateHandController()
    {
        return propTemplate != null
            ? propTemplate.CreateHandController(unarmedHandClips)
            : null;
    }

    // ***************************************************************
    // Helpers
    // ***************************************************************

    /// <summary><see cref="weaponHandOffsets"/>로 <see cref="_handOffsets"/>를 다시 채운다.</summary>
    private void BuildHandOffsets()
    {
        _handOffsets.Clear();

        if (weaponHandOffsets == null) return;

        foreach (WeaponHandOffset weaponHandOffset in weaponHandOffsets)
        {
            if (weaponHandOffset.weapon != null)
            {
                _handOffsets[weaponHandOffset.weapon] = weaponHandOffset.offset;
            }
        }
    }
}