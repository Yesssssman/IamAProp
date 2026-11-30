using UnityEngine;
using UnityEngine.UI;

public sealed class DamageArcGraphic : MaskableGraphic
{
    [SerializeField, Min(1f)] private float _radius = 150f;
    [SerializeField, Min(1f)] private float _thickness = 9f;
    [SerializeField, Range(1f, 180f)] private float _arcDegrees = 32f;

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();

        float innerRadius = Mathf.Max(0f, _radius - _thickness);
        int segments = Mathf.CeilToInt(_arcDegrees / 4f);
        for (int step = 0; step <= segments; step++)
        {
            float angle = (_arcDegrees * step / segments - _arcDegrees * 0.5f) * Mathf.Deg2Rad;
            var direction = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            mesh.AddVert(direction * _radius, color, Vector2.zero);
            mesh.AddVert(direction * innerRadius, color, Vector2.zero);

            if (step == 0)
                continue;

            int vertex = step * 2;
            mesh.AddTriangle(vertex - 2, vertex, vertex - 1);
            mesh.AddTriangle(vertex - 1, vertex, vertex + 1);
        }
    }
}
