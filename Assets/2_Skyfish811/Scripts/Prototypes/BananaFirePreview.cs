using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(Animator))]
public sealed class BananaFirePreview : MonoBehaviour
{
    [SerializeField] private Animator handAnimator;
    [SerializeField] private ParticleSystem casingParticles;
    [SerializeField] private AudioSource shotAudio;
    [SerializeField, Min(0.01f)] private float fireInterval = 0.1f;

    [Header("Shot effects")]
    [SerializeField] private GameObject muzzleFlash;
    [SerializeField, Min(0.01f)] private float flashLifetime = 0.045f;
    [SerializeField] private LineRenderer tracerPrefab;
    [SerializeField] private GameObject impactMarkPrefab;
    [SerializeField, Min(0.01f)] private float tracerLength = 0.85f;
    [SerializeField, Min(0.01f)] private float tracerLifetime = 0.075f;
    [SerializeField, Min(0.1f)] private float decalLifetime = 6f;
    [SerializeField, Min(1)] private int maxDecals = 8;

    [Header("Preview target")]
    [SerializeField] private BoxCollider previewTarget;
    [SerializeField, Min(2f)] private float previewRange = 8f;

    private const int BurstSize = 10;
    private static readonly int ShotState = Animator.StringToHash("Base Layer.Shot");
    private readonly Queue<GameObject> _decals = new Queue<GameObject>();

    private Animator _weaponAnimator;
    private GameObject _worldEffects;
    private float _nextFireTime;
    private float _flashEndTime;
    private int _burstRemaining;
    private bool _shotPending;

    private void Awake()
    {
        _weaponAnimator = GetComponent<Animator>();
        _worldEffects = new GameObject("Banana Shot Preview Effects");
        SceneManager.MoveGameObjectToScene(_worldEffects, gameObject.scene);
        if (muzzleFlash != null) muzzleFlash.SetActive(false);
        if (previewTarget != null) previewTarget.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (muzzleFlash != null && muzzleFlash.activeSelf && Time.time >= _flashEndTime)
            muzzleFlash.SetActive(false);

        var keyboard = Keyboard.current;
        if (previewTarget != null && muzzleFlash != null && keyboard != null)
        {
            if (keyboard.digit1Key.wasPressedThisFrame) SetTarget(null);
            if (keyboard.digit2Key.wasPressedThisFrame) SetTarget(0f);
            if (keyboard.digit4Key.wasPressedThisFrame) SetTarget(30f);
        }

        if (keyboard?.digit3Key.wasPressedThisFrame == true && _burstRemaining == 0)
            _burstRemaining = BurstSize;

        var space = keyboard?.spaceKey;
        var click = Mouse.current?.leftButton;
        bool fireHeld = (space != null && (space.isPressed || space.wasPressedThisFrame))
            || (click != null && (click.isPressed || click.wasPressedThisFrame));
        if ((!fireHeld && _burstRemaining == 0) || Time.time < _nextFireTime || _shotPending)
            return;

        if (_burstRemaining > 0) _burstRemaining--;
        _nextFireTime = Time.time + fireInterval;
        _shotPending = true;
        handAnimator.Play(ShotState, 0, 0f);
        _weaponAnimator.Play(ShotState, 0, 0f);
    }

    /// <summary>발사 클립의 프레임에 맞춰 프리뷰 효과를 재생한다.</summary>
    public void EmitCasing()
    {
        if (!_shotPending) return;
        _shotPending = false;
        casingParticles.Emit(1);
        if (shotAudio.clip != null) shotAudio.PlayOneShot(shotAudio.clip);
        if (muzzleFlash == null) return;

        _flashEndTime = Time.time + flashLifetime;
        muzzleFlash.SetActive(true);

        Vector3 origin = muzzleFlash.transform.position;
        Vector3 direction = muzzleFlash.transform.forward;
        float distance = previewRange;
        Ray ray = new Ray(origin, direction);
        if (previewTarget != null && previewTarget.gameObject.activeInHierarchy && previewTarget.Raycast(ray, out RaycastHit hit, previewRange))
        {
            distance = hit.distance;
            if (impactMarkPrefab != null)
                PlaceImpactMark(hit);
        }

        if (tracerPrefab != null)
        {
            LineRenderer line = Instantiate(tracerPrefab, _worldEffects.transform);
            Destroy(line.gameObject, tracerLifetime + 0.15f);
            StartCoroutine(AnimateTracer(line, ray, distance));
        }
    }

    private void PlaceImpactMark(RaycastHit hit)
    {
        while (_decals.Count > 0 && _decals.Peek() == null) _decals.Dequeue();
        while (_decals.Count >= Mathf.Max(1, maxDecals))
        {
            GameObject oldest = _decals.Dequeue();
            if (oldest == null) continue;
            oldest.SetActive(false);
            Destroy(oldest);
        }

        GameObject decal = Instantiate(impactMarkPrefab, hit.point + hit.normal * 0.001f,
            Quaternion.FromToRotation(Vector3.forward, hit.normal), _worldEffects.transform);
        _decals.Enqueue(decal);
        Destroy(decal, decalLifetime);
    }

    private IEnumerator AnimateTracer(LineRenderer line, Ray ray, float distance)
    {
        float startTime = Time.time;
        float elapsed = 0f;
        float initialLength = Mathf.Min(distance, tracerLength);
        while (line != null)
        {
            float head = Mathf.Lerp(initialLength, distance, elapsed / tracerLifetime);
            line.SetPosition(0, ray.GetPoint(Mathf.Max(0f, head - tracerLength)));
            line.SetPosition(1, ray.GetPoint(head));

            yield return null;
            if (elapsed >= tracerLifetime) break;
            elapsed = Time.time - startTime;
        }

        if (line != null) Destroy(line.gameObject);
    }

    private void SetTarget(float? slope)
    {
        previewTarget.gameObject.SetActive(false);
        while (_decals.Count > 0)
        {
            GameObject decal = _decals.Dequeue();
            if (decal != null) Destroy(decal);
        }

        if (!slope.HasValue) return;

        Transform muzzle = muzzleFlash.transform;
        previewTarget.transform.SetPositionAndRotation(muzzle.position + muzzle.forward * 1.55f,
            Quaternion.LookRotation(muzzle.forward) * Quaternion.Euler(slope.Value, 0f, 0f));
        previewTarget.gameObject.SetActive(true);
        Physics.SyncTransforms();
    }

    private void OnDisable()
    {
        _burstRemaining = 0;
        _shotPending = false;
        if (muzzleFlash != null) muzzleFlash.SetActive(false);
    }

    private void OnDestroy()
    {
        if (_worldEffects != null) Destroy(_worldEffects);
    }

    private void OnGUI()
    {
        if (previewTarget == null) return;

        GUI.Label(new Rect(12, 12, 620, 24),
            "Space / Click  Fire     1  Open air     2  Wall     3  Ten shots     4  Sloped surface");
    }
}
