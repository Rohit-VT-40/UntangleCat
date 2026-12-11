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

        private readonly Stack<int> _undoStack = new Stack<int>();
        private LevelData _currentLevel;
        private int _currentStage = 1;
        private int _lives;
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
            cam.backgroundColor = new Color(1.0f, 0.984f, 0.953f, 1f);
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
            Camera mainCam = Camera.main;

            var audioGo = new GameObject("AudioManager");
            audioGo.transform.SetParent(transform, false);
            _audio = audioGo.AddComponent<AudioManager>();
            _audio.Initialize();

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
            _hud.OnUndoClicked += HandleUndo;
            _hud.OnHintClicked += HandleHint;
            _hud.OnResetClicked += HandleReset;
            _hud.OnRetryClicked += HandleRetry;
            _hud.OnNextStageClicked += HandleNextStage;
            _hud.OnSoundToggled += HandleSoundToggle;
            _hud.OnStageSelected += LoadStage;

            _hud.RefreshSoundButton(ProgressService.SoundEnabled);
            LoadStage(ProgressService.HighestUnlockedStage);
        }

        public void LoadStage(int stageNumber)
        {
            StopAllCoroutines();
            _currentStage = Mathf.Clamp(stageNumber, 1, LevelCatalog.TotalStages);
            _currentLevel = LevelCatalog.GetLevel(_currentStage);

            _lives = _currentLevel.maxLives;
            _mistakes = 0;
            _moves = 0;
            _roundEnded = false;
            _undoStack.Clear();

            _audio.ResetCombo();
            _hud.ShowOutOfLivesModal(false);
            _hud.ShowLevelCompleteModal(false, _currentStage, _currentLevel.stageName, 0);
            _hud.UpdateStageHeader(_currentStage, _currentLevel.stageName);
            _hud.UpdateYarnsLeft(_currentLevel.strands.Count, _currentLevel.strands.Count);
            _hud.UpdateLives(_lives, _currentLevel.maxLives);
            _hud.SetActionStates(false, true);

            _board.LoadLevel(_currentLevel);
        }

        private void HandleStrandCleared(int strandId)
        {
            if (_roundEnded) return;

            _moves++;
            _undoStack.Push(strandId);
            _audio.PlayValidClear();
            _hud.UpdateYarnsLeft(_board.RemainingCount, _currentLevel.strands.Count);
            _hud.SetActionStates(_undoStack.Count > 0, true);

            if (_board.RemainingCount <= 0)
            {
                _roundEnded = true;
                _board.SetInputLocked(true);
                _hud.SetActionStates(false, false);

                int earnedStars = _mistakes == 0 ? 3 : (_mistakes == 1 ? 2 : 1);
                ProgressService.RecordStageClear(_currentStage, earnedStars);
                StartCoroutine(StageWinSequence(earnedStars));
            }
        }

        private IEnumerator StageWinSequence(int earnedStars)
        {
            _audio.PlayStageWin();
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
                _currentLevel.maxLives,
                idx => _audio.PlayStarPop(idx));
        }

        private void HandleStrandBlocked(int strandId)
        {
            if (_roundEnded) return;

            _moves++;
            _audio.PlayBlockedBuzz();
            _hud.ShowToast("Bonk! Another kitty is sitting on that yarn!");

            _lives = Mathf.Max(0, _lives - 1);
            _mistakes++;
            _hud.UpdateLives(_lives, _currentLevel.maxLives);

            if (_lives <= 0)
            {
                _roundEnded = true;
                _board.SetInputLocked(true);
                _hud.SetActionStates(false, false);
                StartCoroutine(OutOfLivesSequence());
            }
        }

        private IEnumerator OutOfLivesSequence()
        {
            yield return new WaitForSeconds(0.32f);
            _audio.PlayOutOfLives();
            _hud.ShowOutOfLivesModal(true);
        }

        private void HandleUndo()
        {
            if (_roundEnded || _board.IsBusy || _undoStack.Count == 0) return;

            _audio.PlayButtonClick();
            int lastId = _undoStack.Pop();
            _board.RestoreStrand(lastId);
            _hud.UpdateYarnsLeft(_board.RemainingCount, _currentLevel.strands.Count);
            _hud.SetActionStates(_undoStack.Count > 0, true);
        }

        private void HandleHint()
        {
            if (_roundEnded || _board.IsBusy) return;

            _audio.PlayButtonClick();
            int hintId = _board.GetHintStrandId();
            if (hintId >= 0)
            {
                _board.ShowHint(hintId);
            }
        }

        private void HandleReset()
        {
            if (_board.IsBusy) return;
            _audio.PlayButtonClick();
            LoadStage(_currentStage);
        }

        private void HandleRetry()
        {
            _audio.PlayButtonClick();
            LoadStage(_currentStage);
        }

        private void HandleNextStage()
        {
            _audio.PlayButtonClick();
            int next = _currentStage < LevelCatalog.TotalStages ? _currentStage + 1 : 1;
            LoadStage(next);
        }

        private void HandleSoundToggle()
        {
            ProgressService.SoundEnabled = !ProgressService.SoundEnabled;
            _hud.RefreshSoundButton(ProgressService.SoundEnabled);
            if (ProgressService.SoundEnabled)
            {
                _audio.PlayButtonClick();
            }
        }
    }
}
