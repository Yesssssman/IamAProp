using System.Collections.Generic;
using DG.Tweening;
using Networking.Dto;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MatchInfoPanel : MonoBehaviour
{
    [SerializeField] private GameObject _content;
    [SerializeField] private Text _matchStatus;
    [SerializeField] private Text _emptyMessage;
    [SerializeField] private Text _positionHeader;
    [SerializeField] private RectTransform _rowsContainer;
    [SerializeField] private MatchInfoRow _rowTemplate;

    [Header("Panel Tween")]
    [SerializeField, Min(0f)] private float _fadeInSeconds = 0.12f;
    [SerializeField, Min(0f)] private float _fadeOutSeconds = 0.10f;
    [SerializeField] private Ease _fadeInEase = Ease.OutQuad;
    [SerializeField] private Ease _fadeOutEase = Ease.InQuad;

    [Header("Preview Scene")]
    [SerializeField] private PlayerMatchRecord[] _previewRecords;
    [SerializeField] private int _previewLocalClientId = -1;

    private readonly List<MatchInfoRow> _rows = new();
    private readonly List<PlayerMatchRecord> _sortedRecords = new();
    private MatchManager _match;
    private MatchState? _displayedState;
    private int _displayedSeconds;
    private CanvasGroup _contentGroup;
    private Tween _fade;
    private bool _showContent;
    private bool _displayedBattleRoyale;

    internal IReadOnlyList<PlayerMatchRecord> PreviewRecords => _previewRecords;
    internal bool PreviewBattleRoyale { private get; set; }

    private bool IsBattleRoyale => _match != null ? _match.ActiveModeType == EGameMode.BattleRoyale : PreviewBattleRoyale;

    internal static int CountSurvivors(IReadOnlyList<PlayerMatchRecord> records)
    {
        int count = 0;
        if (records == null)
            return count;

        for (int i = 0; i < records.Count; i++)
        {
            if (IsSurviving(records[i]))
                count++;
        }

        return count;
    }

    private void Awake()
    {
        _contentGroup = _content.GetComponent<CanvasGroup>();
        _rowTemplate.gameObject.SetActive(false);
        CompleteVisibility(false);
    }

    private void OnDisable()
    {
        _fade?.Kill();
        _showContent = false;
        CompleteVisibility(false);
        Bind(null);
    }

    private void Update()
    {
        MatchManager match = MatchManager.Instance;
        if (!ReferenceEquals(_match, match))
            Bind(match);

        var keyboard = Keyboard.current;
        bool canOpen = _match != null
            ? _match.IsMatchNetworkActive && _match.State is MatchState.WaitingForPlayers or MatchState.Countdown or MatchState.InProgress
            : _previewRecords is { Length: > 0 };
        bool shouldShow = canOpen && keyboard != null && keyboard.tabKey.isPressed &&
            !keyboard.leftAltKey.isPressed && !keyboard.rightAltKey.isPressed;
        if (_showContent != shouldShow)
            SetVisible(shouldShow);

        if (!shouldShow)
            return;

        if (_displayedBattleRoyale != IsBattleRoyale)
            RefreshRows();
        RefreshStatus();
    }

    private void SetVisible(bool visible)
    {
        _showContent = visible;
        _fade?.Kill();
        _fade = null;

        if (visible)
        {
            _content.SetActive(true);
            _displayedState = null;
            RefreshRows();
        }

        float duration = visible ? _fadeInSeconds : _fadeOutSeconds;
        float targetAlpha = visible ? 1f : 0f;
        if (_contentGroup == null || duration <= 0f || Mathf.Approximately(_contentGroup.alpha, targetAlpha))
        {
            CompleteVisibility(visible);
            return;
        }

        Ease ease = visible ? _fadeInEase : _fadeOutEase;
        _fade = _contentGroup.DOFade(targetAlpha, duration)
            .SetEase(ease)
            .SetUpdate(true)
            .OnComplete(() => CompleteVisibility(visible));
    }

    private void CompleteVisibility(bool visible)
    {
        _fade = null;
        if (_contentGroup != null)
            _contentGroup.alpha = visible ? 1f : 0f;

        if (!visible)
            _content.SetActive(false);
    }

    private void Bind(MatchManager match)
    {
        if (_match != null)
            _match.OnRecordsUpdated -= RefreshRows;

        _match = match;
        if (_match != null)
            _match.OnRecordsUpdated += RefreshRows;

        _displayedState = null;
        RefreshRows();
    }

    private void RefreshRows()
    {
        if (!_content.activeSelf)
            return;

        _sortedRecords.Clear();
        IReadOnlyList<PlayerMatchRecord> records = _match != null ? _match.Records : _previewRecords;
        if (records != null)
        {
            for (int i = 0; i < records.Count; i++)
                _sortedRecords.Add(records[i]);
        }

        bool isBattleRoyale = IsBattleRoyale;
        _displayedBattleRoyale = isBattleRoyale;
        if (_positionHeader != null)
            _positionHeader.text = isBattleRoyale ? "번호" : "순위";

        if (isBattleRoyale)
            _sortedRecords.Sort(CompareSurvivalRecords);
        else
            _sortedRecords.Sort(DeathmatchGameMode.CompareRecords);
        _emptyMessage.gameObject.SetActive(_sortedRecords.Count == 0);
        while (_rows.Count < _sortedRecords.Count)
            _rows.Add(Instantiate(_rowTemplate, _rowsContainer));

        int localClientId = _match == null ? _previewLocalClientId :
            (_match.LocalConnection != null && _match.LocalConnection.IsValid ? _match.LocalConnection.ClientId : -1);
        for (int i = 0; i < _rows.Count; i++)
        {
            MatchInfoRow row = _rows[i];
            bool hasRecord = i < _sortedRecords.Count;
            row.gameObject.SetActive(hasRecord);
            if (hasRecord)
            {
                PlayerMatchRecord record = _sortedRecords[i];
                row.Show(i + 1, record, record.ClientId == localClientId, isBattleRoyale);
            }
        }
    }

    private static int CompareSurvivalRecords(PlayerMatchRecord first, PlayerMatchRecord second)
    {
        int bySurvival = IsSurviving(second).CompareTo(IsSurviving(first));
        return bySurvival != 0 ? bySurvival : DeathmatchGameMode.CompareRecords(first, second);
    }

    private static bool IsSurviving(PlayerMatchRecord record) => record.IsAlive && record.IsConnected && record.IsLoaded;

    private void RefreshStatus()
    {
        if (_match == null)
        {
            if (_matchStatus.text != "미리보기")
                _matchStatus.text = "미리보기";
            return;
        }

        MatchState state = _match.State;
        int seconds = Mathf.CeilToInt(_match.StateRemainingTime);
        if (_displayedState == state && _displayedSeconds == seconds)
            return;

        _displayedState = state;
        _displayedSeconds = seconds;
        _matchStatus.text = state switch
        {
            MatchState.WaitingForPlayers => "참가자 대기 중",
            MatchState.Countdown => $"경기 시작까지  {seconds}초",
            _ => $"남은 시간  {seconds / 60:00}:{seconds % 60:00}"
        };
    }
}
