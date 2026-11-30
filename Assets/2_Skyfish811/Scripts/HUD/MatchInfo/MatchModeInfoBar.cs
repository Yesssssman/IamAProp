using System;
using Networking.Dto;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MatchModeInfoBar : MonoBehaviour
{
    private enum PreviewMode
    {
        Basic,
        Deathmatch,
        BattleRoyale
    }

    [Serializable]
    private struct DisplaySettings
    {
        public string modeLabel;
        public bool showTimer;
        public bool showLeader;
        public bool showPersonalScore;
        public bool showSurvivalStatus;
    }

    [SerializeField] private Text _modeLabel;
    [SerializeField] private Text _timer;
    [SerializeField] private Text _leader;
    [SerializeField] private Text _personalScore;
    [SerializeField] private Text _survivalStatus;

    [Header("Mode Settings")]
    [SerializeField] private DisplaySettings _basic = new()
    {
        modeLabel = "기본 모드",
        showTimer = true
    };
    [SerializeField] private DisplaySettings _deathmatch = new()
    {
        modeLabel = "데스매치",
        showTimer = true,
        showLeader = true,
        showPersonalScore = true
    };
    [SerializeField] private DisplaySettings _battleRoyale = new()
    {
        modeLabel = "배틀로얄",
        showTimer = true,
        showSurvivalStatus = true
    };

    [Header("Preview")]
    [SerializeField] private PreviewMode _previewMode = PreviewMode.Deathmatch;
    [SerializeField] private MatchInfoPanel _previewPanel;

    private PreviewMode? _displayedMode;
    private int _displayedSurvivors = -1;

    private void OnEnable()
    {
        _displayedMode = null;
        RefreshMode();
    }

    private void LateUpdate()
    {
        RefreshMode();
    }

    private void OnValidate()
    {
        _displayedMode = null;
    }

    private void RefreshMode()
    {
        if (_modeLabel == null || _timer == null || _leader == null || _personalScore == null)
            return;

        MatchManager match = MatchManager.Instance;
        bool live = match != null && match.IsMatchNetworkActive;
        PreviewMode mode = !live ? _previewMode : match.ActiveModeType switch
        {
            EGameMode.Deathmatch => PreviewMode.Deathmatch,
            EGameMode.BattleRoyale => PreviewMode.BattleRoyale,
            _ => PreviewMode.Basic
        };

        if (!live && _previewPanel != null)
            _previewPanel.PreviewBattleRoyale = mode == PreviewMode.BattleRoyale;

        if (_displayedMode != mode)
        {
            _displayedMode = mode;
            _displayedSurvivors = -1;
            DisplaySettings settings = mode switch
            {
                PreviewMode.Deathmatch => _deathmatch,
                PreviewMode.BattleRoyale => _battleRoyale,
                _ => _basic
            };
            _modeLabel.text = settings.modeLabel;
            _modeLabel.enabled = !settings.showLeader && !string.IsNullOrEmpty(settings.modeLabel);
            _timer.enabled = settings.showTimer;
            _leader.enabled = settings.showLeader;
            _personalScore.enabled = settings.showPersonalScore;
            if (_survivalStatus != null)
                _survivalStatus.enabled = settings.showSurvivalStatus;
        }

        if (mode != PreviewMode.BattleRoyale || _survivalStatus == null || !_survivalStatus.enabled)
            return;

        int survivors = MatchInfoPanel.CountSurvivors(live ? match.Records : _previewPanel?.PreviewRecords);
        if (_displayedSurvivors == survivors)
            return;

        _displayedSurvivors = survivors;
        _survivalStatus.text = $"생존 {survivors}명";
    }
}
