using UnityEngine;

[RequireComponent(typeof(MeshRenderer))]
public sealed class ImpactMarkVfx : MonoBehaviour
{
    [SerializeField] private Color hotColor = new(1f, 0.36f, 0.07f, 1f);
    [SerializeField] private Color coldColor = new(0.035f, 0.027f, 0.022f, 1f);
    [SerializeField, Min(0.01f)] private float coolingDuration = 0.75f;
    [SerializeField] private Vector2 lifetimeRange = new(3f, 4f);

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly System.Random LifetimeRandom = new();

    private MeshRenderer _meshRenderer;
    private MaterialPropertyBlock _properties;
    private float _spawnTime;

    private void Awake()
    {
        _meshRenderer = GetComponent<MeshRenderer>();
        _properties = new MaterialPropertyBlock();
        _meshRenderer.GetPropertyBlock(_properties);
        _spawnTime = Time.time;
        SetColor(hotColor);

        float minimum = Mathf.Max(0.01f, lifetimeRange.x);
        float maximum = Mathf.Max(minimum, lifetimeRange.y);
        float lifetime = Mathf.Lerp(minimum, maximum, (float)LifetimeRandom.NextDouble());
        Destroy(gameObject, lifetime);
    }

    private void Update()
    {
        float progress = Mathf.Clamp01((Time.time - _spawnTime) / coolingDuration);
        SetColor(Color.Lerp(hotColor, coldColor, progress));
        if (progress >= 1f) enabled = false;
    }

    private void SetColor(Color color)
    {
        _properties.SetColor(BaseColorId, color);
        _meshRenderer.SetPropertyBlock(_properties);
    }
}
