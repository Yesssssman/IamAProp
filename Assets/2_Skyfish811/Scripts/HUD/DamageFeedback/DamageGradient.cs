using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
[DisallowMultipleComponent]
public sealed class DamageGradient : MonoBehaviour
{
    [Header("Damage Motion")]
    [SerializeField] private float _startScale = 1f;
    [SerializeField] private float _endScale = 0.74f;

    [SerializeField, Min(0f)]
    private float _holdDuration = 0.05f;

    [SerializeField, Min(0.01f)]
    private float _duration = 0.45f;

    [SerializeField] private Ease _scaleEase = Ease.OutQuad;
    [SerializeField] private Ease _fadeEase = Ease.InQuad;

    private Image _image;
    private RectTransform _rectTransform;
    private Sequence _sequence;

    private void Awake()
    {
        _image = GetComponent<Image>();
        _rectTransform = _image.rectTransform;

        SetAlpha(0f);
    }

    public void Play()
    {
        if (!isActiveAndEnabled)
            return;

        _sequence?.Kill(false);

        _rectTransform.localScale = Vector3.one * _startScale;

        SetAlpha(1f);

        _sequence = DOTween.Sequence();

        _sequence
            .AppendInterval(_holdDuration)

            .Append(
                _rectTransform.DOScale(_endScale, _duration)
                    .SetEase(_scaleEase)
            )

            .Join(
                _image.DOFade(0f, _duration)
                    .SetEase(_fadeEase)
            )

            .SetEase(Ease.Linear)
            .SetUpdate(UpdateType.Normal, true)
            .SetAutoKill(true)
            .SetRecyclable(false)

            .OnComplete(() =>
            {
                _sequence = null;
            });
    }

    private void SetAlpha(float alpha)
    {
        Color color = _image.color;
        color.a = alpha;
        _image.color = color;
    }

    public void Stop()
    {
        _sequence?.Kill(false);
        _sequence = null;

        if (_image != null)
            SetAlpha(0f);
    }

    private void OnDisable() => Stop();

    [ContextMenu("Test Damage Gradient")]
    private void TestDamageGradient()
    {
        if (Application.isPlaying)
            Play();
    }
}
