using DG.Tweening;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasGroup))]
public sealed class DamageDirectionIndicator : MonoBehaviour
{
    private const float MinimumHorizontalDistanceSquared = 0.0001f;

    [SerializeField] private RectTransform _arc;
    [SerializeField, Min(0f)] private float _holdSeconds = 0.12f;
    [SerializeField, Min(0.01f)] private float _fadeSeconds = 0.30f;
    [SerializeField] private Ease _fadeEase = Ease.OutQuad;

    private CanvasGroup _group;
    private Tween _fade;
    private Vector3 _sourcePosition;
    private Transform _player;
    private Transform _view;

    private void Awake()
    {
        _group = GetComponent<CanvasGroup>();
        Hide();
    }

    public void Show(Vector3 worldSourcePosition, Transform player, Transform view)
    {
        if (!isActiveAndEnabled || player == null || view == null || _arc == null)
            return;

        Vector3 horizontal = Vector3.ProjectOnPlane(worldSourcePosition - player.position, Vector3.up);
        if (horizontal.sqrMagnitude < MinimumHorizontalDistanceSquared)
            return;

        _fade?.Kill(false);
        _sourcePosition = worldSourcePosition;
        _player = player;
        _view = view;
        UpdateAngle();
        _group.alpha = 1f;

        _fade = _group.DOFade(0f, _fadeSeconds)
            .SetDelay(_holdSeconds)
            .SetEase(_fadeEase)
            .SetUpdate(true)
            .OnComplete(() =>
            {
                _fade = null;
                _player = null;
                _view = null;
            });
    }

    private void LateUpdate()
    {
        if (_player != null && _view != null)
            UpdateAngle();
        else if (_fade != null)
            Hide();
    }

    private void UpdateAngle()
    {
        Vector3 toSource = Vector3.ProjectOnPlane(_sourcePosition - _player.position, Vector3.up);
        if (toSource.sqrMagnitude < MinimumHorizontalDistanceSquared)
            return;

        Vector3 forward = Vector3.ProjectOnPlane(_view.forward, Vector3.up);
        if (forward.sqrMagnitude < MinimumHorizontalDistanceSquared)
            forward = Vector3.Cross(_view.right, Vector3.up);

        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        float angle = Mathf.Atan2(Vector3.Dot(right, toSource),
            Vector3.Dot(forward, toSource)) * Mathf.Rad2Deg;

        _arc.localRotation = Quaternion.Euler(0f, 0f, -angle);
    }

    private void Hide()
    {
        _fade?.Kill(false);
        _fade = null;
        _player = null;
        _view = null;
        if (_group != null)
            _group.alpha = 0f;
    }

    private void OnDisable()
    {
        Hide();
    }
}
