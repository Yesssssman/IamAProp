using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(UserHudController))]
public sealed class PlayerHealthHudBinding : MonoBehaviour
{
    private UserHudController _view;
    private PlayerController _player;
    private PlayerHealth _health;
    private bool _snapNextPositiveHealth;

    private void Awake()
    {
        _view = GetComponent<UserHudController>();
    }

    private void OnEnable()
    {
        PlayerController.OnLocalPlayerStarted += Bind;
        PlayerController.OnLocalPlayerStopped += HandleLocalPlayerStopped;

        PlayerController player = PlayerController.LocalPlayer;
        if (player != null && player.IsSpawned && player.IsOwner)
            Bind(player);
        else
            _view.ClearHealth();
    }

    private void OnDisable()
    {
        PlayerController.OnLocalPlayerStarted -= Bind;
        PlayerController.OnLocalPlayerStopped -= HandleLocalPlayerStopped;
        Unbind();
    }

    private void Bind(PlayerController player)
    {
        if (player == null || !player.IsOwner || player == _player)
            return;

        Unbind();
        if (!player.TryGetComponent(out PlayerHealth health))
        {
            _view.ClearHealth();
            return;
        }

        _player = player;
        _health = health;
        _health.OnHealthChanged += HandleHealthChanged;
        float currentHp = _health.CurrentHealth;
        _snapNextPositiveHealth = currentHp <= 0f;
        _view.SetHealthImmediate(currentHp, _health.MaxHealth);
    }

    private void HandleHealthChanged(float currentHp, float maxHp)
    {
        // The first positive value after zero is a spawn or respawn snapshot.
        if (_snapNextPositiveHealth && currentHp > 0f)
            _view.SetHealthImmediate(currentHp, maxHp);
        else
            _view.SetHealth(currentHp, maxHp);

        _snapNextPositiveHealth = currentHp <= 0f;
    }

    private void HandleLocalPlayerStopped(PlayerController player)
    {
        if (player != _player)
            return;

        Unbind();
        _view.ClearHealth();
    }

    private void Unbind()
    {
        if (_health != null)
            _health.OnHealthChanged -= HandleHealthChanged;

        _health = null;
        _player = null;
        _snapNextPositiveHealth = false;
    }
}
