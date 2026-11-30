using System;
using UnityEngine;

public sealed class PortraitScene : MonoBehaviour
{
    [Serializable]
    private struct PropModel
    {
        [SerializeField] internal EPropType propType;
        [SerializeField] internal GameObject prefab;
    }

    [SerializeField] private PropModel[] _models = Array.Empty<PropModel>();
    [SerializeField] private Transform _modelRoot;
    [SerializeField] private BoundsCamera _boundsCamera;
    [SerializeField] private Camera _portraitCamera;
    [SerializeField] private RenderTexture _renderTexture;

    private GameObject _currentModel;

    public RenderTexture Output => _renderTexture;

    private void Awake()
    {
        _portraitCamera.targetTexture = _renderTexture;
        _portraitCamera.enabled = false;
    }

    public bool ShowProp(EPropType propType)
    {
        Clear();

        foreach (PropModel model in _models)
        {
            if (model.propType != propType || model.prefab == null)
                continue;

            _currentModel = Instantiate(model.prefab, _modelRoot);
            foreach (Transform child in _currentModel.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = _modelRoot.gameObject.layer;

            _boundsCamera.FitModel(_currentModel);
            _portraitCamera.enabled = true;
            return true;
        }

        return false;
    }

    public void Clear()
    {
        _portraitCamera.enabled = false;
        if (_currentModel == null)
            return;

        _currentModel.SetActive(false);
        Destroy(_currentModel);
        _currentModel = null;
    }
}
