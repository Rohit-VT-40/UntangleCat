using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UntangleCat.Audio;
using UntangleCat.Data;
using UntangleCat.Visuals;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace UntangleCat.Core
{
    /// <summary>
    /// Manages the puzzle board: spawns yarns and cat nodes, frames the camera,
    /// handles Input System taps, runs slide-along-curve clear animations, and supports Undo/Hint.
    /// </summary>
    public class BoardController : MonoBehaviour
    {
        public const float GridStep = 0.80f;
        private const float ReferenceHalfWidth = 3.55f;
        private const float ReferenceHalfHeight = 4.60f;
        private const float DoubleTapMaxDelay = 0.32f;
        private const float DoubleTapMaxDistPx = 56f;
        private const float DoubleTapMaxDistSq = DoubleTapMaxDistPx * DoubleTapMaxDistPx;
        private const float DragThresholdPx = 14f;
        private const float DragThresholdSq = DragThresholdPx * DragThresholdPx;

        private float TapHitRadius => _settings != null ? _settings.tapHitRadius : 0.48f;
        private float SlideDuration => _settings != null ? _settings.slideDuration : 0.46f;
        private float DefaultZoom => _settings != null ? _settings.defaultZoom : 1.0f;
        private float MaxZoom => _settings != null ? _settings.maxZoom : 2.4f;
        private float DefaultCatScale => _settings != null ? _settings.catBaseScale : 0.78f;
        private float RelativeCatScale => (_currentNodeScale > 0f && DefaultCatScale > 0.01f) ? (_currentNodeScale / DefaultCatScale) : 1f;
        private float EffectiveMaxZoom => RelativeCatScale < 0.65f ? Mathf.Max(MaxZoom, 4.0f) : MaxZoom;
        private float DoubleTapZoom => _settings != null ? _settings.doubleTapZoom : 1.85f;

        private static readonly WaitForSeconds BonkImpactWait = new WaitForSeconds(0.05f);
        private static readonly WaitForSeconds ClearStartWait = new WaitForSeconds(0.06f);

        private class StrandInstance
        {
            public GameObject Holder;
            public YarnStrandData Data;
            public YarnView Yarn;
            public CatNodeView CatStart;
            public CatNodeView CatEnd;
            public bool IsCleared;
            public bool IsAnimating;
        }

        private readonly Dictionary<int, StrandInstance> _strands = new Dictionary<int, StrandInstance>(16);
        private readonly Stack<StrandInstance> _strandPool = new Stack<StrandInstance>(16);
        private readonly HashSet<int> _clearedIds = new HashSet<int>();
        private readonly HashSet<int> _mergedIds = new HashSet<int>();
        private readonly List<CatNodeView> _allCats = new List<CatNodeView>(32);
        private readonly List<RaycastResult> _uiHits = new List<RaycastResult>(16);
        private PointerEventData _cachedPointerEventData;
        private EventSystem _cachedEventSystem;

        [Header("Scene References")]
        [SerializeField] private Camera _mainCam;
        [SerializeField] private TabletopBackground _tabletop;
        [SerializeField] private Transform _boardRoot;

        private LevelData _currentLevel;
        private float _currentNodeScale = 1f;
        private float _currentBlockRadius;
        private bool _currentLayerBlocking;
        private GameSettings _settings;
        private float _lastCamAspect = -1f;
        private bool _lastFitBoardToScreen;
        private int _hoveredStrandId = -1;
        private bool _inputLocked;
        private int _activeAnimations;
        private Coroutine _boardShakeCoroutine;

        private float _baseOrthoSize = 4.6f;
        private Vector2 _baseCamCenter;
        private Bounds _boardBounds;
        private float _minZoom = 0.65f;
        private float _zoomMultiplier = 1f;
        private float _zoomTarget = 1f;
        private Vector2 _panOffset;
        private Vector2 _panTarget;
        private Vector2 _shakeOffset;
        private bool _pointerDownValid;
        private bool _isPanDragging;
        private Vector2 _pointerDownScreenPos;
        private Vector2 _lastDragScreenPos;
        private bool _wasPinching;
        private float _lastPinchDist;
        private Vector2 _lastPinchMidScreenPos;
        private float _lastEmptyTapTime = -10f;
        private Vector2 _lastEmptyTapScreenPos;

        public event Action<int> OnStrandCleared;
        public event Action<int> OnStrandBlocked;

        public bool IsBusy => _activeAnimations > 0;
        public bool LastBlockWasLock { get; private set; }
        public bool LastBlockWasIce { get; private set; }
        public bool LastBlockWasLayer { get; private set; }
        public int LastBlockRemainingIce { get; private set; }
        public int RemainingCount => _currentLevel == null ? 0 : _currentLevel.strands.Count - _clearedIds.Count;
        public IReadOnlyCollection<int> ClearedIds => _clearedIds;

        private void OnEnable()
        {
            if (!EnhancedTouchSupport.enabled)
            {
                EnhancedTouchSupport.Enable();
            }
        }

        public void ResetZoom()
        {
            _zoomTarget = DefaultZoom;
            _panTarget = ClampPan(Vector2.zero, DefaultZoom);
        }

        public void Initialize(Camera mainCam, GameSettings settings = null)
        {
            _settings = settings;
            if (_mainCam == null) _mainCam = mainCam != null ? mainCam : Camera.main;

            if (_tabletop == null) _tabletop = GetComponentInChildren<TabletopBackground>(true);
            if (_tabletop == null)
            {
                var bgGo = new GameObject("TabletopBackground");
                bgGo.transform.SetParent(transform, false);
                _tabletop = bgGo.AddComponent<TabletopBackground>();
            }
            _tabletop.Initialize(_mainCam, _settings);

            if (_boardRoot == null) _boardRoot = transform.Find("BoardRoot");
            if (_boardRoot == null)
            {
                var rootGo = new GameObject("BoardRoot");
                rootGo.transform.SetParent(transform, false);
                _boardRoot = rootGo.transform;
            }
        }

        public void SetInputLocked(bool locked)
        {
            _inputLocked = locked;
        }

        public void LoadLevel(LevelData level)
        {
            StopAllCoroutines();
            _boardShakeCoroutine = null;
            if (_boardRoot != null)
            {
                _boardRoot.localPosition = Vector3.zero;
                _boardRoot.localScale = Vector3.one;
            }
            _activeAnimations = 0;
            _inputLocked = false;
            _zoomMultiplier = DefaultZoom;
            _zoomTarget = DefaultZoom;
            _panOffset = Vector2.zero;
            _panTarget = Vector2.zero;
            _shakeOffset = Vector2.zero;
            _pointerDownValid = false;
            _isPanDragging = false;
            _wasPinching = false;
            _lastEmptyTapTime = -10f;

            ClearBoardObjects();
            _currentLevel = level;
            _currentNodeScale = level != null && level.nodeScale > 0f ? level.nodeScale : 0f;
            _currentBlockRadius = level != null ? level.blockRadius : 0f;
            _currentLayerBlocking = level != null && level.layerBlocking;
            LastBlockWasLock = false;
            LastBlockWasIce = false;
            LastBlockWasLayer = false;
            LastBlockRemainingIce = 0;
            _clearedIds.Clear();
            _mergedIds.Clear();

            if (level == null) return;

            foreach (YarnStrandData data in level.strands)
            {
                SpawnStrand(data);
            }

            RefreshModifierVisuals(playUnlockPop: false);
            RefreshDepthVisuals();
            FrameCameraToBoard();
        }

        public void RestoreStrand(int strandId)
        {
            if (!_strands.TryGetValue(strandId, out StrandInstance inst) || !inst.IsCleared)
            {
                return;
            }

            ClearAllHints();
            _clearedIds.Remove(strandId);
            _mergedIds.Remove(strandId);
            inst.IsCleared = false;
            inst.IsAnimating = false;

            inst.Yarn.gameObject.SetActive(true);
            inst.Yarn.SetTrim(0f, 1f);

            inst.CatStart.gameObject.SetActive(true);
            inst.CatStart.SetPosition(inst.Data.startPos);
            inst.CatStart.SetExpression(CatNodeView.Expression.Normal);
            inst.CatStart.SetHalo(false);
            inst.CatStart.SetHovered(false);
            inst.CatStart.SetMergeScale(1f);
            inst.CatStart.SetSlideTilt(0f);
            inst.CatStart.SetSortingBoost(0);
            inst.CatStart.PlayAppearPop();

            inst.CatEnd.gameObject.SetActive(true);
            inst.CatEnd.SetPosition(inst.Data.endPos);
            inst.CatEnd.SetExpression(CatNodeView.Expression.Normal);
            inst.CatEnd.SetHalo(false);
            inst.CatEnd.SetHovered(false);
            inst.CatEnd.SetMergeScale(1f);
            inst.CatEnd.SetSlideTilt(0f);
            inst.CatEnd.SetSortingBoost(0);
            inst.CatEnd.PlayAppearPop();

            RefreshModifierVisuals(playUnlockPop: false);
            RefreshDepthVisuals();
        }

        public int GetHintStrandId()
        {
            if (_currentLevel == null) return -1;
            return BlockingSolver.FindHintStrandId(_currentLevel.strands, _clearedIds, _currentBlockRadius, _currentLayerBlocking);
        }

        public void ShowHint(int strandId)
        {
            ClearAllHints();
            if (_strands.TryGetValue(strandId, out StrandInstance inst) && !inst.IsCleared)
            {
                inst.CatStart.SetHint(true);
                inst.CatEnd.SetHint(true);
            }
        }

        public void ClearAllHints()
        {
            foreach (var kv in _strands)
            {
                if (kv.Value.CatStart != null) kv.Value.CatStart.SetHint(false);
                if (kv.Value.CatEnd != null) kv.Value.CatEnd.SetHint(false);
            }
        }

        private void SpawnStrand(YarnStrandData data)
        {
            StrandInstance inst = null;
            while (_strandPool.Count > 0)
            {
                inst = _strandPool.Pop();
                if (inst != null && inst.Holder != null) break;
                inst = null;
            }

            if (inst == null)
            {
                var holder = new GameObject($"Strand_{data.id}");
                holder.transform.SetParent(_boardRoot, false);

                var yarnGo = new GameObject("Yarn");
                yarnGo.transform.SetParent(holder.transform, false);
                var yarnView = yarnGo.AddComponent<YarnView>();

                var catAGo = new GameObject($"Cat_{data.id}_A");
                catAGo.transform.SetParent(holder.transform, false);
                var catA = catAGo.AddComponent<CatNodeView>();

                var catBGo = new GameObject($"Cat_{data.id}_B");
                catBGo.transform.SetParent(holder.transform, false);
                var catB = catBGo.AddComponent<CatNodeView>();

                inst = new StrandInstance
                {
                    Holder = holder,
                    Yarn = yarnView,
                    CatStart = catA,
                    CatEnd = catB
                };
            }
            else
            {
                inst.Holder.name = $"Strand_{data.id}";
                inst.Holder.SetActive(true);
                inst.Yarn.gameObject.SetActive(true);
                inst.CatStart.gameObject.SetActive(true);
                inst.CatEnd.gameObject.SetActive(true);
            }

            inst.Data = data;
            inst.IsCleared = false;
            inst.IsAnimating = false;
            inst.Yarn.Initialize(data, _currentNodeScale);
            inst.CatStart.Initialize(data.id, true, data.colorIndex, data.layerOrder, data.startPos, _currentNodeScale);
            inst.CatEnd.Initialize(data.id, false, data.colorIndex, data.layerOrder, data.endPos, _currentNodeScale);

            _strands[data.id] = inst;
            _allCats.Add(inst.CatStart);
            _allCats.Add(inst.CatEnd);
        }

        private void Update()
        {
            bool fitBoard = _settings != null && _settings.fitBoardToScreen;
            if (_mainCam != null && _currentLevel != null &&
                (!Mathf.Approximately(_mainCam.aspect, _lastCamAspect) || fitBoard != _lastFitBoardToScreen))
            {
                FrameCameraToBoard();
            }

            UpdateBoardZoomPan();

            if (_inputLocked || _currentLevel == null)
            {
                _pointerDownValid = false;
                _isPanDragging = false;
                _wasPinching = false;
                SetHoveredStrand(-1);
                return;
            }

            HandleZoomAndPanInputs();

            var pointer = Pointer.current;
            if (pointer == null || _wasPinching)
            {
                if (_wasPinching) SetHoveredStrand(-1);
                return;
            }

            bool isTouch = pointer is Touchscreen;
            var press = pointer.press;
            if (isTouch && !press.isPressed && !press.wasPressedThisFrame && !press.wasReleasedThisFrame)
            {
                _pointerDownValid = false;
                _isPanDragging = false;
                SetHoveredStrand(-1);
                return;
            }

            Vector2 screenPos = pointer.position.ReadValue();
            bool pointerOverUi = IsPointerOverUI(screenPos);
            if (!_pointerDownValid && pointerOverUi)
            {
                SetHoveredStrand(-1);
                return;
            }

            if (Pointer.current.press.wasPressedThisFrame)
            {
                if (!pointerOverUi)
                {
                    _pointerDownValid = true;
                    _isPanDragging = false;
                    _pointerDownScreenPos = screenPos;
                    _lastDragScreenPos = screenPos;
                }
            }
            else if (Pointer.current.press.isPressed && _pointerDownValid)
            {
                if (CanPanAtZoom(_zoomMultiplier) || CanPanAtZoom(_zoomTarget))
                {
                    if (!_isPanDragging && (screenPos - _pointerDownScreenPos).sqrMagnitude > DragThresholdSq)
                    {
                        _isPanDragging = true;
                        _lastEmptyTapTime = -10f;
                        SetHoveredStrand(-1);
                    }

                    if (_isPanDragging && _mainCam != null)
                    {
                        Vector2 prevW = ScreenToWorld2D(_lastDragScreenPos);
                        Vector2 currW = ScreenToWorld2D(screenPos);
                        Vector2 delta = currW - prevW;
                        _panTarget = ClampPan(_panTarget + delta, _zoomTarget);
                        _panOffset = ClampPan(_panOffset + delta, _zoomMultiplier);
                        ApplyBoardZoomTransform();
                    }
                }
                _lastDragScreenPos = screenPos;
            }
            else if (Pointer.current.press.wasReleasedThisFrame)
            {
                if (_pointerDownValid && !_isPanDragging && !pointerOverUi)
                {
                    HandleBoardTap(screenPos);
                }
                _pointerDownValid = false;
                _isPanDragging = false;
            }

            if (!_isPanDragging && !pointerOverUi && (!isTouch || press.isPressed))
            {
                UpdateHover(screenPos);
            }
            else if (isTouch && !press.isPressed)
            {
                SetHoveredStrand(-1);
            }
        }

        private void HandleZoomAndPanInputs()
        {
            if (Touch.activeTouches.Count >= 2)
            {
                var t0 = Touch.activeTouches[0];
                var t1 = Touch.activeTouches[1];
                if (!IsPointerOverUI(t0.screenPosition) && !IsPointerOverUI(t1.screenPosition))
                {
                    float dist = Vector2.Distance(t0.screenPosition, t1.screenPosition);
                    Vector2 midScreen = (t0.screenPosition + t1.screenPosition) * 0.5f;
                    if (_wasPinching && _lastPinchDist > 4f && dist > 4f)
                    {
                        float ratio = dist / _lastPinchDist;
                        float nextZoom = Mathf.Clamp(_zoomTarget * ratio, _minZoom, EffectiveMaxZoom);
                        SetZoomAnchoredAtScreenPoint(nextZoom, _lastPinchMidScreenPos, midScreen);
                    }
                    _lastPinchDist = dist;
                    _lastPinchMidScreenPos = midScreen;
                    _wasPinching = true;
                    _pointerDownValid = false;
                    _isPanDragging = false;
                    _lastEmptyTapTime = -10f;
                    return;
                }
            }
            _wasPinching = false;

            if (Mouse.current != null)
            {
                float scrollY = Mouse.current.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    Vector2 mousePos = Mouse.current.position.ReadValue();
                    if (!IsPointerOverUI(mousePos))
                    {
                        float nextZoom = Mathf.Clamp(_zoomTarget + Mathf.Sign(scrollY) * 0.22f, _minZoom, EffectiveMaxZoom);
                        SetZoomAnchoredAtScreenPoint(nextZoom, mousePos, mousePos);
                    }
                }
            }
        }

        private void SetZoomAnchoredAtScreenPoint(float nextZoom, Vector2 prevScreenAnchor, Vector2 currScreenAnchor)
        {
            nextZoom = Mathf.Clamp(nextZoom, _minZoom, EffectiveMaxZoom);

            Vector2 pivot = _boardBounds.center;
            Vector2 prevW = ScreenToWorld2D(prevScreenAnchor);
            Vector2 currW = ScreenToWorld2D(currScreenAnchor);
            float z0 = Mathf.Max(0.35f, _zoomTarget);
            Vector2 rel = (prevW - pivot - _panTarget) / z0;
            Vector2 nextPan = currW - pivot - nextZoom * rel;

            _zoomTarget = nextZoom;
            _panTarget = ClampPan(nextPan, nextZoom);
        }

        private void UpdateBoardZoomPan()
        {
            if (_mainCam == null || _currentLevel == null) return;

            float dt = Time.unscaledDeltaTime;
            float t = 1f - Mathf.Exp(-14f * dt);

            float prevZoom = _zoomMultiplier;
            Vector2 prevPan = _panOffset;

            _zoomMultiplier = Mathf.Lerp(_zoomMultiplier, _zoomTarget, t);
            if (Mathf.Abs(_zoomMultiplier - _zoomTarget) < 0.001f)
            {
                _zoomMultiplier = _zoomTarget;
            }

            _panTarget = ClampPan(_panTarget, _zoomTarget);
            _panOffset = Vector2.Lerp(_panOffset, _panTarget, t);
            if ((_panOffset - _panTarget).sqrMagnitude < 0.000004f) _panOffset = _panTarget;
            _panOffset = ClampPan(_panOffset, _zoomMultiplier);

            if (!Mathf.Approximately(prevZoom, _zoomMultiplier) || (_panOffset - prevPan).sqrMagnitude > 0.000001f)
            {
                ApplyBoardZoomTransform();
            }
        }

        private void ComputeMaxPan(float zoom, out float maxPanX, out float maxPanY)
        {
            float aspect = _mainCam != null ? Mathf.Max(0.45f, _mainCam.aspect) : 0.5625f;
            float camHalfH = _baseOrthoSize;
            float camHalfW = camHalfH * aspect;

            float z = Mathf.Max(0.35f, zoom);
            float carpetHalfW = Mathf.Max(2.40f, _boardBounds.extents.x + 0.85f) * z;
            float carpetHalfH = Mathf.Max(1.78f, _boardBounds.extents.y + 0.85f) * z;

            float overflowX = Mathf.Max(0f, carpetHalfW - camHalfW + 0.40f);
            float overflowY = Mathf.Max(0f, carpetHalfH - camHalfH + 0.65f);

            maxPanX = overflowX > 0.02f ? overflowX : (z > 1.02f ? _boardBounds.extents.x * (z - 1f) + 0.45f : 0f);
            maxPanY = overflowY > 0.02f ? overflowY : (z > 1.02f ? _boardBounds.extents.y * (z - 1f) + 0.65f : 0f);
        }

        private bool CanPanAtZoom(float zoom)
        {
            ComputeMaxPan(zoom, out float maxPanX, out float maxPanY);
            return maxPanX > 0.02f || maxPanY > 0.02f;
        }

        private Vector2 ClampPan(Vector2 pan, float zoom)
        {
            ComputeMaxPan(zoom, out float maxPanX, out float maxPanY);
            pan.x = Mathf.Clamp(pan.x, -maxPanX, maxPanX);
            pan.y = Mathf.Clamp(pan.y, -maxPanY, maxPanY);
            return pan;
        }

        private void ApplyBoardZoomTransform()
        {
            float z = Mathf.Max(_minZoom, _zoomMultiplier);
            Vector2 pivot = _boardBounds.center;

            if (_boardRoot != null)
            {
                Vector2 rootPos = pivot * (1f - z) + _panOffset + _shakeOffset;
                _boardRoot.localScale = new Vector3(z, z, 1f);
                _boardRoot.localPosition = new Vector3(rootPos.x, rootPos.y, 0f);
            }

            _tabletop?.SetBoardZoomAndPan(pivot, z, _panOffset);
        }

        private Vector2 ScreenToWorld2D(Vector2 screenPos)
        {
            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null) return Vector2.zero;
            Vector3 w = _mainCam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -_mainCam.transform.position.z));
            return new Vector2(w.x, w.y);
        }

        private Vector2 ScreenToBoardLocal(Vector2 screenPos)
        {
            Vector2 world2 = ScreenToWorld2D(screenPos);
            if (_boardRoot == null) return world2;
            Vector3 local3 = _boardRoot.InverseTransformPoint(new Vector3(world2.x, world2.y, 0f));
            return new Vector2(local3.x, local3.y);
        }

        private void UpdateHover(Vector2 screenPos)
        {
            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null) return;

            CatNodeView hoverCat = FindTopmostCatAt(ScreenToBoardLocal(screenPos));
            SetHoveredStrand(hoverCat != null ? hoverCat.StrandId : -1);
        }

        private void SetHoveredStrand(int strandId)
        {
            if (_hoveredStrandId == strandId) return;

            if (_hoveredStrandId >= 0 && _strands.TryGetValue(_hoveredStrandId, out StrandInstance prev))
            {
                prev.Yarn.SetHovered(false);
                prev.CatStart.SetHovered(false);
                prev.CatEnd.SetHovered(false);
            }

            _hoveredStrandId = strandId;

            if (_hoveredStrandId >= 0 && _strands.TryGetValue(_hoveredStrandId, out StrandInstance next) &&
                !next.IsCleared && !next.IsAnimating)
            {
                next.Yarn.SetHovered(true);
                next.CatStart.SetHovered(true);
                next.CatEnd.SetHovered(true);
            }
        }

        private void HandleBoardTap(Vector2 screenPos)
        {
            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null) return;

            Vector2 boardLocal = ScreenToBoardLocal(screenPos);
            CatNodeView hitCat = FindTopmostCatAt(boardLocal);
            if (hitCat == null)
            {
                float now = Time.unscaledTime;
                if (now - _lastEmptyTapTime <= DoubleTapMaxDelay &&
                    (screenPos - _lastEmptyTapScreenPos).sqrMagnitude <= DoubleTapMaxDistSq)
                {
                    _lastEmptyTapTime = -10f;
                    float targetZoom = (_zoomTarget > 1.06f || _zoomTarget < 0.94f) ? DefaultZoom : DoubleTapZoom;
                    SetZoomAnchoredAtScreenPoint(targetZoom, screenPos, screenPos);
                }
                else
                {
                    _lastEmptyTapTime = now;
                    _lastEmptyTapScreenPos = screenPos;
                }
                return;
            }

            _lastEmptyTapTime = -10f;

            if (!_strands.TryGetValue(hitCat.StrandId, out StrandInstance inst)) return;
            if (inst.IsCleared || inst.IsAnimating) return;

            SetHoveredStrand(-1);
            ClearAllHints();
            HapticsManager.Instance?.PlayTap();

            BlockingSolver.BlockingHitInfo hit = BlockingSolver.FindFirstBlockingHit(
                inst.Data.id,
                _currentLevel.strands,
                _clearedIds,
                _currentBlockRadius,
                _mergedIds,
                _currentLayerBlocking);

            if (hit.IsBlocked)
            {
                LastBlockWasLock = hit.IsLockedByDependency;
                LastBlockWasIce = hit.IsFrozenByIce;
                LastBlockWasLayer = hit.IsBlockedByLayer;
                LastBlockRemainingIce = hit.RemainingIceCount;
                StartCoroutine(AnimateBlockedBonkRoutine(inst, hit));
            }
            else
            {
                LastBlockWasLock = false;
                LastBlockWasIce = false;
                LastBlockWasLayer = false;
                LastBlockRemainingIce = 0;
                StartCoroutine(AnimateClearRoutine(inst));
            }
        }

        private CatNodeView FindTopmostCatAt(Vector2 boardLocalPos)
        {
            CatNodeView best = null;
            int bestLayer = int.MinValue;
            float bestDistSq = float.MaxValue;
            float relScale = RelativeCatScale;
            float hitRadius = relScale < 0.99f ? Mathf.Max(0.14f, TapHitRadius * relScale) : TapHitRadius;
            float hitRadiusSq = hitRadius * hitRadius;

            for (int i = 0; i < _allCats.Count; i++)
            {
                CatNodeView cat = _allCats[i];
                if (cat == null || !cat.gameObject.activeInHierarchy) continue;

                if (_strands.TryGetValue(cat.StrandId, out StrandInstance inst))
                {
                    if (inst.IsCleared || inst.IsAnimating) continue;
                }

                float dSq = (boardLocalPos - cat.Position2D).sqrMagnitude;
                if (dSq <= hitRadiusSq)
                {
                    if (cat.LayerOrder > bestLayer || (cat.LayerOrder == bestLayer && dSq < bestDistSq))
                    {
                        bestLayer = cat.LayerOrder;
                        bestDistSq = dSq;
                        best = cat;
                    }
                }
            }

            return best;
        }

        private IEnumerator AnimateBlockedBonkRoutine(
            StrandInstance inst,
            BlockingSolver.BlockingHitInfo hit)
        {
            _activeAnimations++;
            inst.IsAnimating = true;

            CatNodeView catA = inst.CatStart;
            CatNodeView catB = inst.CatEnd;

            catA.SetHalo(true);
            catB.SetHalo(true);
            catA.PlayTapPop();
            catB.PlayTapPop();
            catA.SetSortingBoost(150);
            catB.SetSortingBoost(150);

            float hitInward = hit.InwardT;

            // 1. Both cats slide inward together along the yarn until colliding with the blocker
            const float forwardDur = 0.13f;
            float elapsed = 0f;
            while (elapsed < forwardDur)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / forwardDur);
                float eased = u * u;
                float tA = Mathf.Lerp(0f, hitInward, eased);
                float tB = Mathf.Lerp(1f, 1f - hitInward, eased);

                catA.SetPosition(BezierUtility.Evaluate(inst.Data, tA));
                catB.SetPosition(BezierUtility.Evaluate(inst.Data, tB));

                Vector2 tanA = BezierUtility.EvaluateTangent(inst.Data, tA);
                Vector2 tanB = -BezierUtility.EvaluateTangent(inst.Data, tB);
                catA.SetSlideTilt(Mathf.Clamp(-tanA.x * 14f, -14f, 14f));
                catB.SetSlideTilt(Mathf.Clamp(-tanB.x * 14f, -14f, 14f));

                inst.Yarn.SetTrim(tA, tB);
                yield return null;
            }

            // 2. BONK! Impact feedback + red ring on blocker + board shake + toast/buzz/life loss
            TriggerBoardShake();
            ConfettiBurst.SpawnBonkRing(hit.ImpactPosition, _boardRoot);
            inst.Yarn.PlayBlockedShake();
            catA.PlayBlockedFeedback();
            catB.PlayBlockedFeedback();

            if (_strands.TryGetValue(hit.BlockerStrandId, out StrandInstance blocker) && !blocker.IsCleared)
            {
                if (hit.HitBlockerStartCat) blocker.CatStart.PlayBlockerPulse();
                if (hit.HitBlockerEndCat) blocker.CatEnd.PlayBlockerPulse();
                if (!hit.HitBlockerStartCat && !hit.HitBlockerEndCat)
                {
                    blocker.Yarn.PlayBlockedShake();
                    blocker.CatStart.PlayBlockerPulse();
                    blocker.CatEnd.PlayBlockerPulse();
                }
            }

            OnStrandBlocked?.Invoke(inst.Data.id);

            yield return BonkImpactWait;

            // 3. Both cats spring-bounce back together to their grid dots
            const float returnDur = 0.22f;
            elapsed = 0f;
            while (elapsed < returnDur)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / returnDur);
                float back = 1f - Mathf.Pow(1f - u, 3f);
                float tA = Mathf.Lerp(hitInward, 0f, back);
                float tB = Mathf.Lerp(1f - hitInward, 1f, back);

                catA.SetPosition(BezierUtility.Evaluate(inst.Data, tA));
                catB.SetPosition(BezierUtility.Evaluate(inst.Data, tB));
                catA.SetSlideTilt(Mathf.Sin(u * Mathf.PI) * 8f);
                catB.SetSlideTilt(-Mathf.Sin(u * Mathf.PI) * 8f);

                inst.Yarn.SetTrim(tA, tB);
                yield return null;
            }

            catA.SetPosition(inst.Data.startPos);
            catB.SetPosition(inst.Data.endPos);
            catA.SetSlideTilt(0f);
            catB.SetSlideTilt(0f);
            catA.SetSortingBoost(0);
            catB.SetSortingBoost(0);
            catA.SetHalo(false);
            catB.SetHalo(false);
            inst.Yarn.SetTrim(0f, 1f);

            inst.IsAnimating = false;
            _activeAnimations--;
        }

        private void TriggerBoardShake()
        {
            if (_boardRoot == null) return;
            if (_boardShakeCoroutine != null)
            {
                StopCoroutine(_boardShakeCoroutine);
            }
            _boardShakeCoroutine = StartCoroutine(ShakeBoardRoutine());
        }

        private IEnumerator ShakeBoardRoutine()
        {
            const float dur = 0.32f;
            float elapsed = 0f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / dur);
                float damp = 1f - u;
                float x = Mathf.Sin(elapsed * 70f) * 0.13f * damp;
                float y = Mathf.Cos(elapsed * 92f) * 0.03f * damp;
                _shakeOffset = new Vector2(x, y);
                ApplyBoardZoomTransform();
                yield return null;
            }

            _shakeOffset = Vector2.zero;
            ApplyBoardZoomTransform();
            _boardShakeCoroutine = null;
        }

        private IEnumerator AnimateClearRoutine(StrandInstance inst)
        {
            _activeAnimations++;
            inst.IsAnimating = true;
            _clearedIds.Add(inst.Data.id);

            CatNodeView catA = inst.CatStart;
            CatNodeView catB = inst.CatEnd;

            catA.SetHalo(true);
            catB.SetHalo(true);
            catA.SetExpression(CatNodeView.Expression.Happy);
            catB.SetExpression(CatNodeView.Expression.Happy);
            catA.PlayTapPop();
            catB.PlayTapPop();
            catA.SetSortingBoost(200);
            catB.SetSortingBoost(200);

            yield return ClearStartWait;

            Color yarnCol = YarnColorPalette.Get(inst.Data.colorIndex).YarnMain;
            float elapsed = 0f;
            float trailTimer = 0f;
            while (elapsed < SlideDuration)
            {
                elapsed += Time.deltaTime;
                trailTimer += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / SlideDuration);
                // Quintic smootherstep for silky-smooth acceleration & deceleration into midpoint
                float eased = u * u * u * (u * (u * 6f - 15f) + 10f);

                float tA = Mathf.Lerp(0f, 0.5f, eased);
                float tB = Mathf.Lerp(1f, 0.5f, eased);

                Vector2 posA = BezierUtility.Evaluate(inst.Data, tA);
                Vector2 posB = BezierUtility.Evaluate(inst.Data, tB);
                catA.SetPosition(posA);
                catB.SetPosition(posB);

                float leanFactor = Mathf.Sin(u * Mathf.PI);
                Vector2 tanA = BezierUtility.EvaluateTangent(inst.Data, tA);
                Vector2 tanB = -BezierUtility.EvaluateTangent(inst.Data, tB);
                catA.SetSlideTilt(Mathf.Clamp(-tanA.x * 16f, -16f, 16f) * leanFactor);
                catB.SetSlideTilt(Mathf.Clamp(-tanB.x * 16f, -16f, 16f) * leanFactor);

                if (trailTimer >= 0.042f)
                {
                    trailTimer = 0f;
                    ConfettiBurst.SpawnTrailSparkle(posA, yarnCol, _boardRoot);
                    ConfettiBurst.SpawnTrailSparkle(posB, yarnCol, _boardRoot);
                }

                inst.Yarn.SetTrim(tA, tB);
                yield return null;
            }

            // Smooth midpoint merge squeeze before bursting
            Vector2 midPoint = BezierUtility.Evaluate(inst.Data, 0.5f);
            catA.SetPosition(midPoint);
            catB.SetPosition(midPoint);
            catA.SetSlideTilt(0f);
            catB.SetSlideTilt(0f);
            inst.Yarn.SetTrim(0.5f, 0.5f);
            HapticsManager.Instance?.PlayMergeKiss();

            const float mergeDur = 0.16f;
            float mergeElapsed = 0f;
            while (mergeElapsed < mergeDur)
            {
                mergeElapsed += Time.deltaTime;
                float m = Mathf.Clamp01(mergeElapsed / mergeDur);
                float scale;
                if (m < 0.45f)
                {
                    float s = m / 0.45f;
                    scale = Mathf.Lerp(1f, 1.24f, 1f - Mathf.Pow(1f - s, 2f));
                }
                else
                {
                    float s = (m - 0.45f) / 0.55f;
                    scale = Mathf.Lerp(1.24f, 0.10f, s * s);
                }
                catA.SetMergeScale(scale);
                catB.SetMergeScale(scale);
                yield return null;
            }

            catA.SetMergeScale(1f);
            catB.SetMergeScale(1f);
            ConfettiBurst.SpawnPairClearBurst(midPoint, yarnCol, _boardRoot);

            inst.IsAnimating = false;
            inst.IsCleared = true;
            _mergedIds.Add(inst.Data.id);
            inst.Yarn.gameObject.SetActive(false);
            inst.CatStart.gameObject.SetActive(false);
            inst.CatEnd.gameObject.SetActive(false);

            RefreshModifierVisuals(playUnlockPop: true);
            RefreshDepthVisuals();
            _activeAnimations--;

            OnStrandCleared?.Invoke(inst.Data.id);
        }

        private void RefreshModifierVisuals(bool playUnlockPop)
        {
            foreach (var kv in _strands)
            {
                StrandInstance inst = kv.Value;
                if (inst == null || inst.IsCleared) continue;
                bool locked = BlockingSolver.IsStrandLocked(inst.Data, _mergedIds);
                bool isKey = inst.Data.IsKeyModifier;
                int remainingIce = BlockingSolver.GetRemainingIceCount(inst.Data, _mergedIds);
                Color badgeCol = YarnColorPalette.ResolveModifierColor(inst.Data.modifierColor);

                inst.Yarn?.SetLocked(locked);
                inst.Yarn?.SetIceFrozen(remainingIce > 0);
                inst.CatStart?.SetModifierVisual(locked, isKey, badgeCol, remainingIce, playUnlockPop);
                inst.CatEnd?.SetModifierVisual(locked, isKey, badgeCol, remainingIce, playUnlockPop);
            }
        }

        private void RefreshDepthVisuals()
        {
            // All strands render solid and vibrant regardless of layer order;
            // skip per-clear O(N^2) blocking checks unless dimming visuals are enabled.
        }

        private void FrameCameraToBoard()
        {
            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null || _currentLevel == null || _currentLevel.strands.Count == 0) return;

            Bounds bounds = new Bounds(_currentLevel.strands[0].startPos, Vector3.zero);
            for (int i = 0; i < _currentLevel.strands.Count; i++)
            {
                YarnStrandData s = _currentLevel.strands[i];
                if (s.HasPath)
                {
                    for (int p = 0; p < s.path.Length; p++)
                    {
                        bounds.Encapsulate(s.path[p]);
                    }
                }
                else
                {
                    bounds.Encapsulate(s.startPos);
                    bounds.Encapsulate(s.endPos);
                    bounds.Encapsulate(BezierUtility.Evaluate(s, 0.25f));
                    bounds.Encapsulate(BezierUtility.Evaluate(s, 0.50f));
                    bounds.Encapsulate(BezierUtility.Evaluate(s, 0.75f));
                }
            }

            _boardBounds = bounds;
            float padX = 1.35f;
            float padY = 2.02f;
            float halfW = bounds.extents.x + padX;
            float halfH = bounds.extents.y + padY;

            float aspect = Mathf.Max(0.45f, _mainCam.aspect);
            _lastCamAspect = _mainCam.aspect;

            bool fitBoard = _settings != null && _settings.fitBoardToScreen;
            _lastFitBoardToScreen = fitBoard;

            // Keep cat/yarn size constant across levels unless Fit Board To Screen is enabled for oversized levels
            float constantOrtho = Mathf.Max(ReferenceHalfHeight, ReferenceHalfWidth / aspect);
            float fullFitOrtho = Mathf.Max(constantOrtho, Mathf.Max(halfH, halfW / aspect));

            _baseOrthoSize = fitBoard ? fullFitOrtho : constantOrtho;
            _minZoom = fitBoard
                ? 0.85f
                : Mathf.Clamp(constantOrtho / fullFitOrtho, 0.45f, 0.85f);
            // Shift camera slightly down in world space so board appears cleanly centered between top HUD and bottom bar
            _baseCamCenter = new Vector2(bounds.center.x, bounds.center.y - 0.12f);

            _mainCam.orthographic = true;
            _mainCam.orthographicSize = _baseOrthoSize;
            _mainCam.transform.position = new Vector3(_baseCamCenter.x, _baseCamCenter.y, -10f);

            if (_tabletop != null)
            {
                _tabletop.UpdateLayout(_mainCam, _boardBounds);
            }

            ApplyBoardZoomTransform();
        }

        private bool IsPointerOverUI(Vector2 screenPos)
        {
            EventSystem es = EventSystem.current;
            if (es == null) return false;
            if (_cachedPointerEventData == null || _cachedEventSystem != es)
            {
                _cachedEventSystem = es;
                _cachedPointerEventData = new PointerEventData(es);
            }
            _cachedPointerEventData.position = screenPos;
            _uiHits.Clear();
            es.RaycastAll(_cachedPointerEventData, _uiHits);
            return _uiHits.Count > 0;
        }

        private void ClearBoardObjects()
        {
            foreach (var kv in _strands)
            {
                StrandInstance inst = kv.Value;
                if (inst != null && inst.Holder != null)
                {
                    inst.Holder.SetActive(false);
                    _strandPool.Push(inst);
                }
            }
            _strands.Clear();
            _allCats.Clear();
        }
    }
}
