using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UntangleCat.Data;
using UntangleCat.Visuals;

namespace UntangleCat.Core
{
    /// <summary>
    /// Manages the puzzle board: spawns yarns and cat nodes, frames the camera,
    /// handles Input System taps, runs slide-along-curve clear animations, and supports Undo/Hint.
    /// </summary>
    public class BoardController : MonoBehaviour
    {
        public const float GridStep = 0.80f;
        private const float TapHitRadius = 0.44f;
        private const float SlideDuration = 0.32f;

        private class StrandInstance
        {
            public YarnStrandData Data;
            public YarnView Yarn;
            public CatNodeView CatStart;
            public CatNodeView CatEnd;
            public bool IsCleared;
            public bool IsAnimating;
        }

        private readonly Dictionary<int, StrandInstance> _strands = new Dictionary<int, StrandInstance>();
        private readonly HashSet<int> _clearedIds = new HashSet<int>();
        private readonly List<CatNodeView> _allCats = new List<CatNodeView>();
        private readonly List<RaycastResult> _uiHits = new List<RaycastResult>();

        private LevelData _currentLevel;
        private Transform _boardRoot;
        private Camera _mainCam;
        private Material _gridMaterial;
        private int _hoveredStrandId = -1;
        private bool _inputLocked;
        private int _activeAnimations;
        private Coroutine _boardShakeCoroutine;

        public event Action<int> OnStrandCleared;
        public event Action<int> OnStrandBlocked;

        public bool IsBusy => _activeAnimations > 0;
        public int RemainingCount => _currentLevel == null ? 0 : _currentLevel.strands.Count - _clearedIds.Count;
        public IReadOnlyCollection<int> ClearedIds => _clearedIds;

        public void Initialize(Camera mainCam)
        {
            _mainCam = mainCam != null ? mainCam : Camera.main;
            BuildWorldDotGrid();

            var rootGo = new GameObject("BoardRoot");
            rootGo.transform.SetParent(transform, false);
            _boardRoot = rootGo.transform;
        }

        private void BuildWorldDotGrid()
        {
            const int tileCount = 41; // odd count guarantees a dot dead-center at world (0,0)
            float halfSize = GridStep * tileCount * 0.5f;

            var gridGo = new GameObject("WorldDotGrid");
            gridGo.transform.SetParent(transform, false);
            gridGo.transform.position = new Vector3(0f, 0f, 5f);

            var mesh = new Mesh { name = "WorldDotGridMesh" };
            mesh.vertices = new[]
            {
                new Vector3(-halfSize, -halfSize, 0f),
                new Vector3( halfSize, -halfSize, 0f),
                new Vector3( halfSize,  halfSize, 0f),
                new Vector3(-halfSize,  halfSize, 0f)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(tileCount, 0f),
                new Vector2(tileCount, tileCount),
                new Vector2(0f, tileCount)
            };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };

            var mf = gridGo.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            _gridMaterial = new Material(shader);
            _gridMaterial.mainTexture = SpriteLibrary.DottedBgTile.texture;

            var mr = gridGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _gridMaterial;
            mr.sortingOrder = -200;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        public void SetInputLocked(bool locked)
        {
            _inputLocked = locked;
        }

        public void LoadLevel(LevelData level)
        {
            StopAllCoroutines();
            _boardShakeCoroutine = null;
            if (_boardRoot != null) _boardRoot.localPosition = Vector3.zero;
            _activeAnimations = 0;
            _inputLocked = false;

            ClearBoardObjects();
            _currentLevel = level;
            _clearedIds.Clear();

            if (level == null) return;

            foreach (YarnStrandData data in level.strands)
            {
                SpawnStrand(data);
            }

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

            RefreshDepthVisuals();
        }

        public int GetHintStrandId()
        {
            if (_currentLevel == null) return -1;
            return BlockingSolver.FindHintStrandId(_currentLevel.strands, _clearedIds);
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
            var holder = new GameObject($"Strand_{data.id}");
            holder.transform.SetParent(_boardRoot, false);

            var yarnGo = new GameObject("Yarn");
            yarnGo.transform.SetParent(holder.transform, false);
            var yarnView = yarnGo.AddComponent<YarnView>();
            yarnView.Initialize(data);

            var catAGo = new GameObject($"Cat_{data.id}_A");
            catAGo.transform.SetParent(holder.transform, false);
            var catA = catAGo.AddComponent<CatNodeView>();
            catA.Initialize(data.id, true, data.colorIndex, data.layerOrder, data.startPos);

            var catBGo = new GameObject($"Cat_{data.id}_B");
            catBGo.transform.SetParent(holder.transform, false);
            var catB = catBGo.AddComponent<CatNodeView>();
            catB.Initialize(data.id, false, data.colorIndex, data.layerOrder, data.endPos);

            var inst = new StrandInstance
            {
                Data = data,
                Yarn = yarnView,
                CatStart = catA,
                CatEnd = catB,
                IsCleared = false,
                IsAnimating = false
            };

            _strands[data.id] = inst;
            _allCats.Add(catA);
            _allCats.Add(catB);
        }

        private void Update()
        {
            if (_inputLocked || _currentLevel == null || Pointer.current == null)
            {
                SetHoveredStrand(-1);
                return;
            }

            Vector2 screenPos = Pointer.current.position.ReadValue();
            if (IsPointerOverUI(screenPos))
            {
                SetHoveredStrand(-1);
                return;
            }

            UpdateHover(screenPos);

            if (Pointer.current.press.wasPressedThisFrame)
            {
                HandleBoardTap(screenPos);
            }
        }

        private void UpdateHover(Vector2 screenPos)
        {
            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null) return;

            Vector3 world3 = _mainCam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -_mainCam.transform.position.z));
            CatNodeView hoverCat = FindTopmostCatAt(new Vector2(world3.x, world3.y));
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

            Vector3 world3 = _mainCam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -_mainCam.transform.position.z));
            Vector2 world2 = new Vector2(world3.x, world3.y);

            CatNodeView hitCat = FindTopmostCatAt(world2);
            if (hitCat == null) return;

            if (!_strands.TryGetValue(hitCat.StrandId, out StrandInstance inst)) return;
            if (inst.IsCleared || inst.IsAnimating) return;

            SetHoveredStrand(-1);
            ClearAllHints();

            BlockingSolver.BlockingHitInfo hit = BlockingSolver.FindFirstBlockingHit(
                inst.Data.id,
                _currentLevel.strands,
                _clearedIds);

            if (hit.IsBlocked)
            {
                StartCoroutine(AnimateBlockedBonkRoutine(inst, hit));
            }
            else
            {
                StartCoroutine(AnimateClearRoutine(inst));
            }
        }

        private CatNodeView FindTopmostCatAt(Vector2 worldPos)
        {
            CatNodeView best = null;
            int bestLayer = int.MinValue;
            float bestDist = float.MaxValue;

            for (int i = 0; i < _allCats.Count; i++)
            {
                CatNodeView cat = _allCats[i];
                if (cat == null || !cat.gameObject.activeInHierarchy) continue;

                if (_strands.TryGetValue(cat.StrandId, out StrandInstance inst))
                {
                    if (inst.IsCleared || inst.IsAnimating) continue;
                }

                float d = Vector2.Distance(worldPos, cat.Position2D);
                if (d <= TapHitRadius)
                {
                    if (cat.LayerOrder > bestLayer || (cat.LayerOrder == bestLayer && d < bestDist))
                    {
                        bestLayer = cat.LayerOrder;
                        bestDist = d;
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

            yield return new WaitForSeconds(0.05f);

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
                if (_boardRoot != null)
                {
                    _boardRoot.localPosition = new Vector3(x, y, 0f);
                }
                yield return null;
            }

            if (_boardRoot != null)
            {
                _boardRoot.localPosition = Vector3.zero;
            }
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

            yield return new WaitForSeconds(0.05f);

            Color yarnCol = YarnColorPalette.Get(inst.Data.colorIndex).YarnMain;
            float elapsed = 0f;
            float trailTimer = 0f;
            while (elapsed < SlideDuration)
            {
                elapsed += Time.deltaTime;
                trailTimer += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / SlideDuration);
                float eased = u < 0.5f ? 4f * u * u * u : 1f - Mathf.Pow(-2f * u + 2f, 3f) / 2f;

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

                if (trailTimer >= 0.055f)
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

            const float mergeDur = 0.07f;
            float mergeElapsed = 0f;
            while (mergeElapsed < mergeDur)
            {
                mergeElapsed += Time.deltaTime;
                float m = Mathf.Clamp01(mergeElapsed / mergeDur);
                float scale = m < 0.35f ? Mathf.Lerp(1f, 1.18f, m / 0.35f) : Mathf.Lerp(1.18f, 0.15f, (m - 0.35f) / 0.65f);
                catA.SetMergeScale(scale);
                catB.SetMergeScale(scale);
                yield return null;
            }

            catA.SetMergeScale(1f);
            catB.SetMergeScale(1f);
            ConfettiBurst.SpawnPairClearBurst(midPoint, yarnCol, _boardRoot);

            inst.IsAnimating = false;
            inst.IsCleared = true;
            inst.Yarn.gameObject.SetActive(false);
            inst.CatStart.gameObject.SetActive(false);
            inst.CatEnd.gameObject.SetActive(false);

            RefreshDepthVisuals();
            _activeAnimations--;

            OnStrandCleared?.Invoke(inst.Data.id);
        }

        private void RefreshDepthVisuals()
        {
            if (_currentLevel == null) return;

            foreach (var kv in _strands)
            {
                StrandInstance inst = kv.Value;
                if (inst.IsCleared || inst.IsAnimating) continue;

                bool blocked = BlockingSolver.IsStrandBlocked(inst.Data.id, _currentLevel.strands, _clearedIds);
                inst.Yarn.SetDimmed(blocked);
            }
        }

        private void FrameCameraToBoard()
        {
            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null || _currentLevel == null || _currentLevel.strands.Count == 0) return;

            Bounds bounds = new Bounds(_currentLevel.strands[0].startPos, Vector3.zero);
            for (int i = 0; i < _currentLevel.strands.Count; i++)
            {
                YarnStrandData s = _currentLevel.strands[i];
                bounds.Encapsulate(s.startPos);
                bounds.Encapsulate(s.endPos);
                bounds.Encapsulate(BezierUtility.Evaluate(s, 0.5f));
            }

            float padX = 1.35f;
            float padY = 1.85f;
            float halfW = bounds.extents.x + padX;
            float halfH = bounds.extents.y + padY;

            float aspect = Mathf.Max(0.45f, _mainCam.aspect);
            float sizeByWidth = halfW / aspect;
            float ortho = Mathf.Max(4.2f, Mathf.Max(halfH, sizeByWidth));

            _mainCam.orthographic = true;
            _mainCam.orthographicSize = ortho;
            // Shift camera slightly down in world space so board appears cleanly centered between top HUD and bottom bar
            _mainCam.transform.position = new Vector3(bounds.center.x, bounds.center.y - 0.12f, -10f);
        }

        private bool IsPointerOverUI(Vector2 screenPos)
        {
            if (EventSystem.current == null) return false;
            var ped = new PointerEventData(EventSystem.current) { position = screenPos };
            _uiHits.Clear();
            EventSystem.current.RaycastAll(ped, _uiHits);
            return _uiHits.Count > 0;
        }

        private void ClearBoardObjects()
        {
            foreach (var kv in _strands)
            {
                if (kv.Value.Yarn != null && kv.Value.Yarn.transform.parent != null)
                {
                    Destroy(kv.Value.Yarn.transform.parent.gameObject);
                }
            }
            _strands.Clear();
            _allCats.Clear();
        }
    }
}
