using UnityEngine;

/// <summary>이 정적 프롭 메시를 <see cref="PropDataSO.PropMeshOffset"/> 위치에 둠.</summary>
public class PropMeshOffsetApplier : MonoBehaviour
{
    /// <summary>오프셋을 가진 프롭 데이터.</summary>
    [SerializeField] private PropDataSO propData;

    private void Awake()
    {
        propData.ApplyPropMeshOffset(transform);
    }
}
