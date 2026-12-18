using System.Collections;
using UnityEngine;
using UntangleCat.Audio;
using UntangleCat.Data;
using UntangleCat.UI;
using UntangleCat.Visuals;

namespace UntangleCat.Core
{
    public enum GameState
    {
        Home,
        Playing,
        StageWon,
        OutOfLives
    }

    /// <summary>
    /// Central coordinator for UntangleCat gameplay, lives, hints, stage transitions, and persistence.
    /// Configured via serialized scene references in MainScene.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }
        public static int CurrentStageStatic => Instance != null ? Instance._currentStage : 1;

        private WaitForSeconds _stageWinModalWait;
        private WaitForSeconds _outOfLivesModalWait;

        [Header("Scene References")]
        [SerializeField] private GameSettings _settings;
        [SerializeField] private Camera _mainCamera;
        [SerializeField] private BoardController _board;
        [SerializeField] private GameHUDController _hud;
        [SerializeField] private AudioManager _audio;
        [SerializeField] private HapticsManager _haptics;

        private LevelData _currentLevel;
        private int _currentStage = 1;
        private int _lives;
        private int _currentMaxLives = 3;
        private int _mistakes;
        private int _moves;
        private bool _started;

        public GameSettings Settings => _settings;
        public GameState State { get; private set; } = GameState.Home;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            SetupAndStart();
        }

        public void SetupAndStart()
        {
            if (_started) return;
            _started = true;

            if (_settings == null)
            {
                _settings = ScriptableObject.CreateInstance<GameSettings>();
            }
            _settings.ApplyPlatformSettings();
            _stageWinModalWait = new WaitForSeconds(_settings.stageWinModalDelay);
            _outOfLivesModalWait = new WaitForSeconds(_settings.outOfLivesModalDelay);

            Camera mainCam = _mainCamera != null ? _mainCamera : Camera.main;

            if (_audio == null) _audio = GetComponentInChildren<AudioManager>(true);
            if (_audio == null)
            {
                var audioGo = new GameObject("AudioManager");
                audioGo.transform.SetParent(transform, false);
                _audio = audioGo.AddComponent<AudioManager>();
            }
            _audio.Initialize(_settings);

            if (_haptics == null) _haptics = GetComponentInChildren<HapticsManager>(true);
            if (_haptics == null)
            {
                var hapticsGo = new GameObject("HapticsManager");
                hapticsGo.transform.SetParent(transform, false);
                _haptics = hapticsGo.AddComponent<HapticsManager>();
            }
            _haptics.Initialize();

            if (_board == null) _board = GetComponentInChildren<BoardController>(true);
            if (_board == null)
            {
                var boardGo = new GameObject("BoardController");
                boardGo.transform.SetParent(transform, false);
                _board = boardGo.AddComponent<BoardController>();
            }
            _board.Initialize(mainCam, _settings);
            _board.OnStrandCleared += HandleStrandCleared;
            _board.OnStrandBlocked += HandleStrandBlocked;

            if (_hud == null) _hud = GetComponentInChildren<GameHUDController>(true);
            if (_hud == null)
            {
                var hudGo = new GameObject("GameHUDController");
                hudGo.transform.SetParent(transform, false);
                _hud = hudGo.AddComponent<GameHUDController>();
            }
            _hud.Initialize(mainCam, _settings);
            _hud.OnPrevClicked += HandlePrev;
            _hud.OnHintClicked += HandleHint;
            _hud.OnNextClicked += HandleNext;
            _hud.OnRetryClicked += HandleRetry;
            _hud.OnNextStageClicked += HandleNextStage;
            _hud.OnHomePlayClicked += HandleHomePlay;
            _hud.OnStageJumpSelected += HandleStageJumpSelected;
            _hud.OnLevelSelectVisibilityChanged += HandleLevelSelectVisibilityChanged;

#if UNITY_EDITOR
            string editorDbPath = UnityEditor.EditorPrefs.GetString("UntangleCat_EditorPlayDatabasePath", string.Empty);
            if (!string.IsNullOrEmpty(editorDbPath))
            {
                UnityEditor.EditorPrefs.DeleteKey("UntangleCat_EditorPlayDatabasePath");
                LevelDatabase editorDb = UnityEditor.AssetDatabase.LoadAssetAtPath<LevelDatabase>(editorDbPath);
                if (editorDb != null)
                {
                    LevelCatalog.SetActiveDatabase(editorDb);
                }
            }

            int testStage = UnityEditor.EditorPrefs.GetInt("UntangleCat_EditorPlayStage", 0);
            if (testStage > 0)
            {
                UnityEditor.EditorPrefs.DeleteKey("UntangleCat_EditorPlayStage");
                _hud.ShowHomePage(false, testStage);
                LoadStage(testStage);
                return;
            }
#endif

            State = GameState.Home;
            _board.SetInputLocked(true);
            _hud.ShowHomePage(true, ProgressService.HighestUnlockedStage);
        }

        private void HandleHomePlay()
        {
            _audio.PlayButtonClick();
            _haptics.PlayUiClick();
            _hud.PlayHomeExitTransition(() =>
            {
                _hud.ShowHomePage(false, ProgressService.HighestUnlockedStage);
                LoadStage(ProgressService.HighestUnlockedStage);
            });
        }

        public void LoadStage(int stageNumber)
        {
            StopAllCoroutines();
            int total = LevelCatalog.TotalStages;
            _currentStage = total > 0 ? Mathf.Clamp(stageNumber, 1, total) : 1;
            _currentLevel = LevelCatalog.GetLevel(_currentStage);

            int fallbackLives = _settings != null ? _settings.defaultMaxLives : _currentLevel.maxLives;
            _currentMaxLives = _hud.SceneHeartCount > 0 ? _hud.SceneHeartCount : fallbackLives;
            _lives = _currentMaxLives;
            _mistakes = 0;
            _moves = 0;
            State = GameState.Playing;

            _audio.ResetCombo();
            _hud.ShowLevelSelect(false);
            _hud.ShowOutOfLivesModal(false);
            _hud.ShowLevelCompleteModal(false, _currentStage, _currentLevel.stageName, 0);
            _hud.UpdateStageHeader(_currentStage, _currentLevel.stageName);
            _hud.UpdateLives(_lives, _currentMaxLives);
            _hud.SetActionStates(_currentStage > 1, _currentStage < LevelCatalog.TotalStages, true);

            _board.SetInputLocked(false);
            _board.LoadLevel(_currentLevel);
        }

        private void HandleStrandCleared(int strandId)
        {
            if (State != GameState.Playing) return;

            _moves++;
            _audio.PlayValidClear();
            _haptics.PlayConnectClear();

            if (_board.RemainingCount <= 0)
            {
                State = GameState.StageWon;
                _board.SetInputLocked(true);
                _hud.SetActionStates(false, false, false);

                int threeMax = _settings != null ? _settings.threeStarMaxMistakes : 0;
                int twoMax = _settings != null ? _settings.twoStarMaxMistakes : 1;
                int earnedStars = _mistakes <= threeMax ? 3 : (_mistakes <= twoMax ? 2 : 1);
                ProgressService.RecordStageClear(_currentStage, earnedStars);
                StartCoroutine(StageWinSequence(earnedStars));
            }
        }

        private IEnumerator StageWinSequence(int earnedStars)
        {
            _audio.PlayStageWin();
            _haptics.PlayStageWin();
            Vector3 center = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            ConfettiBurst.SpawnVictoryBurst(new Vector2(center.x, center.y), transform);

            yield return _stageWinModalWait ?? (_stageWinModalWait = new WaitForSeconds(0.45f));
            _hud.ShowLevelCompleteModal(
                true,
                _currentStage,
                _currentLevel.stageName,
                earnedStars,
                _moves,
                _lives,
                _currentMaxLives,
                idx =>
                {
                    _audio.PlayStarPop(idx);
                    _haptics.PlayStarPop(idx);
                });
        }

        private void HandleStrandBlocked(int strandId)
        {
            if (State != GameState.Playing) return;

            _moves++;
            _audio.PlayBlockedBuzz();
            _haptics.PlayBlockedBonk();
            string toast;
            if (_board != null && _board.LastBlockWasLock)
            {
                toast = "Locked! Clear the matching key kitty first!";
            }
            else if (_board != null && _board.LastBlockWasIce)
            {
                int rem = _board.LastBlockRemainingIce;
                toast = rem <= 1
                    ? "Frozen! Clear 1 more yarn to thaw!"
                    : $"Frozen! Clear {rem} more yarns to thaw!";
            }
            else if (_board != null && _board.LastBlockWasLayer)
            {
                toast = "Blocked! Another yarn crosses over this one!";
            }
            else
            {
                toast = (_settings != null && !string.IsNullOrEmpty(_settings.blockedToastMessage))
                    ? _settings.blockedToastMessage
                    : "Bonk! Another kitty is sitting on that yarn!";
            }
            _hud.ShowToast(toast);

            _lives = Mathf.Max(0, _lives - 1);
            _mistakes++;
            _hud.UpdateLives(_lives, _currentMaxLives);

            if (_lives <= 0)
            {
                State = GameState.OutOfLives;
                _board.SetInputLocked(true);
                _hud.SetActionStates(false, false, false);
                StartCoroutine(OutOfLivesSequence());
            }
        }

        private IEnumerator OutOfLivesSequence()
        {
            yield return _outOfLivesModalWait ?? (_outOfLivesModalWait = new WaitForSeconds(0.32f));
            _audio.PlayOutOfLives();
            _haptics.PlayOutOfLives();
            _hud.ShowOutOfLivesModal(true);
        }

        private void HandlePrev()
        {
            if (_board.IsBusy || _currentStage <= 1) return;

            _audio.PlayButtonClick();
            _haptics.PlayUiClick();
            LoadStage(_currentStage - 1);
        }

        private void HandleHint()
        {
            if (State != GameState.Playing || _board.IsBusy) return;

            _audio.PlayButtonClick();
            _haptics.PlayUiClick();
            int hintId = _board.GetHintStrandId();
            if (hintId >= 0)
            {
                _board.ShowHint(hintId);
            }
        }

        private void HandleNext()
        {
            if (_board.IsBusy || _currentStage >= LevelCatalog.TotalStages) return;

            _audio.PlayButtonClick();
            _haptics.PlayUiClick();
            LoadStage(_currentStage + 1);
        }

        private void HandleRetry()
        {
            _audio.PlayButtonClick();
            _haptics.PlayUiClick();
            LoadStage(_currentStage);
        }

        private void HandleLevelSelectVisibilityChanged(bool isOpen)
        {
            _audio?.PlayButtonClick();
            _haptics?.PlayUiClick();
            if (_board != null)
            {
                _board.SetInputLocked(isOpen || State != GameState.Playing);
            }
        }

        private void HandleStageJumpSelected(int stageNumber)
        {
            if (_board != null && _board.IsBusy) return;
            _audio?.PlayButtonClick();
            _haptics?.PlayUiClick();
            LoadStage(stageNumber);
        }

        private void HandleNextStage()
        {
            _audio.PlayButtonClick();
            _haptics.PlayUiClick();
            int next = _currentStage < LevelCatalog.TotalStages ? _currentStage + 1 : 1;
            LoadStage(next);
        }
    }
}
