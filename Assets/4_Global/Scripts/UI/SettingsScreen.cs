using System;
using System.Globalization;
using Localization;
using Settings;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    /// <summary>
    /// 로비 및 인게임 공용 설정 화면. 언어, 마우스 감도, 렌더링 모드(실사화/툰)를 제어한다.
    /// </summary>
    public class SettingsScreen : MonoBehaviour
    {
        // ***************************************************************
        // Fields
        // ***************************************************************

        /// <summary>항목 순서는 <see cref="ELanguage"/> 순서. 항목은 프리팹에 들어 있음.</summary>
        [SerializeField] private Dropdown languageDropdown;

        /// <summary>마우스 감도 수치 입력 필드 (0.1 ~ 10.0).</summary>
        [SerializeField] private InputField mouseSensitivityInput;

        /// <summary>마우스 감도 조절 슬라이더 (0.1 ~ 10.0, 기본값 5.0 = 1.0x).</summary>
        [SerializeField] private Slider mouseSensitivitySlider;

        /// <summary>실사화 모드와 툰 모드를 전환하는 토글 버튼.</summary>
        [SerializeField] private Button renderModeButton;

        /// <summary>현재 선택된 렌더링 모드 이름을 표시하는 버튼 텍스트.</summary>
        [SerializeField] private Text renderModeButtonText;

        /// <summary>이전 화면으로 돌아가는 뒤로가기 버튼.</summary>
        [SerializeField] private Button backButton;

        /// <summary>로비 씬에서 부모에 존재하는 <see cref="LobbySceneUI"/> 참조 (인게임에서는 null).</summary>
        private LobbySceneUI _lobbySceneUI;

        // ***************************************************************
        // Events
        // ***************************************************************

        /// <summary>뒤로가기 버튼이 눌렸을 때 외부(인게임 일시정지 메뉴 등)로 알리는 이벤트.</summary>
        public event Action BackRequested;

        // ***************************************************************
        // MonoBehaviour
        // ***************************************************************

        private void Awake()
        {
            _lobbySceneUI = GetComponentInParent<LobbySceneUI>(true);

            if (languageDropdown != null)
            {
                languageDropdown.onValueChanged.AddListener(HandleLanguageSelected);
            }

            if (mouseSensitivitySlider != null)
            {
                mouseSensitivitySlider.minValue = GameSettings.MinMouseSensitivity;
                mouseSensitivitySlider.maxValue = GameSettings.MaxMouseSensitivity;
                mouseSensitivitySlider.onValueChanged.AddListener(HandleMouseSensitivitySliderChanged);
            }

            if (mouseSensitivityInput != null)
            {
                mouseSensitivityInput.onEndEdit.AddListener(HandleMouseSensitivityInputEnded);
            }

            if (renderModeButton != null)
            {
                renderModeButton.onClick.AddListener(HandleRenderModeButtonClicked);
            }

            if (backButton != null)
            {
                backButton.onClick.AddListener(HandleBackClicked);
            }
        }

        private void OnEnable()
        {
            Language.Changed += RefreshRenderModeLabel;
            GameSettings.RenderModeChanged += HandleRenderModeChanged;

            if (languageDropdown != null)
            {
                languageDropdown.SetValueWithoutNotify((int)Language.Current);
            }

            SyncMouseSensitivityUI(GameSettings.MouseSensitivity);
            RefreshRenderModeLabel();
        }

        private void OnDisable()
        {
            Language.Changed -= RefreshRenderModeLabel;
            GameSettings.RenderModeChanged -= HandleRenderModeChanged;
        }

        // ***************************************************************
        // 이벤트
        // ***************************************************************

        private void HandleLanguageSelected(int index)
        {
            Language.Current = (ELanguage)index;
        }

        private void HandleMouseSensitivitySliderChanged(float value)
        {
            float rounded = Mathf.Round(value * 10f) * 0.1f;
            GameSettings.MouseSensitivity = rounded;
            SyncMouseSensitivityUI(GameSettings.MouseSensitivity);
        }

        private void HandleMouseSensitivityInputEnded(string rawText)
        {
            if (float.TryParse(rawText, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
            {
                float rounded = Mathf.Round(parsed * 10f) * 0.1f;
                GameSettings.MouseSensitivity = rounded;
            }

            SyncMouseSensitivityUI(GameSettings.MouseSensitivity);
        }

        private void HandleRenderModeButtonClicked()
        {
            GameSettings.RenderMode = GameSettings.RenderMode == ERenderMode.Toon
                ? ERenderMode.Realistic
                : ERenderMode.Toon;
        }

        private void HandleRenderModeChanged(ERenderMode mode)
        {
            RefreshRenderModeLabel();
        }

        private void HandleBackClicked()
        {
            if (BackRequested != null)
            {
                BackRequested.Invoke();
                return;
            }

            _lobbySceneUI?.ShowMain();
        }

        // ***************************************************************
        // Helpers
        // ***************************************************************

        private void SyncMouseSensitivityUI(float sensitivity)
        {
            if (mouseSensitivitySlider != null)
            {
                mouseSensitivitySlider.SetValueWithoutNotify(sensitivity);
            }

            if (mouseSensitivityInput != null)
            {
                mouseSensitivityInput.SetTextWithoutNotify(sensitivity.ToString("0.0", CultureInfo.InvariantCulture));
            }
        }

        private void RefreshRenderModeLabel()
        {
            if (renderModeButtonText == null) return;

            string key = GameSettings.RenderMode == ERenderMode.Toon
                ? LanguageTable.SETTINGS_RENDER_TOON
                : LanguageTable.SETTINGS_RENDER_REALISTIC;
            renderModeButtonText.text = Language.Get(key);
        }
    }
}
