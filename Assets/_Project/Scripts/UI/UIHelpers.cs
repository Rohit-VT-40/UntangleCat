using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UntangleCat.Visuals;

namespace UntangleCat.UI
{
    /// <summary>
    /// Lightweight uGUI builder helpers for crisp tactile buttons, cards, texts, and icons.
    /// </summary>
    public static class UIHelpers
    {
        private static Font _cachedFont;

        public static Font UIFont
        {
            get
            {
                if (_cachedFont == null)
                {
                    _cachedFont = Font.CreateDynamicFontFromOSFont(
                        new[] { "Roboto-Medium", "Roboto", "sans-serif", "Segoe UI Semibold", "Segoe UI", "Arial", "Helvetica" }, 24);
                    if (_cachedFont == null)
                    {
                        _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    }
                }
                return _cachedFont;
            }
        }

        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        public static void StretchFill(RectTransform rt, float pad = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(pad, pad);
            rt.offsetMax = new Vector2(-pad, -pad);
        }

        public static Image CreateRoundedPanel(string name, Transform parent, Color fillColor, bool raycast = true)
        {
            var rt = CreateRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = SpriteLibrary.RoundedPanel;
            img.type = Image.Type.Sliced;
            img.color = fillColor;
            img.raycastTarget = raycast;
            return img;
        }

        public static Image CreateShadowedCard(
            string name,
            Transform parent,
            Color fillColor,
            Color shadowColor,
            float shadowDrop = 6f)
        {
            var root = CreateRect(name, parent);

            var shadow = CreateRoundedPanel("Shadow", root, shadowColor, false);
            StretchFill(shadow.rectTransform);
            shadow.rectTransform.anchoredPosition = new Vector2(0f, -shadowDrop);

            var body = CreateRoundedPanel("Body", root, fillColor, true);
            StretchFill(body.rectTransform);
            return body;
        }

        public static Text CreateText(
            string name,
            Transform parent,
            string content,
            int fontSize,
            Color color,
            FontStyle style = FontStyle.Bold,
            TextAnchor alignment = TextAnchor.MiddleCenter)
        {
            var rt = CreateRect(name, parent);
            var txt = rt.gameObject.AddComponent<Text>();
            txt.font = UIFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.color = color;
            txt.fontStyle = style;
            txt.alignment = alignment;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            txt.raycastTarget = false;
            return txt;
        }

        public static Image CreateIcon(string name, Transform parent, Sprite sprite, Color color, Vector2 size)
        {
            var rt = CreateRect(name, parent);
            rt.sizeDelta = size;
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        public static Button CreateTactileButton(
            string name,
            Transform parent,
            string label,
            Color bgColor,
            Color lipColor,
            Color textColor,
            Vector2 size,
            int fontSize,
            UnityAction onClick)
        {
            var root = CreateRect(name, parent);
            root.sizeDelta = size;

            var lip = CreateRoundedPanel("Lip", root, lipColor, false);
            StretchFill(lip.rectTransform);
            lip.rectTransform.anchoredPosition = new Vector2(0f, -4f);

            var face = CreateRoundedPanel("Face", root, bgColor, true);
            StretchFill(face.rectTransform);

            var btn = root.gameObject.AddComponent<Button>();
            btn.targetGraphic = face;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(0.98f, 0.98f, 0.98f, 1f);
            cb.pressedColor = new Color(0.90f, 0.90f, 0.90f, 1f);
            cb.disabledColor = new Color(1f, 1f, 1f, 0.45f);
            btn.colors = cb;

            if (onClick != null) btn.onClick.AddListener(onClick);

            var txt = CreateText("Label", face.rectTransform, label, fontSize, textColor, FontStyle.Bold, TextAnchor.MiddleCenter);
            StretchFill(txt.rectTransform, 10f);

            root.gameObject.AddComponent<TactileButtonPress>();
            return btn;
        }
    }

    /// <summary>
    /// Adds snappy press-squish, spring-back, and optional gentle idle breathing to any uGUI Button.
    /// </summary>
    public class TactileButtonPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public bool IdlePulse;
        public float PressScale = 0.91f;

        private bool _isPressed;
        private bool _overrideAnimating;
        private float _currentScale = 1f;
        private float _pulsePhase;

        public void SetOverrideAnimating(bool active)
        {
            _overrideAnimating = active;
        }

        public void ResetVisualState()
        {
            _isPressed = false;
            _overrideAnimating = false;
            _currentScale = 1f;
            transform.localScale = Vector3.one;
        }

        private void Awake()
        {
            _pulsePhase = Random.Range(0f, Mathf.PI * 2f);
        }

        private void OnDisable()
        {
            _isPressed = false;
            _overrideAnimating = false;
            _currentScale = 1f;
            transform.localScale = Vector3.one;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _isPressed = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _isPressed = false;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isPressed = false;
        }

        private void Update()
        {
            if (_overrideAnimating) return;

            float idle = IdlePulse && !_isPressed
                ? 1f + Mathf.Sin(Time.unscaledTime * 2.8f + _pulsePhase) * 0.025f
                : 1f;
            float target = _isPressed ? PressScale : idle;
            float speed = _isPressed ? 26f : 18f;
            _currentScale = Mathf.Lerp(_currentScale, target, 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime));
            transform.localScale = Vector3.one * _currentScale;
        }
    }
}
