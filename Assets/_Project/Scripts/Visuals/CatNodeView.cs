using UnityEngine;
using UntangleCat.Data;

namespace UntangleCat.Visuals
{
    /// <summary>
    /// Visual representation of one cute cat head sitting at an endpoint of a yarn strand.
    /// Features idle breathing/blinking, selection/hint halo ring, happy slide face, and blocked shake.
    /// </summary>
    public class CatNodeView : MonoBehaviour
    {
        public enum Expression
        {
            Normal,
            Happy,
            Dizzy
        }

        private const float BaseScale = 0.78f;

        private int _strandId;
        private bool _isStartEnd;
        private int _layerOrder;
        private YarnColorPalette.PaletteEntry _palette;

        private Transform _visualRoot;
        private SpriteRenderer _shadowRenderer;
        private SpriteRenderer _haloRenderer;
        private SpriteRenderer _baseRenderer;
        private SpriteRenderer _markingRenderer;
        private SpriteRenderer _outlineRenderer;
        private SpriteRenderer _faceRenderer;
        private SpriteRenderer _eyesRenderer;

        private Expression _expression = Expression.Normal;
        private float _blinkTimer;
        private bool _isBlinking;
        private float _breathPhase;
        private float _popTimer;
        private float _appearTimer;
        private float _blockerPulseTimer;
        private float _shakeTimer;
        private float _dizzyTimer;
        private float _slideTiltDeg;
        private float _mergeScale = 1f;
        private bool _hintActive;
        private bool _haloVisible;
        private bool _hovered;
        private Vector3 _anchorPosition;

        public int StrandId => _strandId;
        public bool IsStartEnd => _isStartEnd;
        public int LayerOrder => _layerOrder;
        public Vector2 Position2D => new Vector2(transform.localPosition.x, transform.localPosition.y);

        public void Initialize(int strandId, bool isStartEnd, int colorIndex, int layerOrder, Vector2 position)
        {
            _strandId = strandId;
            _isStartEnd = isStartEnd;
            _layerOrder = layerOrder;
            _palette = YarnColorPalette.Get(colorIndex);
            _anchorPosition = new Vector3(position.x, position.y, 0f);
            transform.localPosition = _anchorPosition;

            _breathPhase = Random.Range(0f, Mathf.PI * 2f);
            _blinkTimer = Random.Range(1.5f, 4.5f);

            int baseSort = 220 + layerOrder * 10 + 3;

            _visualRoot = new GameObject("VisualRoot").transform;
            _visualRoot.SetParent(transform, false);
            _visualRoot.localScale = Vector3.one * BaseScale;

            _shadowRenderer = CreateSpriteChild("Shadow", _visualRoot, SpriteLibrary.SoftShadow, new Color(0.22f, 0.14f, 0.08f, 0.16f), baseSort);
            _shadowRenderer.transform.localPosition = new Vector3(0.04f, -0.07f, 0f);
            _shadowRenderer.transform.localScale = Vector3.one * 1.12f;

            _haloRenderer = CreateSpriteChild("HaloRing", _visualRoot, SpriteLibrary.HaloRing, _palette.YarnMain, baseSort + 1);
            _haloRenderer.transform.localScale = Vector3.one * 1.24f;
            _haloRenderer.enabled = false;

            _baseRenderer = CreateSpriteChild("HeadBase", _visualRoot, SpriteLibrary.CatBase, new Color(1.0f, 0.992f, 0.976f, 1f), baseSort + 2);
            int patternIdx = ((colorIndex % 4) + 4) % 4;
            Color patchCol = Color.Lerp(_palette.YarnMain, Color.white, 0.08f);
            _markingRenderer = CreateSpriteChild("Marking", _visualRoot, SpriteLibrary.GetCatMarking(patternIdx), patchCol, baseSort + 3);
            Color outlineCol = Color.Lerp(_palette.YarnOutline, _palette.YarnMain, 0.20f);
            _outlineRenderer = CreateSpriteChild("OutlineRing", _visualRoot, SpriteLibrary.CatOutlineRing, outlineCol, baseSort + 4);
            _faceRenderer = CreateSpriteChild("FaceOverlay", _visualRoot, SpriteLibrary.CatFaceOverlay, Color.white, baseSort + 5);
            _eyesRenderer = CreateSpriteChild("Eyes", _visualRoot, SpriteLibrary.CatEyesOpen, Color.white, baseSort + 6);
        }

        private SpriteRenderer CreateSpriteChild(string childName, Transform parent, Sprite sprite, Color color, int sortingOrder)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = sortingOrder;
            return sr;
        }

        public void SetPosition(Vector2 pos)
        {
            _anchorPosition = new Vector3(pos.x, pos.y, 0f);
            transform.localPosition = _anchorPosition;
        }

        public void SetSortingBoost(int extraOrder)
        {
            int baseSort = 220 + _layerOrder * 10 + 3 + extraOrder;
            _shadowRenderer.sortingOrder = baseSort;
            _haloRenderer.sortingOrder = baseSort + 1;
            _baseRenderer.sortingOrder = baseSort + 2;
            _markingRenderer.sortingOrder = baseSort + 3;
            _outlineRenderer.sortingOrder = baseSort + 4;
            _faceRenderer.sortingOrder = baseSort + 5;
            _eyesRenderer.sortingOrder = baseSort + 6;
        }

        public void SetExpression(Expression expr)
        {
            _expression = expr;
            RefreshEyesSprite();
        }

        public void SetHalo(bool visible, Color? overrideColor = null)
        {
            _haloVisible = visible;
            RefreshHaloVisual(overrideColor);
        }

        public void SetHovered(bool hovered)
        {
            if (_hovered == hovered) return;
            _hovered = hovered;
            RefreshHaloVisual(null);
        }

        public void SetHint(bool active)
        {
            _hintActive = active;
            RefreshHaloVisual(null);
        }

        public void SetMergeScale(float mult)
        {
            _mergeScale = mult;
        }

        private void RefreshHaloVisual(Color? overrideColor)
        {
            if (_blockerPulseTimer > 0f) return;

            bool show = _haloVisible || _hintActive || _hovered;
            _haloRenderer.enabled = show;
            if (!show) return;

            if (overrideColor.HasValue)
            {
                _haloRenderer.color = overrideColor.Value;
            }
            else if (_hintActive)
            {
                _haloRenderer.color = new Color(1f, 0.58f, 0.08f, 0.95f);
            }
            else if (_haloVisible)
            {
                _haloRenderer.color = _palette.YarnMain;
            }
            else // hovered
            {
                _haloRenderer.color = new Color(1f, 0.72f, 0.14f, 0.82f);
            }
        }

        public void PlayTapPop()
        {
            _popTimer = 0.22f;
        }

        public void PlayAppearPop()
        {
            _appearTimer = 0.24f;
        }

        public void SetSlideTilt(float angleDeg)
        {
            _slideTiltDeg = angleDeg;
            _visualRoot.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
        }

        public void PlayBlockerPulse()
        {
            _blockerPulseTimer = 0.48f;
            _haloRenderer.enabled = true;
            _haloRenderer.color = new Color(0.96f, 0.25f, 0.34f, 0.95f);
        }

        public void PlayBlockedFeedback()
        {
            _shakeTimer = 0.42f;
            _dizzyTimer = 0.55f;
            SetExpression(Expression.Dizzy);
        }

        private void Update()
        {
            // Idle breathing
            float breath = 1f + Mathf.Sin(Time.time * 2.6f + _breathPhase) * 0.025f;

            // Tap pop squash-stretch
            float popScale = 1f;
            if (_popTimer > 0f)
            {
                _popTimer -= Time.deltaTime;
                float t = 1f - Mathf.Clamp01(_popTimer / 0.22f);
                popScale = 1f + Mathf.Sin(t * Mathf.PI) * 0.20f;
            }

            // Undo appear spring
            float appearScale = 1f;
            if (_appearTimer > 0f)
            {
                _appearTimer -= Time.deltaTime;
                float t = 1f - Mathf.Clamp01(_appearTimer / 0.24f);
                appearScale = Mathf.LerpUnclamped(0.25f, 1f, Mathf.Sin(t * Mathf.PI * 0.65f) / Mathf.Sin(Mathf.PI * 0.65f));
            }

            // Blocker highlight hop
            float blockerScale = 1f;
            if (_blockerPulseTimer > 0f)
            {
                _blockerPulseTimer -= Time.deltaTime;
                float t = 1f - Mathf.Clamp01(_blockerPulseTimer / 0.48f);
                float hop = Mathf.Sin(t * Mathf.PI * 2f);
                blockerScale = 1f + Mathf.Abs(hop) * 0.16f;
                transform.localPosition = _anchorPosition + new Vector3(0f, Mathf.Abs(hop) * 0.09f, 0f);
                _haloRenderer.transform.localScale = Vector3.one * (1.26f + Mathf.Abs(hop) * 0.16f);
                if (_blockerPulseTimer <= 0f)
                {
                    transform.localPosition = _anchorPosition;
                    RefreshHaloVisual(null);
                }
            }

            // Hint / Hover / Selection halo
            float hintScale = 1f;
            if (_hintActive)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6.5f);
                hintScale = 1f + pulse * 0.10f;
                _haloRenderer.transform.localScale = Vector3.one * (1.22f + pulse * 0.18f);
                Color hc = _haloRenderer.color;
                hc.a = Mathf.Lerp(0.55f, 1f, pulse);
                _haloRenderer.color = hc;
            }
            else if (_haloVisible && _blockerPulseTimer <= 0f)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 10f);
                _haloRenderer.transform.localScale = Vector3.one * (1.22f + pulse * 0.08f);
            }
            else if (_hovered && _blockerPulseTimer <= 0f)
            {
                hintScale = 1.09f;
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 5f);
                _haloRenderer.transform.localScale = Vector3.one * (1.26f + pulse * 0.06f);
            }

            _visualRoot.localScale = Vector3.one * (BaseScale * breath * popScale * appearScale * blockerScale * hintScale * _mergeScale);

            // Blocked shake
            if (_shakeTimer > 0f)
            {
                _shakeTimer -= Time.deltaTime;
                float p = Mathf.Clamp01(_shakeTimer / 0.42f);
                float dx = Mathf.Sin(Time.time * 74f) * 0.14f * p;
                float rot = Mathf.Sin(Time.time * 62f) * 14f * p;
                _visualRoot.localPosition = new Vector3(dx, 0f, 0f);
                _visualRoot.localRotation = Quaternion.Euler(0f, 0f, _slideTiltDeg + rot);
                if (_shakeTimer <= 0f)
                {
                    _visualRoot.localPosition = Vector3.zero;
                    _visualRoot.localRotation = Quaternion.Euler(0f, 0f, _slideTiltDeg);
                }
            }

            // Recover from dizzy face
            if (_dizzyTimer > 0f)
            {
                _dizzyTimer -= Time.deltaTime;
                if (_dizzyTimer <= 0f && _expression == Expression.Dizzy)
                {
                    SetExpression(Expression.Normal);
                }
            }

            // Idle blinking
            if (_expression == Expression.Normal)
            {
                _blinkTimer -= Time.deltaTime;
                if (_blinkTimer <= 0f)
                {
                    if (!_isBlinking)
                    {
                        _isBlinking = true;
                        _blinkTimer = 0.11f;
                        _eyesRenderer.sprite = SpriteLibrary.CatEyesBlink;
                    }
                    else
                    {
                        _isBlinking = false;
                        _blinkTimer = Random.Range(2.2f, 5.2f);
                        _eyesRenderer.sprite = SpriteLibrary.CatEyesOpen;
                    }
                }
            }
        }

        private void RefreshEyesSprite()
        {
            switch (_expression)
            {
                case Expression.Happy:
                    _eyesRenderer.sprite = SpriteLibrary.CatEyesHappy;
                    break;
                case Expression.Dizzy:
                    _eyesRenderer.sprite = SpriteLibrary.CatEyesDizzy;
                    break;
                default:
                    _eyesRenderer.sprite = _isBlinking ? SpriteLibrary.CatEyesBlink : SpriteLibrary.CatEyesOpen;
                    break;
            }
        }
    }
}
