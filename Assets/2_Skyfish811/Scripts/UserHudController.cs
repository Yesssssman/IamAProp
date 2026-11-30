using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class UserHudController : MonoBehaviour
{
    private const float DrainAccelerationDelay = 0.05f;
    private const float MaxDrainSpeedMultiplier = 1.8f;
    private const int PreviewMaxHp = 200;
    private const int DefaultSegmentCount = 8;

    [Header("Health UI")]
    [SerializeField] private Image[] _healthGroup = new Image[DefaultSegmentCount];
    [SerializeField] private DamageEffect[] _damageEffects = new DamageEffect[DefaultSegmentCount];
    [SerializeField] private TMP_Text _healthValue;

    [Header("Health Settings")]
    [SerializeField] private float _hp = PreviewMaxHp;
    [SerializeField, Min(0)] private int _displayMaxHp = PreviewMaxHp;
    [SerializeField, Min(0.01f)] private float _secondsPerSegment = 0.12f;
    [SerializeField, Min(0f)] private float accelSpeed = 5f;

    [Header("Profile Setting")]
    [SerializeField] private RawImage _profile;
    [SerializeField] private RenderTexture _renderTexture;

    private PortraitScene _profileController;
    private float _maxHp = PreviewMaxHp;
    private float _displayedSegments;
    private float _targetSegments;
    private float _drainElapsed;

    private void Awake()
    {
        if (_profile != null)
            _profile.texture = _renderTexture;

        SetHealthImmediate(_hp, _maxHp);
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        ConnectProfile(SceneManager.GetSceneByName("PropProfile"));
    }

    private void OnDisable()
    {
        ResetDamageEffects();
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void Update()
    {
        if (_displayedSegments == _targetSegments)
            return;

        float deltaTime = Time.unscaledDeltaTime;
        float segmentsPerSecond = 1f / Mathf.Max(0.01f, _secondsPerSegment);

        if (_displayedSegments > _targetSegments)
        {
            float acceleratingTime = Mathf.Max(0f, _drainElapsed - DrainAccelerationDelay);
            float multiplier = 1f + Mathf.Max(0f, accelSpeed) * acceleratingTime;
            segmentsPerSecond *= Mathf.Min(multiplier, MaxDrainSpeedMultiplier);
            _drainElapsed += deltaTime;
        }
        else
        {
            _drainElapsed = 0f;
        }

        float previousSegments = _displayedSegments;
        _displayedSegments = Mathf.MoveTowards(_displayedSegments, _targetSegments, segmentsPerSecond * deltaTime);

        if (_displayedSegments == _targetSegments)
            _drainElapsed = 0f;

        UpdateHealthFill(previousSegments);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ConnectProfile(scene);
    }

    private void ConnectProfile(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded || scene.name != "PropProfile")
            return;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            PortraitScene controller = root.GetComponentInChildren<PortraitScene>();
            if (controller != null)
            {
                _profileController = controller;
                return;
            }
        }
    }

    public void SetHealth(float currentHp, float maxHp)
    {
        _maxHp = Mathf.Max(1f, maxHp);
        _hp = Mathf.Clamp(currentHp, 0f, _maxHp);
        float healthRatio = _hp / _maxHp;
        _targetSegments = healthRatio * _healthGroup.Length;

        if (_healthValue != null)
        {
            float displayMaxHp = _displayMaxHp > 0 ? _displayMaxHp : _maxHp;
            int displayHp = (int)System.Math.Ceiling((double)_hp * displayMaxHp / _maxHp);
            _healthValue.text = $"{displayHp} / {Mathf.CeilToInt(displayMaxHp)}";
        }
    }

    public void SetHealthImmediate(float currentHp, float maxHp)
    {
        SetHealth(currentHp, maxHp);
        _displayedSegments = _targetSegments;
        _drainElapsed = 0f;
        ResetDamageEffects();
        UpdateHealthFill(_displayedSegments);
    }

    public void ClearHealth()
    {
        SetHealthImmediate(0f, _maxHp);
        if (_healthValue != null)
            _healthValue.text = string.Empty;
    }

    private void UpdateHealthFill(float previousSegments)
    {
        for (int i = _healthGroup.Length - 1; i >= 0; i--)
        {
            Image fillImage = _healthGroup[i];
            if (fillImage != null)
                fillImage.fillAmount = Mathf.Clamp01(_displayedSegments - i);

            if (i >= _damageEffects.Length || _damageEffects[i] == null)
                continue;

            DamageEffect effect = _damageEffects[i];
            if (previousSegments > i && _displayedSegments <= i)
                effect.Play();
            else if (previousSegments <= i && _displayedSegments > i)
                effect.ResetEffect();
        }
    }

    private void ResetDamageEffects()
    {
        foreach (DamageEffect effect in _damageEffects)
        {
            if (effect != null)
                effect.ResetEffect();
        }
    }
}
