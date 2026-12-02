using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class WeaponSwitchHudMotion : MonoBehaviour
{
    [SerializeField] private Image[] _slots;
    [SerializeField] private RectTransform _selectionMarker;
    [SerializeField] private CanvasGroup _weaponDetails;

    [Header("Switch Motion")]
    [SerializeField] private Color _selectedColor = new Color(0.32f, 0.23f, 0.12f, 0.95f);
    [SerializeField, Min(0f)] private float _duration = 0.18f;
    [SerializeField, Min(0f)] private float _detailsRise = 10f;
    [SerializeField, Range(0f, 1f)] private float _detailsStartAlpha = 0.55f;
    [SerializeField, Min(0f)] private float _markerInset = 6f;
    [SerializeField] private Ease _movementEase = Ease.OutCubic;
    [SerializeField] private Ease _fadeAndTintEase = Ease.OutQuad;
    [SerializeField] private bool _emphasizeEquippedSlot;

    private Color[] _idleColors;
    private RectTransform _detailsRect;
    private Vector2 _detailsRestPosition;
    private Sequence _transition;
    private RectTransform _transitionIcon;
    private Vector3 _iconRestScale;
    private int _selectedSlot = -1;

    private void Awake()
    {
        if (_slots == null || _slots.Length == 0 || System.Array.Exists(_slots, slot => slot == null) ||
            _selectionMarker == null || _weaponDetails == null)
        {
            Debug.LogError("무기 교체 연출의 슬롯, 선택 표시, 상세 패널을 연결해 주세요.", this);
            enabled = false;
            return;
        }

        _detailsRect = (RectTransform)_weaponDetails.transform;
        _detailsRestPosition = _detailsRect.anchoredPosition;
        _idleColors = new Color[_slots.Length];
        for (int i = 0; i < _slots.Length; i++)
            _idleColors[i] = _slots[i].color;
    }

    private void Start()
    {
        Canvas.ForceUpdateCanvases();
        ShowSlot(_selectedSlot < 0 ? 0 : _selectedSlot, immediate: true);
    }

    public void ShowSlot(int slotIndex, bool immediate = false)
    {
        if (!isActiveAndEnabled || _idleColors == null || slotIndex < 0 || slotIndex >= _slots.Length)
            return;

        if (slotIndex == _selectedSlot && !immediate)
            return;

        StopTransition();
        _selectedSlot = slotIndex;

        if (immediate || _duration <= 0f)
        {
            ApplySelection();
            return;
        }

        _weaponDetails.alpha = Mathf.Min(_weaponDetails.alpha, _detailsStartAlpha);
        _detailsRect.anchoredPosition = _detailsRestPosition - Vector2.up * _detailsRise;

        _transition = DOTween.Sequence().SetUpdate(UpdateType.Normal, true).SetRecyclable(false);
        _transition.Join(_selectionMarker.DOLocalMove(MarkerPosition(), _duration).SetEase(_movementEase));
        _transition.Join(_detailsRect.DOAnchorPos(_detailsRestPosition, _duration).SetEase(_movementEase));
        _transition.Join(_weaponDetails.DOFade(1f, _duration).SetEase(_fadeAndTintEase));

        for (int i = 0; i < _slots.Length; i++)
        {
            Color targetColor = i == _selectedSlot ? _selectedColor : _idleColors[i];
            if (_emphasizeEquippedSlot)
                _slots[i].color = targetColor;
            else
                _transition.Join(_slots[i].DOColor(targetColor, _duration).SetEase(_fadeAndTintEase));
        }

        if (_emphasizeEquippedSlot)
        {
            Transform slot = _slots[_selectedSlot].transform;
            var icon = slot.Find(_selectedSlot == 0 ? "UnarmedIcon" : "WeaponIcon") as RectTransform;
            if (icon == null || !icon.TryGetComponent(out Image image) || !image.enabled)
                icon = slot.Find("WeaponName") as RectTransform;

            if (icon != null)
            {
                _transitionIcon = icon;
                _iconRestScale = icon.localScale;
                icon.localScale = _iconRestScale * 1.09f;
                _transition.Join(icon.DOScale(_iconRestScale, _duration).SetEase(_movementEase));
            }
        }
    }

    private Vector3 MarkerPosition()
    {
        RectTransform slot = _slots[_selectedSlot].rectTransform;
        Vector3 point = new Vector3(slot.rect.center.x, slot.rect.yMin + _markerInset, 0f);
        return _selectionMarker.parent.InverseTransformPoint(slot.TransformPoint(point));
    }

    private void ApplySelection()
    {
        _selectionMarker.localPosition = MarkerPosition();
        _detailsRect.anchoredPosition = _detailsRestPosition;
        _weaponDetails.alpha = 1f;
        for (int i = 0; i < _slots.Length; i++)
            _slots[i].color = i == _selectedSlot ? _selectedColor : _idleColors[i];
    }

    private void StopTransition()
    {
        _transition?.Kill();
        _transition = null;
        if (_transitionIcon != null)
            _transitionIcon.localScale = _iconRestScale;

        _transitionIcon = null;
    }

    private void OnDisable()
    {
        StopTransition();
        if (_selectedSlot >= 0)
            ApplySelection();
    }
}
