using System;
using UnityEngine;

/// <summary>무기 슬롯 분류.</summary>
public enum EWeaponCategory
{
    Primary,
    Secondary,
    Melee,
    Throwable
}

/// <summary>산탄총 등 다중 펠릿 무기의 1회 발사당 고정 탄착군 각도 프리셋.</summary>
[Serializable]
public struct WeaponSpreadPreset
{
    /// <summary>조준 방향 기준 각 펠릿의 (좌우 Yaw, 상하 Pitch) 편차 각도 (도 단위).</summary>
    public Vector2[] pelletAngles;

    /// <summary><paramref name="pelletIndex"/>에 해당하는 펠릿 각도를 반환한다.</summary>
    public Vector2 GetPelletAngle(int pelletIndex)
    {
        if (pelletAngles == null || pelletAngles.Length == 0) return Vector2.zero;
        return pelletAngles[pelletIndex % pelletAngles.Length];
    }
}

/// <summary>사거리에 따른 4단계 데미지 감소(Damage Falloff) 설정.</summary>
[Serializable]
public struct DamageFalloffSettings
{
    /// <summary>거리별 데미지 감소 적용 여부 (근접 무기는 <c>false</c>).</summary>
    public bool enableDamageFalloff;

    /// <summary>구간 내 선형 보간(Lerp) 적용 여부 (<c>false</c>면 계단식 Step 적용).</summary>
    public bool useLinearFalloff;

    /// <summary>1~2레벨 구간 상한 거리 (0 ~ 이 거리까지 기본 데미지 유지, 미터).</summary>
    [Min(0f)]
    public float level2Distance;

    /// <summary>2~3레벨 구간 상한 거리 (미터).</summary>
    [Min(0f)]
    public float level3Distance;

    /// <summary>3~4레벨 구간 상한 거리 (초과 시 <see cref="minDamage"/> 적용, 미터).</summary>
    [Min(0f)]
    public float level4Distance;

    /// <summary>2~3레벨 구간(1차 감소)에 적용할 데미지.</summary>
    [Min(0f)]
    public float level2To3Damage;

    /// <summary>3~4레벨 구간(2차 감소)에 적용할 데미지.</summary>
    [Min(0f)]
    public float level3To4Damage;

    /// <summary>4레벨 초과 구간에 적용할 최소 데미지.</summary>
    [Min(0f)]
    public float minDamage;

    /// <summary>신규 무기 에셋 생성 시 사용할 기본 거리 감쇠 설정.</summary>
    public static DamageFalloffSettings Default => new()
    {
        enableDamageFalloff = true,
        useLinearFalloff = false,
        level2Distance = 20f,
        level3Distance = 40f,
        level4Distance = 65f,
        level2To3Damage = 20f,
        level3To4Damage = 15f,
        minDamage = 10f
    };
}

/// <summary>개별 무기의 식별자, 장착 비주얼, 애니메이션 오버라이드, 전투 수치 및 사운드 데이터를 정의한다.</summary>
[CreateAssetMenu(fileName = "WeaponData", menuName = "IamAProp/Combat/Weapon Data")]
public class WeaponDataSO : ScriptableObject
{
    // ***************************************************************
    // Fields
    // ***************************************************************

    /// <summary>네트워크 동기화 및 데이터베이스 조회에 사용할 고유 무기 식별자.</summary>
    [Header("무기 식별")]
    [SerializeField] private string weaponId = string.Empty;

    /// <summary>UI 및 로그에 표시할 무기 이름.</summary>
    [SerializeField] private string weaponName = "Weapon";

    /// <summary>이 데이터가 대응하는 장착 무기 모드.</summary>
    [SerializeField] private EWeaponType weaponType = EWeaponType.Ak;

    /// <summary>이 무기가 장착되는 키 입력 슬롯 카테고리.</summary>
    [SerializeField] private EWeaponSlotType slotType = EWeaponSlotType.Primary;

    /// <summary>무기 분류 (주무기, 보조무기, 근접무기).</summary>
    [SerializeField] private EWeaponCategory category = EWeaponCategory.Primary;

    /// <summary>인게임 HUD 툴바 및 무기 정보에 표시할 무기 아이콘.</summary>
    [Header("UI 표시")]
    [SerializeField] private Sprite weaponIcon;

    /// <summary>오른손 소켓에 장착할 무기 프리팹.</summary>
    [Header("장착 및 월드 비주얼")]
    [SerializeField] private GameObject equippedPrefab;

    /// <summary>바닥에 떨어진 월드 픽업에 표시할 비주얼 프리팹 (비워두면 <see cref="equippedPrefab"/> 사용).</summary>
    [SerializeField] private GameObject worldVisualPrefab;

    /// <summary>장착된 무기 오브젝트의 <see cref="Animator"/>에 할당할 컨트롤러.</summary>
    [SerializeField] private RuntimeAnimatorController weaponAnimController;

    /// <summary>오른손 본 기준 무기 로컬 위치.</summary>
    [SerializeField] private Vector3 gripPosition;

    /// <summary>오른손 본 기준 무기 로컬 오일러 회전각 (도 단위).</summary>
    [SerializeField] private Vector3 gripRotation;

    /// <summary>오른손 본 기준 무기 로컬 스케일.</summary>
    [SerializeField] private Vector3 gripScale = Vector3.one;

    /// <summary>왼손 본 기준 샷건 산탄(<c>BenelliM4_Bullet</c>) 로컬 위치.</summary>
    [SerializeField] private Vector3 shellGripPosition;

    /// <summary>왼손 본 기준 샷건 산탄 로컬 오일러 회전각 (도 단위).</summary>
    [SerializeField] private Vector3 shellGripRotation;

    /// <summary>왼손 본 기준 샷건 산탄 로컬 스케일.</summary>
    [SerializeField] private Vector3 shellGripScale = Vector3.one;

    /// <summary>바닥 월드 픽업에 표시할 모델의 로컬 스케일.</summary>
    [SerializeField] private Vector3 worldPickupScale = Vector3.one;

    /// <summary>바닥 월드 픽업의 무기 형태에 맞춘 복합 <see cref="BoxCollider"/> 목록 (비어 있으면 메쉬 바운드로 자동 생성).</summary>
    [SerializeField] private WeaponColliderBox[] worldPickupColliders;

    /// <summary>장착 상태에서 이동 시 조준 달리기 클립(<c>AimRun</c>)을 사용하는지 여부.</summary>
    [SerializeField] private bool usesAimLocomotion = true;

    /// <summary>손 애니메이터의 무기 드로우 상태에 오버라이드할 클립.</summary>
    [Header("손 애니메이션 오버라이드")]
    [SerializeField] private AnimationClip handDrawClip;

    /// <summary>손 애니메이터의 대기/조준 상태에 오버라이드할 클립.</summary>
    [SerializeField] private AnimationClip handIdleClip;

    /// <summary>손 애니메이터의 기본 공격/사격 상태에 오버라이드할 클립.</summary>
    [SerializeField] private AnimationClip handAttackClip;

    /// <summary>손 애니메이터의 2타 근접 공격 상태에 오버라이드할 클립.</summary>
    [SerializeField] private AnimationClip handSecondaryAttackClip;

    /// <summary>손 애니메이터의 우클릭 근접 강공격(찌르기) 상태에 오버라이드할 클립.</summary>
    [SerializeField] private AnimationClip handHeavyAttackClip;

    /// <summary>손 애니메이터의 재장전 상태 및 왼손 탄창 샘플링에 사용할 클립.</summary>
    [SerializeField] private AnimationClip handReloadClip;

    /// <summary>1발씩 장전하는 무기의 재장전 시작 상태에 오버라이드할 클립.</summary>
    [SerializeField] private AnimationClip handReloadStartClip;

    /// <summary>1발씩 장전하는 무기의 재장전 반복 상태에 오버라이드할 클립.</summary>
    [SerializeField] private AnimationClip handReloadLoopClip;

    /// <summary>1발씩 장전하는 무기의 재장전 마무리 상태에 오버라이드할 클립.</summary>
    [SerializeField] private AnimationClip handReloadFinishClip;

    /// <summary>투척무기 조준 홀드 상태에 오버라이드할 클립.</summary>
    [SerializeField] private AnimationClip handGrenadeAimClip;

    /// <summary>손 발사 클립의 총 프레임 수.</summary>
    [Header("총기 프레임 동기화")]
    [Min(0f)]
    [SerializeField] private float handShotFrames = 17f;

    /// <summary>총기 발사 클립의 총 프레임 수.</summary>
    [Min(0f)]
    [SerializeField] private float weaponShotFrames = 9f;

    /// <summary>손 재장전 클립의 총 프레임 수.</summary>
    [Min(0f)]
    [SerializeField] private float handReloadTotalFrames;

    /// <summary>손 재장전 중 총기 노리쇠/슬라이드 모션이 시작되는 프레임.</summary>
    [Min(0f)]
    [SerializeField] private float weaponReloadStartFrame;

    /// <summary>총기 재장전 클립의 총 프레임 수.</summary>
    [Min(0f)]
    [SerializeField] private float weaponReloadTotalFrames;

    /// <summary>손 드로우 클립의 총 프레임 수.</summary>
    [Min(0f)]
    [SerializeField] private float handDrawTotalFrames;

    /// <summary>손 드로우 중 총기 노리쇠/슬라이드 모션이 시작되는 프레임.</summary>
    [Min(0f)]
    [SerializeField] private float weaponDrawStartFrame;

    /// <summary>총기 드로우 연동 클립의 총 프레임 수.</summary>
    [Min(0f)]
    [SerializeField] private float weaponDrawTotalFrames;

    /// <summary>단일 적중 시 적용할 기본 공격력.</summary>
    [Header("전투 성능")]
    [Min(0f)]
    [SerializeField] private float damage = 25f;

    /// <summary>초당 발사 또는 공격 횟수 (RPS).</summary>
    [Min(0.1f)]
    [SerializeField] private float fireRate = 10f;

    /// <summary>공격 입력을 유지할 때 연속 발사되는지 여부.</summary>
    [SerializeField] private bool isAutomatic = true;

    /// <summary>히트스캔 또는 근접 공격 최대 사거리 (미터).</summary>
    [Min(0.1f)]
    [SerializeField] private float range = 100f;

    /// <summary>근접 공격 시 사용할 구체 캐스트 반지름 (0이면 Raycast 사용, 미터).</summary>
    [Min(0f)]
    [SerializeField] private float meleeCastRadius;

    /// <summary>근접무기 우클릭 강공격(찌르기) 적중 데미지 (0 이하면 기본 데미지 사용).</summary>
    [Min(0f)]
    [SerializeField] private float heavyAttackDamage;

    /// <summary>근접무기 우클릭 강공격(찌르기) 후 대기 시간 (0 이하면 기본 발사 간격 사용, 초 단위).</summary>
    [Min(0f)]
    [SerializeField] private float heavyAttackCooldown;

    /// <summary>근접무기 우클릭 강공격(찌르기) 최대 사거리 (0 이하면 기본 사거리 사용, 미터).</summary>
    [Min(0f)]
    [SerializeField] private float heavyAttackRange;

    /// <summary>총기 히트스캔 구체 캐스트 반지름 오버라이드 (0 이하면 <see cref="PlayerWeaponController"/> 기본값 사용, 미터).</summary>
    [Min(0f)]
    [SerializeField] private float shotSphereRadiusOverride;

    /// <summary>거리별 4단계 데미지 감소 설정.</summary>
    [Header("거리별 데미지 감소 (Damage Falloff)")]
    [SerializeField] private DamageFalloffSettings damageFalloff = DamageFalloffSettings.Default;

    /// <summary>1회 발사 시 동시 발사할 펠릿(Raycast) 개수 (1이면 단일 사격, 2 이상이면 고정 탄착군 다중 Raycast).</summary>
    [Header("다중 펠릿 및 고정 탄착군")]
    [Min(1)]
    [SerializeField] private int pelletsPerShot = 1;

    /// <summary>발사마다 순환 적용할 고정 탄착군 프리셋 목록.</summary>
    [SerializeField] private WeaponSpreadPreset[] spreadPresets;

    /// <summary>1인칭 정조준(ADS) 시 고정 탄착군 각도에 곱하는 집탄 배율.</summary>
    [Range(0.1f, 1f)]
    [SerializeField] private float adsSpreadMultiplier = 1f;

    /// <summary>공격 시 탄약을 소모하는지 여부 (근접 무기는 false).</summary>
    [Header("탄약 및 재장전")]
    [SerializeField] private bool usesAmmo = true;

    /// <summary>탄창 최대 장탄 수.</summary>
    [Min(0)]
    [SerializeField] private int maxAmmo = 30;

    /// <summary>초기 및 최대 예비 탄약 수.</summary>
    [Min(0)]
    [SerializeField] private int maxReserveAmmo = 90;

    /// <summary>재장전 완료까지 소요되는 시간 (초 단위).</summary>
    [Min(0f)]
    [SerializeField] private float reloadTime = 2.5f;

    /// <summary>Start → Loop → Finish 흐름으로 1발씩 반복 장전하는 샷건 방식 여부.</summary>
    [SerializeField] private bool isShellReload;

    /// <summary>1발 장전 시 시작 모션(<c>Reload_Start</c>)의 서버 검증용 최소 대기 시간 (초 단위).</summary>
    [Min(0f)]
    [SerializeField] private float shellReloadStartDuration;

    /// <summary>1발 장전 루프(<c>Reload_Loop</c>) 1회당 서버 검증용 최소 장전 간격 (초 단위).</summary>
    [Min(0f)]
    [SerializeField] private float shellInsertInterval = 0.55f;

    /// <summary>발사 시 재생할 총성 오디오 클립.</summary>
    [Header("사운드")]
    [SerializeField] private AudioClip shotClip;

    /// <summary>무기 장착(드로우) 시 재생할 전용 오디오 클립 (비워두면 <see cref="reloadClips"/> 마지막 요소 사용).</summary>
    [SerializeField] private AudioClip drawClip;

    /// <summary>투척무기 조준 대기(좌클릭 홀드 시작) 시 재생할 오디오 클립.</summary>
    [SerializeField] private AudioClip throwAimClip;

    /// <summary>재장전 단계별 오디오 클립 (마지막 요소는 드로우 노리쇠/슬라이드 사운드로 공용).</summary>
    [SerializeField] private AudioClip[] reloadClips;

    /// <summary>사격 사운드 재생 볼륨 배율.</summary>
    [Range(0f, 1f)]
    [SerializeField] private float shotVolume = 1f;

    /// <summary>재장전 사운드 재생 볼륨 배율.</summary>
    [Range(0f, 1f)]
    [SerializeField] private float reloadVolume = 1f;

    /// <summary>1발 발사 시 카메라가 위로 튀는 상하 반동 각도 (도 단위).</summary>
    [Header("반동 및 화면 흔들림")]
    [Min(0f)]
    [SerializeField] private float recoilPitch;

    /// <summary>1발 발사 시 카메라 좌우 반동 최소 각도 (도 단위).</summary>
    [SerializeField] private float recoilYawMin;

    /// <summary>1발 발사 시 카메라 좌우 반동 최대 각도 (도 단위).</summary>
    [SerializeField] private float recoilYawMax;

    /// <summary>반동 목표 각도로 튀어 오르는 반응 속도.</summary>
    [Min(0.01f)]
    [SerializeField] private float recoilSnappiness = 20f;

    /// <summary>반동 오프셋이 원래 조준점으로 복귀하는 속도.</summary>
    [Min(0.01f)]
    [SerializeField] private float recoilReturnSpeed = 10f;

    /// <summary>연사 시 누적되는 좌우 반동 최대 절대 각도 제한 (도 단위).</summary>
    [Min(0f)]
    [SerializeField] private float maxRecoilYaw = 5f;

    /// <summary>발사 순간 미세 펄스 화면 흔들림 강도.</summary>
    [Min(0f)]
    [SerializeField] private float shakeIntensity;

    /// <summary>발사 순간 미세 펄스 화면 흔들림 지속 시간 (초 단위).</summary>
    [Min(0f)]
    [SerializeField] private float shakeDuration = 0.05f;

    /// <summary>1인칭 정조준 시 이 무기 전용으로 사용할 시야각 (0 이하면 카메라 기본 ADS FOV 사용, 도 단위).</summary>
    [Header("1인칭 정조준 (ADS)")]
    [Min(0f)]
    [SerializeField] private float adsFovOverride;

    /// <summary>무기 프리팹의 <c>AdsCameraAnchor</c> 로컬 좌표에 추가로 더할 미세 위치 오프셋 (로컬 단위).</summary>
    [SerializeField] private Vector3 adsAnchorLocalOffset;

    /// <summary>무기 프리팹의 <c>AdsCameraAnchor</c> 로컬 회전에 추가로 더할 미세 오일러 각도 (도 단위).</summary>
    [SerializeField] private Vector3 adsAnchorLocalRotationOffset;

    /// <summary>일반 1인칭(FPS) 시점에서 공통 무기 위치 오프셋에 추가로 더할 무기별 위치 보정 (카메라 로컬, 미터).</summary>
    [SerializeField] private Vector3 fpsWeaponOffsetAdjustment;

    /// <summary>일반 1인칭(FPS) 시점에서 공통 무기 회전 오프셋에 추가로 더할 무기별 회전 보정 (도 단위).</summary>
    [SerializeField] private Vector3 fpsWeaponRotationAdjustment;

    /// <summary>1인칭 정조준 발사 시 이 무기 전용 Z축 후퇴 반동 거리 (0 이하면 카메라 기본값 사용, 미터).</summary>
    [Min(0f)]
    [SerializeField] private float adsKickbackZOverride;

    /// <summary>1인칭 정조준 시 스코프 UI 오버레이를 표시하고 1인칭 손·총기 렌더러를 숨길지 여부.</summary>
    [SerializeField] private bool usesScopeOverlay;

    /// <summary>무기 전용 스코프 레티클 스프라이트 (비워두면 HUD 기본 스코프 이미지 사용).</summary>
    [SerializeField] private Sprite scopeOverlaySprite;

    /// <summary>스코프 정조준 중 1인칭 카메라 회전 감도에 곱하는 배율.</summary>
    [Range(0.05f, 1f)]
    [SerializeField] private float scopeSensitivityMultiplier = 1f;

    /// <summary>로컬 소유자 발사 시 물리 풀에서 배출할 탄피 <see cref="EjectedCasing"/> 프리팹 (비워두면 미사용).</summary>
    [Header("이펙트")]
    [SerializeField] private EjectedCasing casingPrefab;

    /// <summary>화염방사기 등 연속 스트림 다중 SphereCast 틱 판정 무기 여부.</summary>
    [Header("화염방사기 / 연속 스트림 설정")]
    [SerializeField] private bool isFlameStream;

    /// <summary>연속 화염 스트림 시작 구간(총구 근처)의 구체 판정 반지름 (미터).</summary>
    [Min(0.01f)]
    [SerializeField] private float flameStartRadius = 0.15f;

    /// <summary>연속 화염 스트림 최대 사거리 끝단의 구체 판정 반지름 (미터).</summary>
    [Min(0.01f)]
    [SerializeField] private float flameEndRadius = 0.65f;

    /// <summary>연속 화염 스트림 사거리를 분할해 판정할 다중 <c>SphereCast</c> 구간 수.</summary>
    [Range(1, 8)]
    [SerializeField] private int flameSegmentCount = 4;

    /// <summary>총구(<c>MuzzlePoint</c>)에 부착해 발사 유지 동안 재생할 화염 파티클 프리팹.</summary>
    [SerializeField] private GameObject flameStreamVfxPrefab;

    /// <summary>장착 시 플레이어 등뒤 소켓에 부착할 연료통 등 백팩 프리팹.</summary>
    [SerializeField] private GameObject backAttachmentPrefab;

    /// <summary>화염 스트림 발사 유지 중 모든 클라이언트에 루프 재생할 오디오 클립 (선택).</summary>
    [SerializeField] private AudioClip flameLoopClip;

    /// <summary>화염 스트림 상시 루프 사운드 볼륨 배율.</summary>
    [Range(0f, 1f)]
    [SerializeField] private float flameLoopVolume = 1f;

    /// <summary>화염 스트림 종료 시 사운드 페이드아웃 시간 (초 단위).</summary>
    [Min(0f)]
    [SerializeField] private float flameFadeOutDuration = 0.12f;

    /// <summary>화염 스트림 최초 분출 시 모든 클라이언트에 1회 강조 재생할 점화 오디오 클립 (선택).</summary>
    [SerializeField] private AudioClip flameAccentClip;

    /// <summary>화염 최초 분출 강조 사운드 볼륨 배율.</summary>
    [Range(0f, 1f)]
    [SerializeField] private float flameAccentVolume = 1f;

    /// <summary>짧은 연타 시 최초 분출 강조 사운드가 과도하게 반복되지 않도록 막는 최소 재재생 간격 (초, 0이면 매 분출마다 재생).</summary>
    [Min(0f)]
    [SerializeField] private float flameAccentCooldown = 0.8f;

    /// <summary>투척 시 서버에서 스폰할 네트워크 수류탄 프리팹.</summary>
    [Header("투척무기 설정")]
    [SerializeField] private NetworkGrenade grenadePrefab;

    /// <summary>투척 초기 속력 (m/s).</summary>
    [Min(0.1f)]
    [SerializeField] private float throwForce = 14f;

    /// <summary>조준 방향에 더할 상방 각도 보정 비율.</summary>
    [SerializeField] private float throwUpwardBias = 0.25f;

    /// <summary>투척 시 수류탄 각 축에 적용할 랜덤 회전 각속도 최대 크기 (rad/s).</summary>
    [Min(0f)]
    [SerializeField] private float throwRandomTorque = 8f;

    /// <summary>투척 후 폭발까지 대기하는 신관 시간 (초 단위).</summary>
    [Min(0.1f)]
    [SerializeField] private float grenadeFuseTime = 3f;

    /// <summary>폭발 피해 반경 (미터).</summary>
    [Min(0.1f)]
    [SerializeField] private float explosionRadius = 5f;

    /// <summary>폭발 반경 끝자락에 적용할 최소 데미지 (중심 최대 데미지는 <see cref="damage"/> 사용).</summary>
    [Min(0f)]
    [SerializeField] private float explosionMinDamage = 25f;

    /// <summary>투척 원점 기준 전방 스폰 오프셋 (미터).</summary>
    [Min(0f)]
    [SerializeField] private float throwSpawnForwardOffset = 0.45f;

    /// <summary>투척 원점 기준 우측(오른손/어깨) 스폰 오프셋 (미터).</summary>
    [SerializeField] private float throwSpawnRightOffset = 0.15f;

    /// <summary>투척 원점 기준 상방 스폰 오프셋 (미터).</summary>
    [SerializeField] private float throwSpawnUpOffset = 0.1f;

    // ***************************************************************
    // Properties
    // ***************************************************************

    /// <summary>고유 무기 식별자.</summary>
    public string WeaponId => weaponId;

    /// <summary>무기 이름.</summary>
    public string WeaponName => weaponName;

    /// <summary>대응하는 장착 무기 모드.</summary>
    public EWeaponType WeaponType => weaponType;

    /// <summary>이 무기가 장착되는 키 입력 슬롯 카테고리.</summary>
    public EWeaponSlotType SlotType => slotType;

    /// <summary>무기 분류.</summary>
    public EWeaponCategory Category => category;

    /// <summary>인게임 HUD 툴바 및 무기 정보에 표시할 무기 아이콘.</summary>
    public Sprite WeaponIcon => weaponIcon;

    /// <summary>오른손 소켓 장착용 프리팹.</summary>
    public GameObject EquippedPrefab => equippedPrefab;

    /// <summary>월드 픽업 비주얼용 프리팹.</summary>
    public GameObject WorldVisualPrefab => worldVisualPrefab != null ? worldVisualPrefab : equippedPrefab;

    /// <summary>무기 오브젝트 <see cref="Animator"/> 컨트롤러.</summary>
    public RuntimeAnimatorController WeaponAnimController => weaponAnimController;

    /// <summary>오른손 본 기준 무기 로컬 위치.</summary>
    public Vector3 GripPosition => gripPosition;

    /// <summary>오른손 본 기준 무기 로컬 오일러 회전각 (도 단위).</summary>
    public Vector3 GripRotation => gripRotation;

    /// <summary>오른손 본 기준 무기 로컬 스케일.</summary>
    public Vector3 GripScale => gripScale;

    /// <summary>왼손 본 기준 샷건 산탄 로컬 위치.</summary>
    public Vector3 ShellGripPosition => shellGripPosition;

    /// <summary>왼손 본 기준 샷건 산탄 로컬 오일러 회전각 (도 단위).</summary>
    public Vector3 ShellGripRotation => shellGripRotation;

    /// <summary>왼손 본 기준 샷건 산탄 로컬 스케일.</summary>
    public Vector3 ShellGripScale => shellGripScale;

    /// <summary>바닥 월드 픽업 모델 스케일.</summary>
    public Vector3 WorldPickupScale => worldPickupScale;

    /// <summary>바닥 월드 픽업용 복합 <see cref="BoxCollider"/> 정의 배열.</summary>
    public WeaponColliderBox[] WorldPickupColliders => worldPickupColliders;

    /// <summary>장착 이동 시 조준 달리기 클립 사용 여부.</summary>
    public bool UsesAimLocomotion => usesAimLocomotion;

    /// <summary>손 드로우 오버라이드 클립.</summary>
    public AnimationClip HandDrawClip => handDrawClip;

    /// <summary>손 대기/조준 오버라이드 클립.</summary>
    public AnimationClip HandIdleClip => handIdleClip;

    /// <summary>손 기본 공격/사격 오버라이드 클립.</summary>
    public AnimationClip HandAttackClip => handAttackClip;

    /// <summary>손 2타 근접 공격 오버라이드 클립.</summary>
    public AnimationClip HandSecondaryAttackClip => handSecondaryAttackClip;

    /// <summary>손 우클릭 근접 강공격(찌르기) 오버라이드 클립.</summary>
    public AnimationClip HandHeavyAttackClip => handHeavyAttackClip;

    /// <summary>손 재장전 오버라이드 클립.</summary>
    public AnimationClip HandReloadClip => handReloadClip;

    /// <summary>손 1발 장전 시작 오버라이드 클립.</summary>
    public AnimationClip HandReloadStartClip => handReloadStartClip;

    /// <summary>손 1발 장전 루프 오버라이드 클립.</summary>
    public AnimationClip HandReloadLoopClip => handReloadLoopClip;

    /// <summary>손 1발 장전 마무리 오버라이드 클립.</summary>
    public AnimationClip HandReloadFinishClip => handReloadFinishClip;

    /// <summary>투척무기 조준 홀드 오버라이드 클립.</summary>
    public AnimationClip HandGrenadeAimClip => handGrenadeAimClip;

    /// <summary>손 발사 클립 총 프레임 수.</summary>
    public float HandShotFrames => handShotFrames;

    /// <summary>총기 발사 클립 총 프레임 수.</summary>
    public float WeaponShotFrames => weaponShotFrames;

    /// <summary>손 재장전 클립 총 프레임 수.</summary>
    public float HandReloadTotalFrames => handReloadTotalFrames;

    /// <summary>손 재장전 중 총기 모션 시작 프레임.</summary>
    public float WeaponReloadStartFrame => weaponReloadStartFrame;

    /// <summary>총기 재장전 클립 총 프레임 수.</summary>
    public float WeaponReloadTotalFrames => weaponReloadTotalFrames;

    /// <summary>손 드로우 클립 총 프레임 수.</summary>
    public float HandDrawTotalFrames => handDrawTotalFrames;

    /// <summary>손 드로우 중 총기 모션 시작 프레임.</summary>
    public float WeaponDrawStartFrame => weaponDrawStartFrame;

    /// <summary>총기 드로우 연동 클립 총 프레임 수.</summary>
    public float WeaponDrawTotalFrames => weaponDrawTotalFrames;

    /// <summary>단일 적중 데미지.</summary>
    public float Damage => damage;

    /// <summary>초당 발사 횟수.</summary>
    public float FireRate => fireRate;

    /// <summary>연속 공격 사이 최소 대기 시간 (초 단위).</summary>
    public float AttackCooldown => fireRate > 0f ? 1f / fireRate : 0f;

    /// <summary>연사 가능 여부.</summary>
    public bool IsAutomatic => isAutomatic;

    /// <summary>최대 사거리 (미터).</summary>
    public float Range => range;

    /// <summary>근접 구체 캐스트 반지름 (미터).</summary>
    public float MeleeCastRadius => meleeCastRadius;

    /// <summary>근접 우클릭 강공격(찌르기) 지원 여부.</summary>
    public bool HasHeavyAttack => category == EWeaponCategory.Melee && (handHeavyAttackClip != null || heavyAttackDamage > 0f);

    /// <summary>근접 우클릭 강공격(찌르기) 데미지.</summary>
    public float HeavyAttackDamage => heavyAttackDamage > 0f ? heavyAttackDamage : damage;

    /// <summary>근접 우클릭 강공격(찌르기) 대기 시간 (초 단위).</summary>
    public float HeavyAttackCooldown => heavyAttackCooldown > 0f ? heavyAttackCooldown : AttackCooldown;

    /// <summary>근접 우클릭 강공격(찌르기) 최대 사거리 (미터).</summary>
    public float HeavyAttackRange => heavyAttackRange > 0f ? heavyAttackRange : range;

    /// <summary>총기 구체 캐스트 반지름 오버라이드 (0 이하면 기본값 사용, 미터).</summary>
    public float ShotSphereRadiusOverride => shotSphereRadiusOverride;

    /// <summary>거리별 4단계 데미지 감소 설정.</summary>
    public DamageFalloffSettings DamageFalloff => damageFalloff;

    /// <summary>1회 발사 시 동시 발사할 펠릿(Raycast) 개수.</summary>
    public int PelletsPerShot => Mathf.Max(1, pelletsPerShot);

    /// <summary>다중 펠릿 산탄 발사 무기 여부.</summary>
    public bool IsMultiPellet => pelletsPerShot > 1;

    /// <summary>순환 적용할 고정 탄착군 프리셋 배열.</summary>
    public WeaponSpreadPreset[] SpreadPresets => spreadPresets;

    /// <summary>1인칭 정조준 시 탄착군 각도 배율.</summary>
    public float AdsSpreadMultiplier => adsSpreadMultiplier;

    /// <summary>탄약 소모 여부.</summary>
    public bool UsesAmmo => usesAmmo;

    /// <summary>탄창 최대 용량.</summary>
    public int MaxAmmo => maxAmmo;

    /// <summary>최대 예비 탄약 수.</summary>
    public int MaxReserveAmmo => maxReserveAmmo;

    /// <summary>재장전 소요 시간 (초 단위).</summary>
    public float ReloadTime => reloadTime;

    /// <summary>1발씩 반복 장전하는 샷건 방식 여부.</summary>
    public bool IsShellReload => isShellReload;

    /// <summary>1발 장전 시작 모션 최소 대기 시간 (초 단위).</summary>
    public float ShellReloadStartDuration => shellReloadStartDuration;

    /// <summary>1발 장전 루프 1회당 최소 장전 간격 (초 단위).</summary>
    public float ShellInsertInterval => shellInsertInterval;

    /// <summary>발사 시 재생할 총성 오디오 클립.</summary>
    public AudioClip ShotClip => shotClip;

    /// <summary>재장전 단계별 오디오 클립 배열.</summary>
    public AudioClip[] ReloadClips => reloadClips;

    /// <summary>드로우 시 재생할 오디오 클립 (<see cref="drawClip"/> 우선, 비어 있으면 <see cref="reloadClips"/> 마지막 요소).</summary>
    public AudioClip DrawSoundClip => drawClip != null
        ? drawClip
        : (reloadClips != null && reloadClips.Length > 0 ? reloadClips[reloadClips.Length - 1] : null);

    /// <summary>투척무기 조준 대기(좌클릭 홀드 시작) 시 재생할 오디오 클립.</summary>
    public AudioClip ThrowAimClip => throwAimClip;

    /// <summary>사격 사운드 볼륨 배율.</summary>
    public float ShotVolume => shotVolume;

    /// <summary>재장전 사운드 볼륨 배율.</summary>
    public float ReloadVolume => reloadVolume;

    /// <summary>1발 발사 시 상하 반동 각도 (도 단위).</summary>
    public float RecoilPitch => recoilPitch;

    /// <summary>1발 발사 시 좌우 반동 최소 각도 (도 단위).</summary>
    public float RecoilYawMin => recoilYawMin;

    /// <summary>1발 발사 시 좌우 반동 최대 각도 (도 단위).</summary>
    public float RecoilYawMax => recoilYawMax;

    /// <summary>반동 반응 속도.</summary>
    public float RecoilSnappiness => recoilSnappiness;

    /// <summary>반동 원점 복귀 속도.</summary>
    public float RecoilReturnSpeed => recoilReturnSpeed;

    /// <summary>누적 좌우 반동 최대 절대 각도 제한 (도 단위).</summary>
    public float MaxRecoilYaw => maxRecoilYaw;

    /// <summary>발사 순간 미세 펄스 화면 흔들림 강도.</summary>
    public float ShakeIntensity => shakeIntensity;

    /// <summary>발사 순간 미세 펄스 화면 흔들림 지속 시간 (초 단위).</summary>
    public float ShakeDuration => shakeDuration;

    /// <summary>1인칭 정조준 시 이 무기 전용 시야각 (0 이하면 기본 ADS FOV 사용).</summary>
    public float AdsFovOverride => adsFovOverride;

    /// <summary><c>AdsCameraAnchor</c> 로컬 좌표 추가 미세 오프셋.</summary>
    public Vector3 AdsAnchorLocalOffset => adsAnchorLocalOffset;

    /// <summary><c>AdsCameraAnchor</c> 로컬 회전 추가 미세 오일러 각도 (도 단위).</summary>
    public Vector3 AdsAnchorLocalRotationOffset => adsAnchorLocalRotationOffset;

    /// <summary>일반 1인칭(FPS) 시점에서 공통 무기 위치 오프셋에 더할 무기별 위치 보정 (카메라 로컬, 미터).</summary>
    public Vector3 FpsWeaponOffsetAdjustment => fpsWeaponOffsetAdjustment;

    /// <summary>일반 1인칭(FPS) 시점에서 공통 무기 회전 오프셋에 더할 무기별 회전 보정 (도 단위).</summary>
    public Vector3 FpsWeaponRotationAdjustment => fpsWeaponRotationAdjustment;

    /// <summary>1인칭 정조준 발사 시 이 무기 전용 Z축 후퇴 반동 거리 (0 이하면 기본값 사용, 미터).</summary>
    public float AdsKickbackZOverride => adsKickbackZOverride;

    /// <summary>1인칭 정조준 시 스코프 UI 오버레이를 사용하는지 여부.</summary>
    public bool UsesScopeOverlay => usesScopeOverlay;

    /// <summary>무기 전용 스코프 레티클 스프라이트 (없으면 기본 이미지 사용).</summary>
    public Sprite ScopeOverlaySprite => scopeOverlaySprite;

    /// <summary>스코프 정조준 중 1인칭 카메라 회전 감도 배율.</summary>
    public float ScopeSensitivityMultiplier => scopeSensitivityMultiplier;

    /// <summary>로컬 소유자 발사 시 물리 풀에서 배출할 탄피 <see cref="EjectedCasing"/> 프리팹.</summary>
    public EjectedCasing CasingPrefab => casingPrefab;

    /// <summary>화염방사기 등 연속 스트림 다중 SphereCast 틱 판정 무기 여부.</summary>
    public bool IsFlameStream => isFlameStream;

    /// <summary>연속 화염 스트림 시작 구간 구체 판정 반지름 (미터).</summary>
    public float FlameStartRadius => flameStartRadius;

    /// <summary>연속 화염 스트림 최대 사거리 끝단 구체 판정 반지름 (미터).</summary>
    public float FlameEndRadius => flameEndRadius;

    /// <summary>연속 화염 스트림 다중 <c>SphereCast</c> 분할 구간 수.</summary>
    public int FlameSegmentCount => Mathf.Max(1, flameSegmentCount);

    /// <summary>총구에 부착할 화염 스트림 파티클 프리팹.</summary>
    public GameObject FlameStreamVfxPrefab => flameStreamVfxPrefab;

    /// <summary>장착 시 등뒤 소켓에 부착할 백팩/연료통 프리팹.</summary>
    public GameObject BackAttachmentPrefab => backAttachmentPrefab;

    /// <summary>화염 스트림 발사 유지 중 모든 클라이언트에 루프 재생할 오디오 클립.</summary>
    public AudioClip FlameLoopClip => flameLoopClip;

    /// <summary>화염 스트림 상시 루프 사운드 볼륨 배율.</summary>
    public float FlameLoopVolume => flameLoopVolume;

    /// <summary>화염 스트림 종료 시 사운드 페이드아웃 시간 (초 단위).</summary>
    public float FlameFadeOutDuration => flameFadeOutDuration;

    /// <summary>화염 스트림 최초 분출 시 모든 클라이언트에 강조 재생할 오디오 클립.</summary>
    public AudioClip FlameAccentClip => flameAccentClip;

    /// <summary>화염 최초 분출 강조 사운드 볼륨 배율.</summary>
    public float FlameAccentVolume => flameAccentVolume;

    /// <summary>최초 분출 강조 사운드의 최소 재재생 간격 (초 단위).</summary>
    public float FlameAccentCooldown => flameAccentCooldown;

    /// <summary>투척무기 카테고리 여부.</summary>
    public bool IsThrowable => category == EWeaponCategory.Throwable;

    /// <summary>투척 시 서버에서 스폰할 네트워크 수류탄 프리팹.</summary>
    public NetworkGrenade GrenadePrefab => grenadePrefab;

    /// <summary>투척 초기 속력 (m/s).</summary>
    public float ThrowForce => throwForce;

    /// <summary>조준 방향에 더할 상방 각도 보정 비율.</summary>
    public float ThrowUpwardBias => throwUpwardBias;

    /// <summary>투척 시 적용할 랜덤 회전 각속도 최대 크기 (rad/s).</summary>
    public float ThrowRandomTorque => throwRandomTorque;

    /// <summary>투척 후 폭발까지 대기하는 신관 시간 (초 단위).</summary>
    public float GrenadeFuseTime => grenadeFuseTime;

    /// <summary>폭발 피해 반경 (미터).</summary>
    public float ExplosionRadius => explosionRadius;

    /// <summary>폭발 반경 끝자락 최소 데미지.</summary>
    public float ExplosionMinDamage => explosionMinDamage;

    /// <summary>투척 원점 기준 전방 스폰 오프셋 (미터).</summary>
    public float ThrowSpawnForwardOffset => throwSpawnForwardOffset;

    /// <summary>투척 원점 기준 우측 스폰 오프셋 (미터).</summary>
    public float ThrowSpawnRightOffset => throwSpawnRightOffset;

    /// <summary>투척 원점 기준 상방 스폰 오프셋 (미터).</summary>
    public float ThrowSpawnUpOffset => throwSpawnUpOffset;

    // ***************************************************************
    // ScriptableObject
    // ***************************************************************

    private void OnValidate()
    {
        damage = Mathf.Max(0f, damage);

        damageFalloff.level2Distance = Mathf.Max(0f, damageFalloff.level2Distance);
        damageFalloff.level3Distance = Mathf.Max(damageFalloff.level2Distance, damageFalloff.level3Distance);
        damageFalloff.level4Distance = Mathf.Max(damageFalloff.level3Distance, damageFalloff.level4Distance);

        damageFalloff.level2To3Damage = Mathf.Clamp(damageFalloff.level2To3Damage, 0f, damage);
        damageFalloff.level3To4Damage = Mathf.Clamp(damageFalloff.level3To4Damage, 0f, damageFalloff.level2To3Damage);
        damageFalloff.minDamage = Mathf.Clamp(damageFalloff.minDamage, 0f, damageFalloff.level3To4Damage);
    }

    // ***************************************************************
    // Public Control API
    // ***************************************************************

    /// <summary>사거리(<paramref name="distance"/>)에 따른 4단계 감소 데미지를 계산한다.</summary>
    public float EvaluateDamage(float distance)
    {
        return EvaluateDamage(distance, out _);
    }

    /// <summary>사거리(<paramref name="distance"/>)에 따른 최종 데미지와 적용된 거리 레벨(1~4)을 계산한다.</summary>
    public float EvaluateDamage(float distance, out int falloffLevel)
    {
        float baseDamage = Mathf.Max(0f, damage);
        if (!damageFalloff.enableDamageFalloff || category == EWeaponCategory.Melee)
        {
            falloffLevel = 1;
            return baseDamage;
        }

        float safeDistance = float.IsFinite(distance) ? Mathf.Max(0f, distance) : float.PositiveInfinity;
        float d2 = Mathf.Max(0f, damageFalloff.level2Distance);
        float d3 = Mathf.Max(d2, damageFalloff.level3Distance);
        float d4 = Mathf.Max(d3, damageFalloff.level4Distance);

        float tier2Damage = Mathf.Clamp(damageFalloff.level2To3Damage, 0f, baseDamage);
        float tier3Damage = Mathf.Clamp(damageFalloff.level3To4Damage, 0f, tier2Damage);
        float minDmg = Mathf.Clamp(damageFalloff.minDamage, 0f, tier3Damage);

        if (safeDistance <= d2)
        {
            falloffLevel = 1;
            return baseDamage;
        }

        if (safeDistance <= d3)
        {
            falloffLevel = 2;
            if (!damageFalloff.useLinearFalloff) return tier2Damage;

            float span = d3 - d2;
            float t = span > 0.0001f ? Mathf.Clamp01((safeDistance - d2) / span) : 1f;
            return Mathf.Lerp(baseDamage, tier2Damage, t);
        }

        if (safeDistance <= d4)
        {
            falloffLevel = 3;
            if (!damageFalloff.useLinearFalloff) return tier3Damage;

            float span = d4 - d3;
            float t = span > 0.0001f ? Mathf.Clamp01((safeDistance - d3) / span) : 1f;
            return Mathf.Lerp(tier2Damage, tier3Damage, t);
        }

        falloffLevel = 4;
        return minDmg;
    }

    /// <summary>재장전 단계 번호(<paramref name="step"/>: 1부터 시작)에 해당하는 오디오 클립을 반환한다.</summary>
    public AudioClip GetReloadClip(int step)
    {
        int index = step - 1;
        if (reloadClips == null || index < 0 || index >= reloadClips.Length) return null;
        return reloadClips[index];
    }

    /// <summary><paramref name="presetIndex"/>에 대응하는 고정 탄착군 프리셋을 반환한다.</summary>
    public WeaponSpreadPreset GetSpreadPreset(int presetIndex)
    {
        if (spreadPresets == null || spreadPresets.Length == 0) return default;
        int safeIndex = ((presetIndex % spreadPresets.Length) + spreadPresets.Length) % spreadPresets.Length;
        return spreadPresets[safeIndex];
    }
}
