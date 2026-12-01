using FishNet.Object;
using UnityEngine;

/// <summary>피해와 카메라 진동 없이 모든 클라이언트에 연막을 생성하는 네트워크 연막탄 투척체.</summary>
public class NetworkSmokeGrenade : NetworkGrenade
{
    // ***************************************************************
    // Fields
    // ***************************************************************

    /// <summary>연막이 터질 때 재생할 오디오 클립 (비워두면 생략).</summary>
    [Header("연막탄 사운드")]
    [SerializeField] private AudioClip smokeSfx;

    /// <summary>연막 사운드 재생 볼륨.</summary>
    [Range(0f, 1f)]
    [SerializeField] private float smokeSfxVolume = 1f;

    // ***************************************************************
    // NetworkGrenade
    // ***************************************************************

    /// <summary>서버에서 피해 판정 없이 연막 생성을 클라이언트에 전파한다.</summary>
    [Server]
    protected override void DetonateOnServer(Vector3 explosionPos)
    {
        OnSmokeDetonatedClientRpc(explosionPos);
    }

    // ***************************************************************
    // Network RPCs
    // ***************************************************************

    /// <summary>모든 클라이언트에서 연막 VFX와 사운드를 재생한다.</summary>
    [ObserversRpc]
    private void OnSmokeDetonatedClientRpc(Vector3 explosionPos)
    {
        HideVisuals();

        if (ExplosionVfxPrefab != null)
        {
            GameObject vfx = Instantiate(ExplosionVfxPrefab, explosionPos, Quaternion.identity);
            Destroy(vfx, Mathf.Max(0.1f, VfxAutoDestroyTime));
        }

        if (smokeSfx != null)
        {
            AudioSource.PlayClipAtPoint(smokeSfx, explosionPos, smokeSfxVolume);
        }

        InvokeExplodedEvents(explosionPos);
    }
}
