using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class InGameShotVfx : MonoBehaviour
{
    [SerializeField] private GameObject muzzleFlashPrefab;
    [SerializeField, Min(0.01f)] private float flashLifetime = 0.045f;
    [SerializeField] private LineRenderer tracerPrefab;
    [SerializeField, Min(0.01f)] private float tracerLength = 0.85f;
    [SerializeField, Min(0.01f)] private float tracerLifetime = 0.075f;
    [SerializeField] private GameObject impactMarkPrefab;
    [SerializeField, Min(0.1f)] private float decalLifetime = 6f;
    [SerializeField, Min(1)] private int maxDecals = 8;

    private static readonly Dictionary<Scene, InGameShotVfx> ByScene = new();
    private readonly Queue<GameObject> _decals = new();
    private Scene _scene;

    public static InGameShotVfx ForScene(Scene scene, InGameShotVfx prefab)
    {
        if (prefab == null || !scene.IsValid() || !scene.isLoaded) return null;
        if (ByScene.TryGetValue(scene, out InGameShotVfx existing) && existing != null) return existing;

        InGameShotVfx effects = Instantiate(prefab);
        SceneManager.MoveGameObjectToScene(effects.gameObject, scene);
        effects._scene = scene;
        ByScene[scene] = effects;
        return effects;
    }

    public void PlayFlash(Transform muzzle)
    {
        if (muzzle == null || muzzleFlashPrefab == null) return;

        GameObject flash = Instantiate(muzzleFlashPrefab, muzzle, false);
        flash.layer = muzzle.gameObject.layer;
        Destroy(flash, flashLifetime);
    }

    public void PlayShot(Vector3 origin, Vector3 end, Vector3 impactNormal)
    {
        Vector3 delta = end - origin;
        float distance = delta.magnitude;
        if (tracerPrefab != null && distance > 0.001f)
        {
            LineRenderer line = Instantiate(tracerPrefab, transform);
            StartCoroutine(AnimateTracer(line, origin, delta / distance, distance));
        }

        if (impactMarkPrefab == null || impactNormal.sqrMagnitude < 0.01f) return;

        while (_decals.Count > 0 && _decals.Peek() == null) _decals.Dequeue();
        if (_decals.Count >= Mathf.Max(1, maxDecals))
        {
            GameObject oldest = _decals.Dequeue();
            oldest.SetActive(false);
            Destroy(oldest);
        }

        GameObject decal = Instantiate(impactMarkPrefab, end + impactNormal * 0.001f,
            Quaternion.FromToRotation(Vector3.forward, impactNormal), transform);
        _decals.Enqueue(decal);
        Destroy(decal, decalLifetime);
    }

    private IEnumerator AnimateTracer(LineRenderer line, Vector3 origin, Vector3 direction, float distance)
    {
        float startTime = Time.time;
        float elapsed = 0f;
        float initialLength = Mathf.Min(distance, tracerLength);
        while (line != null)
        {
            float head = Mathf.Lerp(initialLength, distance, elapsed / tracerLifetime);
            line.SetPosition(0, origin + direction * Mathf.Max(0f, head - tracerLength));
            line.SetPosition(1, origin + direction * head);
            yield return null;
            if (elapsed >= tracerLifetime) break;
            elapsed = Time.time - startTime;
        }

        if (line != null) Destroy(line.gameObject);
    }

    private void OnDestroy()
    {
        if (ByScene.TryGetValue(_scene, out InGameShotVfx existing) && existing == this)
            ByScene.Remove(_scene);
    }
}
