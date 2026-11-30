using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(RawImage))]
public sealed class PlayerPortraitHudBinding : MonoBehaviour
{
    private const string PortraitScenePath = "Assets/2_Skyfish811/1_Scene/PropProfile.unity";

    private RawImage _image;
    private PlayerController _player;
    private PortraitScene _portrait;
    private EPropType? _displayedProp;
    private AsyncOperation _loadOperation;
    private AsyncOperation _unloadOperation;
    private bool _ownsScene;

    private void Awake()
    {
        _image = GetComponent<RawImage>();
    }

    private void OnEnable()
    {
        PlayerController.OnLocalPlayerStarted += Bind;
        PlayerController.OnLocalPlayerStopped += HandlePlayerStopped;
        ClearPortrait();
        Bind(PlayerController.LocalPlayer);
    }

    private void OnDisable()
    {
        PlayerController.OnLocalPlayerStarted -= Bind;
        PlayerController.OnLocalPlayerStopped -= HandlePlayerStopped;
        _player = null;
        ClearPortrait();
        ReleaseScene();
    }

    private void LateUpdate()
    {
        // The player exposes the current type but has no prop-change event.
        if (_player != null && _portrait != null && _displayedProp != _player.PropType)
            RefreshPortrait();
    }

    private void Bind(PlayerController player)
    {
        if (player == null || !player.IsOwner || !player.IsSpawned)
            return;

        _player = player;
        ConnectPortraitScene();
    }

    private void ConnectPortraitScene()
    {
        if (_loadOperation != null || _unloadOperation != null)
            return;

        Scene scene = SceneManager.GetSceneByPath(PortraitScenePath);
        if (scene.isLoaded)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                _portrait = root.GetComponentInChildren<PortraitScene>();
                if (_portrait != null)
                {
                    RefreshPortrait();
                    return;
                }
            }

            Debug.LogError("PropProfile does not contain a PortraitScene component.", this);
            return;
        }

        int buildIndex = SceneUtility.GetBuildIndexByScenePath(PortraitScenePath);
        if (buildIndex < 0)
        {
            Debug.LogError("Add PropProfile to the build scene list to display the player portrait.", this);
            return;
        }

        _loadOperation = SceneManager.LoadSceneAsync(buildIndex, LoadSceneMode.Additive);
        _ownsScene = true;
        _loadOperation.completed += _ =>
        {
            _loadOperation = null;
            if (this != null && isActiveAndEnabled && _player != null)
                ConnectPortraitScene();
            else
                ReleaseScene();
        };
    }

    private void RefreshPortrait()
    {
        EPropType prop = _player.PropType;
        _displayedProp = prop;
        _image.texture = _portrait.ShowProp(prop) ? _portrait.Output : null;
        _image.enabled = _image.texture != null;
    }

    private void HandlePlayerStopped(PlayerController player)
    {
        if (player != _player)
            return;

        _player = null;
        ClearPortrait();
    }

    private void ClearPortrait()
    {
        _displayedProp = null;
        _image.texture = null;
        _image.enabled = false;
        if (_portrait != null)
            _portrait.Clear();
    }

    private void ReleaseScene()
    {
        if (!_ownsScene || _loadOperation != null)
            return;

        _ownsScene = false;
        _portrait = null;
        Scene scene = SceneManager.GetSceneByPath(PortraitScenePath);
        if (!scene.isLoaded)
            return;

        _unloadOperation = SceneManager.UnloadSceneAsync(scene);
        if (_unloadOperation == null)
            return;

        _unloadOperation.completed += _ =>
        {
            _unloadOperation = null;
            if (this != null && isActiveAndEnabled && _player != null)
                ConnectPortraitScene();
        };
    }
}
