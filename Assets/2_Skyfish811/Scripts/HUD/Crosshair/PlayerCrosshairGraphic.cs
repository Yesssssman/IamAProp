using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class PlayerCrosshairGraphic : MaskableGraphic
{
    [Header("Lines")]
    [SerializeField, Min(0f)] private float _lineLength = 7f;
    [SerializeField, Min(1f)] private float _lineThickness = 2f;
    [SerializeField, Min(0f)] private float _centerGap = 4f;

    [Header("Center Dot")]
    [SerializeField, Min(0f)] private float _centerDotSize;

    [Header("Outline")]
    [SerializeField, Min(0f)] private float _outlineWidth = 1f;
    [SerializeField] private Color _outlineColor = new(0.05f, 0.05f, 0.05f, 0.9f);

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Vector2 center = rectTransform.rect.center;

        if (_outlineWidth > 0f && _outlineColor.a > 0f)
        {
            Color outline = _outlineColor;
            outline.a *= color.a;
            DrawCrosshair(mesh, center, _outlineWidth, outline);
        }

        DrawCrosshair(mesh, center, 0f, color);
    }

    private void DrawCrosshair(VertexHelper mesh, Vector2 center, float padding, Color32 tint)
    {
        if (_lineLength > 0f)
        {
            float halfThickness = _lineThickness * 0.5f;
            float end = _centerGap + _lineLength;

            AddRectangle(mesh, center, -end, -halfThickness, -_centerGap, halfThickness, padding, tint);
            AddRectangle(mesh, center, _centerGap, -halfThickness, end, halfThickness, padding, tint);
            AddRectangle(mesh, center, -halfThickness, -end, halfThickness, -_centerGap, padding, tint);
            AddRectangle(mesh, center, -halfThickness, _centerGap, halfThickness, end, padding, tint);
        }

        if (_centerDotSize > 0f)
        {
            float halfSize = _centerDotSize * 0.5f;
            AddRectangle(mesh, center, -halfSize, -halfSize, halfSize, halfSize, padding, tint);
        }
    }

    private static void AddRectangle(VertexHelper mesh, Vector2 center, float left, float bottom,
        float right, float top, float padding, Color32 tint)
    {
        int start = mesh.currentVertCount;
        mesh.AddVert(center + new Vector2(left - padding, bottom - padding), tint, Vector2.zero);
        mesh.AddVert(center + new Vector2(left - padding, top + padding), tint, Vector2.zero);
        mesh.AddVert(center + new Vector2(right + padding, top + padding), tint, Vector2.zero);
        mesh.AddVert(center + new Vector2(right + padding, bottom - padding), tint, Vector2.zero);
        mesh.AddTriangle(start, start + 1, start + 2);
        mesh.AddTriangle(start, start + 2, start + 3);
    }
}
