using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public sealed class SlantedHealthFill : MonoBehaviour
{
    [SerializeField] private RectTransform _mask;
    [SerializeField, Range(0.01f, 1f)] private float _visibleWidthRatio = 1f;

    private float _fraction = 1f;

    public void SetFraction(float fraction)
    {
        _fraction = Mathf.Clamp01(fraction);
        UpdateMask();
    }

    private void OnRectTransformDimensionsChange()
    {
        UpdateMask();
    }

    private void UpdateMask()
    {
        if (_mask == null)
            return;

        var fill = (RectTransform)transform;
        float travel = _fraction > 0f ? (1f - _fraction) * _visibleWidthRatio : 1f;
        var offset = Vector2.right * (fill.rect.width * travel);
        _mask.anchoredPosition = -offset;
        // Keep the fill sprite in place while its parent mask moves.
        fill.anchoredPosition = offset;
    }
}
