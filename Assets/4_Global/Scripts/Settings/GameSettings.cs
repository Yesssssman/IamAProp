using System;
using UnityEngine;

namespace Settings
{
    /// <summary>런타임 렌더링 스타일 모드.</summary>
    public enum ERenderMode
    {
        Realistic = 0,
        Toon = 1,
    }

    /// <summary>로컬 클라이언트 전용 렌더링 모드와 마우스 감도 설정을 관리한다.</summary>
    public static class GameSettings
    {
        // ***************************************************************
        // Constants
        // ***************************************************************

        private const string RenderModePrefsKey = "RenderMode";
        private const string MouseSensitivityPrefsKey = "MouseSensitivity";

        /// <summary>마우스 감도 최소 입력값.</summary>
        public const float MinMouseSensitivity = 0.1f;

        /// <summary>마우스 감도 최대 입력값.</summary>
        public const float MaxMouseSensitivity = 10f;

        /// <summary>기본 마우스 감도 입력값 (배율 1.0x 기준).</summary>
        public const float DefaultMouseSensitivity = 5f;

        // ***************************************************************
        // Fields
        // ***************************************************************

        private static ERenderMode? _renderMode;
        private static float? _mouseSensitivity;

        // ***************************************************************
        // Events
        // ***************************************************************

        /// <summary><see cref="RenderMode"/>가 변경되었을 때 호출된다.</summary>
        public static event Action<ERenderMode> RenderModeChanged;

        /// <summary><see cref="MouseSensitivity"/>가 변경되었을 때 호출된다.</summary>
        public static event Action<float> MouseSensitivityChanged;

        // ***************************************************************
        // Properties
        // ***************************************************************

        /// <summary>현재 렌더링 모드. 저장된 값이 없으면 실사화 모드를 사용한다.</summary>
        public static ERenderMode RenderMode
        {
            get
            {
                if (_renderMode == null)
                {
                    int saved = PlayerPrefs.GetInt(RenderModePrefsKey, (int)ERenderMode.Realistic);
                    _renderMode = Enum.IsDefined(typeof(ERenderMode), saved)
                        ? (ERenderMode)saved
                        : ERenderMode.Realistic;
                }

                return _renderMode.Value;
            }
            set
            {
                if (RenderMode == value) return;

                _renderMode = value;
                PlayerPrefs.SetInt(RenderModePrefsKey, (int)value);
                PlayerPrefs.Save();
                RenderModeChanged?.Invoke(value);
            }
        }

        /// <summary>사용자 마우스 감도 입력값 (0.1 ~ 10.0, 기본값 5.0).</summary>
        public static float MouseSensitivity
        {
            get
            {
                if (_mouseSensitivity == null)
                {
                    float saved = PlayerPrefs.GetFloat(MouseSensitivityPrefsKey, DefaultMouseSensitivity);
                    _mouseSensitivity = Mathf.Clamp(saved, MinMouseSensitivity, MaxMouseSensitivity);
                }

                return _mouseSensitivity.Value;
            }
            set
            {
                float clamped = Mathf.Clamp(value, MinMouseSensitivity, MaxMouseSensitivity);
                if (Mathf.Approximately(MouseSensitivity, clamped)) return;

                _mouseSensitivity = clamped;
                PlayerPrefs.SetFloat(MouseSensitivityPrefsKey, clamped);
                PlayerPrefs.Save();
                MouseSensitivityChanged?.Invoke(clamped);
            }
        }

        /// <summary>카메라 축 <c>Gain</c>에 곱해지는 실제 마우스 감도 배율 (5.0 = 1.0x).</summary>
        public static float MouseSensitivityMultiplier => MouseSensitivity / DefaultMouseSensitivity;
    }
}
