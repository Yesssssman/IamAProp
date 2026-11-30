using UnityEngine;

public class PortraitScene : MonoBehaviour
{

    [SerializeField] GameObject[] _playerableProps;
    [SerializeField] Transform _modelRoot;
    [SerializeField] BoundsCamera _mainCamera;
    private GameObject _currentModel;
    [SerializeField] private Camera _portraitCamera;
    [SerializeField] private RenderTexture _renderTexture;

    private void OnEnable()
    {
        SetProp(_playerableProps[0]);
        _mainCamera.FitModel(_currentModel);
    }

    private void SetProp(GameObject visualPrefeb)
    {
        _currentModel = Instantiate(_playerableProps[0], _modelRoot);

        int profileLayer = LayerMask.NameToLayer("PropProfile");
        foreach (Transform child in _currentModel.GetComponentsInChildren<Transform>(true))
        {
            child.gameObject.layer = profileLayer;
        }
    }
    private void Awake()
    {
        _portraitCamera.targetTexture = _renderTexture;

    }
}
