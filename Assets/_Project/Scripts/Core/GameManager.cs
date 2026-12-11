using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UntangleCat.Audio;
using UntangleCat.Data;
using UntangleCat.UI;
using UntangleCat.Visuals;

namespace UntangleCat.Core
{
    /// <summary>
    /// Central coordinator for UntangleCat gameplay, lives, undo history, hints, stage transitions, and persistence.
    /// Automatically bootstraps the scene on Play if no GameManager exists yet.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }
        public static int CurrentStageStatic => Instance != null ? Instance._currentStage : 1;

        private BoardController _board;
        private GameHUDController _hud;
        private AudioManager _audio;
        private HapticsManager _haptics;

        private readonly Stack<int> _undoStack = new Stack<int>();
        private LevelData _currentLevel;
        private int _currentStage = 1;
        private int _lives;
        private int _currentMaxLives = 4;
        private int _mistakes;
        private int _moves;
        private bool _roundEnded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (FindFirstObjectByType<GameManager>() != null) return;

            EnsureCamera();
            EnsureEventSystem();

            var gmGo = new GameObject("UntangleCat_GameManager");
            var gm = gmGo.AddComponent<GameManager>();
            gm.SetupAndStart();
        }

        private static void EnsureCamera()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.83f, 0.54f, 0.27f, 1f);
            cam.transform.position = new Vector3(0f, 0f, -10f);
        }

        private static void EnsureEventSystem()
        {
            EventSystem es = FindFirstObjectByType<EventSystem>();
            if (es == null)
            {
                var esGo = new GameObject("EventSystem");
                es = esGo.AddComponent<EventSystem>();
            }

            if (es.GetComponent<InputSystemUIInputModule>() == null)
            {
                var legacy = es.GetComponent<StandaloneInputModule>();
                if (legacy != null) Destroy(legacy);
                es.gameObject.AddComponent<InputSystemUIInputModule>();
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        public void SetupAndStart()
        {
            Application.targetFrameRate = 60;
            Screen.orientation = ScreenOrientation.Portrait;

            Camera mainCam = Camera.main;

            var audioGo = new GameObject("AudioManager");
            audioGo.transform.SetParent(transform, false);
            _audio = audioGo.AddComponent<AudioManager>();
            _audio.Initialize();

            var hapticsGo = new GameObject("HapticsManager");
            hapticsGo.transform.SetParent(transform, false);
            _haptics = hapticsGo.AddComponent<HapticsManager>();
            _haptics.Initialize();

            var boardGo = new GameObject("BoardController");
            boardGo.transform.SetParent(transform, false);
            _board = boardGo.AddComponent<BoardController>();
            _board.Initialize(mainCam);
            _board.OnStrandCleared += HandleStrandCleared;
            _board.OnStrandBlocked += HandleStrandBlocked;

            var hudGo = new GameObject("GameHUDController");
            hudGo.transform.SetParent(transform, false);
            _hud = hudGo.AddComponent<GameHUDController>();
            _hud.Initialize(mainCam);
            _board.OnZoomChanged += _hud.RefreshZoomButtons;
            _hud.OnPrevClicked += HandlePrev;
            _hud.OnHintClicked += HandleHint;
            _hud.OnNextClicked += HandleNext;
            _hud.OnRetryClicked += HandleRetry;
            _hud.OnNextStageClicked += HandleNextStage;
            _hud.OnHomePlayClicked += HandleHomePlay;
            _hud.OnZoomInClicked += HandleZoomIn;
            _hud.OnZoomOutClicked += HandleZoomOut;
            _hud.RefreshZoomButtons(_board.ZoomTarget);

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

        private void HandleZoomIn()
        {
            if (_roundEnded) return;
            _audio.PlayButtonClick();
            _haptics.PlayUiClick();
            _board.ZoomInStep();
        }

        private void HandleZoomOut()
        {
            if (_roundEnded) return;
            _audio.PlayButtonClick();
            _haptics.PlayUiClick();
            _board.ZoomOutStep();
        }

        public void LoadStage(int stageNumber)
        {
            StopAllCoroutines();
            _currentStage = Mathf.Clamp(stageNumber, 1, LevelCatalog.TotalStages);
            _currentLevel = LevelCatalog.GetLevel(_currentStage);

            _currentMaxLives = _hud.SceneHeartCount > 0 ? _hud.SceneHeartCount : _currentLevel.maxLives;
            _lives = _currentMaxLives;
            _mistakes = 0;
            _moves = 0;
            _roundEnded = false;
            _undoStack.Clear();

            _audio.ResetCombo();
            _hud.ShowOutOfLivesModal(false);
            _hud.ShowLevelCompleteModal(false, _currentStage, _currentLevel.stageName, 0);
            _hud.UpdateStageHeader(_currentStage, _currentLevel.stageName);
            _hud.UpdateLives(_lives, _currentMaxLives);
            _hud.SetActionStates(_currentStage > 1, _currentStage < LevelCatalog.TotalStages, true);

            _board.LoadLevel(_currentLevel);
        }

        private void HandleStrandCleared(int strandId)
        {
            if (_roundEnded) return;

            _moves++;
            _undoStack.Push(strandId);
            _audio.PlayValidClear();
            _haptics.PlayConnectClear();

            if (_board.RemainingCount <= 0)
            {
                _roundEnded = true;
                _board.SetInputLocked(true);
                _hud.SetActionStates(false, false, false);

                int earnedStars = _mistakes == 0 ? 3 : (_mistakes == 1 ? 2 : 1);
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

            yield return new WaitForSeconds(0.45f);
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
            if (_roundEnded) return;

            _moves++;
            _audio.PlayBlockedBuzz();
            _haptics.PlayBlockedBonk();
            _hud.ShowToast("Bonk! Another kitty is sitting on that yarn!");

            _lives = Mathf.Max(0, _lives - 1);
            _mistakes++;
            _hud.UpdateLives(_lives, _currentMaxLives);

            if (_lives <= 0)
            {
                _roundEnded = true;
                _board.SetInputLocked(true);
                _hud.SetActionStates(false, false, false);
                StartCoroutine(OutOfLivesSequence());
            }
        }

        private IEnumerator OutOfLivesSequence()
        {
            yield return new WaitForSeconds(0.32f);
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
            if (_roundEnded || _board.IsBusy) return;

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

        private void HandleNextStage()
        {
            _audio.PlayButtonClick();
            _haptics.PlayUiClick();
            int next = _currentStage < LevelCatalog.TotalStages ? _currentStage + 1 : 1;
            LoadStage(next);
        }
    }
}
