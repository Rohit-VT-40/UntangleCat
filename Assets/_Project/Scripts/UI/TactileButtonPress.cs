using UnityEngine;
using UnityEngine.EventSystems;

namespace UntangleCat.UI
{
    /// <summary>
    /// Adds snappy press-squish, spring-back, and optional gentle idle breathing to any uGUI Button.
    /// </summary>
    public class TactileButtonPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public bool IdlePulse;
        public float PressScale = 0.91f;

        private Transform _cachedTransform;
        private bool _isPressed;
        private bool _overrideAnimating;
        private float _currentScale = 1f;
        private float _pulsePhase;

        public void SetOverrideAnimating(bool active)
        {
            _overrideAnimating = active;
            if (!active) enabled = true;
        }

        public void ResetVisualState()
        {
            if (_cachedTransform == null) _cachedTransform = transform;
            _isPressed = false;
            _overrideAnimating = false;
            _currentScale = 1f;
            _cachedTransform.localScale = Vector3.one;
            if (IdlePulse) enabled = true;
        }

        private void Awake()
        {
            _cachedTransform = transform;
            _pulsePhase = Random.Range(0f, Mathf.PI * 2f);
        }

        private void OnDisable()
        {
            if (_cachedTransform == null) _cachedTransform = transform;
            _isPressed = false;
            _overrideAnimating = false;
            _currentScale = 1f;
            _cachedTransform.localScale = Vector3.one;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _isPressed = true;
            enabled = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _isPressed = false;
            enabled = true;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isPressed = false;
        }

        private void Update()
        {
            if (_overrideAnimating) return;

            if (!IdlePulse && !_isPressed && Mathf.Approximately(_currentScale, 1f))
            {
                _currentScale = 1f;
                _cachedTransform.localScale = Vector3.one;
                enabled = false;
                return;
            }

            float idle = IdlePulse && !_isPressed
                ? 1f + Mathf.Sin(Time.unscaledTime * 2.8f + _pulsePhase) * 0.025f
                : 1f;
            float target = _isPressed ? PressScale : idle;
            float speed = _isPressed ? 26f : 18f;
            _currentScale = Mathf.Lerp(_currentScale, target, 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime));
            _cachedTransform.localScale = new Vector3(_currentScale, _currentScale, _currentScale);
        }
    }
}
