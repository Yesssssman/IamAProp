
    using DG.Tweening;
    using UnityEngine;
    using UnityEngine.UI;

    public class DamageEffect : MonoBehaviour
    {
        [SerializeField] private Image _image;

        [SerializeField] private DOTweenAnimation _popAnimation;
        [SerializeField] private DOTweenAnimation _fadeAnimation;

        private Vector3 _baseScale;
        private Color _baseColor;
        private bool _initialized;
        private Sequence _sequence;

        private void Awake()
        {
            if (_image == null)
                return;

            _baseScale = _image.transform.localScale;
            _baseColor = _image.color;
            _initialized = true;
            ResetVisual();
        }

            public void Play()
            {
                if (!isActiveAndEnabled || !_initialized || _popAnimation == null || _fadeAnimation == null)
                    return;

                ResetEffect();
                _popAnimation.CreateTween(true, false);
                _fadeAnimation.CreateTween(true, false);

                Tween pop = _popAnimation.tween;
                Tween fade = _fadeAnimation.tween;
                if (pop == null || fade == null)
                {
                    pop?.Kill();
                    fade?.Kill();
                    return;
                }

                _image.enabled = true;

                Sequence sequence = DOTween.Sequence();
                _sequence = sequence;

                sequence
                    .Append(pop)
                    .Append(fade)
                    .SetUpdate(UpdateType.Normal, true)
                    .SetAutoKill(true)
                    .SetRecyclable(false)
                    .OnKill(() =>
                    {
                        if (_sequence != sequence)
                            return;

                        _sequence = null;
                        ResetVisual();
                    })
                    .Play();
            }

        public void ResetEffect()
        {
            Sequence sequence = _sequence;
            _sequence = null;
            sequence?.Kill(false);

            ResetVisual();
        }

        private void ResetVisual()
        {
            if (!_initialized)
                return;

            _image.transform.localScale = _baseScale;
            _image.color = _baseColor;
            _image.enabled = false;
        }

        private void OnDisable()
        {
            ResetEffect();
        }

        [ContextMenu("Test Damage Effect")]
        private void TestDamageEffect()
        {
            if (Application.isPlaying)
                Play();
        }
    }
