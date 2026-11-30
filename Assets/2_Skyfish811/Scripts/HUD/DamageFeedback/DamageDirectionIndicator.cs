using System;
using DG.Tweening;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasGroup))]
public sealed class DamageDirectionIndicator : MonoBehaviour
{
    private const float MinimumHorizontalDistanceSquared = 0.0001f;

    [SerializeField] private RectTransform _arc;
    [SerializeField] private DOTweenAnimation[] _animations;

    private CanvasGroup _group;
    private Sequence _motion;
    private Vector3 _sourceDirection;
    private Transform _view;

    private void Awake()
    {
        _group = GetComponent<CanvasGroup>();
        Hide();
    }

    public void Show(Vector3 worldSourcePosition, Transform player, Transform view)
    {
        if (player != null)
            ShowDirection(worldSourcePosition - player.position, view);
    }

    public bool ShowDirection(Vector3 sourceDirection, Transform view, Action onFinished = null)
    {
        if (!isActiveAndEnabled || view == null || _arc == null || _animations == null)
            return false;

        Vector3 horizontal = Vector3.ProjectOnPlane(sourceDirection, Vector3.up);
        if (horizontal.sqrMagnitude < MinimumHorizontalDistanceSquared)
            return false;

        Hide();
        _sourceDirection = horizontal;
        _view = view;
        UpdateAngle();
        _group.alpha = 1f;

        _motion = DOTween.Sequence().SetUpdate(true).SetAutoKill(false).Pause();
        bool hasAnimation = false;
        foreach (DOTweenAnimation animation in _animations)
        {
            if (animation == null || !animation.isActiveAndEnabled || !animation.isActive)
                continue;

            animation.CreateTween(true, false);
            if (animation.tween == null)
                continue;

            _motion.Insert(0f, animation.tween);
            hasAnimation = true;
        }
        if (!hasAnimation)
        {
            Hide();
            return false;
        }

        _motion.OnComplete(() =>
        {
            _view = null;
            _group.alpha = 0f;
            onFinished?.Invoke();
        }).Play();
        return true;
    }

    private void LateUpdate()
    {
        if (_view != null)
            UpdateAngle();
    }

    private void UpdateAngle()
    {
        Vector3 forward = Vector3.ProjectOnPlane(_view.forward, Vector3.up);
        if (forward.sqrMagnitude < MinimumHorizontalDistanceSquared)
            forward = Vector3.Cross(_view.right, Vector3.up);

        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        float angle = Mathf.Atan2(Vector3.Dot(right, _sourceDirection),
            Vector3.Dot(forward, _sourceDirection)) * Mathf.Rad2Deg;

        _arc.localRotation = Quaternion.Euler(0f, 0f, -angle);
    }

    private void Hide()
    {
        _motion?.Rewind(false);
        _motion?.Kill(false);
        _motion = null;
        _view = null;
        if (_group != null)
            _group.alpha = 0f;
    }

    private void OnDisable()
    {
        Hide();
    }
}
