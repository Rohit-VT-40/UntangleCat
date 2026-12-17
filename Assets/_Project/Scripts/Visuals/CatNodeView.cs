using UnityEngine;
using UntangleCat.Data;

namespace UntangleCat.Visuals
{
    /// <summary>
    /// Visual representation of one cute cat head sitting at an endpoint of a yarn strand.
    /// Features idle breathing/blinking, selection/hint halo ring, happy slide face, and blocked shake.
    /// Supports pooling via Initialize().
    /// </summary>
    public class CatNodeView : MonoBehaviour
    {
        public enum Expression
        {
            Normal,
            Happy,
            Dizzy
        }

        private static readonly Color DefaultHeadBaseColor = new Color(1.0f, 0.992f, 0.976f, 1f);
        private static readonly Color DefaultShadowColor = new Color(0.22f, 0.14f, 0.08f, 0.16f);
        private static readonly Color DefaultHintHaloColor = new Color(1f, 0.58f, 0.08f, 0.95f);
        private static readonly Color DefaultHoverHaloColor = new Color(1f, 0.72f, 0.14f, 0.82f);
        private static readonly Color DefaultBlockerPulseColor = new Color(0.96f, 0.25f, 0.34f, 0.95f);

        private float DefaultCatScale => GameSettings.Active != null ? GameSettings.Active.catBaseScale : 0.78f;
        private float BaseScale => _nodeScale > 0f ? _nodeScale : DefaultCatScale;
        private Color CatHeadBaseColor => GameSettings.Active != null ? GameSettings.Active.catHeadBaseColor : DefaultHeadBaseColor;
        private Color CatShadowColor => GameSettings.Active != null ? GameSettings.Active.catShadowColor : DefaultShadowColor;
        private Color HintHaloColor => GameSettings.Active != null ? GameSettings.Active.hintHaloColor : DefaultHintHaloColor;
        private Color HoverHaloColor => GameSettings.Active != null ? GameSettings.Active.hoverHaloColor : DefaultHoverHaloColor;
        private Color BlockerPulseColor => GameSettings.Active != null ? GameSettings.Active.blockerPulseColor : DefaultBlockerPulseColor;

        private int _strandId;
        private bool _isStartEnd;
        private int _layerOrder;
        private YarnColorPalette.PaletteEntry _palette;
        private bool _initialized;

        private Transform _cachedTransform;
        private Transform _visualRoot;
        private Transform _haloTransform;
        private SpriteRenderer _shadowRenderer;
        private SpriteRenderer _haloRenderer;
        private SpriteRenderer _baseRenderer;
        private SpriteRenderer _markingRenderer;
        private SpriteRenderer _outlineRenderer;
        private SpriteRenderer _faceRenderer;
        private SpriteRenderer _eyesRenderer;
        private SpriteRenderer _iceOverlayRenderer;
        private SpriteRenderer _badgeBgRenderer;
        private SpriteRenderer _lockRenderer;
        private SpriteRenderer _iceBadgeRenderer;
        private SpriteRenderer _iceDigitRendererA;
        private SpriteRenderer _iceDigitRendererB;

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
        private float _nodeScale;
        private bool _hintActive;
        private bool _haloVisible;
        private bool _hovered;
        private bool _isLocked;
        private bool _isKey;
        private int _iceRemaining;
        private Vector3 _anchorPosition;

        public int StrandId => _strandId;
        public bool IsStartEnd => _isStartEnd;
        public int LayerOrder => _layerOrder;
        public Vector2 Position2D => new Vector2(_cachedTransform.localPosition.x, _cachedTransform.localPosition.y);

        public void Initialize(int strandId, bool isStartEnd, int colorIndex, int layerOrder, Vector2 position, float nodeScale = 0f)
        {
            if (_cachedTransform == null) _cachedTransform = transform;

            _strandId = strandId;
            _isStartEnd = isStartEnd;
            _layerOrder = layerOrder;
            _nodeScale = nodeScale > 0f ? nodeScale : 0f;
            _palette = YarnColorPalette.Get(colorIndex);
            _anchorPosition = new Vector3(position.x, position.y, 0f);
            _cachedTransform.localPosition = _anchorPosition;

            _breathPhase = Random.Range(0f, Mathf.PI * 2f);
            _blinkTimer = Random.Range(1.5f, 4.5f);
            _isBlinking = false;
            _expression = Expression.Normal;
            _popTimer = 0f;
            _appearTimer = 0f;
            _blockerPulseTimer = 0f;
            _shakeTimer = 0f;
            _dizzyTimer = 0f;
            _slideTiltDeg = 0f;
            _mergeScale = 1f;
            _hintActive = false;
            _haloVisible = false;
            _hovered = false;
            _isLocked = false;
            _isKey = false;
            _iceRemaining = 0;

            int baseSort = 220 + layerOrder * 10 + 3;
            int patternIdx = ((colorIndex % 4) + 4) % 4;
            Color patchCol = Color.Lerp(_palette.YarnMain, Color.white, 0.08f);
            Color outlineCol = Color.Lerp(_palette.YarnOutline, _palette.YarnMain, 0.20f);

            if (!_initialized)
            {
                _initialized = true;
                _visualRoot = new GameObject("VisualRoot").transform;
                _visualRoot.SetParent(_cachedTransform, false);
                _visualRoot.localScale = new Vector3(BaseScale, BaseScale, BaseScale);

                _shadowRenderer = CreateSpriteChild("Shadow", _visualRoot, SpriteLibrary.SoftShadow, CatShadowColor, baseSort);
                _shadowRenderer.transform.localPosition = new Vector3(0.04f, -0.07f, 0f);
                _shadowRenderer.transform.localScale = new Vector3(1.12f, 1.12f, 1.12f);

                _haloRenderer = CreateSpriteChild("HaloRing", _visualRoot, SpriteLibrary.HaloRing, _palette.YarnMain, baseSort + 1);
                _haloTransform = _haloRenderer.transform;
                _haloTransform.localScale = new Vector3(1.24f, 1.24f, 1.24f);
                _haloRenderer.enabled = false;

                _baseRenderer = CreateSpriteChild("HeadBase", _visualRoot, SpriteLibrary.CatBase, CatHeadBaseColor, baseSort + 2);
                _markingRenderer = CreateSpriteChild("Marking", _visualRoot, SpriteLibrary.GetCatMarking(patternIdx), patchCol, baseSort + 3);
                _outlineRenderer = CreateSpriteChild("OutlineRing", _visualRoot, SpriteLibrary.CatOutlineRing, outlineCol, baseSort + 4);
                _faceRenderer = CreateSpriteChild("FaceOverlay", _visualRoot, SpriteLibrary.CatFaceOverlay, Color.white, baseSort + 5);
                _eyesRenderer = CreateSpriteChild("Eyes", _visualRoot, SpriteLibrary.CatEyesOpen, Color.white, baseSort + 6);

                _iceOverlayRenderer = CreateSpriteChild("IceOverlay", _visualRoot, SpriteLibrary.IceOverlay, Color.white, baseSort + 7);
                _iceOverlayRenderer.enabled = false;

                _badgeBgRenderer = CreateSpriteChild("BadgeBg", _visualRoot, SpriteLibrary.BadgeCircle, Color.white, baseSort + 8);
                _badgeBgRenderer.transform.localPosition = new Vector3(0.25f, -0.24f, 0f);
                _badgeBgRenderer.transform.localScale = new Vector3(0.42f, 0.42f, 0.42f);
                _badgeBgRenderer.enabled = false;

                _lockRenderer = CreateSpriteChild("LockBadge", _visualRoot, SpriteLibrary.LockIcon, new Color(0.22f, 0.14f, 0.08f, 0.96f), baseSort + 9);
                _lockRenderer.transform.localPosition = new Vector3(0.25f, -0.24f, 0f);
                _lockRenderer.transform.localScale = new Vector3(0.26f, 0.26f, 0.26f);
                _lockRenderer.enabled = false;

                _iceBadgeRenderer = CreateSpriteChild("IceBadge", _visualRoot, SpriteLibrary.IceBadge, Color.white, baseSort + 8);
                _iceBadgeRenderer.transform.localPosition = new Vector3(0f, -0.04f, 0f);
                _iceBadgeRenderer.transform.localScale = new Vector3(0.46f, 0.46f, 0.46f);
                _iceBadgeRenderer.enabled = false;

                _iceDigitRendererA = CreateSpriteChild("IceDigitA", _visualRoot, SpriteLibrary.GetDigitSprite(1), Color.white, baseSort + 9);
                _iceDigitRendererA.transform.localPosition = new Vector3(0f, -0.04f, 0f);
                _iceDigitRendererA.transform.localScale = new Vector3(0.26f, 0.26f, 0.26f);
                _iceDigitRendererA.enabled = false;

                _iceDigitRendererB = CreateSpriteChild("IceDigitB", _visualRoot, SpriteLibrary.GetDigitSprite(0), Color.white, baseSort + 9);
                _iceDigitRendererB.transform.localPosition = new Vector3(0.08f, -0.04f, 0f);
                _iceDigitRendererB.transform.localScale = new Vector3(0.20f, 0.20f, 0.20f);
                _iceDigitRendererB.enabled = false;
            }
            else
            {
                _visualRoot.localPosition = Vector3.zero;
                _visualRoot.localRotation = Quaternion.identity;
                _visualRoot.localScale = new Vector3(BaseScale, BaseScale, BaseScale);

                _shadowRenderer.color = CatShadowColor;
                _baseRenderer.color = CatHeadBaseColor;
                _haloRenderer.color = _palette.YarnMain;
                _haloTransform.localScale = new Vector3(1.24f, 1.24f, 1.24f);
                _haloRenderer.enabled = false;

                _markingRenderer.sprite = SpriteLibrary.GetCatMarking(patternIdx);
                _markingRenderer.color = patchCol;
                _outlineRenderer.color = outlineCol;
                _eyesRenderer.sprite = SpriteLibrary.CatEyesOpen;
                if (_iceOverlayRenderer != null) _iceOverlayRenderer.enabled = false;
                if (_badgeBgRenderer != null) _badgeBgRenderer.enabled = false;
                if (_lockRenderer != null) _lockRenderer.enabled = false;
                if (_iceBadgeRenderer != null) _iceBadgeRenderer.enabled = false;
                if (_iceDigitRendererA != null) _iceDigitRendererA.enabled = false;
                if (_iceDigitRendererB != null) _iceDigitRendererB.enabled = false;
                SetSortingBoost(0);
            }
        }

        private static SpriteRenderer CreateSpriteChild(string childName, Transform parent, Sprite sprite, Color color, int sortingOrder)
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
            _cachedTransform.localPosition = _anchorPosition;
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
            if (_iceOverlayRenderer != null) _iceOverlayRenderer.sortingOrder = baseSort + 7;
            if (_badgeBgRenderer != null) _badgeBgRenderer.sortingOrder = baseSort + 8;
            if (_lockRenderer != null) _lockRenderer.sortingOrder = baseSort + 9;
            if (_iceBadgeRenderer != null) _iceBadgeRenderer.sortingOrder = baseSort + 8;
            if (_iceDigitRendererA != null) _iceDigitRendererA.sortingOrder = baseSort + 9;
            if (_iceDigitRendererB != null) _iceDigitRendererB.sortingOrder = baseSort + 9;
        }

        public void SetLocked(bool locked, bool playUnlockPop = false)
        {
            SetModifierVisual(locked, false, new Color(0.22f, 0.14f, 0.08f, 0.96f), 0, playUnlockPop);
        }

        public void SetModifierVisual(bool isLocked, bool isKey, Color badgeColor, int remainingIceCount, bool playTransitionPop = false)
        {
            bool wasLocked = _isLocked;
            int prevIce = _iceRemaining;
            _isLocked = isLocked;
            _isKey = isKey;
            _iceRemaining = Mathf.Max(0, remainingIceCount);

            bool showLockOrKey = isLocked || isKey;
            if (_badgeBgRenderer != null) _badgeBgRenderer.enabled = showLockOrKey;
            if (_lockRenderer != null)
            {
                _lockRenderer.enabled = showLockOrKey;
                if (showLockOrKey)
                {
                    _lockRenderer.sprite = isKey ? SpriteLibrary.KeyIcon : SpriteLibrary.LockIcon;
                    _lockRenderer.color = badgeColor;
                    float iconScale = isKey ? 0.28f : 0.26f;
                    _lockRenderer.transform.localScale = new Vector3(iconScale, iconScale, iconScale);
                }
            }

            bool frozen = _iceRemaining > 0;
            if (_iceOverlayRenderer != null) _iceOverlayRenderer.enabled = frozen;
            if (_iceBadgeRenderer != null) _iceBadgeRenderer.enabled = frozen;
            if (_iceDigitRendererA != null && _iceDigitRendererB != null)
            {
                if (!frozen)
                {
                    _iceDigitRendererA.enabled = false;
                    _iceDigitRendererB.enabled = false;
                }
                else if (_iceRemaining < 10)
                {
                    _iceDigitRendererA.enabled = true;
                    _iceDigitRendererA.sprite = SpriteLibrary.GetDigitSprite(_iceRemaining);
                    _iceDigitRendererA.transform.localPosition = new Vector3(0f, -0.04f, 0f);
                    _iceDigitRendererA.transform.localScale = new Vector3(0.26f, 0.26f, 0.26f);
                    _iceDigitRendererB.enabled = false;
                }
                else
                {
                    int clamped = Mathf.Min(_iceRemaining, 99);
                    _iceDigitRendererA.enabled = true;
                    _iceDigitRendererA.sprite = SpriteLibrary.GetDigitSprite(clamped / 10);
                    _iceDigitRendererA.transform.localPosition = new Vector3(-0.072f, -0.04f, 0f);
                    _iceDigitRendererA.transform.localScale = new Vector3(0.20f, 0.20f, 0.20f);

                    _iceDigitRendererB.enabled = true;
                    _iceDigitRendererB.sprite = SpriteLibrary.GetDigitSprite(clamped % 10);
                    _iceDigitRendererB.transform.localPosition = new Vector3(0.072f, -0.04f, 0f);
                    _iceDigitRendererB.transform.localScale = new Vector3(0.20f, 0.20f, 0.20f);
                }
            }

            if (_baseRenderer != null)
            {
                if (isLocked)
                {
                    _baseRenderer.color = Color.Lerp(CatHeadBaseColor, new Color(0.75f, 0.72f, 0.70f, 1f), 0.35f);
                }
                else if (frozen)
                {
                    _baseRenderer.color = Color.Lerp(CatHeadBaseColor, new Color(0.84f, 0.95f, 1.0f, 1f), 0.48f);
                }
                else
                {
                    _baseRenderer.color = CatHeadBaseColor;
                }
            }

            if (playTransitionPop && ((wasLocked && !isLocked) || (prevIce > 0 && _iceRemaining != prevIce)))
            {
                PlayTapPop();
            }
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
                _haloRenderer.color = HintHaloColor;
            }
            else if (_haloVisible)
            {
                _haloRenderer.color = _palette.YarnMain;
            }
            else // hovered
            {
                _haloRenderer.color = HoverHaloColor;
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
            _haloRenderer.color = BlockerPulseColor;
        }

        public void PlayBlockedFeedback()
        {
            _shakeTimer = 0.42f;
            _dizzyTimer = 0.55f;
            SetExpression(Expression.Dizzy);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            float now = Time.time;

            // Idle breathing
            float breath = 1f + Mathf.Sin(now * 2.6f + _breathPhase) * 0.025f;

            // Tap pop squash-stretch
            float popScale = 1f;
            if (_popTimer > 0f)
            {
                _popTimer -= dt;
                float t = 1f - Mathf.Clamp01(_popTimer / 0.22f);
                popScale = 1f + Mathf.Sin(t * Mathf.PI) * 0.20f;
            }

            // Undo appear spring
            float appearScale = 1f;
            if (_appearTimer > 0f)
            {
                _appearTimer -= dt;
                float t = 1f - Mathf.Clamp01(_appearTimer / 0.24f);
                appearScale = Mathf.LerpUnclamped(0.25f, 1f, Mathf.Sin(t * Mathf.PI * 0.65f) / Mathf.Sin(Mathf.PI * 0.65f));
            }

            // Blocker highlight hop
            float blockerScale = 1f;
            if (_blockerPulseTimer > 0f)
            {
                _blockerPulseTimer -= dt;
                float t = 1f - Mathf.Clamp01(_blockerPulseTimer / 0.48f);
                float absHop = Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2f));
                blockerScale = 1f + absHop * 0.16f;
                _cachedTransform.localPosition = new Vector3(_anchorPosition.x, _anchorPosition.y + absHop * 0.09f, _anchorPosition.z);
                float hs = 1.26f + absHop * 0.16f;
                _haloTransform.localScale = new Vector3(hs, hs, hs);
                if (_blockerPulseTimer <= 0f)
                {
                    _cachedTransform.localPosition = _anchorPosition;
                    RefreshHaloVisual(null);
                }
            }

            // Hint / Hover / Selection halo
            float hintScale = 1f;
            if (_hintActive)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(now * 6.5f);
                hintScale = 1f + pulse * 0.10f;
                float hs = 1.22f + pulse * 0.18f;
                _haloTransform.localScale = new Vector3(hs, hs, hs);
                Color hc = _haloRenderer.color;
                hc.a = Mathf.Lerp(0.55f, 1f, pulse);
                _haloRenderer.color = hc;
            }
            else if (_haloVisible && _blockerPulseTimer <= 0f)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(now * 10f);
                float hs = 1.22f + pulse * 0.08f;
                _haloTransform.localScale = new Vector3(hs, hs, hs);
            }
            else if (_hovered && _blockerPulseTimer <= 0f)
            {
                hintScale = 1.09f;
                float pulse = 0.5f + 0.5f * Mathf.Sin(now * 5f);
                float hs = 1.26f + pulse * 0.06f;
                _haloTransform.localScale = new Vector3(hs, hs, hs);
            }

            float finalScale = BaseScale * breath * popScale * appearScale * blockerScale * hintScale * _mergeScale;
            _visualRoot.localScale = new Vector3(finalScale, finalScale, finalScale);

            // Blocked shake
            if (_shakeTimer > 0f)
            {
                _shakeTimer -= dt;
                float p = Mathf.Clamp01(_shakeTimer / 0.42f);
                float dx = Mathf.Sin(now * 74f) * 0.14f * p;
                float rot = Mathf.Sin(now * 62f) * 14f * p;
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
                _dizzyTimer -= dt;
                if (_dizzyTimer <= 0f && _expression == Expression.Dizzy)
                {
                    SetExpression(Expression.Normal);
                }
            }

            // Idle blinking
            if (_expression == Expression.Normal)
            {
                _blinkTimer -= dt;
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
