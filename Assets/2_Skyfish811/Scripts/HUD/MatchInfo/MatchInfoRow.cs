using UnityEngine;
using UnityEngine.UI;

public sealed class MatchInfoRow : MonoBehaviour
{
    [SerializeField] private Image _background;
    [SerializeField] private Text _rank;
    [SerializeField] private Text _playerName;
    [SerializeField] private Text _kills;
    [SerializeField] private Text _deaths;
    [SerializeField] private Text _status;
    [SerializeField] private Color _alternateBackground = new(0.115f, 0.15f, 0.19f, 1f);
    [SerializeField] private Color _localBackground = new(0.29f, 0.23f, 0.16f, 1f);
    [SerializeField] private Color _localName = new(1f, 0.83f, 0.58f, 1f);
    [SerializeField] private Color _mutedStatus = new(0.69f, 0.73f, 0.79f, 1f);
    [SerializeField] private Color _aliveStatus = new(0.69f, 0.85f, 0.74f, 1f);

    private Color _normalBackground;
    private Color _normalName;

    private void Awake()
    {
        _normalBackground = _background.color;
        _normalName = _playerName.color;
    }

    public void Show(int rank, PlayerMatchRecord record, bool isLocal, bool isBattleRoyale = false)
    {
        _background.color = isLocal ? _localBackground : (rank % 2 == 0 ? _alternateBackground : _normalBackground);
        _rank.text = rank.ToString();
        _playerName.text = string.IsNullOrWhiteSpace(record.NickName) ? $"플레이어 {record.ClientId + 1}" : record.NickName;
        _playerName.color = isLocal ? _localName : _normalName;
        _kills.text = record.Kills.ToString();
        _deaths.text = record.Deaths.ToString();
        _status.text = !record.IsConnected ? "이탈" : !record.IsLoaded ? "로딩 중" : record.IsAlive ? "생존" :
            isBattleRoyale ? "탈락" : "리스폰 대기";
        _status.color = record.IsConnected && record.IsLoaded && record.IsAlive ? _aliveStatus : _mutedStatus;
    }
}
