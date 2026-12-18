using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UntangleCat.Data;

namespace UntangleCat.UI
{
    /// <summary>
    /// Controls the single-Canvas scene UI: HomePage transition, MainPage header & hearts,
    /// BottomBar (Prev/Hint/Next), BlockedToast, OutOfLivesModal, and LevelCompleteModal.
    /// </summary>
    public class GameHUDController : MonoBehaviour
    {
        private static readonly Color DefaultStarGold = new Color(1.0f, 0.74f, 0.10f, 1f);
        private static readonly Color DefaultStarEmpty = new Color(0.84f, 0.81f, 0.78f, 1f);
        private static readonly Color DefaultHeartActive = Color.white;
        private static readonly Color DefaultHeartEmpty = new Color(0.52f, 0.48f, 0.46f, 0.45f);

        private GameSettings _settings;
        private Color StarGold => _settings != null ? _settings.starGoldColor : DefaultStarGold;
        private Color StarEmpty => _settings != null ? _settings.starEmptyColor : DefaultStarEmpty;
        private Color SceneHeartActive => _settings != null ? _settings.heartActiveColor : DefaultHeartActive;
        private Color SceneHeartEmpty => _settings != null ? _settings.heartEmptyColor : DefaultHeartEmpty;

        private static readonly WaitForSeconds ToastHoldWait = new WaitForSeconds(1.85f);
        private static readonly WaitForSeconds StarInitialWait = new WaitForSeconds(0.14f);
        private static readonly WaitForSeconds StarStepWait = new WaitForSeconds(0.08f);

        public event Action OnPrevClicked;
        public event Action OnHintClicked;
        public event Action OnNextClicked;
        public event Action OnRetryClicked;
        public event Action OnNextStageClicked;
        public event Action OnHomePlayClicked;
        public event Action<int> OnStageJumpSelected;
        public event Action<bool> OnLevelSelectVisibilityChanged;

        [Header("Scene Pages & Header")]
        [SerializeField] private GameObject _sceneHomePage;
        [SerializeField] private Button _scenePlayBtn;
        [SerializeField] private GameObject _sceneMainPage;
        [SerializeField] private TMP_Text _sceneLevelTmpText;
        [SerializeField] private List<Image> _sceneHeartIcons = new List<Image>();

        [Header("Bottom Bar")]
        [SerializeField] private Button _prevBtn;
        [SerializeField] private Button _hintBtn;
        [SerializeField] private Button _nextBtn;

        [Header("Toast")]
        [SerializeField] private RectTransform _toastRect;
        [SerializeField] private CanvasGroup _toastGroup;
        [SerializeField] private Text _toastText;

        [Header("Out Of Lives Modal")]
        [SerializeField] private GameObject _outOfLivesOverlay;
        [SerializeField] private RectTransform _outOfLivesCardRoot;
        [SerializeField] private Button _retryBtn;

        [Header("Level Complete Modal")]
        [SerializeField] private GameObject _levelCompleteOverlay;
        [SerializeField] private RectTransform _levelCompleteCardRoot;
        [SerializeField] private Text _winSubtitleText;
        [SerializeField] private Text _winMovesText;
        [SerializeField] private Text _winHeartsText;
        [SerializeField] private List<Image> _winStars = new List<Image>();
        [SerializeField] private Button _winReplayBtn;
        [SerializeField] private Button _winNextBtn;
        [SerializeField] private Text _winNextBtnText;

        private readonly Coroutine[] _heartCoroutines = new Coroutine[4];
        private int _lastLives = 3;
        private Coroutine _toastCoroutine;
        private Coroutine _starRevealCoroutine;
        private bool _homeTransitioning;
        private Coroutine _homeExitCoroutine;

        private struct LevelSelectCell
        {
            public int Stage;
            public GameObject Root;
            public Button Button;
            public Image Background;
            public TMP_Text NumberLabel;
            public TMP_Text SubLabel;
        }

        private int _currentStageNumber = 1;
        private Canvas _levelSelectCanvas;
        private RectTransform _levelSelectCardRoot;
        private RectTransform _levelSelectContent;
        private TMP_Text _levelSelectTitleTmp;
        private TMP_Text _levelSelectSubtitleTmp;
        private ScrollRect _levelSelectScrollRect;
        private Sprite _roundedPanelSprite;
        private Texture2D _roundedPanelTexture;
        private Coroutine _levelSelectPopCoroutine;
        private readonly List<LevelSelectCell> _levelSelectCells = new List<LevelSelectCell>(32);

        public bool IsLevelSelectOpen => _levelSelectCanvas != null && _levelSelectCanvas.gameObject.activeSelf;

        public int SceneHeartCount => _sceneHeartIcons.Count;

        public void Initialize(Camera mainCam, GameSettings settings = null)
        {
            _settings = settings;
            BindButtons();
        }

        private void BindButtons()
        {
            if (_scenePlayBtn != null)
            {
                _scenePlayBtn.onClick.RemoveListener(HandleScenePlayClicked);
                _scenePlayBtn.onClick.AddListener(HandleScenePlayClicked);
            }

            BindClick(_prevBtn, HandlePrevClicked);
            BindClick(_hintBtn, HandleHintClicked);
            BindClick(_nextBtn, HandleNextClicked);
            BindClick(_retryBtn, HandleRetryClicked);
            BindClick(_winReplayBtn, HandleRetryClicked);
            BindClick(_winNextBtn, HandleNextStageClicked);
            BindLevelHeaderTrigger();
        }

        private void BindLevelHeaderTrigger()
        {
            if (_sceneLevelTmpText == null) return;

            // Attach click trigger onto the pill Image parent if available so the entire pill is tappable
            Transform parent = _sceneLevelTmpText.transform.parent;
            Image pillImg = parent != null ? parent.GetComponent<Image>() : null;
            GameObject targetGo = pillImg != null ? pillImg.gameObject : _sceneLevelTmpText.gameObject;

            if (pillImg != null)
            {
                pillImg.raycastTarget = true;
                _sceneLevelTmpText.raycastTarget = false;
            }
            else
            {
                _sceneLevelTmpText.raycastTarget = true;
            }

            Button btn = targetGo.GetComponent<Button>();
            if (btn == null) btn = targetGo.AddComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;
            btn.targetGraphic = pillImg != null ? (Graphic)pillImg : _sceneLevelTmpText;

            if (targetGo.GetComponent<TactileButtonPress>() == null)
            {
                targetGo.AddComponent<TactileButtonPress>();
            }

            btn.onClick.RemoveListener(HandleLevelHeaderClicked);
            btn.onClick.AddListener(HandleLevelHeaderClicked);
        }

        private static void BindClick(Button btn, UnityEngine.Events.UnityAction action)
        {
            if (btn == null) return;
            btn.onClick.RemoveListener(action);
            btn.onClick.AddListener(action);
        }

        private void HandleScenePlayClicked()
        {
            if (_homeTransitioning) return;
            OnHomePlayClicked?.Invoke();
        }

        private void HandlePrevClicked() => OnPrevClicked?.Invoke();
        private void HandleHintClicked() => OnHintClicked?.Invoke();
        private void HandleNextClicked() => OnNextClicked?.Invoke();
        private void HandleRetryClicked() => OnRetryClicked?.Invoke();
        private void HandleNextStageClicked() => OnNextStageClicked?.Invoke();
        private void HandleLevelHeaderClicked() => ShowLevelSelect(!IsLevelSelectOpen);

        public void UpdateStageHeader(int stageNumber, string stageName)
        {
            _currentStageNumber = Mathf.Max(1, stageNumber);
            if (_sceneLevelTmpText != null)
            {
                _sceneLevelTmpText.text = $"Level {stageNumber:00}";
            }
        }

        public void ShowLevelSelect(bool visible)
        {
            if (_levelSelectPopCoroutine != null)
            {
                StopCoroutine(_levelSelectPopCoroutine);
                _levelSelectPopCoroutine = null;
            }
            if (!visible)
            {
                if (_levelSelectCanvas != null && _levelSelectCanvas.gameObject.activeSelf)
                {
                    _levelSelectCanvas.gameObject.SetActive(false);
                    OnLevelSelectVisibilityChanged?.Invoke(false);
                }
                return;
            }

            EnsureLevelSelectCanvas();
            PopulateLevelSelectGrid();
            bool wasOpen = _levelSelectCanvas.gameObject.activeSelf;
            _levelSelectCanvas.gameObject.SetActive(true);
            if (_levelSelectCardRoot != null)
            {
                _levelSelectPopCoroutine = StartCoroutine(ModalPopRoutine(_levelSelectCardRoot));
            }
            if (!wasOpen)
            {
                OnLevelSelectVisibilityChanged?.Invoke(true);
            }
        }

        public void UpdateLives(int currentLives, int maxLives)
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
        }

        public void SetActionStates(bool canPrev, bool canNext, bool canInteract)
        {
            if (_prevBtn != null) _prevBtn.interactable = canInteract && canPrev;
            if (_hintBtn != null) _hintBtn.interactable = canInteract;
            if (_nextBtn != null) _nextBtn.interactable = canInteract && canNext;
        }

        public void ShowToast(string message)
        {
            if (_toastRect == null) return;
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
            int livesLeft = 3,
            int maxLives = 3,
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

            if (_winSubtitleText != null) _winSubtitleText.text = $"LEVEL {stageNumber} CLEARED!";
            if (_winMovesText != null) _winMovesText.text = moves.ToString();
            if (_winHeartsText != null) _winHeartsText.text = $"{livesLeft} / {maxLives}";
            for (int i = 0; i < _winStars.Count; i++)
            {
                _winStars[i].color = StarEmpty;
                _winStars[i].transform.localScale = Vector3.one * 0.82f;
            }

            bool hasNext = stageNumber < LevelCatalog.TotalStages;
            if (_winNextBtnText != null) _winNextBtnText.text = hasNext ? "Next Level" : "Play Again";

            _starRevealCoroutine = StartCoroutine(StarRevealRoutine(earnedStars, onStarRevealed));
        }

        public void ShowHomePage(bool visible, int levelNumber)
        {
            if (visible) ShowLevelSelect(false);
            if (_homeExitCoroutine != null)
            {
                StopCoroutine(_homeExitCoroutine);
                _homeExitCoroutine = null;
            }
            _homeTransitioning = false;

            if (_sceneHomePage != null)
            {
                _sceneHomePage.SetActive(visible);
                ResetHomeVisual(_sceneHomePage, _scenePlayBtn);
            }
            if (_sceneMainPage != null)
            {
                _sceneMainPage.SetActive(!visible);
            }
        }

        public void PlayHomeExitTransition(Action onComplete)
        {
            if (_homeTransitioning) return;
            _homeTransitioning = true;

            if (_sceneHomePage == null)
            {
                _homeTransitioning = false;
                onComplete?.Invoke();
                return;
            }

            if (_homeExitCoroutine != null)
            {
                StopCoroutine(_homeExitCoroutine);
            }
            _homeExitCoroutine = StartCoroutine(HomeExitRoutine(_sceneHomePage, _scenePlayBtn, onComplete));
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
                    btn.transform.localScale = new Vector3(s, s, s);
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
                    btn.transform.localScale = new Vector3(s, s, s);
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
                float ps = Mathf.Lerp(1f, 1.05f, ease);
                page.transform.localScale = new Vector3(ps, ps, ps);
                yield return null;
            }

            _homeExitCoroutine = null;
            _homeTransitioning = false;
            onComplete?.Invoke();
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
                cardRoot.localScale = new Vector3(s, s, s);
                yield return null;
            }
            cardRoot.localScale = Vector3.one;
        }

        private IEnumerator ToastRoutine(string message)
        {
            _toastText.text = message;
            _toastRect.gameObject.SetActive(true);

            Vector2 hiddenPos = new Vector2(0f, -96f);
            Vector2 shownPos = new Vector2(0f, -126f);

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
            yield return ToastHoldWait;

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
                heart.transform.localScale = new Vector3(pop, pop, pop);
                heart.transform.localRotation = Quaternion.Euler(0f, 0f, rot);
                heart.color = Color.Lerp(SceneHeartActive, SceneHeartEmpty, u);
                yield return null;
            }
            heart.color = SceneHeartEmpty;
            heart.transform.localScale = new Vector3(0.80f, 0.80f, 0.80f);
            heart.transform.localRotation = Quaternion.identity;
        }

        private IEnumerator StarRevealRoutine(int earnedStars, Action<int> onStarRevealed)
        {
            yield return StarInitialWait;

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
                    star.transform.localScale = new Vector3(s, s, s);
                    yield return null;
                }

                star.transform.localScale = new Vector3(1.08f, 1.08f, 1.08f);
                yield return StarStepWait;
            }

            _starRevealCoroutine = null;
        }

        private void EnsureLevelSelectCanvas()
        {
            if (_levelSelectCanvas != null) return;

            Canvas rootCanvas = _sceneMainPage != null ? _sceneMainPage.GetComponentInParent<Canvas>(true) : GetComponentInParent<Canvas>(true);
            if (rootCanvas != null && !rootCanvas.isRootCanvas) rootCanvas = rootCanvas.rootCanvas;

            var canvasGo = new GameObject("LevelSelectCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            if (rootCanvas != null)
            {
                canvasGo.transform.SetParent(rootCanvas.transform, false);
                var rt = (RectTransform)canvasGo.transform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
            else
            {
                canvasGo.transform.SetParent(transform, false);
                var scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1080f, 1920f);
                scaler.matchWidthOrHeight = 0.5f;
            }

            _levelSelectCanvas = canvasGo.GetComponent<Canvas>();
            if (rootCanvas != null)
            {
                _levelSelectCanvas.overrideSorting = true;
                _levelSelectCanvas.sortingOrder = rootCanvas.sortingOrder + 150;
            }
            else
            {
                _levelSelectCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _levelSelectCanvas.sortingOrder = 150;
            }

            if (_roundedPanelSprite == null)
            {
                _roundedPanelSprite = CreateRoundedPanelSprite(40, 12, out _roundedPanelTexture);
            }

            // Dimmed backdrop (click outside card to close)
            var backdropGo = CreateUIChild("Backdrop", canvasGo.transform);
            StretchFull((RectTransform)backdropGo.transform);
            var backdropImg = backdropGo.AddComponent<Image>();
            backdropImg.color = new Color(0.10f, 0.06f, 0.03f, 0.72f);
            backdropImg.raycastTarget = true;
            var backdropBtn = backdropGo.AddComponent<Button>();
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(() => ShowLevelSelect(false));

            // Cozy Card Container
            var cardGo = CreateUIChild("Card", canvasGo.transform);
            _levelSelectCardRoot = (RectTransform)cardGo.transform;
            _levelSelectCardRoot.anchorMin = new Vector2(0.5f, 0.5f);
            _levelSelectCardRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _levelSelectCardRoot.sizeDelta = new Vector2(900f, 1260f);
            var cardImg = cardGo.AddComponent<Image>();
            cardImg.sprite = _roundedPanelSprite;
            cardImg.type = Image.Type.Sliced;
            cardImg.color = new Color(0.99f, 0.96f, 0.90f, 1f);
            cardImg.raycastTarget = true;

            // Header bar
            var headerGo = CreateUIChild("Header", _levelSelectCardRoot);
            var headerRt = (RectTransform)headerGo.transform;
            headerRt.anchorMin = new Vector2(0f, 1f);
            headerRt.anchorMax = new Vector2(1f, 1f);
            headerRt.pivot = new Vector2(0.5f, 1f);
            headerRt.anchoredPosition = Vector2.zero;
            headerRt.sizeDelta = new Vector2(0f, 148f);

            var titleGo = CreateUIChild("Title", headerRt);
            var titleRt = (RectTransform)titleGo.transform;
            titleRt.anchorMin = new Vector2(0f, 0.42f);
            titleRt.anchorMax = new Vector2(1f, 1f);
            titleRt.offsetMin = new Vector2(36f, 0f);
            titleRt.offsetMax = new Vector2(-120f, -14f);
            _levelSelectTitleTmp = CreateTmpLabel(titleGo, "ALL LEVELS", 42f, FontStyles.Bold, new Color(0.24f, 0.14f, 0.08f, 1f), TextAlignmentOptions.Left);

            var subGo = CreateUIChild("Subtitle", headerRt);
            var subRt = (RectTransform)subGo.transform;
            subRt.anchorMin = new Vector2(0f, 0f);
            subRt.anchorMax = new Vector2(1f, 0.48f);
            subRt.offsetMin = new Vector2(36f, 10f);
            subRt.offsetMax = new Vector2(-120f, 0f);
            _levelSelectSubtitleTmp = CreateTmpLabel(subGo, "Tap any level to play", 24f, FontStyles.Normal, new Color(0.52f, 0.37f, 0.25f, 1f), TextAlignmentOptions.Left);

            // Close button top-right
            var closeGo = CreateUIChild("CloseBtn", headerRt);
            var closeRt = (RectTransform)closeGo.transform;
            closeRt.anchorMin = new Vector2(1f, 0.5f);
            closeRt.anchorMax = new Vector2(1f, 0.5f);
            closeRt.pivot = new Vector2(1f, 0.5f);
            closeRt.anchoredPosition = new Vector2(-28f, 0f);
            closeRt.sizeDelta = new Vector2(82f, 82f);
            var closeImg = closeGo.AddComponent<Image>();
            closeImg.sprite = _roundedPanelSprite;
            closeImg.type = Image.Type.Sliced;
            closeImg.color = new Color(0.92f, 0.35f, 0.35f, 1f);
            var closeBtn = closeGo.AddComponent<Button>();
            closeBtn.targetGraphic = closeImg;
            closeGo.AddComponent<TactileButtonPress>();
            closeBtn.onClick.AddListener(() => ShowLevelSelect(false));
            var closeTxtGo = CreateUIChild("X", closeRt);
            StretchFull((RectTransform)closeTxtGo.transform);
            CreateTmpLabel(closeTxtGo, "X", 38f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);

            // Divider line
            var divGo = CreateUIChild("Divider", _levelSelectCardRoot);
            var divRt = (RectTransform)divGo.transform;
            divRt.anchorMin = new Vector2(0f, 1f);
            divRt.anchorMax = new Vector2(1f, 1f);
            divRt.pivot = new Vector2(0.5f, 1f);
            divRt.anchoredPosition = new Vector2(0f, -148f);
            divRt.sizeDelta = new Vector2(-48f, 3f);
            var divImg = divGo.AddComponent<Image>();
            divImg.color = new Color(0.88f, 0.80f, 0.69f, 1f);
            divImg.raycastTarget = false;

            // ScrollRect container
            var scrollGo = CreateUIChild("Scroll", _levelSelectCardRoot);
            var scrollRt = (RectTransform)scrollGo.transform;
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(20f, 24f);
            scrollRt.offsetMax = new Vector2(-20f, -162f);
            _levelSelectScrollRect = scrollGo.AddComponent<ScrollRect>();
            _levelSelectScrollRect.horizontal = false;
            _levelSelectScrollRect.vertical = true;
            _levelSelectScrollRect.movementType = ScrollRect.MovementType.Elastic;
            _levelSelectScrollRect.scrollSensitivity = 36f;

            var viewportGo = CreateUIChild("Viewport", scrollRt);
            var viewportRt = (RectTransform)viewportGo.transform;
            StretchFull(viewportRt);
            viewportGo.AddComponent<RectMask2D>();
            var vpImg = viewportGo.AddComponent<Image>();
            vpImg.color = new Color(1f, 1f, 1f, 0.005f);
            vpImg.raycastTarget = true;
            _levelSelectScrollRect.viewport = viewportRt;

            var contentGo = CreateUIChild("Content", viewportRt);
            _levelSelectContent = (RectTransform)contentGo.transform;
            _levelSelectContent.anchorMin = new Vector2(0f, 1f);
            _levelSelectContent.anchorMax = new Vector2(1f, 1f);
            _levelSelectContent.pivot = new Vector2(0.5f, 1f);
            _levelSelectContent.anchoredPosition = Vector2.zero;
            _levelSelectContent.sizeDelta = new Vector2(0f, 0f);

            var grid = contentGo.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(182f, 134f);
            grid.spacing = new Vector2(20f, 20f);
            grid.padding = new RectOffset(28, 28, 18, 26);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;
            grid.childAlignment = TextAnchor.UpperCenter;

            var fitter = contentGo.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _levelSelectScrollRect.content = _levelSelectContent;
            canvasGo.SetActive(false);
        }

        private void PopulateLevelSelectGrid()
        {
            int total = Mathf.Max(1, LevelCatalog.TotalStages);
            string dbName = LevelCatalog.ActiveDatabase != null ? LevelCatalog.ActiveDatabase.DisplayName : "Levels";
            if (_levelSelectTitleTmp != null)
            {
                _levelSelectTitleTmp.text = $"LEVELS (1 - {total})";
            }
            if (_levelSelectSubtitleTmp != null)
            {
                _levelSelectSubtitleTmp.text = $"{dbName}  •  Current: #{_currentStageNumber}";
            }

            while (_levelSelectCells.Count < total)
            {
                int stageIdx = _levelSelectCells.Count + 1;
                _levelSelectCells.Add(CreateLevelSelectCell(stageIdx));
            }

            Color activeBg = new Color(0.96f, 0.62f, 0.08f, 1f);
            Color normalBg = new Color(0.93f, 0.87f, 0.77f, 1f);
            Color activeTxt = Color.white;
            Color normalTxt = new Color(0.24f, 0.14f, 0.08f, 1f);

            for (int i = 0; i < _levelSelectCells.Count; i++)
            {
                LevelSelectCell cell = _levelSelectCells[i];
                bool inRange = i < total;
                cell.Root.SetActive(inRange);
                if (!inRange) continue;

                bool isCurrent = cell.Stage == _currentStageNumber;
                cell.Background.color = isCurrent ? activeBg : normalBg;
                cell.NumberLabel.color = isCurrent ? activeTxt : normalTxt;
                cell.SubLabel.text = isCurrent ? "CURRENT" : "PLAY";
                cell.SubLabel.color = isCurrent ? new Color(1f, 0.96f, 0.84f, 0.95f) : new Color(0.52f, 0.37f, 0.25f, 0.82f);
            }

            if (_levelSelectScrollRect != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_levelSelectContent);
                int rows = Mathf.CeilToInt(total / 4f);
                if (rows > 1)
                {
                    int curRow = (_currentStageNumber - 1) / 4;
                    float normY = 1f - Mathf.Clamp01((float)curRow / (rows - 1));
                    _levelSelectScrollRect.verticalNormalizedPosition = normY;
                }
                else
                {
                    _levelSelectScrollRect.verticalNormalizedPosition = 1f;
                }
            }
        }

        private LevelSelectCell CreateLevelSelectCell(int stageNumber)
        {
            var go = CreateUIChild($"LevelBtn_{stageNumber:00}", _levelSelectContent);
            var bg = go.AddComponent<Image>();
            bg.sprite = _roundedPanelSprite;
            bg.type = Image.Type.Sliced;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = bg;
            go.AddComponent<TactileButtonPress>();
            int capturedStage = stageNumber;
            btn.onClick.AddListener(() =>
            {
                ShowLevelSelect(false);
                OnStageJumpSelected?.Invoke(capturedStage);
            });

            var numGo = CreateUIChild("Num", go.transform);
            var numRt = (RectTransform)numGo.transform;
            numRt.anchorMin = new Vector2(0f, 0.32f);
            numRt.anchorMax = new Vector2(1f, 1f);
            numRt.offsetMin = Vector2.zero;
            numRt.offsetMax = new Vector2(0f, -6f);
            TMP_Text numTmp = CreateTmpLabel(numGo, stageNumber.ToString("00"), 44f, FontStyles.Bold, new Color(0.24f, 0.14f, 0.08f, 1f), TextAlignmentOptions.Center);

            var subGo = CreateUIChild("Tag", go.transform);
            var subRt = (RectTransform)subGo.transform;
            subRt.anchorMin = new Vector2(0f, 0f);
            subRt.anchorMax = new Vector2(1f, 0.36f);
            subRt.offsetMin = new Vector2(0f, 8f);
            subRt.offsetMax = Vector2.zero;
            TMP_Text subTmp = CreateTmpLabel(subGo, "PLAY", 18f, FontStyles.Bold, new Color(0.52f, 0.37f, 0.25f, 0.85f), TextAlignmentOptions.Center);

            return new LevelSelectCell
            {
                Stage = stageNumber,
                Root = go,
                Button = btn,
                Background = bg,
                NumberLabel = numTmp,
                SubLabel = subTmp
            };
        }

        private TMP_Text CreateTmpLabel(GameObject go, string text, float fontSize, FontStyles style, Color color, TextAlignmentOptions align)
        {
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (_sceneLevelTmpText != null && _sceneLevelTmpText.font != null)
            {
                tmp.font = _sceneLevelTmpText.font;
            }
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static GameObject CreateUIChild(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Sprite CreateRoundedPanelSprite(int size, int radius, out Texture2D tex)
        {
            tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var cols = new Color32[size * size];
            float r = radius;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x < r ? (r - x - 0.5f) : (x >= size - r ? (x - (size - r) + 0.5f) : 0f);
                    float dy = y < r ? (r - y - 0.5f) : (y >= size - r ? (y - (size - r) + 0.5f) : 0f);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    byte alpha = dist <= r ? (byte)Mathf.Clamp(Mathf.RoundToInt((r - dist + 0.5f) * 255f), 0, 255) : (byte)0;
                    cols[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        }

        private void OnDestroy()
        {
            if (_roundedPanelSprite != null) Destroy(_roundedPanelSprite);
            if (_roundedPanelTexture != null) Destroy(_roundedPanelTexture);
        }
    }
}
