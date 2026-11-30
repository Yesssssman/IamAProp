using System.Collections;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class WeaponHudPreviewHost : MonoBehaviour
{
    private const string LoopbackAddress = "127.0.0.1";
    private const ushort PreviewPort = 17839;

    [SerializeField] private NetworkManager _networkManager;
    [SerializeField] private WeaponDataSO _primaryWeapon;
    [SerializeField] private WeaponDataSO _secondaryWeapon;

    private IEnumerator Start()
    {
        // DynamicSpawner subscribes to the start-scene event in its Start.
        yield return null;

        if (_networkManager == null || _primaryWeapon == null || _secondaryWeapon == null)
        {
            Debug.LogError("HUD 프리뷰의 네트워크 매니저와 시작 무기를 연결해 주세요.", this);
            yield break;
        }

        if (_networkManager.IsServerStarted || _networkManager.IsClientStarted)
            yield break;

        SceneManager.SetActiveScene(gameObject.scene);
        Transport transport = _networkManager.TransportManager.Transport;
        transport.SetServerBindAddress(LoopbackAddress, IPAddressType.IPv4);

        if (!_networkManager.ServerManager.StartConnection(PreviewPort))
        {
            Debug.LogError($"HUD 프리뷰의 로컬 서버를 {PreviewPort} 포트에서 시작하지 못했습니다.", this);
            yield break;
        }

        if (!_networkManager.ClientManager.StartConnection(LoopbackAddress, PreviewPort))
        {
            _networkManager.ServerManager.StopConnection(sendDisconnectMessage: false);
            Debug.LogError("HUD 프리뷰의 로컬 서버에 접속하지 못했습니다.", this);
            yield break;
        }

        float deadline = Time.realtimeSinceStartup + 10f;
        while (PlayerController.LocalPlayer == null && Time.realtimeSinceStartup < deadline)
            yield return null;

        PlayerController player = PlayerController.LocalPlayer;
        if (player == null || !player.TryGetComponent(out PlayerWeaponInventory inventory) || !inventory.IsServerInitialized)
        {
            Debug.LogError("HUD 프리뷰의 로컬 플레이어가 스폰되지 않았거나 무기 인벤토리가 없습니다.", this);
            yield break;
        }

        var loadout = new PlayerLoadoutSelection
        {
            PrimaryWeaponId = _primaryWeapon.WeaponId,
            SecondaryWeaponId = _secondaryWeapon.WeaponId
        };
        inventory.ApplyLoadout(in loadout);
    }
}
