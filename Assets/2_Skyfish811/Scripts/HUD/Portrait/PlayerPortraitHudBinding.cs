using System;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(RawImage))]
public sealed class PlayerPortraitHudBinding : MonoBehaviour
{
    [Serializable]
    private struct PropPortrait
    {
        [SerializeField] internal EPropType propType;
        [SerializeField] internal Texture2D texture;
    }

    [SerializeField] private PropPortrait[] _portraits = Array.Empty<PropPortrait>();

    private RawImage _image;
    private PlayerController _player;

    private void Awake()
    {
        _image = GetComponent<RawImage>();
    }

    private void OnEnable()
    {
        PlayerController.OnLocalPlayerStarted += Bind;
        PlayerController.OnLocalPlayerStopped += HandlePlayerStopped;
        Clear();
        Bind(PlayerController.LocalPlayer);
    }

    private void OnDisable()
    {
        PlayerController.OnLocalPlayerStarted -= Bind;
        PlayerController.OnLocalPlayerStopped -= HandlePlayerStopped;
        Clear();
    }

    private void Bind(PlayerController player)
    {
        if (player == null || !player.IsOwner || !player.IsSpawned)
            return;

        _player = player;
        Texture2D texture = FindPortrait(player.PropType);
        _image.texture = texture;
        _image.enabled = texture != null;
    }

    private Texture2D FindPortrait(EPropType propType)
    {
        foreach (PropPortrait portrait in _portraits)
        {
            if (portrait.propType == propType)
                return portrait.texture;
        }

        return null;
    }

    private void HandlePlayerStopped(PlayerController player)
    {
        if (player == _player)
            Clear();
    }

    private void Clear()
    {
        _player = null;
        _image.texture = null;
        _image.enabled = false;
    }
}
