using UnityEngine;
using UnityEngine.InputSystem;

public sealed class DamageDirectionPreviewInput : MonoBehaviour
{
    private const float PreviewDamage = 10f;

    private enum KeyboardLayout
    {
        Standalone,
        PlayerHud
    }

    private static readonly Key[] StandaloneKeys =
    {
        Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4,
        Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8
    };

    private static readonly Key[] PlayerHudKeys =
    {
        Key.F1, Key.F2, Key.F3, Key.F4,
        Key.F5, Key.F6, Key.F7, Key.F8
    };

    [SerializeField] private DamageDirectionIndicator _indicator;
    [SerializeField] private Transform _view;
    [SerializeField] private KeyboardLayout _keyboardLayout;
    [SerializeField, Min(1f)] private float _turnDegreesPerSecond = 135f;
    [SerializeField, Min(0.1f)] private float _moveMetersPerSecond = 5f;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (_keyboardLayout == KeyboardLayout.Standalone && _view != null)
        {
            float deltaTime = Time.unscaledDeltaTime;
            float turn = (keyboard.eKey.isPressed ? 1f : 0f) - (keyboard.qKey.isPressed ? 1f : 0f);
            if (turn != 0f)
                _view.Rotate(Vector3.up, turn * _turnDegreesPerSecond * deltaTime, Space.World);

            float horizontal = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
            float vertical = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
            Vector3 forward = Vector3.ProjectOnPlane(_view.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 offset = Vector3.ClampMagnitude(right * horizontal + forward * vertical, 1f);
            _view.position += offset * (_moveMetersPerSecond * deltaTime);
        }

        Key[] keys = _keyboardLayout == KeyboardLayout.PlayerHud ? PlayerHudKeys : StandaloneKeys;
        if (_keyboardLayout == KeyboardLayout.PlayerHud && keyboard.f9Key.wasPressedThisFrame)
            ResetPreviewHealth();

        for (int index = 0; index < keys.Length; index++)
        {
            if (keyboard[keys[index]].wasPressedThisFrame)
                PreviewHit(index);
        }
    }

    public void PreviewHit(int directionIndex)
    {
        if (_indicator == null || directionIndex < 0 || directionIndex >= StandaloneKeys.Length)
            return;

        Transform view = _view != null ? _view : Camera.main?.transform;
        bool playerHud = _keyboardLayout == KeyboardLayout.PlayerHud;
        PlayerController localPlayer = playerHud ? PlayerController.LocalPlayer : null;
        if (view == null || (playerHud && localPlayer == null))
            return;

        Transform player = playerHud ? localPlayer.transform : view;
        Vector3 forward = Vector3.ProjectOnPlane(view.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.Cross(view.right, Vector3.up);

        Vector3 direction = Quaternion.AngleAxis(directionIndex * 45f, Vector3.up) * forward.normalized;
        Vector3 sourcePosition = player.position + direction * 5f;
        if (playerHud)
        {
            PlayerHealth health = GetPreviewHealth();
            if (health == null)
                return;

            float previousHealth = health.CurrentHealth;
            var hit = new DamageHitInfo { HitDirection = -direction };
            health.TakeDamage(PreviewDamage, null, in hit);
            if (health.CurrentHealth >= previousHealth)
                return;
        }

        _indicator.Show(sourcePosition, player, view);
    }

    public void ResetPreviewHealth()
    {
        GetPreviewHealth()?.ResetHealth();
    }

    private PlayerHealth GetPreviewHealth()
    {
        PlayerController player = PlayerController.LocalPlayer;
        if (player == null || player.gameObject.scene != gameObject.scene || !player.IsOwner ||
            !player.TryGetComponent(out PlayerHealth health) || !health.IsServerInitialized)
            return null;

        return health;
    }
}
