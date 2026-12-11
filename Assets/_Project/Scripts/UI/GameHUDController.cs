using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UntangleCat.Audio;
using UntangleCat.Core;
using UntangleCat.Data;
using UntangleCat.Visuals;

namespace UntangleCat.UI
{
    /// <summary>
    /// Builds and controls the complete game UI: dotted paper backdrop, HUD, animated toast,
    /// bottom action bar (Undo/Hint/Reset), Out-of-Lives modal, Level-Complete modal, and 30-stage selector.
    /// </summary>
    public class GameHUDController : MonoBehaviour
    {
        private static readonly Color InkDark = new Color(0.20f, 0.14f, 0.12f, 1f);
        private static readonly Color InkMuted = new Color(0.50f, 0.44f, 0.40f, 1f);
        private static readonly Color AccentAmber = new Color(0.96f, 0.62f, 0.04f, 1f);
        private static readonly Color AccentAmberDark = new Color(0.76f, 0.45f, 0.02f, 1f);
        private static readonly Color CardWhite = new Color(1.0f, 0.995f, 0.985f, 1f);
        private static readonly Color CardLip = new Color(0.87f, 0.82f, 0.77f, 1f);
        private static readonly Color HeartActive = new Color(1.0f, 0.28f, 0.45f, 1f);
        private static readonly Color HeartRimActive = new Color(0.66f, 0.12f, 0.26f, 1f);
        private static readonly Color HeartEmpty = new Color(0.86f, 0.82f, 0.80f, 1f);
        private static readonly Color HeartRimEmpty = new Color(0.70f, 0.66f, 0.64f, 1f);
        private static readonly Color StarGold = new Color(1.0f, 0.74f, 0.10f, 1f);
        private static readonly Color StarEmpty = new Color(0.84f, 0.81f, 0.78f, 1f);
        private static readonly Color SceneHeartActive = Color.white;
        private static readonly Color SceneHeartEmpty = new Color(0.52f, 0.48f, 0.46f, 0.45f);

        public event Action OnPrevClicked;
        public event Action OnHintClicked;
        public event Action OnNextClicked;
        public event Action OnRetryClicked;
        public event Action OnNextStageClicked;
        public event Action OnHomePlayClicked;
        public event Action OnZoomInClicked;
        public event Action OnZoomOutClicked;

        private class HeartSlot
        {
            public Transform Root;
            public Image Rim;
            public Image Fill;
            public Image Shine;
        }

        private Text _stagePillText;
        private readonly List<HeartSlot> _heartSlots = new List<HeartSlot>();
        private readonly Coroutine[] _heartCoroutines = new Coroutine[4];
        private int _lastLives = 4;

        private Button _prevBtn;
        private Button _hintBtn;
        private Button _nextBtn;
        private Button _zoomInBtn;
        private Button _zoomOutBtn;

        private RectTransform _toastRect;
        private CanvasGroup _toastGroup;
        private Text _toastText;
        private Coroutine _toastCoroutine;
        private Coroutine _starRevealCoroutine;

        private GameObject _outOfLivesOverlay;
        private RectTransform _outOfLivesCardRoot;
        private GameObject _levelCompleteOverlay;
        private RectTransform _levelCompleteCardRoot;
        private Text _winSubtitleText;
        private Text _winMovesText;
        private Text _winHeartsText;
        private readonly List<Image> _winStars = new List<Image>();
        private Button _winNextBtn;
        private Text _winNextBtnText;

        private Canvas _uiCanvas;
        private GameObject _proceduralTopBar;
        private GameObject _homeOverlay;
        private Button _homeOverlayPlayBtn;
        private Text _homePlayBtnText;
        private Canvas _sceneCanvas;
        private GameObject _sceneHomePage;
        private Button _scenePlayBtn;
        private GameObject _sceneMainPage;
        private TMP_Text _sceneLevelTmpText;
        private Text _sceneLevelUiText;
        private readonly List<Image> _sceneHeartIcons = new List<Image>();
        private bool _homeTransitioning;
        private Coroutine _homeExitCoroutine;

        public int SceneHeartCount => _sceneHeartIcons.Count;

        public void Initialize(Camera mainCam)
        {
            BuildMainUICanvas();
            TryBindSceneUI();
        }

        public void UpdateStageHeader(int stageNumber, string stageName)
        {
            if (_sceneLevelTmpText != null)
            {
                _sceneLevelTmpText.text = $"Level {stageNumber:00}";
            }
            if (_sceneLevelUiText != null)
            {
                _sceneLevelUiText.text = $"Level {stageNumber:00}";
            }
            if (_stagePillText != null)
            {
                _stagePillText.text = $"Level {stageNumber}";
            }
        }

        public void UpdateLives(int currentLives, int maxLives)
        {
            if (_sceneHeartIcons.Count > 0)
            {
                for (int i = 0; i < _sceneHeartIcons.Count; i++)
                {
                    Image heart = _sceneHeartIcons[i];
                    if (heart == null) continue;

                    bool alive = i < currentLives;
                    bool justLost = !alive && i < _lastLives;
                    if (justLost)
                    {
                        if (i < _heartCoroutines.Length && _heartCoroutines[i] != null)
                        {
                            StopCoroutine(_heartCoroutines[i]);
                        }
                        Coroutine c = StartCoroutine(SceneHeartLoseRoutine(heart));
                        if (i < _heartCoroutines.Length) _heartCoroutines[i] = c;
                    }
                    else
                    {
                        if (i < _heartCoroutines.Length && _heartCoroutines[i] != null)
                        {
                            StopCoroutine(_heartCoroutines[i]);
                            _heartCoroutines[i] = null;
                        }
                        heart.color = alive ? SceneHeartActive : SceneHeartEmpty;
                        heart.transform.localScale = Vector3.one * (alive ? 1f : 0.80f);
                        heart.transform.localRotation = Quaternion.identity;
                    }
                }
                _lastLives = currentLives;
                return;
            }

            for (int i = 0; i < _heartSlots.Count; i++)
            {
                HeartSlot slot = _heartSlots[i];
                bool alive = i < currentLives;
                bool justLost = !alive && i < _lastLives;
                if (justLost)
                {
                    if (i < _heartCoroutines.Length && _heartCoroutines[i] != null)
                    {
                        StopCoroutine(_heartCoroutines[i]);
                    }
                    Coroutine c = StartCoroutine(HeartLoseRoutine(slot));
                    if (i < _heartCoroutines.Length) _heartCoroutines[i] = c;
                }
                else
                {
                    if (i < _heartCoroutines.Length && _heartCoroutines[i] != null)
                    {
                        StopCoroutine(_heartCoroutines[i]);
                        _heartCoroutines[i] = null;
                    }
                    slot.Rim.color = alive ? HeartRimActive : HeartRimEmpty;
                    slot.Fill.color = alive ? HeartActive : HeartEmpty;
                    slot.Shine.enabled = alive;
                    slot.Shine.color = new Color(1f, 1f, 1f, alive ? 0.85f : 0f);
                    slot.Root.localScale = Vector3.one * (alive ? 1f : 0.84f);
                    slot.Root.localRotation = Quaternion.identity;
                }
            }
            _lastLives = currentLives;
        }

        public void SetActionStates(bool canPrev, bool canNext, bool canInteract)
        {
            if (_prevBtn != null) _prevBtn.interactable = canInteract && canPrev;
            if (_hintBtn != null) _hintBtn.interactable = canInteract;
            if (_nextBtn != null) _nextBtn.interactable = canInteract && canNext;
        }

        public void RefreshZoomButtons(float zoom)
        {
            if (_zoomOutBtn != null) _zoomOutBtn.interactable = zoom > 1.02f;
            if (_zoomInBtn != null) _zoomInBtn.interactable = zoom < 2.38f;
        }

        public void ShowToast(string message)
        {
            if (_toastCoroutine != null) StopCoroutine(_toastCoroutine);
            _toastCoroutine = StartCoroutine(ToastRoutine(message));
        }

        public void ShowOutOfLivesModal(bool visible)
        {
            if (_outOfLivesOverlay == null) return;
            _outOfLivesOverlay.SetActive(visible);
            if (visible && _outOfLivesCardRoot != null)
            {
                StartCoroutine(ModalPopRoutine(_outOfLivesCardRoot));
            }
        }

        public void ShowLevelCompleteModal(
            bool visible,
            int stageNumber,
            string stageName,
            int earnedStars,
            int moves = 0,
            int livesLeft = 4,
            int maxLives = 4,
            Action<int> onStarRevealed = null)
        {
            if (_levelCompleteOverlay == null) return;
            if (_starRevealCoroutine != null)
            {
                StopCoroutine(_starRevealCoroutine);
                _starRevealCoroutine = null;
            }

            _levelCompleteOverlay.SetActive(visible);
            if (!visible) return;

            if (_levelCompleteCardRoot != null)
            {
                StartCoroutine(ModalPopRoutine(_levelCompleteCardRoot));
            }

            _winSubtitleText.text = $"LEVEL {stageNumber} CLEARED!";
            if (_winMovesText != null) _winMovesText.text = moves.ToString();
            if (_winHeartsText != null) _winHeartsText.text = $"{livesLeft} / {maxLives}";
            for (int i = 0; i < _winStars.Count; i++)
            {
                _winStars[i].color = StarEmpty;
                _winStars[i].transform.localScale = Vector3.one * 0.82f;
            }

            bool hasNext = stageNumber < LevelCatalog.TotalStages;
            _winNextBtnText.text = hasNext ? "Next Level" : "Play Again";

            _starRevealCoroutine = StartCoroutine(StarRevealRoutine(earnedStars, onStarRevealed));
        }

        public void ShowHomePage(bool visible, int levelNumber)
        {
            if (_homeExitCoroutine != null)
            {
                StopCoroutine(_homeExitCoroutine);
                _homeExitCoroutine = null;
            }
            _homeTransitioning = false;

            if (_sceneHomePage != null || _sceneMainPage != null)
            {
                if (_sceneCanvas != null)
                {
                    _sceneCanvas.sortingOrder = visible ? 200 : 95;
                }
                if (_sceneHomePage != null)
                {
                    _sceneHomePage.SetActive(visible);
                    ResetHomeVisual(_sceneHomePage, _scenePlayBtn);
                }
                if (_sceneMainPage != null)
                {
                    _sceneMainPage.SetActive(!visible);
                }
                if (_proceduralTopBar != null)
                {
                    _proceduralTopBar.SetActive(_sceneMainPage == null);
                }
                if (_homeOverlay != null) _homeOverlay.SetActive(false);
                if (_uiCanvas != null) _uiCanvas.gameObject.SetActive(!visible);
                return;
            }

            if (_homeOverlay == null) return;
            if (_homePlayBtnText != null)
            {
                _homePlayBtnText.text = $"Level {levelNumber}";
            }
            _homeOverlay.SetActive(visible);
            ResetHomeVisual(_homeOverlay, _homeOverlayPlayBtn);
        }

        public void PlayHomeExitTransition(Action onComplete)
        {
            if (_homeTransitioning) return;
            _homeTransitioning = true;

            GameObject page = _sceneHomePage != null ? _sceneHomePage : _homeOverlay;
            Button btn = _sceneHomePage != null ? _scenePlayBtn : _homeOverlayPlayBtn;

            if (page == null)
            {
                _homeTransitioning = false;
                onComplete?.Invoke();
                return;
            }

            if (_homeExitCoroutine != null)
            {
                StopCoroutine(_homeExitCoroutine);
            }
            _homeExitCoroutine = StartCoroutine(HomeExitRoutine(page, btn, onComplete));
        }

        private static void ResetHomeVisual(GameObject page, Button btn)
        {
            if (page != null)
            {
                page.transform.localScale = Vector3.one;
                CanvasGroup cg = page.GetComponent<CanvasGroup>();
                if (cg != null)
                {
                    cg.alpha = 1f;
                    cg.blocksRaycasts = true;
                }
            }

            if (btn != null)
            {
                btn.interactable = true;
                TactileButtonPress press = btn.GetComponent<TactileButtonPress>();
                if (press != null) press.ResetVisualState();
                else btn.transform.localScale = Vector3.one;
            }
        }

        private IEnumerator HomeExitRoutine(GameObject page, Button btn, Action onComplete)
        {
            CanvasGroup cg = page.GetComponent<CanvasGroup>();
            if (cg == null) cg = page.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;

            TactileButtonPress press = btn != null ? btn.GetComponent<TactileButtonPress>() : null;
            if (press != null) press.SetOverrideAnimating(true);

            // 1. Snappy squish down
            if (btn != null)
            {
                const float downDur = 0.065f;
                float t = 0f;
                float startS = btn.transform.localScale.x;
                while (t < downDur)
                {
                    t += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(t / downDur);
                    float s = Mathf.Lerp(startS, 0.87f, u * u);
                    btn.transform.localScale = Vector3.one * s;
                    yield return null;
                }

                // 2. Springy bounce overshoot up
                const float popDur = 0.14f;
                t = 0f;
                while (t < popDur)
                {
                    t += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(t / popDur);
                    float s = u < 0.55f
                        ? Mathf.Lerp(0.87f, 1.13f, 1f - Mathf.Pow(1f - u / 0.55f, 2f))
                        : Mathf.Lerp(1.13f, 1.0f, (u - 0.55f) / 0.45f);
                    btn.transform.localScale = Vector3.one * s;
                    yield return null;
                }
                btn.transform.localScale = Vector3.one;
            }

            // 3. Smooth HomePage zoom-fade transition into main game
            const float fadeDur = 0.17f;
            float elapsed = 0f;
            while (elapsed < fadeDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / fadeDur);
                float ease = u * u * (3f - 2f * u);
                cg.alpha = 1f - ease;
                page.transform.localScale = Vector3.one * Mathf.Lerp(1f, 1.05f, ease);
                yield return null;
            }

            _homeExitCoroutine = null;
            _homeTransitioning = false;
            onComplete?.Invoke();
        }

        private void TryBindSceneUI()
        {
            Canvas[] allCanvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allCanvases.Length; i++)
            {
                Canvas c = allCanvases[i];
                if (_uiCanvas != null && c == _uiCanvas) continue;

                Transform hp = FindChildByName(c.transform, "HomePage");
                Transform mp = FindChildByName(c.transform, "MainPage");
                if (hp == null && mp == null) continue;

                _sceneCanvas = c;
                c.sortingOrder = Mathf.Max(c.sortingOrder, 200);

                if (hp != null)
                {
                    _sceneHomePage = hp.gameObject;
                    Transform playTr = hp.Find("Background/PlayButton");
                    _scenePlayBtn = playTr != null
                        ? playTr.GetComponent<Button>()
                        : hp.GetComponentInChildren<Button>(true);

                    if (_scenePlayBtn != null)
                    {
                        TactileButtonPress press = _scenePlayBtn.GetComponent<TactileButtonPress>();
                        if (press == null) press = _scenePlayBtn.gameObject.AddComponent<TactileButtonPress>();
                        press.IdlePulse = true;
                        press.PressScale = 0.90f;

                        _scenePlayBtn.onClick.RemoveListener(HandleScenePlayClicked);
                        _scenePlayBtn.onClick.AddListener(HandleScenePlayClicked);
                    }
                }

                if (mp != null)
                {
                    _sceneMainPage = mp.gameObject;

                    Transform levelNoTr = FindChildByName(mp, "LevelNo");
                    if (levelNoTr != null)
                    {
                        _sceneLevelTmpText = levelNoTr.GetComponentInChildren<TMP_Text>(true);
                        if (_sceneLevelTmpText == null)
                        {
                            _sceneLevelUiText = levelNoTr.GetComponentInChildren<Text>(true);
                        }
                    }

                    Transform heartParentTr = FindChildByName(mp, "HeartParent");
                    if (heartParentTr != null)
                    {
                        _sceneHeartIcons.Clear();
                        for (int k = 0; k < heartParentTr.childCount; k++)
                        {
                            Image heartImg = heartParentTr.GetChild(k).GetComponent<Image>();
                            if (heartImg != null)
                            {
                                _sceneHeartIcons.Add(heartImg);
                            }
                        }
                        _sceneHeartIcons.Sort((a, b) => a.rectTransform.anchoredPosition.x.CompareTo(b.rectTransform.anchoredPosition.x));
                    }

                    if (_proceduralTopBar != null)
                    {
                        _proceduralTopBar.SetActive(false);
                    }
                }
                break;
            }
        }

        private static Transform FindChildByName(Transform root, string targetName)
        {
            if (root == null) return null;
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == targetName) return child;
            }
            return null;
        }

        private void HandleScenePlayClicked()
        {
            if (_homeTransitioning) return;
            OnHomePlayClicked?.Invoke();
        }

        private void BuildMainUICanvas()
        {
            var canvasGo = new GameObject("UICanvas");
            canvasGo.transform.SetParent(transform, false);

            _uiCanvas = canvasGo.AddComponent<Canvas>();
            _uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _uiCanvas.sortingOrder = 100;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            BuildTopBar(canvasGo.transform);
            BuildToast(canvasGo.transform);
            BuildBottomBar(canvasGo.transform);
            BuildOutOfLivesModal(canvasGo.transform);
            BuildLevelCompleteModal(canvasGo.transform);
            BuildHomeOverlay(canvasGo.transform);
        }

        private void BuildTopBar(Transform parent)
        {
            var topBar = UIHelpers.CreateRect("TopBar", parent);
            _proceduralTopBar = topBar.gameObject;
            topBar.anchorMin = new Vector2(0f, 1f);
            topBar.anchorMax = new Vector2(1f, 1f);
            topBar.pivot = new Vector2(0.5f, 1f);
            topBar.anchoredPosition = new Vector2(0f, -18f);
            topBar.sizeDelta = new Vector2(-40f, 52f);

            // Left: Clean Level Pill (only Level number)
            var levelCard = UIHelpers.CreateShadowedCard("LevelPill", topBar, CardWhite, CardLip, 4f);
            var levelRoot = levelCard.transform.parent.GetComponent<RectTransform>();
            levelRoot.anchorMin = new Vector2(0f, 0.5f);
            levelRoot.anchorMax = new Vector2(0f, 0.5f);
            levelRoot.pivot = new Vector2(0f, 0.5f);
            levelRoot.sizeDelta = new Vector2(152f, 48f);
            levelRoot.anchoredPosition = Vector2.zero;
            _stagePillText = UIHelpers.CreateText("Label", levelCard.transform, "Level 1", 20, InkDark, FontStyle.Bold, TextAnchor.MiddleCenter);
            UIHelpers.StretchFill(_stagePillText.rectTransform, 8f);

            // Right: 4 Glossy Candy Hearts Pill
            var livesCard = UIHelpers.CreateShadowedCard("LivesCard", topBar, CardWhite, CardLip, 4f);
            var livesRoot = livesCard.transform.parent.GetComponent<RectTransform>();
            livesRoot.anchorMin = new Vector2(1f, 0.5f);
            livesRoot.anchorMax = new Vector2(1f, 0.5f);
            livesRoot.pivot = new Vector2(1f, 0.5f);
            livesRoot.sizeDelta = new Vector2(184f, 48f);
            livesRoot.anchoredPosition = Vector2.zero;

            var hlg = livesCard.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 10f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            _heartSlots.Clear();
            for (int i = 0; i < 4; i++)
            {
                var slotGo = UIHelpers.CreateRect($"HeartSlot_{i}", livesCard.transform);
                slotGo.sizeDelta = new Vector2(28f, 28f);

                Image rim = UIHelpers.CreateIcon("Rim", slotGo, SpriteLibrary.HeartFilled, HeartRimActive, new Vector2(28f, 28f));
                rim.rectTransform.localScale = new Vector3(1.16f, 1.16f, 1f);

                Image fill = UIHelpers.CreateIcon("Fill", slotGo, SpriteLibrary.HeartFilled, HeartActive, new Vector2(26f, 26f));

                Image shine = UIHelpers.CreateIcon("Shine", slotGo, SpriteLibrary.SoftShadow, new Color(1f, 1f, 1f, 0.85f), new Vector2(8f, 5f));
                shine.rectTransform.anchoredPosition = new Vector2(-5.5f, 4.5f);
                shine.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 32f);

                _heartSlots.Add(new HeartSlot
                {
                    Root = slotGo,
                    Rim = rim,
                    Fill = fill,
                    Shine = shine
                });
            }
        }

        private void BuildToast(Transform parent)
        {
            var toastPanel = UIHelpers.CreateRoundedPanel("BlockedToast", parent, new Color(0.14f, 0.10f, 0.09f, 0.96f), false);
            _toastRect = toastPanel.rectTransform;
            _toastRect.anchorMin = new Vector2(0.5f, 1f);
            _toastRect.anchorMax = new Vector2(0.5f, 1f);
            _toastRect.pivot = new Vector2(0.5f, 1f);
            _toastRect.sizeDelta = new Vector2(500f, 48f);
            _toastRect.anchoredPosition = new Vector2(0f, -84f);

            _toastGroup = toastPanel.gameObject.AddComponent<CanvasGroup>();
            _toastGroup.alpha = 0f;
            _toastGroup.blocksRaycasts = false;

            var layout = toastPanel.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(18, 18, 8, 8);
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;

            UIHelpers.CreateIcon("CatWarnIcon", _toastRect, SpriteLibrary.CatBase, new Color(1f, 0.72f, 0.25f), new Vector2(24f, 24f));
            _toastText = UIHelpers.CreateText(
                "ToastLabel",
                _toastRect,
                "Bonk! Another kitty is sitting on that yarn!",
                18,
                Color.white,
                FontStyle.Bold,
                TextAnchor.MiddleCenter);
            _toastText.rectTransform.sizeDelta = new Vector2(420f, 34f);

            _toastRect.gameObject.SetActive(false);
        }

        private void BuildBottomBar(Transform parent)
        {
            var bar = UIHelpers.CreateRect("BottomBar", parent);
            bar.anchorMin = new Vector2(0.5f, 0f);
            bar.anchorMax = new Vector2(0.5f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.anchoredPosition = new Vector2(0f, 24f);
            bar.sizeDelta = new Vector2(454f, 58f);

            var layout = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 16f;
            layout.childControlWidth = false;
            layout.childControlHeight = false;

            _prevBtn = UIHelpers.CreateTactileButton(
                "PrevBtn",
                bar,
                "Prev",
                CardWhite,
                CardLip,
                InkDark,
                new Vector2(134f, 54f),
                20,
                () => OnPrevClicked?.Invoke());

            _hintBtn = UIHelpers.CreateTactileButton(
                "HintBtn",
                bar,
                "Hint",
                AccentAmber,
                AccentAmberDark,
                Color.white,
                new Vector2(144f, 54f),
                21,
                () => OnHintClicked?.Invoke());

            _nextBtn = UIHelpers.CreateTactileButton(
                "NextBtn",
                bar,
                "Next",
                CardWhite,
                CardLip,
                InkDark,
                new Vector2(134f, 54f),
                20,
                () => OnNextClicked?.Invoke());

            // Compact bottom-right zoom pill (+ / -)
            var zoomPill = UIHelpers.CreateShadowedCard("ZoomControls", parent, CardWhite, CardLip, 4f);
            var zoomRoot = zoomPill.transform.parent.GetComponent<RectTransform>();
            zoomRoot.anchorMin = new Vector2(1f, 0f);
            zoomRoot.anchorMax = new Vector2(1f, 0f);
            zoomRoot.pivot = new Vector2(1f, 0f);
            zoomRoot.sizeDelta = new Vector2(54f, 108f);
            zoomRoot.anchoredPosition = new Vector2(-18f, 94f);

            var zv = zoomPill.gameObject.AddComponent<VerticalLayoutGroup>();
            zv.padding = new RectOffset(5, 5, 5, 5);
            zv.spacing = 6f;
            zv.childAlignment = TextAnchor.MiddleCenter;
            zv.childControlWidth = false;
            zv.childControlHeight = false;

            _zoomInBtn = UIHelpers.CreateTactileButton(
                "ZoomInBtn",
                zoomPill.transform,
                "+",
                CardWhite,
                CardLip,
                InkDark,
                new Vector2(44f, 44f),
                24,
                () => OnZoomInClicked?.Invoke());

            _zoomOutBtn = UIHelpers.CreateTactileButton(
                "ZoomOutBtn",
                zoomPill.transform,
                "-",
                CardWhite,
                CardLip,
                InkDark,
                new Vector2(44f, 44f),
                24,
                () => OnZoomOutClicked?.Invoke());
        }

        private void BuildOutOfLivesModal(Transform parent)
        {
            _outOfLivesOverlay = CreateModalBackdrop("OutOfLivesModal", parent, out RectTransform cardBody);
            _outOfLivesCardRoot = cardBody.transform.parent.GetComponent<RectTransform>();
            _outOfLivesCardRoot.sizeDelta = new Vector2(436f, 356f);

            var vlg = cardBody.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(32, 32, 30, 28);
            vlg.spacing = 14f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;

            // Cute dizzy cat + heart emblem
            var emblem = UIHelpers.CreateRect("Emblem", cardBody.transform);
            emblem.sizeDelta = new Vector2(140f, 68f);
            var catIcon = UIHelpers.CreateIcon("Cat", emblem, SpriteLibrary.CatBase, new Color(1.0f, 0.992f, 0.976f), new Vector2(64f, 64f));
            catIcon.rectTransform.anchoredPosition = new Vector2(-24f, 0f);
            UIHelpers.CreateIcon("CatOutline", catIcon.rectTransform, SpriteLibrary.CatOutlineRing, new Color(0.92f, 0.56f, 0.16f), new Vector2(64f, 64f));
            UIHelpers.CreateIcon("CatFace", catIcon.rectTransform, SpriteLibrary.CatFaceOverlay, Color.white, new Vector2(64f, 64f));
            UIHelpers.CreateIcon("CatEyes", catIcon.rectTransform, SpriteLibrary.CatEyesDizzy, Color.white, new Vector2(64f, 64f));

            var heartIcon = UIHelpers.CreateIcon("Heart", emblem, SpriteLibrary.HeartFilled, HeartEmpty, new Vector2(46f, 46f));
            heartIcon.rectTransform.anchoredPosition = new Vector2(28f, -2f);

            var title = UIHelpers.CreateText("Title", cardBody.transform, "Out of Lives!", 30, InkDark);
            title.rectTransform.sizeDelta = new Vector2(360f, 40f);

            var sub = UIHelpers.CreateText(
                "Subtitle",
                cardBody.transform,
                "Another kitty was sitting on that yarn!\nClear the blocking cats first.",
                17,
                InkMuted,
                FontStyle.Normal);
            sub.rectTransform.sizeDelta = new Vector2(360f, 54f);

            var btnRow = UIHelpers.CreateRect("Buttons", cardBody.transform);
            btnRow.sizeDelta = new Vector2(280f, 60f);
            var hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            UIHelpers.CreateTactileButton(
                "RetryBtn",
                btnRow,
                "Retry Level",
                AccentAmber,
                AccentAmberDark,
                Color.white,
                new Vector2(226f, 54f),
                21,
                () => OnRetryClicked?.Invoke());

            _outOfLivesOverlay.SetActive(false);
        }

        private void BuildLevelCompleteModal(Transform parent)
        {
            _levelCompleteOverlay = CreateModalBackdrop("LevelCompleteModal", parent, out RectTransform cardBody);
            _levelCompleteCardRoot = cardBody.transform.parent.GetComponent<RectTransform>();
            _levelCompleteCardRoot.sizeDelta = new Vector2(448f, 424f);

            var vlg = cardBody.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(28, 28, 28, 26);
            vlg.spacing = 12f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;

            _winSubtitleText = UIHelpers.CreateText("Sub", cardBody.transform, "LEVEL 1 CLEARED!", 15, AccentAmberDark, FontStyle.Bold);
            _winSubtitleText.rectTransform.sizeDelta = new Vector2(380f, 24f);

            var title = UIHelpers.CreateText("Title", cardBody.transform, "Purr-fectly Untangled!", 28, InkDark);
            title.rectTransform.sizeDelta = new Vector2(380f, 38f);

            var starsRow = UIHelpers.CreateRect("StarsRow", cardBody.transform);
            starsRow.sizeDelta = new Vector2(250f, 66f);
            var starLayout = starsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            starLayout.spacing = 18f;
            starLayout.childAlignment = TextAnchor.MiddleCenter;
            starLayout.childControlWidth = false;
            starLayout.childControlHeight = false;

            _winStars.Clear();
            for (int i = 0; i < 3; i++)
            {
                Image s = UIHelpers.CreateIcon($"Star_{i}", starsRow, SpriteLibrary.StarFilled, StarGold, new Vector2(56f, 56f));
                _winStars.Add(s);
            }

            // Stats Row (MOVES / HEARTS LEFT)
            var statsRow = UIHelpers.CreateRect("StatsRow", cardBody.transform);
            statsRow.sizeDelta = new Vector2(360f, 70f);
            var statsLayout = statsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            statsLayout.spacing = 16f;
            statsLayout.childAlignment = TextAnchor.MiddleCenter;
            statsLayout.childControlWidth = false;
            statsLayout.childControlHeight = false;

            _winMovesText = CreateStatBox(statsRow, "MOVES", "0");
            _winHeartsText = CreateStatBox(statsRow, "HEARTS LEFT", "4 / 4");

            var btnRow = UIHelpers.CreateRect("Buttons", cardBody.transform);
            btnRow.sizeDelta = new Vector2(376f, 60f);
            var hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 16f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            UIHelpers.CreateTactileButton(
                "ReplayBtn",
                btnRow,
                "Replay",
                CardWhite,
                CardLip,
                InkDark,
                new Vector2(156f, 52f),
                19,
                () => OnRetryClicked?.Invoke());

            _winNextBtn = UIHelpers.CreateTactileButton(
                "NextBtn",
                btnRow,
                "Next Level",
                AccentAmber,
                AccentAmberDark,
                Color.white,
                new Vector2(188f, 52f),
                20,
                () => OnNextStageClicked?.Invoke());
            _winNextBtnText = _winNextBtn.GetComponentInChildren<Text>();

            _levelCompleteOverlay.SetActive(false);
        }

        private Text CreateStatBox(Transform parent, string label, string initialValue)
        {
            var box = UIHelpers.CreateRoundedPanel($"Stat_{label}", parent, new Color(0.97f, 0.95f, 0.93f, 1f), false);
            box.rectTransform.sizeDelta = new Vector2(162f, 64f);

            var lbl = UIHelpers.CreateText("Label", box.transform, label, 13, InkMuted, FontStyle.Bold);
            lbl.rectTransform.anchorMin = new Vector2(0f, 0.56f);
            lbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            lbl.rectTransform.offsetMin = Vector2.zero;
            lbl.rectTransform.offsetMax = new Vector2(0f, -6f);

            var val = UIHelpers.CreateText("Value", box.transform, initialValue, 23, InkDark, FontStyle.Bold);
            val.rectTransform.anchorMin = new Vector2(0f, 0f);
            val.rectTransform.anchorMax = new Vector2(1f, 0.58f);
            val.rectTransform.offsetMin = new Vector2(0f, 6f);
            val.rectTransform.offsetMax = Vector2.zero;
            return val;
        }

        private GameObject CreateModalBackdrop(string modalName, Transform parent, out RectTransform cardBodyRect)
        {
            var overlay = UIHelpers.CreateRect(modalName, parent);
            UIHelpers.StretchFill(overlay);

            var dim = overlay.gameObject.AddComponent<Image>();
            dim.color = new Color(0.14f, 0.11f, 0.10f, 0.56f);
            dim.raycastTarget = true;

            var cardBody = UIHelpers.CreateShadowedCard("Card", overlay, CardWhite, new Color(0f, 0f, 0f, 0.22f), 10f);
            cardBodyRect = cardBody.rectTransform;
            var cardRoot = cardBody.transform.parent.GetComponent<RectTransform>();
            cardRoot.anchorMin = new Vector2(0.5f, 0.5f);
            cardRoot.anchorMax = new Vector2(0.5f, 0.5f);
            cardRoot.anchoredPosition = Vector2.zero;

            return overlay.gameObject;
        }

        private IEnumerator ModalPopRoutine(RectTransform cardRoot)
        {
            const float dur = 0.22f;
            float elapsed = 0f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / dur);
                float s = u < 0.65f
                    ? Mathf.Lerp(0.82f, 1.05f, 1f - Mathf.Pow(1f - u / 0.65f, 2f))
                    : Mathf.Lerp(1.05f, 1.0f, (u - 0.65f) / 0.35f);
                cardRoot.localScale = Vector3.one * s;
                yield return null;
            }
            cardRoot.localScale = Vector3.one;
        }

        private IEnumerator ToastRoutine(string message)
        {
            _toastText.text = message;
            _toastRect.gameObject.SetActive(true);

            Vector2 hiddenPos = new Vector2(0f, -64f);
            Vector2 shownPos = new Vector2(0f, -84f);

            float t = 0f;
            while (t < 0.16f)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / 0.16f);
                _toastGroup.alpha = u;
                _toastRect.anchoredPosition = Vector2.Lerp(hiddenPos, shownPos, u);
                yield return null;
            }

            _toastGroup.alpha = 1f;
            _toastRect.anchoredPosition = shownPos;
            yield return new WaitForSeconds(1.85f);

            t = 0f;
            while (t < 0.22f)
            {
                t += Time.deltaTime;
                float u = 1f - Mathf.Clamp01(t / 0.22f);
                _toastGroup.alpha = u;
                yield return null;
            }

            _toastGroup.alpha = 0f;
            _toastRect.gameObject.SetActive(false);
            _toastCoroutine = null;
        }

        private IEnumerator HeartLoseRoutine(HeartSlot slot)
        {
            slot.Fill.color = HeartActive;
            slot.Rim.color = HeartRimActive;
            slot.Shine.enabled = true;
            float elapsed = 0f;
            const float dur = 0.30f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / dur);
                float pop = u < 0.35f ? Mathf.Lerp(1f, 1.32f, u / 0.35f) : Mathf.Lerp(1.32f, 0.84f, (u - 0.35f) / 0.65f);
                float rot = Mathf.Sin(u * Mathf.PI * 4f) * 18f * (1f - u);
                slot.Root.localScale = Vector3.one * pop;
                slot.Root.localRotation = Quaternion.Euler(0f, 0f, rot);
                slot.Fill.color = Color.Lerp(HeartActive, HeartEmpty, u);
                slot.Rim.color = Color.Lerp(HeartRimActive, HeartRimEmpty, u);
                slot.Shine.color = new Color(1f, 1f, 1f, 0.85f * (1f - u));
                yield return null;
            }
            slot.Fill.color = HeartEmpty;
            slot.Rim.color = HeartRimEmpty;
            slot.Shine.enabled = false;
            slot.Root.localScale = Vector3.one * 0.84f;
            slot.Root.localRotation = Quaternion.identity;
        }

        private IEnumerator SceneHeartLoseRoutine(Image heart)
        {
            heart.color = SceneHeartActive;
            float elapsed = 0f;
            const float dur = 0.30f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / dur);
                float pop = u < 0.35f ? Mathf.Lerp(1f, 1.32f, u / 0.35f) : Mathf.Lerp(1.32f, 0.80f, (u - 0.35f) / 0.65f);
                float rot = Mathf.Sin(u * Mathf.PI * 4f) * 18f * (1f - u);
                heart.transform.localScale = Vector3.one * pop;
                heart.transform.localRotation = Quaternion.Euler(0f, 0f, rot);
                heart.color = Color.Lerp(SceneHeartActive, SceneHeartEmpty, u);
                yield return null;
            }
            heart.color = SceneHeartEmpty;
            heart.transform.localScale = Vector3.one * 0.80f;
            heart.transform.localRotation = Quaternion.identity;
        }

        private IEnumerator StarRevealRoutine(int earnedStars, Action<int> onStarRevealed)
        {
            yield return new WaitForSeconds(0.14f);

            for (int i = 0; i < earnedStars && i < _winStars.Count; i++)
            {
                Image star = _winStars[i];
                star.color = StarGold;
                onStarRevealed?.Invoke(i);

                float elapsed = 0f;
                const float popDur = 0.22f;
                while (elapsed < popDur)
                {
                    elapsed += Time.deltaTime;
                    float u = Mathf.Clamp01(elapsed / popDur);
                    float s = u < 0.6f
                        ? Mathf.Lerp(0.55f, 1.30f, u / 0.6f)
                        : Mathf.Lerp(1.30f, 1.08f, (u - 0.6f) / 0.4f);
                    star.transform.localScale = Vector3.one * s;
                    yield return null;
                }

                star.transform.localScale = Vector3.one * 1.08f;
                yield return new WaitForSeconds(0.08f);
            }

            _starRevealCoroutine = null;
        }

        private void BuildHomeOverlay(Transform parent)
        {
            var root = UIHelpers.CreateRect("HomeOverlay", parent);
            UIHelpers.StretchFill(root);

            var bg = root.gameObject.AddComponent<Image>();
            bg.color = new Color(1.0f, 0.984f, 0.953f, 1f);
            bg.raycastTarget = true;

            Button playBtn = UIHelpers.CreateTactileButton(
                "HomePlayBtn",
                root,
                "Level 1",
                AccentAmber,
                AccentAmberDark,
                Color.white,
                new Vector2(240f, 76f),
                28,
                () => OnHomePlayClicked?.Invoke());

            var btnRt = playBtn.GetComponent<RectTransform>();
            btnRt.anchorMin = new Vector2(0.5f, 0.5f);
            btnRt.anchorMax = new Vector2(0.5f, 0.5f);
            btnRt.pivot = new Vector2(0.5f, 0.5f);
            btnRt.anchoredPosition = Vector2.zero;

            _homeOverlayPlayBtn = playBtn;
            TactileButtonPress press = playBtn.GetComponent<TactileButtonPress>();
            if (press != null) press.IdlePulse = true;

            _homePlayBtnText = playBtn.GetComponentInChildren<Text>();
            _homeOverlay = root.gameObject;
        }
    }
}
