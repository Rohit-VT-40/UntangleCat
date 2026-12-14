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

        public void UpdateStageHeader(int stageNumber, string stageName)
        {
            if (_sceneLevelTmpText != null)
            {
                _sceneLevelTmpText.text = $"Level {stageNumber:00}";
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
    }
}
