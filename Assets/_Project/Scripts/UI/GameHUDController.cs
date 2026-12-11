using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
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
        private static readonly Color HeartActive = new Color(0.96f, 0.28f, 0.42f, 1f);
        private static readonly Color HeartEmpty = new Color(0.86f, 0.82f, 0.80f, 1f);
        private static readonly Color StarGold = new Color(1.0f, 0.74f, 0.10f, 1f);
        private static readonly Color StarEmpty = new Color(0.84f, 0.81f, 0.78f, 1f);

        public event Action OnUndoClicked;
        public event Action OnHintClicked;
        public event Action OnResetClicked;
        public event Action OnRetryClicked;
        public event Action OnNextStageClicked;
        public event Action OnSoundToggled;
        public event Action<int> OnStageSelected;

        private Text _stagePillText;
        private Text _yarnsLeftText;
        private Text _soundBtnText;
        private readonly List<Image> _heartIcons = new List<Image>();
        private readonly Coroutine[] _heartCoroutines = new Coroutine[4];
        private int _lastLives = 4;

        private Button _undoBtn;
        private Button _hintBtn;
        private Button _resetBtn;

        private RectTransform _toastRect;
        private CanvasGroup _toastGroup;
        private Text _toastText;
        private Coroutine _toastCoroutine;
        private Coroutine _starRevealCoroutine;

        private GameObject _outOfLivesOverlay;
        private GameObject _levelCompleteOverlay;
        private Text _winSubtitleText;
        private Text _winMovesText;
        private Text _winHeartsText;
        private readonly List<Image> _winStars = new List<Image>();
        private Button _winNextBtn;
        private Text _winNextBtnText;

        private GameObject _stageSelectOverlay;
        private Text _totalStarsText;
        private readonly List<StageCardRefs> _stageCards = new List<StageCardRefs>();

        private class StageCardRefs
        {
            public int StageNumber;
            public Button Btn;
            public Image Face;
            public Image Border;
            public Text NumText;
            public Text NameText;
            public GameObject StarsRow;
            public Image[] Stars;
            public Image LockIcon;
        }

        public void Initialize(Camera mainCam)
        {
            BuildMainUICanvas();
        }

        public void UpdateStageHeader(int stageNumber, string stageName)
        {
            if (_stagePillText != null)
            {
                _stagePillText.text = $"#{stageNumber}  {stageName}";
            }
        }

        public void UpdateYarnsLeft(int remaining, int total)
        {
            if (_yarnsLeftText != null)
            {
                _yarnsLeftText.text = $"{remaining} / {total}";
            }
        }

        public void UpdateLives(int currentLives, int maxLives)
        {
            for (int i = 0; i < _heartIcons.Count; i++)
            {
                bool alive = i < currentLives;
                bool justLost = !alive && i < _lastLives;
                if (justLost)
                {
                    if (i < _heartCoroutines.Length && _heartCoroutines[i] != null)
                    {
                        StopCoroutine(_heartCoroutines[i]);
                    }
                    Coroutine c = StartCoroutine(HeartLoseRoutine(_heartIcons[i]));
                    if (i < _heartCoroutines.Length) _heartCoroutines[i] = c;
                }
                else
                {
                    if (i < _heartCoroutines.Length && _heartCoroutines[i] != null)
                    {
                        StopCoroutine(_heartCoroutines[i]);
                        _heartCoroutines[i] = null;
                    }
                    _heartIcons[i].color = alive ? HeartActive : HeartEmpty;
                    _heartIcons[i].transform.localScale = Vector3.one * (alive ? 1f : 0.82f);
                    _heartIcons[i].transform.localRotation = Quaternion.identity;
                }
            }
            _lastLives = currentLives;
        }

        public void SetActionStates(bool canUndo, bool canInteract)
        {
            if (_undoBtn != null) _undoBtn.interactable = canInteract && canUndo;
            if (_hintBtn != null) _hintBtn.interactable = canInteract;
            if (_resetBtn != null) _resetBtn.interactable = canInteract;
        }

        public void RefreshSoundButton(bool soundOn)
        {
            if (_soundBtnText != null)
            {
                _soundBtnText.text = soundOn ? "Sound: ON" : "Sound: OFF";
            }
        }

        public void ShowToast(string message)
        {
            if (_toastCoroutine != null) StopCoroutine(_toastCoroutine);
            _toastCoroutine = StartCoroutine(ToastRoutine(message));
        }

        public void ShowOutOfLivesModal(bool visible)
        {
            if (_outOfLivesOverlay != null) _outOfLivesOverlay.SetActive(visible);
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

            _winSubtitleText.text = $"LEVEL {stageNumber} / {LevelCatalog.TotalStages} CLEARED!  •  {stageName}";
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

        public void OpenStageSelect(int currentStage)
        {
            if (_stageSelectOverlay == null) return;
            RefreshStageGrid(currentStage);
            _stageSelectOverlay.SetActive(true);
        }

        public void CloseStageSelect()
        {
            if (_stageSelectOverlay != null) _stageSelectOverlay.SetActive(false);
        }

        private void BuildMainUICanvas()
        {
            var canvasGo = new GameObject("UICanvas");
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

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
            BuildStageSelectModal(canvasGo.transform);
        }

        private void BuildTopBar(Transform parent)
        {
            var topBar = UIHelpers.CreateRect("TopBar", parent);
            topBar.anchorMin = new Vector2(0f, 1f);
            topBar.anchorMax = new Vector2(1f, 1f);
            topBar.pivot = new Vector2(0.5f, 1f);
            topBar.anchoredPosition = new Vector2(0f, -14f);
            topBar.sizeDelta = new Vector2(-36f, 56f);

            // Left: Stage Pill Button
            Button stageBtn = UIHelpers.CreateTactileButton(
                "StagePill",
                topBar,
                "#1  First Yarn",
                CardWhite,
                CardLip,
                InkDark,
                new Vector2(214f, 46f),
                18,
                () => OpenStageSelect(GameManager.CurrentStageStatic));
            var stageRt = stageBtn.GetComponent<RectTransform>();
            stageRt.anchorMin = new Vector2(0f, 0.5f);
            stageRt.anchorMax = new Vector2(0f, 0.5f);
            stageRt.pivot = new Vector2(0f, 0.5f);
            stageRt.anchoredPosition = Vector2.zero;
            _stagePillText = stageBtn.GetComponentInChildren<Text>();

            // Yarns Left Pill
            var yarnsCard = UIHelpers.CreateShadowedCard("YarnsLeftCard", topBar, CardWhite, CardLip, 4f);
            var yarnsRoot = yarnsCard.transform.parent.GetComponent<RectTransform>();
            yarnsRoot.anchorMin = new Vector2(0f, 0.5f);
            yarnsRoot.anchorMax = new Vector2(0f, 0.5f);
            yarnsRoot.pivot = new Vector2(0f, 0.5f);
            yarnsRoot.sizeDelta = new Vector2(88f, 44f);
            yarnsRoot.anchoredPosition = new Vector2(224f, 0f);
            _yarnsLeftText = UIHelpers.CreateText("YarnsLeft", yarnsCard.transform, "0 / 0", 17, InkDark);
            UIHelpers.StretchFill(_yarnsLeftText.rectTransform, 6f);

            // Center: 4 Hearts Pill
            var livesCard = UIHelpers.CreateShadowedCard("LivesCard", topBar, CardWhite, CardLip, 4f);
            var livesRoot = livesCard.transform.parent.GetComponent<RectTransform>();
            livesRoot.anchorMin = new Vector2(0.5f, 0.5f);
            livesRoot.anchorMax = new Vector2(0.5f, 0.5f);
            livesRoot.sizeDelta = new Vector2(158f, 44f);
            livesRoot.anchoredPosition = Vector2.zero;

            var hlg = livesCard.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 8f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            _heartIcons.Clear();
            for (int i = 0; i < 4; i++)
            {
                Image heart = UIHelpers.CreateIcon($"Heart_{i}", livesCard.transform, SpriteLibrary.HeartFilled, HeartActive, new Vector2(22f, 22f));
                _heartIcons.Add(heart);
            }

            // Right: Levels & Sound Buttons
            var rightGroup = UIHelpers.CreateRect("RightButtons", topBar);
            rightGroup.anchorMin = new Vector2(1f, 0.5f);
            rightGroup.anchorMax = new Vector2(1f, 0.5f);
            rightGroup.pivot = new Vector2(1f, 0.5f);
            rightGroup.sizeDelta = new Vector2(214f, 48f);
            rightGroup.anchoredPosition = Vector2.zero;

            var rightLayout = rightGroup.gameObject.AddComponent<HorizontalLayoutGroup>();
            rightLayout.childAlignment = TextAnchor.MiddleRight;
            rightLayout.spacing = 10f;
            rightLayout.childControlWidth = false;
            rightLayout.childControlHeight = false;

            Button soundBtn = UIHelpers.CreateTactileButton(
                "SoundBtn",
                rightGroup,
                "Sound: ON",
                CardWhite,
                CardLip,
                InkDark,
                new Vector2(106f, 44f),
                16,
                () => OnSoundToggled?.Invoke());
            _soundBtnText = soundBtn.GetComponentInChildren<Text>();

            UIHelpers.CreateTactileButton(
                "LevelsBtn",
                rightGroup,
                "Levels",
                CardWhite,
                CardLip,
                InkDark,
                new Vector2(92f, 44f),
                17,
                () => OpenStageSelect(GameManager.CurrentStageStatic));
        }

        private void BuildToast(Transform parent)
        {
            var toastPanel = UIHelpers.CreateRoundedPanel("BlockedToast", parent, new Color(0.14f, 0.10f, 0.09f, 0.96f), false);
            _toastRect = toastPanel.rectTransform;
            _toastRect.anchorMin = new Vector2(0.5f, 1f);
            _toastRect.anchorMax = new Vector2(0.5f, 1f);
            _toastRect.pivot = new Vector2(0.5f, 1f);
            _toastRect.sizeDelta = new Vector2(540f, 48f);
            _toastRect.anchoredPosition = new Vector2(0f, -76f);

            _toastGroup = toastPanel.gameObject.AddComponent<CanvasGroup>();
            _toastGroup.alpha = 0f;
            _toastGroup.blocksRaycasts = false;

            var layout = toastPanel.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(20, 20, 8, 8);
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;

            UIHelpers.CreateIcon("CatWarnIcon", _toastRect, SpriteLibrary.CatBase, new Color(1f, 0.72f, 0.25f), new Vector2(26f, 26f));
            _toastText = UIHelpers.CreateText(
                "ToastLabel",
                _toastRect,
                "Blocked! Another kitty is sitting on that yarn!",
                19,
                Color.white,
                FontStyle.Bold,
                TextAnchor.MiddleCenter);
            _toastText.rectTransform.sizeDelta = new Vector2(455f, 34f);

            _toastRect.gameObject.SetActive(false);
        }

        private void BuildBottomBar(Transform parent)
        {
            var bar = UIHelpers.CreateRect("BottomBar", parent);
            bar.anchorMin = new Vector2(0.5f, 0f);
            bar.anchorMax = new Vector2(0.5f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.anchoredPosition = new Vector2(0f, 22f);
            bar.sizeDelta = new Vector2(460f, 58f);

            var layout = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 18f;
            layout.childControlWidth = false;
            layout.childControlHeight = false;

            _undoBtn = UIHelpers.CreateTactileButton(
                "UndoBtn",
                bar,
                "Undo",
                CardWhite,
                CardLip,
                InkDark,
                new Vector2(132f, 52f),
                20,
                () => OnUndoClicked?.Invoke());

            _hintBtn = UIHelpers.CreateTactileButton(
                "HintBtn",
                bar,
                "Hint",
                AccentAmber,
                AccentAmberDark,
                Color.white,
                new Vector2(142f, 52f),
                21,
                () => OnHintClicked?.Invoke());

            _resetBtn = UIHelpers.CreateTactileButton(
                "ResetBtn",
                bar,
                "Reset",
                CardWhite,
                CardLip,
                InkDark,
                new Vector2(132f, 52f),
                20,
                () => OnResetClicked?.Invoke());
        }

        private void BuildOutOfLivesModal(Transform parent)
        {
            _outOfLivesOverlay = CreateModalBackdrop("OutOfLivesModal", parent, out RectTransform cardBody);
            var cardRoot = cardBody.transform.parent.GetComponent<RectTransform>();
            cardRoot.sizeDelta = new Vector2(460f, 320f);

            var vlg = cardBody.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(32, 32, 28, 28);
            vlg.spacing = 14f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;

            // Cute cat + yarn emblem
            var emblem = UIHelpers.CreateRect("Emblem", cardBody.transform);
            emblem.sizeDelta = new Vector2(120f, 64f);
            var catIcon = UIHelpers.CreateIcon("Cat", emblem, SpriteLibrary.CatBase, new Color(0.98f, 0.72f, 0.20f), new Vector2(58f, 58f));
            catIcon.rectTransform.anchoredPosition = new Vector2(-24f, 0f);
            UIHelpers.CreateIcon("CatFace", catIcon.rectTransform, SpriteLibrary.CatFaceOverlay, Color.white, new Vector2(58f, 58f));
            UIHelpers.CreateIcon("CatEyes", catIcon.rectTransform, SpriteLibrary.CatEyesDizzy, Color.white, new Vector2(58f, 58f));

            var heartIcon = UIHelpers.CreateIcon("Heart", emblem, SpriteLibrary.HeartFilled, HeartEmpty, new Vector2(44f, 44f));
            heartIcon.rectTransform.anchoredPosition = new Vector2(26f, -2f);

            var title = UIHelpers.CreateText("Title", cardBody.transform, "Out of Lives!", 30, InkDark);
            title.rectTransform.sizeDelta = new Vector2(380f, 40f);

            var sub = UIHelpers.CreateText(
                "Subtitle",
                cardBody.transform,
                "Another kitty was sitting on that yarn strand! Clear the blocking cats first so the yarn slides freely.",
                17,
                InkMuted,
                FontStyle.Normal);
            sub.rectTransform.sizeDelta = new Vector2(380f, 56f);

            var btnRow = UIHelpers.CreateRect("Buttons", cardBody.transform);
            btnRow.sizeDelta = new Vector2(360f, 58f);
            var hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 16f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            UIHelpers.CreateTactileButton(
                "LevelsBtn",
                btnRow,
                "Levels",
                new Color(0.92f, 0.90f, 0.88f),
                new Color(0.78f, 0.74f, 0.70f),
                InkDark,
                new Vector2(154f, 50f),
                20,
                () =>
                {
                    ShowOutOfLivesModal(false);
                    OpenStageSelect(GameManager.CurrentStageStatic);
                });

            UIHelpers.CreateTactileButton(
                "RetryBtn",
                btnRow,
                "Retry Level",
                AccentAmber,
                AccentAmberDark,
                Color.white,
                new Vector2(174f, 50f),
                20,
                () => OnRetryClicked?.Invoke());

            _outOfLivesOverlay.SetActive(false);
        }

        private void BuildLevelCompleteModal(Transform parent)
        {
            _levelCompleteOverlay = CreateModalBackdrop("LevelCompleteModal", parent, out RectTransform cardBody);
            var cardRoot = cardBody.transform.parent.GetComponent<RectTransform>();
            cardRoot.sizeDelta = new Vector2(490f, 396f);

            var vlg = cardBody.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(32, 32, 24, 24);
            vlg.spacing = 12f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;

            _winSubtitleText = UIHelpers.CreateText("Sub", cardBody.transform, "LEVEL 1 / 30 CLEARED!", 15, InkMuted, FontStyle.Bold);
            _winSubtitleText.rectTransform.sizeDelta = new Vector2(410f, 24f);

            var title = UIHelpers.CreateText("Title", cardBody.transform, "Purr-fectly Untangled!", 29, InkDark);
            title.rectTransform.sizeDelta = new Vector2(410f, 38f);

            var starsRow = UIHelpers.CreateRect("StarsRow", cardBody.transform);
            starsRow.sizeDelta = new Vector2(240f, 60f);
            var starLayout = starsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            starLayout.spacing = 16f;
            starLayout.childAlignment = TextAnchor.MiddleCenter;
            starLayout.childControlWidth = false;
            starLayout.childControlHeight = false;

            _winStars.Clear();
            for (int i = 0; i < 3; i++)
            {
                Image s = UIHelpers.CreateIcon($"Star_{i}", starsRow, SpriteLibrary.StarFilled, StarGold, new Vector2(52f, 52f));
                _winStars.Add(s);
            }

            // Stats Row (MOVES / HEARTS LEFT)
            var statsRow = UIHelpers.CreateRect("StatsRow", cardBody.transform);
            statsRow.sizeDelta = new Vector2(360f, 68f);
            var statsLayout = statsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            statsLayout.spacing = 14f;
            statsLayout.childAlignment = TextAnchor.MiddleCenter;
            statsLayout.childControlWidth = false;
            statsLayout.childControlHeight = false;

            _winMovesText = CreateStatBox(statsRow, "MOVES", "0");
            _winHeartsText = CreateStatBox(statsRow, "HEARTS LEFT", "4 / 4");

            var btnRow = UIHelpers.CreateRect("Buttons", cardBody.transform);
            btnRow.sizeDelta = new Vector2(410f, 56f);
            var hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            UIHelpers.CreateTactileButton(
                "LevelsBtn",
                btnRow,
                "Levels",
                new Color(0.92f, 0.90f, 0.88f),
                new Color(0.78f, 0.74f, 0.70f),
                InkDark,
                new Vector2(114f, 50f),
                19,
                () =>
                {
                    ShowLevelCompleteModal(false, 1, string.Empty, 0);
                    OpenStageSelect(GameManager.CurrentStageStatic);
                });

            UIHelpers.CreateTactileButton(
                "ReplayBtn",
                btnRow,
                "Replay",
                CardWhite,
                CardLip,
                InkDark,
                new Vector2(114f, 50f),
                19,
                () => OnRetryClicked?.Invoke());

            _winNextBtn = UIHelpers.CreateTactileButton(
                "NextBtn",
                btnRow,
                "Next Level",
                AccentAmber,
                AccentAmberDark,
                Color.white,
                new Vector2(154f, 50f),
                19,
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

        private void BuildStageSelectModal(Transform parent)
        {
            _stageSelectOverlay = CreateModalBackdrop("StageSelectModal", parent, out RectTransform cardBody);
            var cardRoot = cardBody.transform.parent.GetComponent<RectTransform>();
            cardRoot.sizeDelta = new Vector2(880f, 580f);

            // Header
            var header = UIHelpers.CreateRect("Header", cardBody);
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.anchoredPosition = new Vector2(0f, -14f);
            header.sizeDelta = new Vector2(-44f, 52f);

            var title = UIHelpers.CreateText("Title", header, "Select Stage (1–30)", 26, InkDark, FontStyle.Bold, TextAnchor.MiddleLeft);
            title.rectTransform.anchorMin = new Vector2(0f, 0f);
            title.rectTransform.anchorMax = new Vector2(0.55f, 1f);
            title.rectTransform.offsetMin = Vector2.zero;
            title.rectTransform.offsetMax = Vector2.zero;

            _totalStarsText = UIHelpers.CreateText("TotalStars", header, "Stars: 0 / 90", 19, AccentAmberDark, FontStyle.Bold, TextAnchor.MiddleRight);
            _totalStarsText.rectTransform.anchorMin = new Vector2(0.55f, 0f);
            _totalStarsText.rectTransform.anchorMax = new Vector2(0.88f, 1f);
            _totalStarsText.rectTransform.offsetMin = Vector2.zero;
            _totalStarsText.rectTransform.offsetMax = new Vector2(-12f, 0f);

            Button closeBtn = UIHelpers.CreateTactileButton(
                "CloseBtn",
                header,
                "X",
                new Color(0.93f, 0.90f, 0.87f),
                new Color(0.80f, 0.76f, 0.72f),
                InkDark,
                new Vector2(44f, 44f),
                20,
                CloseStageSelect);
            var closeRt = closeBtn.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(1f, 0.5f);
            closeRt.anchorMax = new Vector2(1f, 0.5f);
            closeRt.pivot = new Vector2(1f, 0.5f);
            closeRt.anchoredPosition = Vector2.zero;

            // ScrollRect
            var scrollGo = UIHelpers.CreateRect("ScrollView", cardBody);
            scrollGo.anchorMin = Vector2.zero;
            scrollGo.anchorMax = Vector2.one;
            scrollGo.offsetMin = new Vector2(22f, 20f);
            scrollGo.offsetMax = new Vector2(-22f, -76f);

            var scroll = scrollGo.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 28f;

            var viewport = UIHelpers.CreateRect("Viewport", scrollGo);
            UIHelpers.StretchFill(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();

            var content = UIHelpers.CreateRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 0f);

            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(154f, 96f);
            grid.spacing = new Vector2(12f, 12f);
            grid.padding = new RectOffset(6, 6, 6, 12);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 5;

            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = viewport;
            scroll.content = content;

            _stageCards.Clear();
            for (int i = 1; i <= LevelCatalog.TotalStages; i++)
            {
                _stageCards.Add(CreateStageCard(i, content));
            }

            _stageSelectOverlay.SetActive(false);
        }

        private StageCardRefs CreateStageCard(int stageNum, Transform parent)
        {
            var root = UIHelpers.CreateRect($"Stage_{stageNum}", parent);
            var border = UIHelpers.CreateRoundedPanel("Border", root, CardLip, false);
            UIHelpers.StretchFill(border.rectTransform);

            var face = UIHelpers.CreateRoundedPanel("Face", root, CardWhite, true);
            UIHelpers.StretchFill(face.rectTransform, 3f);

            var btn = root.gameObject.AddComponent<Button>();
            btn.targetGraphic = face;
            int capturedStage = stageNum;
            btn.onClick.AddListener(() =>
            {
                CloseStageSelect();
                OnStageSelected?.Invoke(capturedStage);
            });

            var numText = UIHelpers.CreateText("Num", face.rectTransform, $"#{stageNum}", 18, InkDark, FontStyle.Bold, TextAnchor.UpperLeft);
            numText.rectTransform.anchorMin = new Vector2(0f, 0.62f);
            numText.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            numText.rectTransform.offsetMin = new Vector2(10f, 0f);
            numText.rectTransform.offsetMax = new Vector2(0f, -8f);

            var nameText = UIHelpers.CreateText("Name", face.rectTransform, LevelCatalog.GetStageName(stageNum), 14, InkMuted, FontStyle.Bold, TextAnchor.MiddleLeft);
            nameText.rectTransform.anchorMin = new Vector2(0f, 0.28f);
            nameText.rectTransform.anchorMax = new Vector2(1f, 0.64f);
            nameText.rectTransform.offsetMin = new Vector2(10f, 0f);
            nameText.rectTransform.offsetMax = new Vector2(-10f, 0f);

            var starsRow = UIHelpers.CreateRect("Stars", face.rectTransform);
            starsRow.anchorMin = new Vector2(0f, 0f);
            starsRow.anchorMax = new Vector2(1f, 0.30f);
            starsRow.offsetMin = new Vector2(10f, 6f);
            starsRow.offsetMax = new Vector2(-10f, 0f);

            var hlg = starsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            var stars = new Image[3];
            for (int s = 0; s < 3; s++)
            {
                stars[s] = UIHelpers.CreateIcon($"S_{s}", starsRow, SpriteLibrary.StarFilled, StarEmpty, new Vector2(16f, 16f));
            }

            var lockIcon = UIHelpers.CreateIcon("Lock", face.rectTransform, SpriteLibrary.LockIcon, InkMuted, new Vector2(16f, 16f));
            lockIcon.rectTransform.anchorMin = new Vector2(1f, 1f);
            lockIcon.rectTransform.anchorMax = new Vector2(1f, 1f);
            lockIcon.rectTransform.pivot = new Vector2(1f, 1f);
            lockIcon.rectTransform.anchoredPosition = new Vector2(-10f, -10f);

            return new StageCardRefs
            {
                StageNumber = stageNum,
                Btn = btn,
                Face = face,
                Border = border,
                NumText = numText,
                NameText = nameText,
                StarsRow = starsRow.gameObject,
                Stars = stars,
                LockIcon = lockIcon
            };
        }

        private void RefreshStageGrid(int currentStage)
        {
            if (_totalStarsText != null)
            {
                _totalStarsText.text = $"Stars: {ProgressService.GetTotalStars()} / {LevelCatalog.TotalStages * 3}";
            }

            for (int i = 0; i < _stageCards.Count; i++)
            {
                StageCardRefs card = _stageCards[i];
                bool unlocked = ProgressService.IsStageUnlocked(card.StageNumber);
                int stars = ProgressService.GetStars(card.StageNumber);
                bool isCurrent = card.StageNumber == currentStage;

                card.Btn.interactable = unlocked;
                card.LockIcon.gameObject.SetActive(!unlocked);
                card.StarsRow.SetActive(unlocked);

                if (isCurrent)
                {
                    card.Border.color = AccentAmber;
                    card.Face.color = new Color(1f, 0.96f, 0.88f, 1f);
                    card.NumText.color = AccentAmberDark;
                }
                else if (unlocked)
                {
                    card.Border.color = CardLip;
                    card.Face.color = CardWhite;
                    card.NumText.color = InkDark;
                }
                else
                {
                    card.Border.color = new Color(0.88f, 0.86f, 0.84f);
                    card.Face.color = new Color(0.95f, 0.93f, 0.91f);
                    card.NumText.color = InkMuted;
                }

                for (int s = 0; s < 3; s++)
                {
                    card.Stars[s].color = s < stars ? StarGold : StarEmpty;
                }
            }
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

        private IEnumerator ToastRoutine(string message)
        {
            _toastText.text = message;
            _toastRect.gameObject.SetActive(true);

            Vector2 hiddenPos = new Vector2(0f, -56f);
            Vector2 shownPos = new Vector2(0f, -76f);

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

        private IEnumerator HeartLoseRoutine(Image heart)
        {
            heart.color = HeartActive;
            float elapsed = 0f;
            const float dur = 0.28f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / dur);
                float pop = u < 0.35f ? Mathf.Lerp(1f, 1.32f, u / 0.35f) : Mathf.Lerp(1.32f, 0.82f, (u - 0.35f) / 0.65f);
                float rot = Mathf.Sin(u * Mathf.PI * 4f) * 18f * (1f - u);
                heart.transform.localScale = Vector3.one * pop;
                heart.transform.localRotation = Quaternion.Euler(0f, 0f, rot);
                heart.color = Color.Lerp(HeartActive, HeartEmpty, u);
                yield return null;
            }
            heart.color = HeartEmpty;
            heart.transform.localScale = Vector3.one * 0.82f;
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
    }
}
