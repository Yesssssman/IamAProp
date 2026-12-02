    using System.Collections.Generic;
    using UnityEngine;

    [DisallowMultipleComponent]
    [RequireComponent(typeof(UserHudController))]
    public sealed class PlayerHealthHudBinding : MonoBehaviour
    {
        [SerializeField] private DamageDirectionIndicator _damageArcPrefab;
        [SerializeField] private DamageGradient _damageGradient;

        private UserHudController _view;
        private PlayerController _player;
        private PlayerHealth _health;
        private readonly List<DamageDirectionIndicator> _damageArcs = new();
        private bool _snapNextPositiveHealth;
        private float _lastHealth;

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
            _health.OnOwnerHitDirection += HandleHitDirection;
            float currentHp = _health.CurrentHealth;
            _lastHealth = currentHp;
            _snapNextPositiveHealth = currentHp <= 0f;
            _view.SetHealthImmediate(currentHp, _health.MaxHealth);
        }

        private void HandleHealthChanged(float currentHp, float maxHp)
        {
            if (currentHp < _lastHealth && _damageGradient != null)
                _damageGradient.Play();

            _lastHealth = currentHp;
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

        private void HandleHitDirection(Vector3 sourceDirection)
        {
            Camera view = Camera.main;
            if (_damageArcPrefab == null || view == null)
                return;

            DamageDirectionIndicator arc = Instantiate(_damageArcPrefab, transform);
            if (arc.ShowDirection(sourceDirection, view.transform, () => RemoveDamageArc(arc)))
                _damageArcs.Add(arc);
            else
                Destroy(arc.gameObject);
        }

        private void RemoveDamageArc(DamageDirectionIndicator arc)
        {
            _damageArcs.Remove(arc);
            Destroy(arc.gameObject);
        }

        private void Unbind()
        {
            if (_health != null)
            {
                _health.OnHealthChanged -= HandleHealthChanged;
                _health.OnOwnerHitDirection -= HandleHitDirection;
            }

            foreach (DamageDirectionIndicator arc in _damageArcs)
            {
                if (arc == null)
                    continue;

                arc.gameObject.SetActive(false);
                Destroy(arc.gameObject);
            }
            _damageArcs.Clear();

            if (_damageGradient != null)
                _damageGradient.Stop();

            _health = null;
            _player = null;
            _snapNextPositiveHealth = false;
        }
    }
