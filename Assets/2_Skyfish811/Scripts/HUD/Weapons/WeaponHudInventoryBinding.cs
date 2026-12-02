using System;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class WeaponHudInventoryBinding : MonoBehaviour
{
    [Serializable]
    private struct SlotView
    {
        public Image icon;
        public Text fallbackName;
    }

    [Serializable]
    private struct IconOverride
    {
        public WeaponDataSO weapon;
        public Sprite sprite;
    }

    [SerializeField] private WeaponSwitchHudMotion _motion;
    [SerializeField] private Text _weaponName;
    [SerializeField] private Text _ammoCount;
    [SerializeField] private Text _reserveCount;
    [SerializeField] private Text _weaponCategory;
    [SerializeField] private Image _equippedIcon;
    [SerializeField] private Sprite _unarmedIcon;
    [SerializeField] private Color _emptyAmmoColor = new Color(1f, 0.38f, 0.38f, 1f);
    [SerializeField] private SlotView[] _slots;
    [SerializeField] private IconOverride[] _iconOverrides;

    private PlayerController _player;
    private PlayerWeaponInventory _inventory;
    private PlayerWeaponController _weaponController;
    private Color _ammoColor;

    private void Awake()
    {
        if (_ammoCount != null)
            _ammoColor = _ammoCount.color;
    }

    private void OnEnable()
    {
        PlayerController.OnLocalPlayerStarted += Bind;
        PlayerController.OnLocalPlayerStopped += HandleLocalPlayerStopped;

        PlayerController player = PlayerController.LocalPlayer;
        if (player != null && player.IsSpawned && player.IsOwner)
            Bind(player);
        else
            Refresh();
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
        _player = player;
        _inventory = player.GetComponent<PlayerWeaponInventory>();
        if (_inventory != null)
        {
            _inventory.OnSlotUpdated += HandleSlotUpdated;
            _inventory.OnEquippedWeaponChanged += HandleEquippedWeaponChanged;
            _weaponController = player.GetComponent<PlayerWeaponController>();
            if (_weaponController != null)
                _weaponController.OnAmmoChanged += HandleAmmoChanged;
        }

        Refresh();
    }

    private void Unbind()
    {
        if (_weaponController != null)
            _weaponController.OnAmmoChanged -= HandleAmmoChanged;

        if (_inventory != null)
        {
            _inventory.OnSlotUpdated -= HandleSlotUpdated;
            _inventory.OnEquippedWeaponChanged -= HandleEquippedWeaponChanged;
        }

        _inventory = null;
        _weaponController = null;
        _player = null;
    }

    private void HandleLocalPlayerStopped(PlayerController player)
    {
        if (player != _player)
            return;

        Unbind();
        Refresh();
    }

    private void Refresh()
    {
        for (int i = 1; i < PlayerWeaponInventory.SlotCount; i++)
        {
            var slot = (EWeaponSlotType)i;
            DisplaySlot(slot, _inventory == null ? null : _inventory.GetWeaponDataInSlot(slot));
        }

        DisplayEquipped(_inventory == null ? EWeaponSlotType.Unarmed : _inventory.ActiveSlot,
            _inventory == null ? null : _inventory.EquippedWeaponData, immediate: true);
    }

    private void HandleSlotUpdated(EWeaponSlotType slot, WeaponSlotState state)
    {
        DisplaySlot(slot, state.IsEmpty ? null : _inventory.GetWeaponDataById(state.WeaponId));
        if (_weaponController == null && slot == _inventory.ActiveSlot)
            DisplayEquippedAmmo(slot, _inventory.EquippedWeaponData);
    }

    private void HandleEquippedWeaponChanged(EquippedWeaponState state)
    {
        WeaponDataSO weapon = _inventory.GetWeaponDataById(state.WeaponId);
        DisplaySlot(state.Slot, weapon);
        DisplayEquipped(state.Slot, weapon, immediate: false);
    }

    private void HandleAmmoChanged(EWeaponType slot, int currentAmmo, int reserveAmmo)
    {
        if ((EWeaponSlotType)slot == _inventory.ActiveSlot)
            DisplayAmmo(_inventory.EquippedWeaponData, currentAmmo, reserveAmmo);
    }

    private void DisplaySlot(EWeaponSlotType slot, WeaponDataSO weapon)
    {
        int index = (int)slot;
        if (index == (int)EWeaponSlotType.Unarmed || index >= _slots.Length)
            return;

        SlotView view = _slots[index];
        Sprite icon = FindIcon(weapon);
        view.icon.sprite = icon;
        view.icon.enabled = icon != null;
        view.fallbackName.text = weapon != null && icon == null ? weapon.WeaponName : string.Empty;
    }

    private Sprite FindIcon(WeaponDataSO weapon)
    {
        if (weapon == null)
            return null;

        foreach (IconOverride item in _iconOverrides)
        {
            if (item.weapon == weapon && item.sprite != null)
                return item.sprite;
        }

        return weapon.WeaponIcon;
    }

    private void DisplayEquipped(EWeaponSlotType slot, WeaponDataSO weapon, bool immediate)
    {
        _weaponName.text = weapon != null ? weapon.WeaponName : "맨손";
        if (_weaponCategory != null)
        {
            _weaponCategory.text = slot switch
            {
                EWeaponSlotType.Primary => "주무기",
                EWeaponSlotType.Secondary => "보조무기",
                EWeaponSlotType.Melee => "근접 무기",
                EWeaponSlotType.Throwable => "투척 장비",
                _ => "장착 무기"
            };
        }

        if (_equippedIcon != null)
        {
            _equippedIcon.sprite = slot == EWeaponSlotType.Unarmed ? _unarmedIcon : FindIcon(weapon);
            _equippedIcon.enabled = _equippedIcon.sprite != null;
        }

        _motion.ShowSlot((int)slot, immediate);
        DisplayEquippedAmmo(slot, weapon);
    }

    private void DisplayEquippedAmmo(EWeaponSlotType slot, WeaponDataSO weapon)
    {
        if (weapon == null || !weapon.UsesAmmo)
        {
            DisplayAmmo(weapon, 0, 0);
            return;
        }

        if (_weaponController != null)
        {
            DisplayAmmo(weapon, _weaponController.CurrentAmmo, _weaponController.ReserveAmmo);
            return;
        }

        WeaponSlotState state = slot == EWeaponSlotType.Throwable
            ? _inventory.GetThrowableState(weapon.WeaponId) : _inventory.GetSlotState(slot);
        DisplayAmmo(weapon, state.CurrentAmmo, state.ReserveAmmo);
    }

    private void DisplayAmmo(WeaponDataSO weapon, int currentAmmo, int reserveAmmo)
    {
        if (_ammoCount == null)
            return;

        if (_reserveCount != null)
        {
            bool hasReserve = weapon != null && weapon.UsesAmmo && !weapon.IsThrowable;
            _reserveCount.gameObject.SetActive(hasReserve);
            if (hasReserve) _reserveCount.text = $"예비 {reserveAmmo}";
        }

        if (weapon == null)
        {
            _ammoCount.text = string.Empty;
            return;
        }

        if (!weapon.UsesAmmo)
            _ammoCount.text = "∞";
        else if (weapon.IsThrowable)
            _ammoCount.text = $"× {currentAmmo}";
        else
            _ammoCount.text = _reserveCount != null ? currentAmmo.ToString() : $"{currentAmmo} / {reserveAmmo}";

        _ammoCount.color = weapon.UsesAmmo && currentAmmo <= 0
            ? _emptyAmmoColor : _ammoColor;
    }
}
