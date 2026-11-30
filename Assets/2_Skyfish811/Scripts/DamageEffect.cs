using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
public class DamageEffect : MonoBehaviour
{
    [Header("Damage Animation")]
    [SerializeField] private float _popScale = 1.3f;
    [SerializeField] private float _popDuration = 0.12f;
    [SerializeField] private float _fadeDuration = 0.3f;
    [SerializeField, Range(0f, 1f)] private float _flashOpacity = 0.5f;
    [SerializeField] private Ease _popEase = Ease.OutBack;
    [SerializeField] private Ease _fadeEase = Ease.OutQuad;

    private Image _image;
    private Vector3 _baseScale;
    private Sequence _sequence;

    private void Awake()
    {
        _image = GetComponent<Image>();
        _baseScale = transform.localScale;
        ResetVisual();
    }

    public void Play()
    {
        if (!isActiveAndEnabled || _image == null)
            return;

        ResetEffect();
        SetAlpha(_flashOpacity);

        Sequence sequence = DOTween.Sequence();
        _sequence = sequence;

        sequence
            .Append(transform.DOScaleY(_baseScale.y * _popScale, _popDuration)
                .SetEase(_popEase))
            .Append(_image.DOFade(0f, _fadeDuration)
                .SetEase(_fadeEase))
            .SetEase(Ease.Linear)   
            .SetUpdate(UpdateType.Normal, true)
            .SetAutoKill(true)
            .SetRecyclable(false)
            .OnKill(() =>
            {
                if (_sequence != sequence)
                    return;

                _sequence = null;
                ResetVisual();
            })
            .Play();
    }

    public void ResetEffect()
    {   
        Sequence sequence = _sequence;
        _sequence = null;
        sequence?.Kill(false);

        ResetVisual();
    }

    private void ResetVisual()
    {
        if (_image == null)
            return;

        transform.localScale = _baseScale;
        SetAlpha(0f);
    }

    private void SetAlpha(float alpha)
    {
        Color color = _image.color;
        color.a = alpha;
        _image.color = color;
    }

    private void OnDisable()
    {
        ResetEffect();
    }
}
