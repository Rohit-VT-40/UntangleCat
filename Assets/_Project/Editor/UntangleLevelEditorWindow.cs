using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UntangleCat.Core;
using UntangleCat.Data;

namespace UntangleCat.Editor
{
    /// <summary>
    /// Lightweight, responsive visual level editor for creating and editing UntangleCat stages manually.
    /// Open via Tools -> UntangleCat -> Level Editor.
    /// </summary>
    public class UntangleLevelEditorWindow : EditorWindow
    {
        private const string LevelsRootDir = "Assets/_Project/Levels";
        private const string EditorPlayPrefKey = "UntangleCat_EditorPlayStage";
        private const string EditorPlayDbPrefKey = "UntangleCat_EditorPlayDatabasePath";
        private const int FixedLives = 3;
        private const float InspectorWidth = 316f;
        private const string DefaultGameSettingsPath = "Assets/_Project/Settings/GameSettings.asset";

        private enum DragMode
        {
            None,
            NewStrand,
            MoveStartCat,
            MoveEndCat,
            MoveControl,
            MovePathVertex,
            DrawPolyClick,
            DrawFreehand,
            DrawSmoothBox
        }

        private enum DrawToolMode
        {
            SelectEdit,
            Curve,
            PolyClick,
            FreehandPen,
            BoxSmooth
        }

        [Serializable]
        private struct StrandSnapshot
        {
            public int id;
            public int colorIndex;
            public Vector2 startPos;
            public Vector2 controlPos;
            public Vector2 endPos;
            public int layerOrder;
            public Vector2[] path;
            public Vector2[] handles;
            public bool hasUnlockDependency;
            public int unlockedBy;
            public int modifierType;
            public string modifierColor;
            public int unlockTargetId;
            public bool hasUnlockTarget;
            public int iceCount;
        }

        [Serializable]
        private class EditorUndoState
        {
            public string stageName;
            public int gridCols;
            public int gridRows;
            public float blockRadius;
            public float nodeScale;
            public bool freePlacement;
            public bool layerBlocking;
            public bool upperLayerOnlyBlocking;
            public float boardWidth;
            public float boardHeight;
            public List<StrandSnapshot> strands = new List<StrandSnapshot>();
        }

        private LevelDatabase _currentDatabase;
        [SerializeField] private string _lastDatabaseGuid;
        private readonly List<LevelDatabase> _allDatabasesCache = new List<LevelDatabase>();
        private readonly List<string> _stageNamesCache = new List<string>();
        private bool _showNewDbBar;
        private string _newDbNameInput = "BonusLevels";

        private LevelData _level;
        private int _stageNumber = 1;
        private int _gridCols = 7;
        private int _gridRows = 7;
        private int _selectedStrandId = -1;
        private bool _snapToGrid = true;
        private bool _dirty;

        private DrawToolMode _toolMode = DrawToolMode.SelectEdit;
        private DragMode _dragMode = DragMode.None;
        private int _dragStrandId = -1;
        private int _dragPathVertexIndex = -1;
        private (int col, int row) _newStartDot;
        private Vector2 _dragCursorWorld;
        [SerializeField] private float _freehandSmoothness = 0.78f;
        [SerializeField] private bool _freehandSharpCorners = false;
        [SerializeField] private bool _polySmoothCurve = true;
        private readonly List<Vector2> _activeDrawPoints = new List<Vector2>(128);
        private readonly List<Vector2> _liveSmoothPreviewPts = new List<Vector2>(256);
        private Vector3[] _activeDrawPreviewCache = new Vector3[0];
        private bool _hasLockedDragBounds;
        private Bounds _lockedDragBounds;

        private bool _hasSmoothBox;
        private Vector2 _smoothBoxWorldMin;
        private Vector2 _smoothBoxWorldMax;
        private Vector2 _smoothBoxDragStartWorld;
        [SerializeField] private float _boxSmoothStrength = 0.80f;
        private bool[] _boxMaskCache = new bool[256];

        private readonly List<int> _solveOrder = new List<int>();
        private readonly HashSet<int> _emptyCleared = new HashSet<int>();
        private readonly HashSet<int> _previewCleared = new HashSet<int>();
        private readonly HashSet<int> _blockedAtStart = new HashSet<int>();
        private bool _isSolvable = true;
        private int _previewStep;

        private readonly Stack<EditorUndoState> _undoStack = new Stack<EditorUndoState>();
        private readonly Stack<EditorUndoState> _redoStack = new Stack<EditorUndoState>();
        private EditorUndoState _pendingDragUndo;

        private readonly List<YarnStrandData> _orderedStrandsCache = new List<YarnStrandData>(64);
        private readonly List<int> _selectedBlockersCache = new List<int>(16);
        private readonly List<int> _hoverBlockersCache = new List<int>(16);
        private readonly List<int> _crossingStrandsCache = new List<int>(16);
        private Vector3[] _curvePtsCache = new Vector3[23];
        private readonly List<Vector2> _blockingPolyCache = new List<Vector2>(29);
        private readonly List<Vector2> _hitPolyCache = new List<Vector2>(25);
        private readonly List<Vector2> _crossPolyA = new List<Vector2>(25);
        private readonly List<Vector2> _crossPolyB = new List<Vector2>(25);

        private GameSettings _gameSettings;
        private Vector2 _inspectorScroll;
        private string _jumpStageInput = "1";
        private bool _showHelpTips = false;
        private int _hoveredStrandId = -1;

        private const float PhoneAspectRatio = 9f / 16f;
        private const float DefaultFreeAreaWidth = 4.8f;
        private const float DefaultFreeAreaHeight = 6.8f;

        private UntangleLevelGamePreview _gamePreview;
        private bool _gamePreviewEnabled;
        private bool _gamePreviewFitBoard = true;
        private bool _gamePreviewDirty;
        [SerializeField] private bool _showPhoneFrameGuide = true;
        private static GUIStyle _guideLabelStyle;

        private bool _showColorForm;
        private int _editingColorIndex = -1;
        private string _colorFormName = "Teal";
        private Color _colorFormMain = new Color(0.08f, 0.72f, 0.65f, 1f);

        private static GUIStyle _badgeStyle;
        private static GUIStyle _cardBoxStyle;
        private static GUIStyle _catLabelStyle;
        private static GUIStyle _legendStyle;
        private static GUIStyle _swatchLabelStyle;
        private static GUIStyle _rowLabelStyle;

        [MenuItem("Tools/UntangleCat/Level Editor")]
        public static void OpenWindow()
        {
            var win = GetWindow<UntangleLevelEditorWindow>("UntangleCat Editor");
            win.minSize = new Vector2(760f, 520f);
            win.Show();
        }

        private void OnEnable()
        {
            wantsMouseMove = true;
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= CleanupGamePreview;
            AssemblyReloadEvents.beforeAssemblyReload += CleanupGamePreview;
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;

            EnsureGameSettingsLoaded();
            RefreshDatabaseList();
            EnsureDatabaseSelected();
            LoadStageIntoEditor(Mathf.Max(1, _stageNumber), clearUndo: true);
        }

        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= CleanupGamePreview;
            EditorApplication.update -= OnEditorUpdate;
            CleanupGamePreview();
        }

        private void OnDestroy()
        {
            CleanupGamePreview();
        }

        private void HandlePlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.EnteredPlayMode)
            {
                CleanupGamePreview();
            }
            else if (state == PlayModeStateChange.EnteredEditMode && _gamePreviewEnabled)
            {
                _gamePreviewDirty = true;
                Repaint();
            }
        }

        private void OnEditorUpdate()
        {
            if (!_gamePreviewEnabled || Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (_gamePreview != null && _gamePreview.HasGameViewSizeChanged())
            {
                _gamePreviewDirty = true;
                RefreshGamePreviewIfNeeded();
            }
        }

        private void CleanupGamePreview()
        {
            if (_gamePreview != null)
            {
                _gamePreview.Dispose();
                _gamePreview = null;
            }
        }

        private void OnGUI()
        {
            EnsureGameSettingsLoaded();
            EnsureDatabaseSelected();
            if (_level == null && _currentDatabase != null && _currentDatabase.Count > 0)
            {
                LoadStageIntoEditor(Mathf.Clamp(_stageNumber, 1, _currentDatabase.Count), clearUndo: true);
            }

            HandleKeyboardShortcuts();
            DrawDatabaseToolbar();
            DrawTopToolbar();

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            DrawCanvasToolBar();
            Rect canvasRect = GUILayoutUtility.GetRect(10f, 10000f, 10f, 10000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            DrawBoardCanvas(canvasRect);
            EditorGUILayout.EndVertical();
            DrawRightInspector();
            EditorGUILayout.EndHorizontal();

            if (_gamePreviewEnabled && Event.current.type == EventType.Repaint && _gamePreviewDirty)
            {
                RefreshGamePreviewIfNeeded();
            }

            if (Event.current.type == EventType.MouseMove || _dragMode != DragMode.None)
            {
                Repaint();
            }
        }

        private void HandleKeyboardShortcuts()
        {
            Event e = Event.current;
            if (e.type != EventType.KeyDown) return;

            if (e.keyCode == KeyCode.Escape)
            {
                if (_dragMode != DragMode.None)
                {
                    CancelActiveDrag();
                    e.Use();
                    return;
                }
                if (_hasSmoothBox)
                {
                    _hasSmoothBox = false;
                    e.Use();
                    Repaint();
                    return;
                }
            }

            if (_hasSmoothBox && _dragMode == DragMode.None && GUIUtility.keyboardControl == 0 &&
                (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                SmoothSelectedBoxArea();
                e.Use();
                return;
            }

            if (_dragMode == DragMode.DrawPolyClick)
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Space)
                {
                    FinishPolyClickStrand();
                    e.Use();
                    return;
                }
                if (e.keyCode == KeyCode.Backspace)
                {
                    if (_activeDrawPoints.Count > 1)
                    {
                        _activeDrawPoints.RemoveAt(_activeDrawPoints.Count - 1);
                    }
                    else
                    {
                        CancelActiveDrag();
                    }
                    e.Use();
                    Repaint();
                    return;
                }
            }

            if ((e.control || e.command) && e.keyCode == KeyCode.S && _level != null)
            {
                SaveCurrentStageToJson();
                e.Use();
                return;
            }

            if ((e.control || e.command) && e.keyCode == KeyCode.Z)
            {
                if (e.shift) Redo();
                else Undo();
                e.Use();
                return;
            }

            if ((e.control || e.command) && e.keyCode == KeyCode.Y)
            {
                Redo();
                e.Use();
                return;
            }

            if (GUIUtility.keyboardControl == 0 && _dragMode == DragMode.None && !e.control && !e.command && !e.alt)
            {
                if (e.keyCode == KeyCode.Alpha1 || e.keyCode == KeyCode.V)
                {
                    SetDrawToolMode(DrawToolMode.SelectEdit);
                    e.Use();
                    return;
                }
                if (e.keyCode == KeyCode.Alpha2)
                {
                    SetDrawToolMode(DrawToolMode.Curve);
                    e.Use();
                    return;
                }
                if (e.keyCode == KeyCode.Alpha3)
                {
                    SetDrawToolMode(DrawToolMode.PolyClick);
                    e.Use();
                    return;
                }
                if (e.keyCode == KeyCode.Alpha4)
                {
                    SetDrawToolMode(DrawToolMode.FreehandPen);
                    e.Use();
                    return;
                }
                if (e.keyCode == KeyCode.Alpha5 || e.keyCode == KeyCode.B)
                {
                    SetDrawToolMode(DrawToolMode.BoxSmooth);
                    e.Use();
                    return;
                }
            }

            if ((e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace) && GUIUtility.keyboardControl == 0 && _selectedStrandId >= 0)
            {
                DeleteStrand(_selectedStrandId);
                e.Use();
            }
        }

        private void SetDrawToolMode(DrawToolMode next)
        {
            if (_toolMode == next) return;
            if (_dragMode == DragMode.DrawPolyClick || _dragMode == DragMode.DrawFreehand || _dragMode == DragMode.NewStrand)
            {
                CancelActiveDrag();
            }
            _toolMode = next;
            Repaint();
        }

        private void DrawCanvasToolBar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            GUILayout.Label("Tool:", EditorStyles.miniBoldLabel, GUILayout.Width(32f));
            DrawToolModeButton(DrawToolMode.SelectEdit, "Select", 52f);
            DrawToolModeButton(DrawToolMode.Curve, "Curve", 50f);
            DrawToolModeButton(DrawToolMode.PolyClick, "Poly Points", 74f);
            DrawToolModeButton(DrawToolMode.FreehandPen, "Freehand", 68f);
            DrawToolModeButton(DrawToolMode.BoxSmooth, "Box Smooth", 78f);

            if (_toolMode == DrawToolMode.FreehandPen)
            {
                GUILayout.Space(6f);
                GUILayout.Label(new GUIContent("Smooth:", "Auto-smooth hand strokes to clean spline curves"), EditorStyles.miniLabel, GUILayout.Width(48f));
                _freehandSmoothness = GUILayout.HorizontalSlider(_freehandSmoothness, 0f, 1f, GUILayout.Width(68f));
                GUILayout.Label($"{Mathf.RoundToInt(_freehandSmoothness * 100f)}%", EditorStyles.miniLabel, GUILayout.Width(32f));
                _freehandSharpCorners = GUILayout.Toggle(_freehandSharpCorners, new GUIContent("Sharp Corners", "Preserve sharp pointed corners instead of rounding wavy curves smoothly"), EditorStyles.toolbarButton, GUILayout.Width(86f));
            }
            else if (_toolMode == DrawToolMode.BoxSmooth)
            {
                GUILayout.Space(6f);
                GUILayout.Label(new GUIContent("Strength:", "Local smoothing intensity inside selected box"), EditorStyles.miniLabel, GUILayout.Width(54f));
                _boxSmoothStrength = GUILayout.HorizontalSlider(_boxSmoothStrength, 0.25f, 1f, GUILayout.Width(60f));
                GUILayout.Label($"{Mathf.RoundToInt(_boxSmoothStrength * 100f)}%", EditorStyles.miniLabel, GUILayout.Width(32f));
                if (_hasSmoothBox)
                {
                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = new Color(0.42f, 0.90f, 0.62f);
                    if (GUILayout.Button("Smooth Area", EditorStyles.toolbarButton, GUILayout.Width(82f)))
                    {
                        SmoothSelectedBoxArea();
                    }
                    GUI.backgroundColor = prevBg;
                    if (GUILayout.Button("Clear", EditorStyles.toolbarButton, GUILayout.Width(44f)))
                    {
                        _hasSmoothBox = false;
                        Repaint();
                    }
                }
            }
            else if (_toolMode == DrawToolMode.PolyClick)
            {
                GUILayout.Space(6f);
                _polySmoothCurve = GUILayout.Toggle(_polySmoothCurve, new GUIContent("Curve Fit", "Fit a silky spline through clicked waypoints instead of sharp corners"), EditorStyles.toolbarButton, GUILayout.Width(68f));
            }

            if (_dragMode == DragMode.DrawPolyClick && _activeDrawPoints.Count > 0)
            {
                GUILayout.Space(6f);
                Color prevBg = GUI.backgroundColor;
                GUI.enabled = _activeDrawPoints.Count >= 2;
                GUI.backgroundColor = new Color(0.45f, 0.92f, 0.55f);
                if (GUILayout.Button("Finish (Enter)", EditorStyles.toolbarButton, GUILayout.Width(86f)))
                {
                    FinishPolyClickStrand();
                }
                GUI.enabled = true;
                GUI.backgroundColor = prevBg;
                if (GUILayout.Button("Undo Pt", EditorStyles.toolbarButton, GUILayout.Width(54f)))
                {
                    if (_activeDrawPoints.Count > 1) _activeDrawPoints.RemoveAt(_activeDrawPoints.Count - 1);
                    else CancelActiveDrag();
                }
                if (GUILayout.Button("Cancel", EditorStyles.toolbarButton, GUILayout.Width(50f)))
                {
                    CancelActiveDrag();
                }
            }

            GUILayout.FlexibleSpace();

            if (_level != null)
            {
                if (_level.freePlacement)
                {
                    Color prevBg = GUI.backgroundColor;
                    if (_showPhoneFrameGuide) GUI.backgroundColor = new Color(0.76f, 0.90f, 1.0f);
                    _showPhoneFrameGuide = GUILayout.Toggle(
                        _showPhoneFrameGuide,
                        new GUIContent("Phone 9:16", "Show exact 9:16 phone viewport, carpet framing, and HUD safe zones"),
                        EditorStyles.toolbarButton,
                        GUILayout.Width(76f));
                    GUI.backgroundColor = prevBg;
                    GUILayout.Space(4f);
                }

                bool nextFree = GUILayout.Toggle(_level.freePlacement, _level.freePlacement ? "Free Shape" : "Grid Board", EditorStyles.toolbarButton, GUILayout.Width(82f));
                if (nextFree != _level.freePlacement)
                {
                    PushUndoState();
                    _level.freePlacement = nextFree;
                    if (nextFree)
                    {
                        if (_level.blockRadius <= 0f)
                        {
                            _level.blockRadius = 0.28f;
                        }
                        if (_level.boardWidth <= 0.01f || _level.boardHeight <= 0.01f)
                        {
                            if (_level.strands.Count == 0)
                            {
                                _level.boardWidth = DefaultFreeAreaWidth;
                                _level.boardHeight = DefaultFreeAreaHeight;
                            }
                            else
                            {
                                float gridW = Mathf.Max(4.0f, (_gridCols - 1) * LevelCatalog.GridStep);
                                float gridH = Mathf.Max(4.0f, (_gridRows - 1) * LevelCatalog.GridStep);
                                _level.boardWidth = Mathf.Round(gridW * 10f) * 0.1f;
                                _level.boardHeight = Mathf.Round(gridH * 10f) * 0.1f;
                            }
                        }
                    }
                    MarkModified(recomputeOnly: false);
                }
            }

            EditorGUILayout.EndHorizontal();
        }

        private void DrawToolModeButton(DrawToolMode mode, string label, float width)
        {
            Color prevBg = GUI.backgroundColor;
            bool active = _toolMode == mode;
            if (active) GUI.backgroundColor = new Color(0.45f, 0.85f, 1.0f);
            if (GUILayout.Toggle(active, label, EditorStyles.toolbarButton, GUILayout.Width(width)) && !active)
            {
                SetDrawToolMode(mode);
            }
            GUI.backgroundColor = prevBg;
        }

        private void DrawDatabaseToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            GUILayout.Label("DB:", EditorStyles.miniBoldLabel, GUILayout.Width(26f));
            string dbLabel = _currentDatabase != null
                ? $"{_currentDatabase.DisplayName} ({_currentDatabase.Count})"
                : "No Database";
            if (GUILayout.Button(dbLabel, EditorStyles.toolbarDropDown, GUILayout.Width(196f)))
            {
                ShowDatabaseSelectorMenu();
            }

            if (GUILayout.Button(_showNewDbBar ? "Close" : "+ New DB", EditorStyles.toolbarButton, GUILayout.Width(66f)))
            {
                _showNewDbBar = !_showNewDbBar;
                if (_showNewDbBar)
                {
                    RefreshDatabaseList();
                    _newDbNameInput = SuggestNewDatabaseName();
                }
            }

            GUILayout.Space(4f);
            bool hasDb = _currentDatabase != null;
            bool isGameActive = hasDb && _gameSettings != null && _gameSettings.activeLevelDatabase == _currentDatabase;
            Color prevBg = GUI.backgroundColor;
            if (isGameActive)
            {
                GUI.backgroundColor = new Color(0.45f, 0.92f, 0.55f);
                if (GUILayout.Button("● Active in Game", EditorStyles.toolbarButton, GUILayout.Width(110f)))
                {
                    if (_gameSettings != null) EditorGUIUtility.PingObject(_gameSettings);
                }
            }
            else
            {
                GUI.enabled = hasDb && _gameSettings != null;
                GUI.backgroundColor = new Color(1f, 0.86f, 0.45f);
                if (GUILayout.Button("Set Active in Game", EditorStyles.toolbarButton, GUILayout.Width(116f)))
                {
                    SetDatabaseAsActiveInGame(_currentDatabase);
                }
                GUI.enabled = true;
            }
            GUI.backgroundColor = prevBg;

            GUILayout.FlexibleSpace();

            GUI.enabled = hasDb;
            if (GUILayout.Button("Locate DB", EditorStyles.toolbarButton, GUILayout.Width(68f)))
            {
                Selection.activeObject = _currentDatabase;
                EditorGUIUtility.PingObject(_currentDatabase);
            }
            GUI.enabled = true;

            EditorGUILayout.EndHorizontal();

            if (_showNewDbBar)
            {
                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                GUILayout.Label("New DB Name:", GUILayout.Width(86f));
                _newDbNameInput = EditorGUILayout.TextField(_newDbNameInput, GUILayout.Width(160f));
                if (GUILayout.Button("Create Empty DB", GUILayout.Width(118f)))
                {
                    CreateNewDatabase(_newDbNameInput, copyCurrentStage: false);
                }
                GUI.enabled = _level != null && _currentDatabase != null;
                if (GUILayout.Button("Create + Copy Current", GUILayout.Width(142f)))
                {
                    CreateNewDatabase(_newDbNameInput, copyCurrentStage: true);
                }
                GUI.enabled = true;
                if (GUILayout.Button("Cancel", GUILayout.Width(60f)))
                {
                    _showNewDbBar = false;
                }
                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
            }
        }

        private void DrawTopToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            int total = _currentDatabase != null ? _currentDatabase.Count : 0;
            bool hasStage = total > 0 && _level != null;

            GUI.enabled = hasStage && _stageNumber > 1;
            if (GUILayout.Button("◀", EditorStyles.toolbarButton, GUILayout.Width(26f)))
            {
                TrySwitchStage(_stageNumber - 1);
            }

            GUI.enabled = hasStage;
            if (GUILayout.Button(BuildStageDropdownLabel(_stageNumber), EditorStyles.toolbarDropDown, GUILayout.Width(205f)))
            {
                ShowStageSelectorMenu(total);
            }

            GUI.enabled = hasStage && _stageNumber < total;
            if (GUILayout.Button("▶", EditorStyles.toolbarButton, GUILayout.Width(26f)))
            {
                TrySwitchStage(_stageNumber + 1);
            }

            GUILayout.Space(4f);
            GUI.enabled = hasStage;
            _jumpStageInput = GUILayout.TextField(_jumpStageInput, EditorStyles.toolbarTextField, GUILayout.Width(36f));
            if (GUILayout.Button("Go", EditorStyles.toolbarButton, GUILayout.Width(30f)))
            {
                if (int.TryParse(_jumpStageInput, out int target))
                {
                    TrySwitchStage(Mathf.Clamp(target, 1, total));
                }
            }

            GUILayout.Space(6f);
            GUI.enabled = _currentDatabase != null;
            if (GUILayout.Button("+ New", EditorStyles.toolbarButton, GUILayout.Width(50f)))
            {
                CreateNewStage();
            }

            GUILayout.FlexibleSpace();

            GUI.enabled = hasStage && _undoStack.Count > 0;
            if (GUILayout.Button("Undo", EditorStyles.toolbarButton, GUILayout.Width(44f))) Undo();
            GUI.enabled = hasStage && _redoStack.Count > 0;
            if (GUILayout.Button("Redo", EditorStyles.toolbarButton, GUILayout.Width(44f))) Redo();

            GUILayout.Space(4f);
            GUI.enabled = hasStage;
            if (GUILayout.Button("Locate", EditorStyles.toolbarButton, GUILayout.Width(52f)))
            {
                LocateCurrentStageFile();
            }

            if (GUILayout.Button("Revert", EditorStyles.toolbarButton, GUILayout.Width(50f)))
            {
                RevertOrResetStage();
            }

            Color prevBg = GUI.backgroundColor;
            if (hasStage && _dirty) GUI.backgroundColor = new Color(0.45f, 0.92f, 0.55f);
            if (GUILayout.Button(hasStage && _dirty ? "Save *" : "Save", EditorStyles.toolbarButton, GUILayout.Width(56f)))
            {
                SaveCurrentStageToJson();
            }
            GUI.backgroundColor = prevBg;

            if (_gamePreviewEnabled) GUI.backgroundColor = new Color(0.45f, 0.90f, 0.95f);
            bool nextPreview = GUILayout.Toggle(_gamePreviewEnabled, "Game Preview", EditorStyles.toolbarButton, GUILayout.Width(90f));
            GUI.backgroundColor = prevBg;
            if (nextPreview != _gamePreviewEnabled)
            {
                _gamePreviewEnabled = nextPreview;
                if (_gamePreviewEnabled)
                {
                    _gamePreviewDirty = true;
                    RefreshGamePreviewIfNeeded();
                }
                else
                {
                    CleanupGamePreview();
                }
            }

            GUI.backgroundColor = new Color(0.98f, 0.78f, 0.35f);
            if (GUILayout.Button("Play", EditorStyles.toolbarButton, GUILayout.Width(44f)))
            {
                PlayCurrentStageInEditor();
            }
            GUI.backgroundColor = prevBg;

            GUI.enabled = _currentDatabase != null;
            if (GUILayout.Button("Tools ▾", EditorStyles.toolbarDropDown, GUILayout.Width(58f)))
            {
                ShowUtilityMenu();
            }
            GUI.enabled = true;

            EditorGUILayout.EndHorizontal();
        }

        private string BuildStageDropdownLabel(int stage)
        {
            if (_currentDatabase == null || _currentDatabase.Count == 0 || _level == null)
            {
                return "(No Stages)";
            }
            string star = _dirty ? " *" : "";
            return $"#{stage:00} {_level.stageName}{star}";
        }

        private void ShowDatabaseSelectorMenu()
        {
            RefreshDatabaseList();
            var menu = new GenericMenu();
            if (_allDatabasesCache.Count == 0)
            {
                menu.AddDisabledItem(new GUIContent("No LevelDatabases found"));
            }
            else
            {
                for (int i = 0; i < _allDatabasesCache.Count; i++)
                {
                    LevelDatabase db = _allDatabasesCache[i];
                    bool isActiveInGame = _gameSettings != null && _gameSettings.activeLevelDatabase == db;
                    string tag = isActiveInGame ? " [Active in Game]" : "";
                    string label = $"{db.DisplayName} ({db.Count} levels){tag}";
                    menu.AddItem(new GUIContent(label), db == _currentDatabase, () => TrySwitchDatabase(db));
                }
            }
            menu.ShowAsContext();
        }

        private void ShowStageSelectorMenu(int total)
        {
            var menu = new GenericMenu();
            for (int i = 1; i <= total; i++)
            {
                int stage = i;
                string stageName = (i - 1) < _stageNamesCache.Count ? _stageNamesCache[i - 1] : $"Stage {stage}";
                string label = $"Level {stage:000} - {stageName}";
                menu.AddItem(new GUIContent(label), stage == _stageNumber, () => TrySwitchStage(stage));
            }
            menu.ShowAsContext();
        }

        private void ShowUtilityMenu()
        {
            var menu = new GenericMenu();
            if (_currentDatabase != null)
            {
                menu.AddItem(new GUIContent($"Validate '{_currentDatabase.DisplayName}'"), false, ValidateCurrentDatabase);
                menu.AddItem(new GUIContent("Validate All Databases"), false, LevelValidatorMenu.ValidateAllDatabases);
                menu.AddSeparator("");
                if (_currentDatabase.Count > 0 && _level != null)
                {
                    menu.AddItem(new GUIContent("Sync Stage Filenames (Level_001..N)"), false, SyncFilenamesInCurrentDatabase);
                    menu.AddItem(new GUIContent($"Delete Stage #{_stageNumber} from '{_currentDatabase.DisplayName}'..."), false, PromptDeleteCurrentStage);
                    menu.AddSeparator("");
                }
                menu.AddItem(new GUIContent($"Open '{_currentDatabase.DisplayName}' Folder"), false, () =>
                {
                    string folder = GetDatabaseFolder(_currentDatabase);
                    EnsureFolderExists(folder);
                    var folderObj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(folder);
                    if (folderObj != null) EditorGUIUtility.PingObject(folderObj);
                });
            }
            menu.AddItem(new GUIContent("Open Levels Root Folder"), false, () =>
            {
                EnsureFolderExists(LevelsRootDir);
                var folderObj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(LevelsRootDir);
                if (folderObj != null) EditorGUIUtility.PingObject(folderObj);
            });
            menu.ShowAsContext();
        }

        private void DrawBoardCanvas(Rect rect)
        {
            if (rect.width < 40f || rect.height < 40f) return;

            ComputeCanvasLayout(rect, out Vector2 originGui, out float pxPerUnit, out Rect matRect);

            if (Event.current.type == EventType.Repaint)
            {
                Rect localRect = new Rect(0f, 0f, rect.width, rect.height);
                Vector2 localOrigin = originGui - rect.position;
                Rect localMatRect = new Rect(matRect.x - rect.x, matRect.y - rect.y, matRect.width, matRect.height);
                Rect localShadowRect = new Rect(localMatRect.x + 4f, localMatRect.y + 6f, localMatRect.width, localMatRect.height);

                GUI.BeginClip(rect);
                try
                {
                    EditorGUI.DrawRect(localRect, new Color(0.68f, 0.45f, 0.25f));

                    if (_currentDatabase == null || _level == null)
                    {
                        DrawEmptyDatabaseCanvasOverlay(localRect);
                        return;
                    }

                    EditorGUI.DrawRect(localShadowRect, new Color(0f, 0f, 0f, 0.18f));
                    EditorGUI.DrawRect(localMatRect, new Color(0.98f, 0.95f, 0.89f));
                    Handles.BeginGUI();
                    try
                    {
                        Handles.color = new Color(0.84f, 0.78f, 0.68f);
                        Handles.DrawSolidRectangleWithOutline(localMatRect, Color.clear, new Color(0.82f, 0.75f, 0.64f));

                        if (!_level.freePlacement)
                        {
                            // Draw exact gridCols x gridRows dots
                            for (int row = 0; row < _gridRows; row++)
                            {
                                for (int col = 0; col < _gridCols; col++)
                                {
                                    Vector2 world = GridIndexToWorld(col, row);
                                    Vector2 gui = WorldToGui(world, localOrigin, pxPerUnit);
                                    bool occupied = IsDotOccupied(col, row);
                                    Handles.color = occupied ? new Color(0.62f, 0.56f, 0.48f, 0.35f) : new Color(0.70f, 0.64f, 0.54f, 0.75f);
                                    Handles.DrawSolidDisc(gui, Vector3.forward, occupied ? 2.5f : 3.4f);
                                }
                            }
                        }
                        else
                        {
                            DrawFreeShapeBoardAndPhoneGuides(localRect, localMatRect, localOrigin, pxPerUnit);
                        }

                        _orderedStrandsCache.Clear();
                        _orderedStrandsCache.AddRange(_level.strands);
                        _orderedStrandsCache.Sort((a, b) => a.layerOrder.CompareTo(b.layerOrder));

                        for (int i = 0; i < _orderedStrandsCache.Count; i++)
                        {
                            YarnStrandData s = _orderedStrandsCache[i];
                            bool inPreviewCleared = _previewStep > 0 && _previewCleared.Contains(s.id);
                            DrawStrandCurve(s, localOrigin, pxPerUnit, inPreviewCleared);
                        }

                        if ((_dragMode == DragMode.NewStrand || _dragMode == DragMode.DrawPolyClick || _dragMode == DragMode.DrawFreehand) && _activeDrawPoints.Count > 0)
                        {
                            YarnColorPalette.PaletteEntry pCol = YarnColorPalette.Get(_level.strands.Count % YarnColorPalette.Count);
                            if (_dragMode == DragMode.NewStrand)
                            {
                                Vector2 pStart = _activeDrawPoints[0];
                                Vector2 pEnd = _dragCursorWorld;
                                Vector2 ctrl = (pStart + pEnd) * 0.5f;
                                var preview = new YarnStrandData(-99, _level.strands.Count % YarnColorPalette.Count, pStart, ctrl, pEnd, 999);
                                DrawStrandCurve(preview, localOrigin, pxPerUnit, false, isPreview: true);
                                DrawCatDisc(pStart, pCol, localOrigin, pxPerUnit, 14f, "?", false, false, false);
                                DrawCatDisc(pEnd, pCol, localOrigin, pxPerUnit, 13f, "+", false, false, false);
                            }
                            else
                            {
                                DrawActivePolyPreview(pCol, localOrigin, pxPerUnit, showWaypoints: _dragMode == DragMode.DrawPolyClick);
                            }
                        }

                        float relScale = GetRelativeCatScale();
                        HashSet<int> currentCleared = _previewStep > 0 ? _previewCleared : _emptyCleared;
                        for (int i = 0; i < _orderedStrandsCache.Count; i++)
                        {
                            YarnStrandData s = _orderedStrandsCache[i];
                            if (_previewStep > 0 && _previewCleared.Contains(s.id)) continue;

                            YarnColorPalette.PaletteEntry pal = YarnColorPalette.Get(s.colorIndex);
                            bool selected = s.id == _selectedStrandId;
                            bool hovered = s.id == _hoveredStrandId && !selected;
                            bool isLocked = BlockingSolver.IsStrandLocked(s, currentCleared);
                            bool isKey = s.IsKeyModifier;
                            int remainingIce = BlockingSolver.GetRemainingIceCount(s, currentCleared);
                            bool isFrozen = remainingIce > 0;
                            Color badgeCol = YarnColorPalette.ResolveModifierColor(s.modifierColor);
                            bool isFree = !isLocked && !isFrozen && !BlockingSolver.IsStrandBlocked(s.id, _level.strands, currentCleared, null, _level.blockRadius, _level.layerBlocking, _level.upperLayerOnlyBlocking);
                            float radius = Mathf.Clamp(pxPerUnit * 0.25f * Mathf.Lerp(1f, relScale, 0.72f), 7f, 22f);

                            DrawCatDisc(s.startPos, pal, localOrigin, pxPerUnit, radius, s.id.ToString(), selected, hovered, isFree, isLocked, isKey, badgeCol, remainingIce);
                            DrawCatDisc(s.endPos, pal, localOrigin, pxPerUnit, radius, s.id.ToString(), selected, hovered, isFree, isLocked, isKey, badgeCol, remainingIce);
                        }

                        for (int i = 0; i < _orderedStrandsCache.Count; i++)
                        {
                            YarnStrandData s = _orderedStrandsCache[i];
                            if (_previewStep > 0 && _previewCleared.Contains(s.id)) continue;

                            bool selected = s.id == _selectedStrandId;
                            if (!s.HasPath)
                            {
                                Vector2 midPos = BezierUtility.Evaluate(s, 0.5f);
                                Vector2 guiMid = WorldToGui(midPos, localOrigin, pxPerUnit);

                                if (selected)
                                {
                                    Handles.color = Color.white;
                                    Handles.DrawSolidDisc(guiMid, Vector3.forward, 6.5f);
                                    Handles.color = new Color(0.15f, 0.55f, 0.95f);
                                    Handles.DrawSolidDisc(guiMid, Vector3.forward, 4.5f);
                                }
                                else
                                {
                                    Handles.color = new Color(1f, 1f, 1f, 0.65f);
                                    Handles.DrawSolidDisc(guiMid, Vector3.forward, 3.6f);
                                }
                            }
                            else if (selected && s.HasHandles)
                            {
                                for (int p = 1; p < s.handles.Length - 1; p++)
                                {
                                    Vector2 vGui = WorldToGui(s.handles[p], localOrigin, pxPerUnit);
                                    bool isActiveVtx = _dragMode == DragMode.MovePathVertex && _dragStrandId == s.id && _dragPathVertexIndex == p;
                                    Handles.color = Color.white;
                                    Handles.DrawSolidDisc(vGui, Vector3.forward, isActiveVtx ? 7.2f : 5.8f);
                                    Handles.color = isActiveVtx ? new Color(1f, 0.62f, 0.08f) : new Color(0.15f, 0.55f, 0.95f);
                                    Handles.DrawSolidDisc(vGui, Vector3.forward, isActiveVtx ? 5.0f : 3.9f);
                                }
                            }
                            else if (selected && s.path.Length >= 2 && s.path.Length <= 40)
                            {
                                if (s.path.Length <= 24)
                                {
                                    for (int p = 0; p < s.path.Length - 1; p++)
                                    {
                                        Vector2 midGui = WorldToGui((s.path[p] + s.path[p + 1]) * 0.5f, localOrigin, pxPerUnit);
                                        Handles.color = new Color(1f, 1f, 1f, 0.52f);
                                        Handles.DrawSolidDisc(midGui, Vector3.forward, 3.2f);
                                    }
                                }

                                for (int p = 1; p < s.path.Length - 1; p++)
                                {
                                    Vector2 vGui = WorldToGui(s.path[p], localOrigin, pxPerUnit);
                                    bool isActiveVtx = _dragMode == DragMode.MovePathVertex && _dragStrandId == s.id && _dragPathVertexIndex == p;
                                    Handles.color = Color.white;
                                    Handles.DrawSolidDisc(vGui, Vector3.forward, isActiveVtx ? 7.2f : 5.8f);
                                    Handles.color = isActiveVtx ? new Color(1f, 0.62f, 0.08f) : new Color(0.15f, 0.55f, 0.95f);
                                    Handles.DrawSolidDisc(vGui, Vector3.forward, isActiveVtx ? 5.0f : 3.9f);
                                }
                            }
                        }

                        if (_selectedStrandId >= 0 && TryFindStrand(_selectedStrandId, out YarnStrandData sel))
                        {
                            DrawBlockingIndicators(sel, localOrigin, pxPerUnit);
                        }

                        if (_dragMode == DragMode.DrawSmoothBox || _hasSmoothBox)
                        {
                            DrawSmoothBoxOverlay(localOrigin, pxPerUnit);
                        }
                    }
                    finally
                    {
                        Handles.EndGUI();
                    }

                    DrawCanvasLegend(localRect);
                    EditorGUI.DrawRect(new Rect(localRect.width - 1f, 0f, 1f, localRect.height), new Color(0.18f, 0.14f, 0.10f, 0.65f));
                }
                finally
                {
                    GUI.EndClip();
                }
            }

            if (_currentDatabase != null && _level != null)
            {
                DrawCanvasBoxSmoothFloatingControls(rect, originGui, pxPerUnit);
                HandleCanvasMouse(rect, originGui, pxPerUnit);
            }
        }

        private void DrawStrandCurve(YarnStrandData s, Vector2 center, float pxPerUnit, bool ghosted, bool isPreview = false)
        {
            int pointCount = s.HasPath ? Mathf.Clamp(s.path.Length, 2, 721) : 23;
            bool directPath = s.HasPath && s.path.Length == pointCount;
            if (_curvePtsCache.Length != pointCount)
            {
                _curvePtsCache = new Vector3[pointCount];
            }
            if (directPath)
            {
                for (int k = 0; k < pointCount; k++)
                {
                    _curvePtsCache[k] = WorldToGui(s.path[k], center, pxPerUnit);
                }
            }
            else
            {
                for (int k = 0; k < pointCount; k++)
                {
                    float t = (float)k / (pointCount - 1);
                    _curvePtsCache[k] = WorldToGui(BezierUtility.Evaluate(s, t), center, pxPerUnit);
                }
            }

            YarnColorPalette.PaletteEntry pal = YarnColorPalette.Get(s.colorIndex);
            bool selected = s.id == _selectedStrandId;
            bool hovered = s.id == _hoveredStrandId && !selected;
            bool isStuck = !_isSolvable && !_solveOrder.Contains(s.id) && !isPreview;
            HashSet<int> curveCleared = _previewStep > 0 ? _previewCleared : _emptyCleared;
            bool isLocked = !isPreview && BlockingSolver.IsStrandLocked(s, curveCleared);
            bool isFrozen = !isPreview && BlockingSolver.IsStrandFrozen(s, curveCleared);
            float alpha = ghosted ? 0.14f : (isPreview ? 0.72f : (isLocked ? 0.55f : (isFrozen ? 0.78f : 1f)));

            float relScale = GetRelativeCatScale();
            float widthScale = relScale < 0.99f ? Mathf.Max(0.22f, relScale * 0.72f) : 1f;
            float baseWidth = Mathf.Clamp(pxPerUnit * 0.135f * widthScale, 2.2f, 12f);

            if (isStuck && !ghosted)
            {
                Handles.color = new Color(0.95f, 0.15f, 0.15f, 0.9f);
                Handles.DrawAAPolyLine(baseWidth + 5f, _curvePtsCache);
            }
            else if (selected && !ghosted)
            {
                Handles.color = new Color(1f, 0.90f, 0.25f, 0.95f);
                Handles.DrawAAPolyLine(baseWidth + 4.5f, _curvePtsCache);
            }
            else if (hovered && !ghosted)
            {
                Handles.color = new Color(1f, 1f, 1f, 0.85f);
                Handles.DrawAAPolyLine(baseWidth + 3.8f, _curvePtsCache);
            }

            if (!ghosted && !isStuck && !selected && !hovered)
            {
                Handles.color = new Color(0.99f, 0.985f, 0.97f, alpha * 0.88f);
                Handles.DrawAAPolyLine(baseWidth + 4.0f, _curvePtsCache);
            }

            Color outline = isFrozen ? Color.Lerp(pal.YarnOutline, new Color(0.18f, 0.52f, 0.72f, 1f), 0.35f) : pal.YarnOutline;
            outline.a = alpha;
            Handles.color = outline;
            Handles.DrawAAPolyLine(baseWidth + 2.2f, _curvePtsCache);

            Color main = isFrozen ? Color.Lerp(pal.YarnMain, new Color(0.74f, 0.92f, 1.0f, 1f), 0.32f) : pal.YarnMain;
            main.a = alpha;
            Handles.color = main;
            Handles.DrawAAPolyLine(baseWidth, _curvePtsCache);
        }

        private void DrawCatDisc(
            Vector2 worldPos,
            YarnColorPalette.PaletteEntry pal,
            Vector2 center,
            float pxPerUnit,
            float radius,
            string label,
            bool selected,
            bool hovered,
            bool isFree,
            bool isLocked = false,
            bool isKey = false,
            Color badgeColor = default,
            int remainingIce = 0)
        {
            Vector2 gui = WorldToGui(worldPos, center, pxPerUnit);
            bool isFrozen = remainingIce > 0;

            float earH = radius * 0.48f;
            var leftEar = new Vector3[]
            {
                new Vector3(gui.x - radius * 0.68f, gui.y - radius * 0.28f),
                new Vector3(gui.x - radius * 0.56f, gui.y - radius - earH),
                new Vector3(gui.x - radius * 0.10f, gui.y - radius * 0.68f)
            };
            var rightEar = new Vector3[]
            {
                new Vector3(gui.x + radius * 0.68f, gui.y - radius * 0.28f),
                new Vector3(gui.x + radius * 0.56f, gui.y - radius - earH),
                new Vector3(gui.x + radius * 0.10f, gui.y - radius * 0.68f)
            };
            Handles.color = pal.YarnOutline;
            Handles.DrawAAConvexPolygon(leftEar);
            Handles.DrawAAConvexPolygon(rightEar);

            if (selected)
            {
                Handles.color = new Color(1f, 0.92f, 0.2f, 0.95f);
                Handles.DrawSolidDisc(gui, Vector3.forward, radius + 3.8f);
            }
            else if (hovered)
            {
                Handles.color = new Color(1f, 1f, 1f, 0.92f);
                Handles.DrawSolidDisc(gui, Vector3.forward, radius + 3.2f);
            }
            else if (isLocked)
            {
                Color c = badgeColor.a > 0f ? badgeColor : new Color(0.95f, 0.55f, 0.12f, 0.90f);
                Handles.color = new Color(c.r, c.g, c.b, 0.92f);
                Handles.DrawSolidDisc(gui, Vector3.forward, radius + 2.6f);
            }
            else if (isFrozen)
            {
                Handles.color = new Color(0.22f, 0.74f, 0.97f, 0.92f);
                Handles.DrawSolidDisc(gui, Vector3.forward, radius + 2.6f);
            }
            else if (isKey)
            {
                Color c = badgeColor.a > 0f ? badgeColor : new Color(0.95f, 0.75f, 0.12f, 0.90f);
                Handles.color = new Color(c.r, c.g, c.b, 0.92f);
                Handles.DrawSolidDisc(gui, Vector3.forward, radius + 2.4f);
            }
            else if (isFree)
            {
                Handles.color = new Color(0.18f, 0.78f, 0.36f, 0.85f);
                Handles.DrawSolidDisc(gui, Vector3.forward, radius + 2.5f);
            }

            Handles.color = pal.YarnOutline;
            Handles.DrawSolidDisc(gui, Vector3.forward, radius);
            Handles.color = isLocked
                ? new Color(0.84f, 0.80f, 0.76f)
                : (isFrozen ? new Color(0.84f, 0.95f, 1.0f) : new Color(1f, 0.99f, 0.97f));
            Handles.DrawSolidDisc(gui, Vector3.forward, radius * 0.82f);

            if (_catLabelStyle == null)
            {
                _catLabelStyle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
                _catLabelStyle.normal.textColor = new Color(0.18f, 0.14f, 0.12f);
            }
            _catLabelStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(radius * 0.68f), 7, 13);
            _catLabelStyle.normal.textColor = new Color(0.18f, 0.14f, 0.12f);
            GUI.Label(new Rect(gui.x - radius, gui.y - radius, radius * 2f, radius * 2f), label, _catLabelStyle);

            if (isLocked || isKey || isFrozen)
            {
                float badgeR = Mathf.Clamp(radius * 0.48f, 5.5f, 10f);
                Vector2 bPos = new Vector2(gui.x + radius * 0.62f, gui.y + radius * 0.62f);
                Color bCol = isFrozen
                    ? new Color(0.03f, 0.56f, 0.85f, 1f)
                    : (badgeColor.a > 0f ? badgeColor : new Color(0.28f, 0.20f, 0.14f, 1f));

                Handles.color = Color.white;
                Handles.DrawSolidDisc(bPos, Vector3.forward, badgeR + 1.4f);
                Handles.color = bCol;
                Handles.DrawSolidDisc(bPos, Vector3.forward, badgeR);

                _catLabelStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(badgeR * 1.15f), 7, 11);
                _catLabelStyle.normal.textColor = Color.white;
                string badgeText = isFrozen ? remainingIce.ToString() : (isKey ? "K" : "L");
                GUI.Label(new Rect(bPos.x - badgeR, bPos.y - badgeR, badgeR * 2f, badgeR * 2f), badgeText, _catLabelStyle);
                _catLabelStyle.normal.textColor = new Color(0.18f, 0.14f, 0.12f);
            }
        }

        private void DrawBlockingIndicators(YarnStrandData target, Vector2 center, float pxPerUnit)
        {
            BezierUtility.SampleCurve(target, 28, _blockingPolyCache);
            Vector2 targetMid = WorldToGui(BezierUtility.Evaluate(target, 0.5f), center, pxPerUnit);
            float blockRadius = _level != null && _level.blockRadius > 0f ? _level.blockRadius : BlockingSolver.CatOnYarnBlockRadius;

            if (target.hasUnlockDependency && TryFindStrand(target.unlockedBy, out YarnStrandData keyStrand))
            {
                if (_previewStep == 0 || !_previewCleared.Contains(keyStrand.id))
                {
                    Color linkCol = YarnColorPalette.ResolveModifierColor(target.modifierColor);
                    Handles.color = new Color(linkCol.r, linkCol.g, linkCol.b, 0.95f);
                    Handles.DrawDottedLine(WorldToGui(keyStrand.startPos, center, pxPerUnit), targetMid, 4f);
                }
            }

            if (target.hasUnlockTarget && TryFindStrand(target.unlockTargetId, out YarnStrandData lockStrand))
            {
                if (_previewStep == 0 || !_previewCleared.Contains(lockStrand.id))
                {
                    Color linkCol = YarnColorPalette.ResolveModifierColor(target.modifierColor);
                    Handles.color = new Color(linkCol.r, linkCol.g, linkCol.b, 0.95f);
                    Handles.DrawDottedLine(WorldToGui(lockStrand.startPos, center, pxPerUnit), targetMid, 4f);
                }
            }

            foreach (YarnStrandData other in _level.strands)
            {
                if (other.id == target.id) continue;
                if (_previewStep > 0 && _previewCleared.Contains(other.id)) continue;
                if (_level.upperLayerOnlyBlocking && other.layerOrder <= target.layerOrder) continue;

                float d1 = BezierUtility.DistancePointToPolyline(other.startPos, _blockingPolyCache);
                float d2 = BezierUtility.DistancePointToPolyline(other.endPos, _blockingPolyCache);
                if (d1 <= blockRadius)
                {
                    Handles.color = new Color(0.95f, 0.25f, 0.20f, 0.9f);
                    Handles.DrawDottedLine(WorldToGui(other.startPos, center, pxPerUnit), targetMid, 4f);
                }
                if (d2 <= blockRadius)
                {
                    Handles.color = new Color(0.95f, 0.25f, 0.20f, 0.9f);
                    Handles.DrawDottedLine(WorldToGui(other.endPos, center, pxPerUnit), targetMid, 4f);
                }
                if (_level.layerBlocking && other.layerOrder > target.layerOrder)
                {
                    BezierUtility.SampleCurve(other, 28, _crossPolyB);
                    if (BezierUtility.TryFindFirstPolylineCrossing(_blockingPolyCache, _crossPolyB, out Vector2 crossPt))
                    {
                        Handles.color = new Color(0.95f, 0.52f, 0.14f, 0.92f);
                        Handles.DrawDottedLine(WorldToGui(crossPt, center, pxPerUnit), targetMid, 4f);
                    }
                }
            }
        }

        private void DrawCanvasLegend(Rect rect)
        {
            if (_legendStyle == null)
            {
                _legendStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter };
            }

            Rect pill = new Rect(rect.x + 10f, rect.y + 8f, 348f, 24f);
            EditorGUI.DrawRect(pill, new Color(0.12f, 0.10f, 0.09f, 0.78f));
            _legendStyle.normal.textColor = _isSolvable ? new Color(0.55f, 0.98f, 0.62f) : new Color(1f, 0.45f, 0.45f);
            string shapeTag;
            if (_level.freePlacement)
            {
                bool hasFixedArea = _level.boardWidth > 0.01f && _level.boardHeight > 0.01f;
                shapeTag = hasFixedArea ? $"Free {_level.boardWidth:0.#}×{_level.boardHeight:0.#}" : "Free (Auto)";
            }
            else
            {
                shapeTag = $"Grid {_gridCols}×{_gridRows}";
            }
            if (_level.layerBlocking) shapeTag += " • LayerBlk";
            if (_level.upperLayerOnlyBlocking) shapeTag += " • TopZ";
            string msg = _isSolvable
                ? $"SOLVABLE  |  {shapeTag}  |  Free: {_level.strands.Count - _blockedAtStart.Count}/{_level.strands.Count}"
                : $"DEADLOCK  |  {_level.strands.Count - _solveOrder.Count} strands stuck";
            GUI.Label(pill, msg, _legendStyle);

            if (_hoveredStrandId >= 0 && TryFindStrand(_hoveredStrandId, out YarnStrandData hov))
            {
                YarnColorPalette.PaletteEntry pal = YarnColorPalette.Get(hov.colorIndex);
                string colorName = GetPaletteDisplayName(pal, hov.colorIndex);
                BlockingSolver.IsStrandBlocked(hov.id, _level.strands, _emptyCleared, _hoverBlockersCache, _level.blockRadius, _level.layerBlocking, _level.upperLayerOnlyBlocking);
                string modTag = hov.IsKeyModifier
                    ? $"Key ({(string.IsNullOrEmpty(hov.modifierColor) ? "link" : hov.modifierColor)} → #{hov.UnlockTargetId})  •  "
                    : string.Empty;
                string blkText;
                if (BlockingSolver.IsStrandLocked(hov, _emptyCleared))
                {
                    string cTag = string.IsNullOrEmpty(hov.modifierColor) ? string.Empty : hov.modifierColor + ", ";
                    blkText = $"Locked ({cTag}key #{hov.unlockedBy})";
                }
                else if (BlockingSolver.IsStrandFrozen(hov, _emptyCleared))
                {
                    blkText = $"Frozen ({hov.iceCount} yarns to thaw)";
                }
                else
                {
                    blkText = _hoverBlockersCache.Count == 0 ? "Free" : "Blocked by #" + string.Join(", #", _hoverBlockersCache);
                }
                string hovMsg = $"Cat #{hov.id}  •  {colorName}  •  {modTag}{blkText}";
                float hovW = Mathf.Min(rect.width - 316f, Mathf.Max(200f, hovMsg.Length * 6.4f + 26f));
                if (hovW > 120f)
                {
                    Rect hovPill = new Rect(rect.xMax - hovW - 10f, rect.y + 8f, hovW, 24f);
                    EditorGUI.DrawRect(hovPill, new Color(0.12f, 0.10f, 0.09f, 0.84f));
                    EditorGUI.DrawRect(new Rect(hovPill.x + 6f, hovPill.y + 6f, 12f, 12f), pal.YarnMain);
                    _legendStyle.normal.textColor = Color.white;
                    Rect textRect = new Rect(hovPill.x + 22f, hovPill.y, hovPill.width - 26f, hovPill.height);
                    GUI.Label(textRect, hovMsg, _legendStyle);
                }
            }
        }

        private void DrawActivePolyPreview(YarnColorPalette.PaletteEntry pal, Vector2 center, float pxPerUnit, bool showWaypoints)
        {
            int rawCount = _activeDrawPoints.Count;
            if (rawCount == 0) return;

            List<Vector2> curvePts = _activeDrawPoints;
            if (!showWaypoints && _dragMode == DragMode.DrawFreehand)
            {
                FreehandCurveUtility.BuildLiveFreehandPreview(_activeDrawPoints, _dragCursorWorld, _freehandSmoothness, _freehandSharpCorners, _liveSmoothPreviewPts);
                if (_liveSmoothPreviewPts.Count >= 2) curvePts = _liveSmoothPreviewPts;
            }
            else if (showWaypoints && _polySmoothCurve)
            {
                _liveSmoothPreviewPts.Clear();
                _liveSmoothPreviewPts.AddRange(_activeDrawPoints);
                if (Vector2.Distance(_activeDrawPoints[rawCount - 1], _dragCursorWorld) >= 0.05f)
                {
                    _liveSmoothPreviewPts.Add(_dragCursorWorld);
                }
                if (_liveSmoothPreviewPts.Count >= 3)
                {
                    curvePts = FreehandCurveUtility.FitSplineThroughAnchors(_liveSmoothPreviewPts, 0.09f);
                }
                else
                {
                    curvePts = _liveSmoothPreviewPts;
                }
            }

            int curveCount = curvePts.Count;
            if (_activeDrawPreviewCache.Length != curveCount)
            {
                _activeDrawPreviewCache = new Vector3[curveCount];
            }
            for (int i = 0; i < curveCount; i++)
            {
                _activeDrawPreviewCache[i] = WorldToGui(curvePts[i], center, pxPerUnit);
            }

            Color outline = pal.YarnOutline;
            outline.a = 0.78f;
            Color main = pal.YarnMain;
            main.a = 0.85f;

            if (curveCount >= 2)
            {
                Handles.color = outline;
                Handles.DrawAAPolyLine(7.5f, _activeDrawPreviewCache);
                Handles.color = main;
                Handles.DrawAAPolyLine(5.0f, _activeDrawPreviewCache);
            }

            Vector2 lastRawGui = WorldToGui(_activeDrawPoints[rawCount - 1], center, pxPerUnit);
            Vector2 cursorGui = WorldToGui(_dragCursorWorld, center, pxPerUnit);
            if (showWaypoints)
            {
                Handles.color = new Color(main.r, main.g, main.b, 0.55f);
                Handles.DrawDottedLine(lastRawGui, cursorGui, 4f);

                for (int i = 1; i < rawCount; i++)
                {
                    Vector2 wpGui = WorldToGui(_activeDrawPoints[i], center, pxPerUnit);
                    Handles.color = Color.white;
                    Handles.DrawSolidDisc(wpGui, Vector3.forward, 5.5f);
                    Handles.color = new Color(0.15f, 0.55f, 0.95f);
                    Handles.DrawSolidDisc(wpGui, Vector3.forward, 3.7f);
                }
            }

            DrawCatDisc(_activeDrawPoints[0], pal, center, pxPerUnit, 14f, "?", false, false, false);
            DrawCatDisc(_dragCursorWorld, pal, center, pxPerUnit, 12f, "+", false, false, false);
        }

        private void HandleCanvasMouse(Rect rect, Vector2 center, float pxPerUnit)
        {
            Event e = Event.current;
            if (!rect.Contains(e.mousePosition))
            {
                if (_dragMode == DragMode.None)
                {
                    if (_hoveredStrandId != -1) _hoveredStrandId = -1;
                    return;
                }
            }

            Vector2 cursorWorld = GuiToWorld(e.mousePosition, center, pxPerUnit);

            if (e.type == EventType.MouseMove)
            {
                if (_dragMode == DragMode.DrawPolyClick)
                {
                    _dragCursorWorld = (!_level.freePlacement && _snapToGrid && !e.alt && TryGetClosestGridDot(cursorWorld, 0.36f, out int gc, out int gr))
                        ? GridIndexToWorld(gc, gr)
                        : cursorWorld;
                    Repaint();
                }
                else if (_dragMode == DragMode.None)
                {
                    _hoveredStrandId = TryHitStrandElement(e.mousePosition, center, pxPerUnit, out int hoverId, out _)
                        ? hoverId
                        : -1;
                }
            }

            if (e.type == EventType.MouseDown && e.button == 1)
            {
                if (_dragMode == DragMode.DrawPolyClick)
                {
                    if (_activeDrawPoints.Count >= 2) FinishPolyClickStrand();
                    else CancelActiveDrag();
                    e.Use();
                    return;
                }

                if (_dragMode != DragMode.None)
                {
                    CancelActiveDrag();
                    e.Use();
                    return;
                }

                if (TryHitSelectedPolyVertex(e.mousePosition, center, pxPerUnit, out int vIdx))
                {
                    ShowVertexContextMenu(_selectedStrandId, vIdx);
                    e.Use();
                    return;
                }

                if (TryHitStrandElement(e.mousePosition, center, pxPerUnit, out int hitId, out _))
                {
                    SelectStrand(hitId);
                    ShowStrandContextMenu(hitId);
                    e.Use();
                }
                return;
            }

            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
            {
                GUIUtility.keyboardControl = 0;

                if (_toolMode == DrawToolMode.PolyClick)
                {
                    Vector2 ptWorld = (!_level.freePlacement && _snapToGrid && !e.alt && TryGetClosestGridDot(cursorWorld, 0.40f, out int gc, out int gr))
                        ? GridIndexToWorld(gc, gr)
                        : cursorWorld;

                    if (_dragMode == DragMode.DrawPolyClick)
                    {
                        if (e.clickCount >= 2)
                        {
                            if (_activeDrawPoints.Count == 1 || Vector2.Distance(_activeDrawPoints[_activeDrawPoints.Count - 1], ptWorld) > 0.08f)
                            {
                                _activeDrawPoints.Add(ptWorld);
                            }
                            FinishPolyClickStrand();
                        }
                        else
                        {
                            if (_activeDrawPoints.Count == 0 || Vector2.Distance(_activeDrawPoints[_activeDrawPoints.Count - 1], ptWorld) > 0.04f)
                            {
                                _activeDrawPoints.Add(ptWorld);
                            }
                            _dragCursorWorld = ptWorld;
                        }
                        e.Use();
                        return;
                    }

                    if (!_level.freePlacement)
                    {
                        if (!TryGetClosestGridDot(cursorWorld, 0.42f, out int sc, out int sr) || IsDotOccupied(sc, sr))
                        {
                            return;
                        }
                        ptWorld = GridIndexToWorld(sc, sr);
                    }

                    _pendingDragUndo = CaptureSnapshot();
                    LockDragBounds();
                    _activeDrawPoints.Clear();
                    _activeDrawPoints.Add(ptWorld);
                    _dragCursorWorld = ptWorld;
                    _dragMode = DragMode.DrawPolyClick;
                    e.Use();
                    return;
                }

                if (_toolMode == DrawToolMode.FreehandPen)
                {
                    Vector2 startPt = cursorWorld;
                    if (!_level.freePlacement)
                    {
                        if (!TryGetClosestGridDot(cursorWorld, 0.42f, out int sc, out int sr) || IsDotOccupied(sc, sr))
                        {
                            return;
                        }
                        startPt = GridIndexToWorld(sc, sr);
                    }

                    _pendingDragUndo = CaptureSnapshot();
                    LockDragBounds();
                    _activeDrawPoints.Clear();
                    _activeDrawPoints.Add(startPt);
                    _dragCursorWorld = startPt;
                    _dragMode = DragMode.DrawFreehand;
                    e.Use();
                    return;
                }

                if (_toolMode == DrawToolMode.BoxSmooth)
                {
                    _smoothBoxDragStartWorld = cursorWorld;
                    _dragCursorWorld = cursorWorld;
                    _dragMode = DragMode.DrawSmoothBox;
                    e.Use();
                    return;
                }

                if (_toolMode == DrawToolMode.SelectEdit && _selectedStrandId >= 0 && TryFindStrandIndex(_selectedStrandId, out int selIdx))
                {
                    float segmentHitRadius = Mathf.Max(0.20f, 16f / Mathf.Max(pxPerUnit, 16f));
                    YarnStrandData sel = _level.strands[selIdx];
                    if (!sel.HasPath)
                    {
                        if (e.shift && TryFindClosestBezierPoint(sel, cursorWorld, segmentHitRadius, out float bestT, out Vector2 curvePt))
                        {
                            _pendingDragUndo = CaptureSnapshot();
                            LockDragBounds();
                            int newIdx = ConvertBezierAndInsertPoint(selIdx, bestT, curvePt);
                            _dragMode = DragMode.MovePathVertex;
                            _dragStrandId = sel.id;
                            _dragPathVertexIndex = newIdx;
                            e.Use();
                            return;
                        }

                        Vector2 guiMid = WorldToGui(BezierUtility.Evaluate(sel, 0.5f), center, pxPerUnit);
                        if (Vector2.Distance(e.mousePosition, guiMid) <= 13f)
                        {
                            _pendingDragUndo = CaptureSnapshot();
                            LockDragBounds();
                            _dragMode = DragMode.MoveControl;
                            _dragStrandId = sel.id;
                            e.Use();
                            return;
                        }
                    }
                    else
                    {
                        if (TryHitSelectedPolyVertex(e.mousePosition, center, pxPerUnit, out int vIdx))
                        {
                            int controlCount = sel.HasHandles ? sel.handles.Length : sel.path.Length;
                            if (e.alt && controlCount > 2)
                            {
                                PushUndoState();
                                RemovePathVertex(selIdx, vIdx);
                                e.Use();
                                return;
                            }

                            _pendingDragUndo = CaptureSnapshot();
                            LockDragBounds();
                            _dragMode = DragMode.MovePathVertex;
                            _dragStrandId = sel.id;
                            _dragPathVertexIndex = vIdx;
                            e.Use();
                            return;
                        }

                        if (e.shift)
                        {
                            if (sel.HasHandles)
                            {
                                if (TryFindSelectedHandleInsert(sel, cursorWorld, segmentHitRadius, out int insertHandleAt, out Vector2 insertHandlePt))
                                {
                                    _pendingDragUndo = CaptureSnapshot();
                                    LockDragBounds();
                                    InsertPathVertex(selIdx, insertHandleAt, insertHandlePt);
                                    _dragMode = DragMode.MovePathVertex;
                                    _dragStrandId = sel.id;
                                    _dragPathVertexIndex = insertHandleAt;
                                    e.Use();
                                    return;
                                }
                            }
                            else if (sel.path.Length <= 40)
                            {
                                if (TryFindSelectedPolySegmentInsert(sel, cursorWorld, segmentHitRadius, out int insertAt, out Vector2 insertPt))
                                {
                                    _pendingDragUndo = CaptureSnapshot();
                                    LockDragBounds();
                                    InsertPathVertex(selIdx, insertAt, insertPt);
                                    _dragMode = DragMode.MovePathVertex;
                                    _dragStrandId = sel.id;
                                    _dragPathVertexIndex = insertAt;
                                    e.Use();
                                    return;
                                }
                            }
                            else if (TryFindClosestBezierPoint(sel, cursorWorld, segmentHitRadius, out _, out _))
                            {
                                ShowNotification(new GUIContent("Dense smooth path (>40 pts): click 'Edit Handles' first to add/move dots."));
                                e.Use();
                                return;
                            }
                        }
                    }
                }

                if (_toolMode == DrawToolMode.SelectEdit && TryHitStrandElement(e.mousePosition, center, pxPerUnit, out int hitStrandId, out DragMode hitMode))
                {
                    SelectStrand(hitStrandId);
                    _pendingDragUndo = CaptureSnapshot();
                    LockDragBounds();
                    _dragMode = hitMode;
                    _dragStrandId = hitStrandId;
                    e.Use();
                    return;
                }

                if (!_level.freePlacement && TryGetClosestGridDot(cursorWorld, 0.36f, out int col, out int row) && !IsDotOccupied(col, row))
                {
                    _pendingDragUndo = CaptureSnapshot();
                    LockDragBounds();
                    _dragMode = DragMode.NewStrand;
                    _newStartDot = (col, row);
                    _activeDrawPoints.Clear();
                    _activeDrawPoints.Add(GridIndexToWorld(col, row));
                    _dragCursorWorld = _activeDrawPoints[0];
                    e.Use();
                    return;
                }

                if (_level.freePlacement && _toolMode == DrawToolMode.Curve)
                {
                    _pendingDragUndo = CaptureSnapshot();
                    LockDragBounds();
                    _dragMode = DragMode.NewStrand;
                    _activeDrawPoints.Clear();
                    _activeDrawPoints.Add(cursorWorld);
                    _dragCursorWorld = cursorWorld;
                    e.Use();
                    return;
                }

                if (_toolMode == DrawToolMode.Curve && TryHitStrandElement(e.mousePosition, center, pxPerUnit, out int curHitId, out _))
                {
                    SelectStrand(curHitId);
                    e.Use();
                    return;
                }

                SelectStrand(-1);
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && e.button == 0 && _dragMode != DragMode.None)
            {
                if (_dragMode == DragMode.NewStrand)
                {
                    _dragCursorWorld = cursorWorld;
                    if (!_level.freePlacement && TryGetClosestGridDot(cursorWorld, 0.36f, out int col, out int row) &&
                        (col != _newStartDot.col || row != _newStartDot.row) && !IsDotOccupied(col, row))
                    {
                        _dragCursorWorld = GridIndexToWorld(col, row);
                    }
                    e.Use();
                }
                else if (_dragMode == DragMode.DrawSmoothBox)
                {
                    _dragCursorWorld = cursorWorld;
                    e.Use();
                }
                else if (_dragMode == DragMode.DrawFreehand)
                {
                    if (_activeDrawPoints.Count == 0 || Vector2.Distance(_activeDrawPoints[_activeDrawPoints.Count - 1], cursorWorld) >= 0.03f)
                    {
                        _activeDrawPoints.Add(cursorWorld);
                    }
                    _dragCursorWorld = cursorWorld;
                    e.Use();
                }
                else if (TryFindStrandIndex(_dragStrandId, out int idx))
                {
                    Vector2 clampedGui = new Vector2(
                        Mathf.Clamp(e.mousePosition.x, rect.x + 12f, rect.xMax - 12f),
                        Mathf.Clamp(e.mousePosition.y, rect.y + 12f, rect.yMax - 12f));
                    Vector2 clampedWorld = GuiToWorld(clampedGui, center, pxPerUnit);

                    YarnStrandData s = _level.strands[idx];
                    if (_dragMode == DragMode.MoveControl && !s.HasPath)
                    {
                        Vector2 chordMid = (s.startPos + s.endPos) * 0.5f;
                        s.controlPos = clampedWorld * 2f - chordMid;
                        _level.strands[idx] = s;
                        MarkModified(recomputeOnly: true);
                    }
                    else if (_dragMode == DragMode.MovePathVertex && s.HasPath)
                    {
                        Vector2 targetPos = clampedWorld;
                        if (!_level.freePlacement && _snapToGrid && !e.alt && TryGetClosestGridDot(clampedWorld, 0.28f, out int col, out int row))
                        {
                            targetPos = GridIndexToWorld(col, row);
                        }

                        if (s.HasHandles && _dragPathVertexIndex > 0 && _dragPathVertexIndex < s.handles.Length - 1)
                        {
                            s.handles[_dragPathVertexIndex] = targetPos;
                            RebuildSplineFromHandles(ref s);
                            _level.strands[idx] = s;
                            MarkModified(recomputeOnly: true);
                        }
                        else if (!s.HasHandles && _dragPathVertexIndex > 0 && _dragPathVertexIndex < s.path.Length - 1)
                        {
                            s.path[_dragPathVertexIndex] = targetPos;
                            s.controlPos = s.path[s.path.Length / 2];
                            _level.strands[idx] = s;
                            MarkModified(recomputeOnly: true);
                        }
                    }
                    else if (_dragMode == DragMode.MoveStartCat || _dragMode == DragMode.MoveEndCat)
                    {
                        Vector2 targetPos = cursorWorld;
                        if (!_level.freePlacement && _snapToGrid && !e.alt)
                        {
                            if (TryGetClosestGridDot(cursorWorld, 0.42f, out int col, out int row) &&
                                !IsDotOccupiedByOther(col, row, s.id, _dragMode == DragMode.MoveStartCat))
                            {
                                targetPos = GridIndexToWorld(col, row);
                            }
                            else
                            {
                                e.Use();
                                return;
                            }
                        }

                        if (_dragMode == DragMode.MoveStartCat)
                        {
                            s.startPos = targetPos;
                            if (s.HasPath) s.path[0] = targetPos;
                            if (s.HasHandles) RebuildSplineFromHandles(ref s);
                        }
                        else
                        {
                            s.endPos = targetPos;
                            if (s.HasPath) s.path[s.path.Length - 1] = targetPos;
                            if (s.HasHandles) RebuildSplineFromHandles(ref s);
                        }

                        _level.strands[idx] = s;
                        MarkModified(recomputeOnly: true);
                    }
                    e.Use();
                }
            }
            else if (e.type == EventType.MouseUp && e.button == 0 && _dragMode != DragMode.None && _dragMode != DragMode.DrawPolyClick)
            {
                if (_dragMode == DragMode.NewStrand)
                {
                    if (!_level.freePlacement)
                    {
                        if (TryGetClosestGridDot(cursorWorld, 0.42f, out int endCol, out int endRow) &&
                            (endCol != _newStartDot.col || endRow != _newStartDot.row) &&
                            !IsDotOccupied(endCol, endRow))
                        {
                            CommitUndoSnapshot(_pendingDragUndo);
                            AddNewStrand(_newStartDot, (endCol, endRow));
                        }
                    }
                    else if (_activeDrawPoints.Count > 0 && Vector2.Distance(_activeDrawPoints[0], cursorWorld) >= 0.24f)
                    {
                        CommitUndoSnapshot(_pendingDragUndo);
                        AddNewFreeCurveStrand(_activeDrawPoints[0], cursorWorld);
                    }
                }
                else if (_dragMode == DragMode.DrawFreehand)
                {
                    FinishFreehandStrand(cursorWorld);
                }
                else if (_dragMode == DragMode.DrawSmoothBox)
                {
                    FinishSmoothBoxDrag(center, pxPerUnit);
                }
                else if (_pendingDragUndo != null)
                {
                    CommitUndoSnapshot(_pendingDragUndo);
                }

                _pendingDragUndo = null;
                _dragMode = DragMode.None;
                _dragStrandId = -1;
                _dragPathVertexIndex = -1;
                _activeDrawPoints.Clear();
                _hasLockedDragBounds = false;
                RecomputeValidation();
                e.Use();
            }
        }

        private void CancelActiveDrag()
        {
            if (_pendingDragUndo != null &&
                _dragMode != DragMode.NewStrand &&
                _dragMode != DragMode.DrawPolyClick &&
                _dragMode != DragMode.DrawFreehand)
            {
                RestoreSnapshot(_pendingDragUndo);
            }
            _pendingDragUndo = null;
            _dragMode = DragMode.None;
            _dragStrandId = -1;
            _dragPathVertexIndex = -1;
            _activeDrawPoints.Clear();
            _hasLockedDragBounds = false;
            RecomputeValidation();
        }

        private void DrawRightInspector()
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(InspectorWidth), GUILayout.ExpandHeight(true));
            _inspectorScroll = EditorGUILayout.BeginScrollView(_inspectorScroll);

            if (_cardBoxStyle == null)
            {
                _cardBoxStyle = new GUIStyle("HelpBox") { padding = new RectOffset(8, 8, 8, 8) };
            }
            if (_badgeStyle == null)
            {
                _badgeStyle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
            }

            if (_currentDatabase == null || _level == null)
            {
                DrawEmptyDatabaseInspector();
                EditorGUILayout.EndScrollView();
                EditorGUILayout.EndVertical();
                return;
            }

            _showHelpTips = EditorGUILayout.Foldout(_showHelpTips, "Quick Controls", true);
            if (_showHelpTips)
            {
                EditorGUILayout.HelpBox(
                    "• Select (1/V): Drag Cats, Bezier Handle, or Poly Vertices\n" +
                    "• Poly Edit: Shift+Click line to add point • Alt+Click dot to delete\n" +
                    "• Curve (2) / Poly (3) / Freehand (4): Draw new strands\n" +
                    "• Box Smooth (5/B): Drag square over kinks -> Smooth Area\n" +
                    "• Esc: Cancel/clear box • Del: Delete strand",
                    MessageType.None);
            }

            EditorGUILayout.BeginVertical(_cardBoxStyle);
            EditorGUILayout.LabelField($"Stage #{_stageNumber:00} / {_currentDatabase.Count}  •  {_currentDatabase.DisplayName}", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            string newName = EditorGUILayout.TextField("Name", _level.stageName);
            int newCols = _gridCols;
            int newRows = _gridRows;
            float newBlockRadius = _level.blockRadius;
            float newBoardWidth = _level.boardWidth;
            float newBoardHeight = _level.boardHeight;
            bool hasFixedArea = _level.freePlacement && _level.boardWidth > 0.01f && _level.boardHeight > 0.01f;
            if (!_level.freePlacement)
            {
                newCols = EditorGUILayout.IntSlider("Grid Dots X", _gridCols, 3, 25);
                newRows = EditorGUILayout.IntSlider("Grid Dots Y", _gridRows, 3, 25);
            }
            else
            {
                newBlockRadius = EditorGUILayout.Slider("Block Radius (0=0.48)", _level.blockRadius, 0f, 0.80f);
                if (hasFixedArea)
                {
                    newBoardWidth = Mathf.Round(EditorGUILayout.Slider(new GUIContent("Area Width", "Fixed Free-Shape playable width (carpet adds padding around it)"), _level.boardWidth, 2.4f, 9.0f) * 20f) * 0.05f;
                    newBoardHeight = Mathf.Round(EditorGUILayout.Slider(new GUIContent("Area Height", "Fixed Free-Shape playable height (carpet adds padding around it)"), _level.boardHeight, 2.4f, 11.0f) * 20f) * 0.05f;
                }
            }
            float defaultCatScale = _gameSettings != null ? _gameSettings.catBaseScale : 0.78f;
            float newCatScale = Mathf.Max(0f, EditorGUILayout.FloatField($"Cat Scale (0 = {defaultCatScale:0.00})", _level.nodeScale));
            bool newLayerBlocking = EditorGUILayout.Toggle(
                new GUIContent("Layer Crossing Blocks", "Dual Blocking (v4): a higher-layer yarn crossing over a lower yarn also blocks it."),
                _level.layerBlocking);
            bool newUpperOnly = EditorGUILayout.Toggle(
                new GUIContent("Upper Layers Only", "Pro z-order rule: lower-layer cats never block higher-layer yarns."),
                _level.upperLayerOnlyBlocking);
            if (EditorGUI.EndChangeCheck())
            {
                PushUndoState();
                _level.stageName = newName;
                _level.maxLives = FixedLives;
                _gridCols = newCols;
                _gridRows = newRows;
                _level.gridCols = newCols;
                _level.gridRows = newRows;
                _level.blockRadius = newBlockRadius;
                _level.boardWidth = newBoardWidth;
                _level.boardHeight = newBoardHeight;
                _level.nodeScale = newCatScale;
                _level.layerBlocking = newLayerBlocking;
                _level.upperLayerOnlyBlocking = newUpperOnly;
                _dirty = true;
                _gamePreviewDirty = true;
                RecomputeValidation();
            }

            if (_level.freePlacement)
            {
                DrawFreeShapeCarpetControls();
            }

            if (!_level.freePlacement)
            {
                _snapToGrid = EditorGUILayout.Toggle("Snap Cats to Grid", _snapToGrid);
            }
            if (_gamePreviewEnabled)
            {
                bool nextFit = EditorGUILayout.Toggle("Game Preview: Fit Board", _gamePreviewFitBoard);
                if (nextFit != _gamePreviewFitBoard)
                {
                    _gamePreviewFitBoard = nextFit;
                    _gamePreviewDirty = true;
                }
            }

            GUILayout.Space(4f);
            EditorGUILayout.LabelField("Order & Database Actions", EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();
            GUI.enabled = _stageNumber > 1;
            if (GUILayout.Button("▲ Earlier", EditorStyles.miniButtonLeft, GUILayout.Height(20f)))
            {
                MoveStageInCurrentDatabase(-1);
                GUI.enabled = true;
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                EditorGUILayout.EndScrollView();
                EditorGUILayout.EndVertical();
                return;
            }
            GUI.enabled = _stageNumber < _currentDatabase.Count;
            if (GUILayout.Button("▼ Later", EditorStyles.miniButtonMid, GUILayout.Height(20f)))
            {
                MoveStageInCurrentDatabase(+1);
                GUI.enabled = true;
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                EditorGUILayout.EndScrollView();
                EditorGUILayout.EndVertical();
                return;
            }
            GUI.enabled = true;
            if (GUILayout.Button("Duplicate", EditorStyles.miniButtonRight, GUILayout.Height(20f)))
            {
                DuplicateCurrentStageInDatabase();
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                EditorGUILayout.EndScrollView();
                EditorGUILayout.EndVertical();
                return;
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Copy to DB ▾", EditorStyles.miniButtonLeft, GUILayout.Height(20f)))
            {
                ShowTargetDatabaseMenu(moveFromCurrent: false);
            }
            if (GUILayout.Button("Move to DB ▾", EditorStyles.miniButtonRight, GUILayout.Height(20f)))
            {
                ShowTargetDatabaseMenu(moveFromCurrent: true);
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            GUILayout.Space(4f);

            EditorGUILayout.BeginVertical(_cardBoxStyle);
            Color prev = GUI.color;
            GUI.color = _isSolvable ? new Color(0.55f, 1f, 0.65f) : new Color(1f, 0.55f, 0.55f);
            EditorGUILayout.LabelField(_isSolvable ? "STATUS: SOLVABLE ✓" : "STATUS: DEADLOCK ✗", _badgeStyle);
            GUI.color = prev;

            int total = _level.strands.Count;
            int freeCount = total - _blockedAtStart.Count;
            EditorGUILayout.LabelField($"Strands: {total}   |   Free Turn 1: {freeCount}   |   Blocked: {_blockedAtStart.Count}", EditorStyles.miniLabel);

            if (!_isSolvable)
            {
                var stuckIds = new List<string>();
                foreach (var s in _level.strands)
                {
                    if (!_solveOrder.Contains(s.id)) stuckIds.Add("#" + s.id);
                }
                EditorGUILayout.HelpBox("Stuck strands: " + string.Join(", ", stuckIds) + "\nAdjust curves or cat positions so at least one stuck strand clears.", MessageType.Error);
            }

            GUILayout.Space(3f);
            EditorGUILayout.LabelField("Solve Order Preview", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            GUI.enabled = _previewStep > 0;
            if (GUILayout.Button("◀ Step", GUILayout.Height(22f))) SetPreviewStep(_previewStep - 1);
            GUI.enabled = true;
            EditorGUILayout.LabelField($"{_previewStep} / {_solveOrder.Count}", new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter }, GUILayout.Width(58f));
            GUI.enabled = _previewStep < _solveOrder.Count;
            if (GUILayout.Button("Step ▶", GUILayout.Height(22f))) SetPreviewStep(_previewStep + 1);
            GUI.enabled = _previewStep > 0;
            if (GUILayout.Button("Reset", GUILayout.Width(48f), GUILayout.Height(22f))) SetPreviewStep(0);
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            GUILayout.Space(4f);

            EditorGUILayout.BeginVertical(_cardBoxStyle);
            if (_selectedStrandId >= 0 && TryFindStrandIndex(_selectedStrandId, out int selIdx))
            {
                YarnStrandData sel = _level.strands[selIdx];
                YarnColorPalette.PaletteEntry selPal = YarnColorPalette.Get(sel.colorIndex);
                string selColorName = GetPaletteDisplayName(selPal, sel.colorIndex);
                bool blocked = _blockedAtStart.Contains(sel.id);

                EditorGUILayout.BeginHorizontal();
                Rect headerSwatch = GUILayoutUtility.GetRect(14f, 14f, GUILayout.Width(14f), GUILayout.Height(14f));
                headerSwatch.y += 2f;
                EditorGUI.DrawRect(headerSwatch, selPal.YarnOutline);
                EditorGUI.DrawRect(new Rect(headerSwatch.x + 1.5f, headerSwatch.y + 1.5f, headerSwatch.width - 3f, headerSwatch.height - 3f), selPal.YarnMain);
                EditorGUILayout.LabelField($"Cat #{sel.id}  •  {selColorName}", EditorStyles.boldLabel);
                Color prevC = GUI.color;
                GUI.color = blocked ? new Color(1f, 0.55f, 0.55f) : new Color(0.55f, 1f, 0.65f);
                EditorGUILayout.LabelField(blocked ? "Blocked" : "Free", EditorStyles.miniBoldLabel, GUILayout.Width(50f));
                GUI.color = prevC;
                EditorGUILayout.EndHorizontal();

                if (sel.hasUnlockDependency)
                {
                    string cTag = string.IsNullOrEmpty(sel.modifierColor) ? "" : $"{sel.modifierColor} ";
                    EditorGUILayout.LabelField($"Locked ({cTag}key: Cat #{sel.unlockedBy})", EditorStyles.miniBoldLabel);
                }
                else if (sel.IsKeyModifier)
                {
                    string cTag = string.IsNullOrEmpty(sel.modifierColor) ? "" : $"{sel.modifierColor} ";
                    string tgt = sel.hasUnlockTarget ? $"Cat #{sel.unlockTargetId}" : "none";
                    EditorGUILayout.LabelField($"Key ({cTag}unlocks {tgt})", EditorStyles.miniBoldLabel);
                }
                else if (sel.IsIceModifier)
                {
                    EditorGUILayout.LabelField($"Frozen Ice (needs {sel.iceCount} cleared yarns)", EditorStyles.miniBoldLabel);
                }
                if (blocked && _selectedBlockersCache.Count > 0)
                {
                    EditorGUILayout.LabelField("Blocked by: " + FormatBlockerList(_selectedBlockersCache), EditorStyles.wordWrappedMiniLabel);
                }

                GUILayout.Space(4f);
                DrawColorPaletteSection(ref sel, selIdx);

                GUILayout.Space(4f);
                DrawModifierSection(ref sel, selIdx);

                GUILayout.Space(6f);
                DrawYarnOverlapSection(sel);

                GUILayout.Space(4f);
                if (sel.HasHandles)
                {
                    EditorGUILayout.LabelField($"Smooth Curve ({Mathf.Max(0, sel.handles.Length - 2)} control dots • {sel.path.Length} pts)", EditorStyles.miniBoldLabel);
                    EditorGUILayout.LabelField("Drag blue dots (stays silky!) • Shift+Click line: +dot • Alt+Click dot: -dot", EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.BeginHorizontal();
                    GUI.enabled = sel.handles.Length > 2;
                    if (GUILayout.Button("Sharp Poly")) ConvertHandlesToSharpPoly(selIdx);
                    GUI.enabled = sel.handles.Length > 5;
                    if (GUILayout.Button("Fewer Dots")) SimplifyToEditableHandles(selIdx, Mathf.Max(4, sel.handles.Length / 2));
                    GUI.enabled = true;
                    if (GUILayout.Button("To 1-Pt Curve")) ConvertPolyToBezier(selIdx);
                    EditorGUILayout.EndHorizontal();

                    GUILayout.Space(3f);
                    EditorGUILayout.BeginHorizontal();
                    Color prevBoxBg = GUI.backgroundColor;
                    if (_toolMode == DrawToolMode.BoxSmooth) GUI.backgroundColor = new Color(0.55f, 0.90f, 1.0f);
                    if (GUILayout.Button(new GUIContent(_hasSmoothBox ? "Redraw Box (B)" : "Box Select Area (B)", "Draw a screenshot-style rectangle over any kinked area on canvas")))
                    {
                        SetDrawToolMode(DrawToolMode.BoxSmooth);
                    }
                    GUI.backgroundColor = prevBoxBg;

                    int boxPts = _hasSmoothBox ? CountVerticesInBoxForStrand(sel, _smoothBoxWorldMin, _smoothBoxWorldMax) : 0;
                    GUI.enabled = _hasSmoothBox && boxPts > 0;
                    Color prevSmoothBg = GUI.backgroundColor;
                    if (GUI.enabled) GUI.backgroundColor = new Color(0.45f, 0.92f, 0.62f);
                    if (GUILayout.Button(boxPts > 0 ? $"Smooth Area ({boxPts})" : "Smooth Area"))
                    {
                        SmoothSelectedBoxArea();
                    }
                    GUI.backgroundColor = prevSmoothBg;

                    GUI.enabled = _hasSmoothBox;
                    if (GUILayout.Button("X", GUILayout.Width(22f)))
                    {
                        _hasSmoothBox = false;
                        Repaint();
                    }
                    GUI.enabled = true;
                    EditorGUILayout.EndHorizontal();
                }
                else if (sel.HasPath)
                {
                    bool densePath = sel.path.Length > 40;
                    EditorGUILayout.LabelField($"Poly-Path ({sel.path.Length} points)", EditorStyles.miniBoldLabel);
                    string tip = densePath
                        ? "Smooth curve (>40 pts) — click 'Edit Handles' to tweak smooth blue dots."
                        : "Drag white/blue dots • Shift+Click path: +pt • Alt+Click dot: -pt";
                    EditorGUILayout.LabelField(tip, EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.BeginHorizontal();
                    GUI.enabled = sel.path.Length > 2;
                    if (GUILayout.Button(densePath ? "Edit Handles" : "Smooth Spline"))
                    {
                        if (densePath) SimplifyToEditableHandles(selIdx, 14);
                        else ConvertSharpPolyToHandles(selIdx);
                    }
                    GUI.enabled = sel.path.Length >= 3;
                    if (GUILayout.Button("Smooth Full")) SmoothStrandPath(selIdx);
                    GUI.enabled = true;
                    if (GUILayout.Button("To Curve")) ConvertPolyToBezier(selIdx);
                    EditorGUILayout.EndHorizontal();

                    GUILayout.Space(3f);
                    EditorGUILayout.BeginHorizontal();
                    Color prevBoxBg = GUI.backgroundColor;
                    if (_toolMode == DrawToolMode.BoxSmooth) GUI.backgroundColor = new Color(0.55f, 0.90f, 1.0f);
                    if (GUILayout.Button(new GUIContent(_hasSmoothBox ? "Redraw Box (B)" : "Box Select Area (B)", "Draw a screenshot-style rectangle over any kinked area on canvas")))
                    {
                        SetDrawToolMode(DrawToolMode.BoxSmooth);
                    }
                    GUI.backgroundColor = prevBoxBg;

                    int boxPts = _hasSmoothBox ? CountVerticesInBoxForStrand(sel, _smoothBoxWorldMin, _smoothBoxWorldMax) : 0;
                    GUI.enabled = _hasSmoothBox && boxPts > 0;
                    Color prevSmoothBg = GUI.backgroundColor;
                    if (GUI.enabled) GUI.backgroundColor = new Color(0.45f, 0.92f, 0.62f);
                    if (GUILayout.Button(boxPts > 0 ? $"Smooth Area ({boxPts})" : "Smooth Area"))
                    {
                        SmoothSelectedBoxArea();
                    }
                    GUI.backgroundColor = prevSmoothBg;

                    GUI.enabled = _hasSmoothBox;
                    if (GUILayout.Button("X", GUILayout.Width(22f)))
                    {
                        _hasSmoothBox = false;
                        Repaint();
                    }
                    GUI.enabled = true;
                    EditorGUILayout.EndHorizontal();
                }
                else
                {
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("Straighten"))
                    {
                        PushUndoState();
                        sel.controlPos = (sel.startPos + sel.endPos) * 0.5f;
                        _level.strands[selIdx] = sel;
                        MarkModified(recomputeOnly: false);
                    }
                    if (GUILayout.Button("Flip"))
                    {
                        PushUndoState();
                        Vector2 mid = (sel.startPos + sel.endPos) * 0.5f;
                        sel.controlPos = mid - (sel.controlPos - mid);
                        _level.strands[selIdx] = sel;
                        MarkModified(recomputeOnly: false);
                    }
                    if (GUILayout.Button("To Poly-Path")) ConvertBezierToPoly(selIdx, 7);
                    EditorGUILayout.EndHorizontal();
                }

                GUILayout.Space(3f);
                Color oldBg = GUI.backgroundColor;
                GUI.backgroundColor = new Color(1f, 0.55f, 0.55f);
                if (GUILayout.Button("Delete Strand (Del)", GUILayout.Height(22f)))
                {
                    DeleteStrand(sel.id);
                }
                GUI.backgroundColor = oldBg;
            }
            else
            {
                EditorGUILayout.LabelField("Strand Inspector", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Click any strand/cat on the board to edit its color, yarn overlap, or curve.", EditorStyles.wordWrappedMiniLabel);
                GUILayout.Space(4f);
                DrawPaletteHeaderAndForm(selectedStrandIndex: -1);
            }
            EditorGUILayout.EndVertical();

            GUILayout.Space(4f);

            EditorGUILayout.BeginVertical(_cardBoxStyle);
            EditorGUILayout.LabelField("Board Helpers", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Auto Colors")) AutoAssignDistinctColors();
            if (GUILayout.Button("Clear All Strands"))
            {
                if (_level.strands.Count > 0 && EditorUtility.DisplayDialog("Clear All Strands", $"Remove all {_level.strands.Count} strands from Stage #{_stageNumber}?", "Clear", "Cancel"))
                {
                    PushUndoState();
                    _level.strands.Clear();
                    _selectedStrandId = -1;
                    _hasSmoothBox = false;
                    MarkModified(recomputeOnly: false);
                }
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private void ShowStrandContextMenu(int strandId)
        {
            var menu = new GenericMenu();
            if (TryFindStrandIndex(strandId, out int idx))
            {
                YarnStrandData sel = _level.strands[idx];
                menu.AddItem(new GUIContent("Bring Yarn Over (Step Up)"), false, () => MoveStrandInLayerStack(strandId, +1));
                menu.AddItem(new GUIContent("Send Yarn Under (Step Down)"), false, () => MoveStrandInLayerStack(strandId, -1));
                menu.AddItem(new GUIContent("Bring Yarn to Front"), false, () => MoveStrandToLayerExtreme(strandId, toTop: true));
                menu.AddItem(new GUIContent("Send Yarn to Back"), false, () => MoveStrandToLayerExtreme(strandId, toTop: false));

                RefreshCrossingListFor(sel, _crossingStrandsCache);
                if (_crossingStrandsCache.Count > 0)
                {
                    menu.AddSeparator("");
                    for (int i = 0; i < _crossingStrandsCache.Count; i++)
                    {
                        int otherId = _crossingStrandsCache[i];
                        if (!TryFindStrand(otherId, out YarnStrandData other)) continue;
                        string otherColor = GetPaletteDisplayName(YarnColorPalette.Get(other.colorIndex), other.colorIndex);
                        bool selIsOver = IsStrandDrawnOver(sel, other);
                        string actionLabel = selIsOver
                            ? $"Put Under #{other.id} ({otherColor})"
                            : $"Put Over #{other.id} ({otherColor})";
                        bool putOver = !selIsOver;
                        menu.AddItem(new GUIContent(actionLabel), false, () => PlaceStrandRelativeTo(strandId, otherId, putOver));
                    }
                }

                menu.AddSeparator("");
                if (sel.HasPath)
                {
                    if (sel.path.Length > 40)
                    {
                        menu.AddItem(new GUIContent("Edit Handles (Reduce to Control Dots)"), false, () => SimplifyToEditableHandles(idx, 16));
                    }
                    else if (sel.path.Length > 2)
                    {
                        menu.AddItem(new GUIContent("Simplify Poly-Path"), false, () => SimplifyStrandPath(idx, 0.14f));
                    }
                    if (sel.path.Length >= 3)
                    {
                        menu.AddItem(new GUIContent("Smooth Poly-Path"), false, () => SmoothStrandPath(idx));
                    }
                    menu.AddItem(new GUIContent("Convert to Bezier Curve"), false, () => ConvertPolyToBezier(idx));
                }
                else
                {
                    menu.AddItem(new GUIContent("Straighten Curve"), false, () =>
                    {
                        PushUndoState();
                        YarnStrandData s = _level.strands[idx];
                        s.controlPos = (s.startPos + s.endPos) * 0.5f;
                        _level.strands[idx] = s;
                        MarkModified(recomputeOnly: false);
                    });
                    menu.AddItem(new GUIContent("Convert to Poly-Path (7 pts)"), false, () => ConvertBezierToPoly(idx, 7));
                }
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Delete Strand"), false, () => DeleteStrand(strandId));
            }
            menu.ShowAsContext();
        }

        private void ShowVertexContextMenu(int strandId, int vertexIndex)
        {
            if (!TryFindStrandIndex(strandId, out int idx)) return;
            YarnStrandData sel = _level.strands[idx];
            var menu = new GenericMenu();
            int ptCount = sel.HasHandles ? sel.handles.Length : (sel.HasPath ? sel.path.Length : 0);
            if (ptCount > 2 && vertexIndex > 0 && vertexIndex < ptCount - 1)
            {
                menu.AddItem(new GUIContent("Delete Point (Alt+Click)"), false, () =>
                {
                    if (!TryFindStrandIndex(strandId, out int curIdx)) return;
                    PushUndoState();
                    RemovePathVertex(curIdx, vertexIndex);
                });
            }
            menu.AddItem(new GUIContent("Simplify Poly-Path"), false, () =>
            {
                if (TryFindStrandIndex(strandId, out int curIdx)) SimplifyStrandPath(curIdx, 0.12f);
            });
            menu.AddItem(new GUIContent("Convert to Bezier Curve"), false, () =>
            {
                if (TryFindStrandIndex(strandId, out int curIdx)) ConvertPolyToBezier(curIdx);
            });
            menu.ShowAsContext();
        }

        private void DrawEmptyDatabaseCanvasOverlay(Rect rect)
        {
            float cardW = Mathf.Min(360f, rect.width - 40f);
            float cardH = 148f;
            Rect card = new Rect(rect.center.x - cardW * 0.5f, rect.center.y - cardH * 0.5f, cardW, cardH);

            EditorGUI.DrawRect(new Rect(card.x + 4f, card.y + 6f, card.width, card.height), new Color(0f, 0f, 0f, 0.22f));
            EditorGUI.DrawRect(card, new Color(0.98f, 0.95f, 0.89f));

            GUILayout.BeginArea(new Rect(card.x + 16f, card.y + 16f, card.width - 32f, card.height - 32f));
            var titleStyle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
            titleStyle.normal.textColor = new Color(0.22f, 0.16f, 0.11f);
            var msgStyle = new GUIStyle(EditorStyles.wordWrappedLabel) { alignment = TextAnchor.MiddleCenter };
            msgStyle.normal.textColor = new Color(0.32f, 0.25f, 0.19f);

            if (_currentDatabase == null)
            {
                GUILayout.Label("No Level Database Selected", titleStyle);
                GUILayout.Space(6f);
                GUILayout.Label("Click '+ New DB' in the top bar to create your first Level Database.", msgStyle);
            }
            else
            {
                GUILayout.Label($"{_currentDatabase.DisplayName} (0 Levels)", titleStyle);
                GUILayout.Space(6f);
                GUILayout.Label("Create a fresh level here, or switch to another database and Copy/Move levels into this one.", msgStyle);
                GUILayout.Space(10f);
                if (GUILayout.Button("+ Create First Level", GUILayout.Height(28f)))
                {
                    CreateNewStage();
                }
            }
            GUILayout.EndArea();
        }

        private void DrawEmptyDatabaseInspector()
        {
            EditorGUILayout.BeginVertical(_cardBoxStyle);
            if (_currentDatabase == null)
            {
                EditorGUILayout.LabelField("No Database", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("Create a LevelDatabase using '+ New DB' above.", MessageType.Info);
            }
            else
            {
                EditorGUILayout.LabelField(_currentDatabase.DisplayName, EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Folder: " + GetDatabaseFolder(_currentDatabase), EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField("Stages: 0", EditorStyles.miniLabel);
                GUILayout.Space(6f);
                if (GUILayout.Button("+ New Level", GUILayout.Height(24f)))
                {
                    CreateNewStage();
                }
                if (_gameSettings != null && _gameSettings.activeLevelDatabase != _currentDatabase)
                {
                    if (GUILayout.Button("Set Active in Game", GUILayout.Height(22f)))
                    {
                        SetDatabaseAsActiveInGame(_currentDatabase);
                    }
                }
            }
            EditorGUILayout.EndVertical();
        }

        private void RefreshDatabaseList()
        {
            _allDatabasesCache.Clear();
            string[] guids = AssetDatabase.FindAssets("t:LevelDatabase");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                LevelDatabase db = AssetDatabase.LoadAssetAtPath<LevelDatabase>(path);
                if (db != null) _allDatabasesCache.Add(db);
            }

            _allDatabasesCache.Sort((a, b) =>
            {
                bool aActive = _gameSettings != null && _gameSettings.activeLevelDatabase == a;
                bool bActive = _gameSettings != null && _gameSettings.activeLevelDatabase == b;
                if (aActive != bActive) return aActive ? -1 : 1;
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });
        }

        private void EnsureDatabaseSelected()
        {
            if (_currentDatabase != null) return;

            if (_allDatabasesCache.Count == 0)
            {
                RefreshDatabaseList();
            }

            if (!string.IsNullOrEmpty(_lastDatabaseGuid))
            {
                string path = AssetDatabase.GUIDToAssetPath(_lastDatabaseGuid);
                if (!string.IsNullOrEmpty(path))
                {
                    _currentDatabase = AssetDatabase.LoadAssetAtPath<LevelDatabase>(path);
                }
            }

            if (_currentDatabase == null && _gameSettings != null && _gameSettings.activeLevelDatabase != null)
            {
                _currentDatabase = _gameSettings.activeLevelDatabase;
            }

            if (_currentDatabase == null && _allDatabasesCache.Count > 0)
            {
                _currentDatabase = _allDatabasesCache[0];
            }

            if (_currentDatabase != null)
            {
                _lastDatabaseGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(_currentDatabase));
                RefreshStageNamesCache();
            }
        }

        private void RefreshStageNamesCache()
        {
            _stageNamesCache.Clear();
            if (_currentDatabase == null) return;

            for (int i = 0; i < _currentDatabase.Count; i++)
            {
                TextAsset asset = _currentDatabase.GetLevelAsset(i);
                LevelData parsed = LevelCatalog.ParseLevelAsset(asset, i + 1);
                _stageNamesCache.Add(parsed != null ? parsed.stageName : $"Stage {i + 1} (Missing)");
            }
        }

        private void TrySwitchDatabase(LevelDatabase nextDb)
        {
            if (nextDb == null || nextDb == _currentDatabase) return;
            if (!ConfirmOrSaveDirtyChanges($"Save changes to Stage #{_stageNumber} before switching database?")) return;

            _currentDatabase = nextDb;
            _lastDatabaseGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(nextDb));
            RefreshStageNamesCache();
            LoadStageIntoEditor(1, clearUndo: true);
        }

        private void CreateNewDatabase(string rawName, bool copyCurrentStage)
        {
            string safeName = SanitizeAssetName(rawName);
            if (string.IsNullOrEmpty(safeName))
            {
                EditorUtility.DisplayDialog("Invalid Name", "Please enter a valid database name.", "OK");
                return;
            }

            EnsureFolderExists(LevelsRootDir);
            string assetPath = AssetDatabase.GenerateUniqueAssetPath($"{LevelsRootDir}/{safeName}.asset");
            string cleanAssetName = Path.GetFileNameWithoutExtension(assetPath);
            string dbFolder = $"{LevelsRootDir}/{cleanAssetName}";
            EnsureFolderExists(dbFolder);

            var db = CreateInstance<LevelDatabase>();
            db.databaseName = rawName.Trim();
            db.description = string.Empty;
            AssetDatabase.CreateAsset(db, assetPath);

            if (copyCurrentStage && _level != null && _currentDatabase != null)
            {
                if (!ConfirmOrSaveDirtyChanges($"Save changes to Stage #{_stageNumber} before copying to '{db.DisplayName}'?"))
                {
                    return;
                }
                LevelData clone = CloneLevelData(_level);
                clone.stageNumber = 1;
                TextAsset copiedAsset = CreateStageJsonAsset(db, clone, 1);
                db.AddLevel(copiedAsset);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            RefreshDatabaseList();
            _showNewDbBar = false;
            _currentDatabase = db;
            _lastDatabaseGuid = AssetDatabase.AssetPathToGUID(assetPath);
            RefreshStageNamesCache();
            LoadStageIntoEditor(1, clearUndo: true);
        }

        private void SetDatabaseAsActiveInGame(LevelDatabase db)
        {
            if (db == null || _gameSettings == null) return;
            UnityEditor.Undo.RecordObject(_gameSettings, "Set Active Level Database");
            _gameSettings.activeLevelDatabase = db;
            EditorUtility.SetDirty(_gameSettings);
            AssetDatabase.SaveAssets();
            LevelCatalog.SetActiveDatabase(db);
            RefreshDatabaseList();
            Repaint();
        }

        private bool ConfirmOrSaveDirtyChanges(string message)
        {
            if (!_dirty || _level == null) return true;
            int choice = EditorUtility.DisplayDialogComplex(
                "Unsaved Changes",
                message,
                "Save",
                "Cancel",
                "Discard");
            if (choice == 1) return false;
            if (choice == 0) SaveCurrentStageToJson();
            return true;
        }

        private void LoadStageIntoEditor(int stageNumber, bool clearUndo)
        {
            if (_currentDatabase == null || _currentDatabase.Count == 0)
            {
                _stageNumber = 0;
                _jumpStageInput = "1";
                _level = null;
                _selectedStrandId = -1;
                _dirty = false;
                _previewStep = 0;
                if (clearUndo)
                {
                    _undoStack.Clear();
                    _redoStack.Clear();
                }
                CleanupGamePreview();
                return;
            }

            _stageNumber = Mathf.Clamp(stageNumber, 1, _currentDatabase.Count);
            _jumpStageInput = _stageNumber.ToString();

            TextAsset asset = _currentDatabase.GetLevelAsset(_stageNumber - 1);
            LevelData src = LevelCatalog.ParseLevelAsset(asset, _stageNumber) ?? new LevelData(_stageNumber, $"Stage {_stageNumber}", FixedLives);
            _level = CloneLevelData(src);
            _level.maxLives = FixedLives;

            InferGridSize(_level, out _gridCols, out _gridRows);
            _selectedStrandId = _level.strands.Count > 0 ? _level.strands[0].id : -1;
            _dragMode = DragMode.None;
            _dragStrandId = -1;
            _dragPathVertexIndex = -1;
            _activeDrawPoints.Clear();
            _hasLockedDragBounds = false;
            _hasSmoothBox = false;
            _dirty = false;
            _previewStep = 0;

            if (clearUndo)
            {
                _undoStack.Clear();
                _redoStack.Clear();
            }

            RecomputeValidation();
        }

        private void TrySwitchStage(int nextStage)
        {
            if (_currentDatabase == null || _currentDatabase.Count == 0) return;
            if (!ConfirmOrSaveDirtyChanges($"Stage #{_stageNumber} has unsaved changes. Save before switching to Stage #{nextStage}?")) return;
            LoadStageIntoEditor(nextStage, clearUndo: true);
        }

        private void CreateNewStage()
        {
            if (_currentDatabase == null) return;
            if (!ConfirmOrSaveDirtyChanges($"Save changes to Stage #{_stageNumber} before creating a new stage?")) return;

            int nextStage = _currentDatabase.Count + 1;
            var newLevel = new LevelData(nextStage, $"Stage {nextStage}", FixedLives)
            {
                gridCols = 7,
                gridRows = 7
            };

            TextAsset created = CreateStageJsonAsset(_currentDatabase, newLevel, nextStage);
            _currentDatabase.AddLevel(created);
            AssetDatabase.SaveAssets();

            RefreshStageNamesCache();
            if (_currentDatabase == LevelCatalog.ActiveDatabase)
            {
                LevelCatalog.ClearCache();
            }
            LoadStageIntoEditor(nextStage, clearUndo: true);
        }

        private void SaveCurrentStageToJson()
        {
            if (_level == null || _currentDatabase == null || _currentDatabase.Count == 0) return;

            _level.stageNumber = _stageNumber;
            _level.maxLives = FixedLives;
            _level.gridCols = _gridCols;
            _level.gridRows = _gridRows;

            TextAsset currentAsset = _currentDatabase.GetLevelAsset(_stageNumber - 1);
            string path = currentAsset != null ? AssetDatabase.GetAssetPath(currentAsset) : string.Empty;
            if (string.IsNullOrEmpty(path))
            {
                TextAsset created = CreateStageJsonAsset(_currentDatabase, _level, _stageNumber);
                var updated = new List<TextAsset>(_currentDatabase.Levels);
                if (_stageNumber - 1 < updated.Count) updated[_stageNumber - 1] = created;
                _currentDatabase.ReplaceAll(updated);
                AssetDatabase.SaveAssets();
            }
            else
            {
                string json = JsonUtility.ToJson(_level, true);
                File.WriteAllText(path, json);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            if (_stageNumber - 1 < _stageNamesCache.Count)
            {
                _stageNamesCache[_stageNumber - 1] = _level.stageName;
            }
            else
            {
                RefreshStageNamesCache();
            }

            if (_currentDatabase == LevelCatalog.ActiveDatabase)
            {
                LevelCatalog.ClearCache(_stageNumber);
            }
            _dirty = false;

            if (Application.isPlaying && GameManager.Instance != null &&
                LevelCatalog.ActiveDatabase == _currentDatabase &&
                GameManager.CurrentStageStatic == _stageNumber)
            {
                GameManager.Instance.LoadStage(_stageNumber);
            }
        }

        private void MoveStageInCurrentDatabase(int delta)
        {
            if (_currentDatabase == null || _currentDatabase.Count < 2 || _level == null) return;
            int fromIdx = _stageNumber - 1;
            int toIdx = Mathf.Clamp(fromIdx + delta, 0, _currentDatabase.Count - 1);
            if (fromIdx == toIdx) return;

            if (_dirty) SaveCurrentStageToJson();

            _currentDatabase.MoveLevel(fromIdx, toIdx);
            SyncStageNumbersInDatabase(_currentDatabase);
            AssetDatabase.SaveAssets();
            RefreshStageNamesCache();

            if (_currentDatabase == LevelCatalog.ActiveDatabase)
            {
                LevelCatalog.ClearCache();
            }
            LoadStageIntoEditor(toIdx + 1, clearUndo: true);
        }

        private void DuplicateCurrentStageInDatabase()
        {
            if (_currentDatabase == null || _level == null) return;
            if (_dirty) SaveCurrentStageToJson();

            int insertIdx = _stageNumber;
            LevelData copy = CloneLevelData(_level);
            copy.stageName = $"{_level.stageName} Copy";
            copy.gridCols = _gridCols;
            copy.gridRows = _gridRows;

            TextAsset newAsset = CreateStageJsonAsset(_currentDatabase, copy, insertIdx + 1);
            _currentDatabase.InsertLevel(insertIdx, newAsset);
            SyncStageNumbersInDatabase(_currentDatabase);
            AssetDatabase.SaveAssets();
            RefreshStageNamesCache();

            if (_currentDatabase == LevelCatalog.ActiveDatabase)
            {
                LevelCatalog.ClearCache();
            }
            LoadStageIntoEditor(insertIdx + 1, clearUndo: true);
        }

        private void ShowTargetDatabaseMenu(bool moveFromCurrent)
        {
            RefreshDatabaseList();
            var menu = new GenericMenu();
            int count = 0;
            for (int i = 0; i < _allDatabasesCache.Count; i++)
            {
                LevelDatabase target = _allDatabasesCache[i];
                if (target == _currentDatabase) continue;
                count++;
                string label = $"{target.DisplayName} ({target.Count} levels)";
                menu.AddItem(new GUIContent(label), false, () => CopyOrMoveStageToDatabase(target, moveFromCurrent));
            }
            if (count == 0)
            {
                menu.AddDisabledItem(new GUIContent("No other databases (click '+ New DB' first)"));
            }
            menu.ShowAsContext();
        }

        private void CopyOrMoveStageToDatabase(LevelDatabase targetDb, bool moveFromCurrent)
        {
            if (targetDb == null || targetDb == _currentDatabase || _level == null || _currentDatabase == null) return;
            string verb = moveFromCurrent ? "moving" : "copying";
            if (!ConfirmOrSaveDirtyChanges($"Save changes to Stage #{_stageNumber} before {verb} to '{targetDb.DisplayName}'?")) return;

            int srcIdx = _stageNumber - 1;
            TextAsset srcAsset = _currentDatabase.GetLevelAsset(srcIdx);
            string srcPath = srcAsset != null ? AssetDatabase.GetAssetPath(srcAsset) : string.Empty;

            LevelData dataCopy = CloneLevelData(_level);
            dataCopy.gridCols = _gridCols;
            dataCopy.gridRows = _gridRows;
            int targetStageNum = targetDb.Count + 1;
            dataCopy.stageNumber = targetStageNum;

            TextAsset destAsset = CreateStageJsonAsset(targetDb, dataCopy, targetStageNum);
            targetDb.AddLevel(destAsset);

            if (moveFromCurrent)
            {
                _currentDatabase.RemoveAt(srcIdx);
                if (srcAsset != null && !string.IsNullOrEmpty(srcPath) && !IsAssetReferencedByOtherDatabase(srcAsset, _currentDatabase))
                {
                    AssetDatabase.DeleteAsset(srcPath);
                }
                SyncStageNumbersInDatabase(_currentDatabase);
            }

            AssetDatabase.SaveAssets();
            RefreshStageNamesCache();
            LevelCatalog.ClearCache();

            if (moveFromCurrent)
            {
                int nextStage = Mathf.Clamp(_stageNumber, 1, Mathf.Max(1, _currentDatabase.Count));
                LoadStageIntoEditor(nextStage, clearUndo: true);
            }

            EditorUtility.DisplayDialog(
                moveFromCurrent ? "Stage Moved" : "Stage Copied",
                $"{(moveFromCurrent ? "Moved" : "Copied")} '{dataCopy.stageName}' to '{targetDb.DisplayName}' as Stage #{targetStageNum}.",
                "OK");
        }

        private void LocateCurrentStageFile()
        {
            if (_currentDatabase == null || _stageNumber < 1) return;
            TextAsset asset = _currentDatabase.GetLevelAsset(_stageNumber - 1);
            if (asset != null)
            {
                Selection.activeObject = asset;
                EditorGUIUtility.PingObject(asset);
            }
        }

        private void RevertOrResetStage()
        {
            if (_currentDatabase == null || _level == null) return;
            if (EditorUtility.DisplayDialog("Revert Stage", $"Reload Stage #{_stageNumber} from saved JSON (discard unsaved edits)?", "Revert", "Cancel"))
            {
                LoadStageIntoEditor(_stageNumber, clearUndo: false);
            }
        }

        private void PromptDeleteCurrentStage()
        {
            if (_currentDatabase == null || _level == null || _stageNumber < 1) return;
            int idx = _stageNumber - 1;
            TextAsset asset = _currentDatabase.GetLevelAsset(idx);
            string assetPath = asset != null ? AssetDatabase.GetAssetPath(asset) : string.Empty;
            bool sharedElsewhere = asset != null && IsAssetReferencedByOtherDatabase(asset, _currentDatabase);

            string msg = sharedElsewhere
                ? $"Remove Stage #{_stageNumber} ('{_level.stageName}') from '{_currentDatabase.DisplayName}'?\n(The JSON file is also used by another database, so it will remain on disk.)"
                : $"Remove Stage #{_stageNumber} ('{_level.stageName}') from '{_currentDatabase.DisplayName}' and delete its JSON file?\n{assetPath}";

            if (!EditorUtility.DisplayDialog("Delete Stage", msg, "Delete", "Cancel")) return;

            _currentDatabase.RemoveAt(idx);
            if (!sharedElsewhere && !string.IsNullOrEmpty(assetPath))
            {
                AssetDatabase.DeleteAsset(assetPath);
            }
            SyncStageNumbersInDatabase(_currentDatabase);
            AssetDatabase.SaveAssets();
            RefreshStageNamesCache();
            LevelCatalog.ClearCache();

            int nextStage = Mathf.Clamp(_stageNumber, 1, Mathf.Max(1, _currentDatabase.Count));
            LoadStageIntoEditor(nextStage, clearUndo: true);
        }

        private void SyncFilenamesInCurrentDatabase()
        {
            if (_currentDatabase == null || _currentDatabase.Count == 0) return;
            if (!ConfirmOrSaveDirtyChanges("Save current changes before syncing filenames?")) return;

            string dbFolder = GetDatabaseFolder(_currentDatabase);
            EnsureFolderExists(dbFolder);

            // Two-pass rename avoids collisions when swapping Level_001 and Level_002
            var tempPaths = new List<string>(_currentDatabase.Count);
            for (int i = 0; i < _currentDatabase.Count; i++)
            {
                TextAsset asset = _currentDatabase.GetLevelAsset(i);
                string curPath = asset != null ? AssetDatabase.GetAssetPath(asset) : string.Empty;
                if (string.IsNullOrEmpty(curPath))
                {
                    tempPaths.Add(string.Empty);
                    continue;
                }
                string tmpName = $"__tmp_sync_{i:000}_{Guid.NewGuid().ToString("N").Substring(0, 6)}";
                string tmpPath = $"{Path.GetDirectoryName(curPath).Replace('\\', '/')}/{tmpName}.json";
                AssetDatabase.RenameAsset(curPath, tmpName);
                tempPaths.Add(tmpPath);
            }

            for (int i = 0; i < tempPaths.Count; i++)
            {
                string tmpPath = tempPaths[i];
                if (string.IsNullOrEmpty(tmpPath)) continue;
                string targetPath = $"{dbFolder}/Level_{(i + 1):000}.json";
                if (!string.Equals(Path.GetDirectoryName(tmpPath).Replace('\\', '/'), dbFolder, StringComparison.OrdinalIgnoreCase))
                {
                    AssetDatabase.MoveAsset(tmpPath, targetPath);
                }
                else
                {
                    AssetDatabase.RenameAsset(tmpPath, $"Level_{(i + 1):000}");
                }
            }

            SyncStageNumbersInDatabase(_currentDatabase);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            RefreshStageNamesCache();
            LoadStageIntoEditor(_stageNumber, clearUndo: false);
            EditorUtility.DisplayDialog("Sync Complete", $"Renamed and synced {_currentDatabase.Count} files in '{_currentDatabase.DisplayName}'.", "OK");
        }

        private void ValidateCurrentDatabase()
        {
            if (_currentDatabase == null) return;
            if (_dirty) SaveCurrentStageToJson();
            (int passed, int total) = LevelValidatorMenu.ValidateDatabase(_currentDatabase);
            EditorUtility.DisplayDialog(
                "Database Validation",
                $"Database '{_currentDatabase.DisplayName}':\n{passed} / {total} stages passed solvability & grid alignment.",
                "OK");
        }

        private void PlayCurrentStageInEditor()
        {
            if (_currentDatabase == null) return;
            if (_dirty) SaveCurrentStageToJson();

            if (Application.isPlaying)
            {
                LevelCatalog.SetActiveDatabase(_currentDatabase);
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.LoadStage(Mathf.Max(1, _stageNumber));
                }
                return;
            }

            string dbPath = AssetDatabase.GetAssetPath(_currentDatabase);
            if (!string.IsNullOrEmpty(dbPath))
            {
                EditorPrefs.SetString(EditorPlayDbPrefKey, dbPath);
            }
            EditorPrefs.SetInt(EditorPlayPrefKey, Mathf.Max(1, _stageNumber));
            EditorApplication.isPlaying = true;
        }

        private void GetNextStrandIdAndLayer(out int nextId, out int maxLayer)
        {
            nextId = 0;
            maxLayer = -1;
            foreach (YarnStrandData s in _level.strands)
            {
                if (s.id >= nextId) nextId = s.id + 1;
                if (s.layerOrder > maxLayer) maxLayer = s.layerOrder;
            }
        }

        private void AddNewStrand((int col, int row) a, (int col, int row) b)
        {
            GetNextStrandIdAndLayer(out int nextId, out int maxLayer);
            Vector2 p1 = GridIndexToWorld(a.col, a.row);
            Vector2 p2 = GridIndexToWorld(b.col, b.row);
            Vector2 mid = (p1 + p2) * 0.5f;
            int colorIdx = nextId % YarnColorPalette.Count;

            _level.strands.Add(new YarnStrandData(nextId, colorIdx, p1, mid, p2, maxLayer + 1));
            _selectedStrandId = nextId;
            MarkModified(recomputeOnly: false);
        }

        private void AddNewFreeCurveStrand(Vector2 p1, Vector2 p2)
        {
            GetNextStrandIdAndLayer(out int nextId, out int maxLayer);
            Vector2 mid = (p1 + p2) * 0.5f;
            int colorIdx = nextId % YarnColorPalette.Count;

            _level.strands.Add(new YarnStrandData(nextId, colorIdx, p1, mid, p2, maxLayer + 1));
            _selectedStrandId = nextId;
            MarkModified(recomputeOnly: false);
        }

        private void AddNewPolyStrand(List<Vector2> points, List<Vector2> smoothHandles = null)
        {
            if (points == null || points.Count < 2) return;
            GetNextStrandIdAndLayer(out int nextId, out int maxLayer);
            Vector2 pStart = points[0];
            Vector2 pEnd = points[points.Count - 1];
            Vector2 pMid = points[points.Count / 2];
            int colorIdx = nextId % YarnColorPalette.Count;

            var strand = new YarnStrandData(nextId, colorIdx, pStart, pMid, pEnd, maxLayer + 1)
            {
                path = points.ToArray(),
                handles = smoothHandles != null && smoothHandles.Count >= 2 ? smoothHandles.ToArray() : null
            };
            _level.strands.Add(strand);
            _selectedStrandId = nextId;
            MarkModified(recomputeOnly: false);
        }

        private void LockDragBounds()
        {
            if (_level == null)
            {
                _hasLockedDragBounds = false;
                return;
            }

            if (_level.freePlacement)
            {
                _lockedDragBounds = ComputeLevelWorldBounds(_level);
                _hasLockedDragBounds = true;
            }
            else
            {
                float gridHalfW = ((_gridCols - 1) * 0.5f) * LevelCatalog.GridStep;
                float gridHalfH = ((_gridRows - 1) * 0.5f) * LevelCatalog.GridStep;
                Bounds b = _level.strands.Count > 0 ? ComputeLevelWorldBounds(_level) : new Bounds(Vector3.zero, Vector3.zero);
                float maxAbsX = Mathf.Max(gridHalfW, Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)));
                float maxAbsY = Mathf.Max(gridHalfH, Mathf.Max(Mathf.Abs(b.min.y), Mathf.Abs(b.max.y)));
                _lockedDragBounds = new Bounds(Vector3.zero, new Vector3(maxAbsX * 2f, maxAbsY * 2f, 0f));
                _hasLockedDragBounds = true;
            }
        }

        private bool TryHitSelectedPolyVertex(Vector2 mouseGui, Vector2 center, float pxPerUnit, out int vertexIndex)
        {
            vertexIndex = -1;
            if (_selectedStrandId < 0 || !TryFindStrand(_selectedStrandId, out YarnStrandData sel)) return false;
            if (_previewStep > 0 && _previewCleared.Contains(sel.id)) return false;

            Vector2[] pts = sel.HasHandles
                ? sel.handles
                : (sel.HasPath && sel.path.Length > 2 && sel.path.Length <= 40 ? sel.path : null);
            if (pts == null || pts.Length <= 2) return false;

            float bestDist = 10.5f;
            for (int p = 1; p < pts.Length - 1; p++)
            {
                float d = Vector2.Distance(mouseGui, WorldToGui(pts[p], center, pxPerUnit));
                if (d <= bestDist)
                {
                    bestDist = d;
                    vertexIndex = p;
                }
            }
            return vertexIndex > 0;
        }

        private static bool TryFindSelectedHandleInsert(in YarnStrandData sel, Vector2 cursorWorld, float maxWorldDist, out int insertHandleAt, out Vector2 projectedPt)
        {
            insertHandleAt = -1;
            projectedPt = cursorWorld;
            if (!sel.HasHandles || !sel.HasPath) return false;

            float bestSq = maxWorldDist * maxWorldDist;
            int bestSegIdx = -1;
            for (int i = 0; i < sel.path.Length - 1; i++)
            {
                Vector2 a = sel.path[i];
                Vector2 b = sel.path[i + 1];
                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                float t = lenSq > 1e-6f ? Mathf.Clamp01(Vector2.Dot(cursorWorld - a, ab) / lenSq) : 0f;
                Vector2 proj = a + ab * t;
                float dSq = (cursorWorld - proj).sqrMagnitude;
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    bestSegIdx = i;
                    projectedPt = proj;
                }
            }
            if (bestSegIdx < 0) return false;

            // Map each handle monotonically to its closest path index so we insert between the exact bracketing handles
            int hCount = sel.handles.Length;
            int minSearchIdx = 0;
            int prevHandlePathIdx = 0;
            for (int h = 1; h < hCount; h++)
            {
                int bestHPathIdx = minSearchIdx;
                float bestHDistSq = float.MaxValue;
                int limit = (h == hCount - 1) ? sel.path.Length - 1 : sel.path.Length - 2;
                for (int pi = minSearchIdx; pi <= limit; pi++)
                {
                    float dSq = (sel.path[pi] - sel.handles[h]).sqrMagnitude;
                    if (dSq < bestHDistSq)
                    {
                        bestHDistSq = dSq;
                        bestHPathIdx = pi;
                    }
                }
                if (bestSegIdx >= prevHandlePathIdx && bestSegIdx <= bestHPathIdx)
                {
                    insertHandleAt = h;
                    return true;
                }
                prevHandlePathIdx = bestHPathIdx;
                minSearchIdx = Mathf.Min(bestHPathIdx + 1, sel.path.Length - 1);
            }

            insertHandleAt = hCount - 1;
            return true;
        }

        private static void RebuildSplineFromHandles(ref YarnStrandData s)
        {
            if (!s.HasHandles) return;
            s.handles[0] = s.startPos;
            s.handles[s.handles.Length - 1] = s.endPos;
            if (s.handles.Length == 2)
            {
                s.path = new[] { s.startPos, s.endPos };
            }
            else
            {
                List<Vector2> spline = FreehandCurveUtility.FitSplineThroughAnchors(s.handles);
                s.path = spline.ToArray();
            }
            s.controlPos = s.path[s.path.Length / 2];
        }

        private bool TryFindSelectedPolySegmentInsert(in YarnStrandData sel, Vector2 cursorWorld, float maxWorldDist, out int insertAt, out Vector2 projectedPt)
        {
            insertAt = -1;
            projectedPt = cursorWorld;
            if (!sel.HasPath || sel.path.Length < 2) return false;

            float bestSq = maxWorldDist * maxWorldDist;
            for (int i = 0; i < sel.path.Length - 1; i++)
            {
                Vector2 a = sel.path[i];
                Vector2 b = sel.path[i + 1];
                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                float t = lenSq > 1e-6f ? Mathf.Clamp01(Vector2.Dot(cursorWorld - a, ab) / lenSq) : 0f;
                Vector2 proj = a + ab * t;
                float dSq = (cursorWorld - proj).sqrMagnitude;
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    insertAt = i + 1;
                    projectedPt = proj;
                }
            }
            return insertAt > 0;
        }

        private void FinishPolyClickStrand()
        {
            if (_activeDrawPoints.Count >= 2)
            {
                if (!_level.freePlacement)
                {
                    Vector2 last = _activeDrawPoints[_activeDrawPoints.Count - 1];
                    if (TryGetClosestGridDot(last, 0.85f, out int col, out int row) && !IsDotOccupied(col, row))
                    {
                        Vector2 snapped = GridIndexToWorld(col, row);
                        if (Vector2.Distance(snapped, _activeDrawPoints[0]) >= 0.20f)
                        {
                            _activeDrawPoints[_activeDrawPoints.Count - 1] = snapped;
                        }
                        else
                        {
                            ShowNotification(new GUIContent("End point must differ from start dot."));
                            return;
                        }
                    }
                    else
                    {
                        ShowNotification(new GUIContent("In Grid mode, finish near an unoccupied grid dot (or enable Free Shape)."));
                        return;
                    }
                }

                CommitUndoSnapshot(_pendingDragUndo);
                if (_polySmoothCurve && _activeDrawPoints.Count >= 3)
                {
                    List<Vector2> finalPts = FreehandCurveUtility.FitSplineThroughAnchors(_activeDrawPoints);
                    AddNewPolyStrand(finalPts, _activeDrawPoints);
                }
                else
                {
                    AddNewPolyStrand(_activeDrawPoints);
                }
            }

            _pendingDragUndo = null;
            _dragMode = DragMode.None;
            _dragStrandId = -1;
            _dragPathVertexIndex = -1;
            _activeDrawPoints.Clear();
            _hasLockedDragBounds = false;
            RecomputeValidation();
            Repaint();
        }

        private void FinishFreehandStrand(Vector2 releaseWorld)
        {
            if (_activeDrawPoints.Count == 0) return;
            if (Vector2.Distance(_activeDrawPoints[_activeDrawPoints.Count - 1], releaseWorld) >= 0.02f)
            {
                _activeDrawPoints.Add(releaseWorld);
            }

            if (_activeDrawPoints.Count < 2) return;

            float totalLen = 0f;
            for (int i = 1; i < _activeDrawPoints.Count; i++)
            {
                totalLen += Vector2.Distance(_activeDrawPoints[i - 1], _activeDrawPoints[i]);
            }
            if (totalLen < 0.24f) return;

            Vector2? snapEnd = null;
            if (!_level.freePlacement)
            {
                if (TryGetClosestGridDot(releaseWorld, 0.85f, out int ec, out int er) && !IsDotOccupied(ec, er))
                {
                    Vector2 endSnapped = GridIndexToWorld(ec, er);
                    if (Vector2.Distance(endSnapped, _activeDrawPoints[0]) < 0.20f)
                    {
                        ShowNotification(new GUIContent("Freehand stroke must end on a different grid dot."));
                        return;
                    }
                    snapEnd = endSnapped;
                }
                else
                {
                    ShowNotification(new GUIContent("End freehand stroke near an unoccupied dot (or switch to Free Shape)."));
                    return;
                }
            }

            List<Vector2> smoothed = FreehandCurveUtility.SmoothFreehandStroke(
                _activeDrawPoints,
                _freehandSmoothness,
                _freehandSharpCorners,
                snapEnd: snapEnd);
            if (smoothed.Count < 2) return;

            CommitUndoSnapshot(_pendingDragUndo);
            AddNewPolyStrand(smoothed);
        }

        private void InsertPathVertex(int strandIdx, int insertAt, Vector2 pt)
        {
            YarnStrandData s = _level.strands[strandIdx];
            if (s.HasHandles)
            {
                if (insertAt <= 0 || insertAt >= s.handles.Length) return;
                var hList = new List<Vector2>(s.handles.Length + 1);
                hList.AddRange(s.handles);
                hList.Insert(insertAt, pt);
                s.handles = hList.ToArray();
                RebuildSplineFromHandles(ref s);
                _level.strands[strandIdx] = s;
                MarkModified(recomputeOnly: false);
                return;
            }

            if (!s.HasPath || insertAt <= 0 || insertAt >= s.path.Length) return;

            var list = new List<Vector2>(s.path.Length + 1);
            list.AddRange(s.path);
            list.Insert(insertAt, pt);
            s.path = list.ToArray();
            s.controlPos = s.path[s.path.Length / 2];
            _level.strands[strandIdx] = s;
            MarkModified(recomputeOnly: false);
        }

        private void RemovePathVertex(int strandIdx, int vertexIdx)
        {
            YarnStrandData s = _level.strands[strandIdx];
            if (s.HasHandles)
            {
                if (s.handles.Length <= 2 || vertexIdx <= 0 || vertexIdx >= s.handles.Length - 1) return;
                var hList = new List<Vector2>(s.handles.Length - 1);
                for (int i = 0; i < s.handles.Length; i++)
                {
                    if (i != vertexIdx) hList.Add(s.handles[i]);
                }
                s.handles = hList.ToArray();
                RebuildSplineFromHandles(ref s);
                _level.strands[strandIdx] = s;
                MarkModified(recomputeOnly: false);
                return;
            }

            if (!s.HasPath || s.path.Length <= 2 || vertexIdx <= 0 || vertexIdx >= s.path.Length - 1) return;

            var list = new List<Vector2>(s.path.Length - 1);
            for (int i = 0; i < s.path.Length; i++)
            {
                if (i != vertexIdx) list.Add(s.path[i]);
            }
            s.path = list.ToArray();
            s.controlPos = s.path[s.path.Length / 2];
            _level.strands[strandIdx] = s;
            MarkModified(recomputeOnly: false);
        }

        private void SimplifyStrandPath(int strandIdx, float tolerance)
        {
            YarnStrandData s = _level.strands[strandIdx];
            if (!s.HasPath || s.path.Length <= 2) return;

            List<Vector2> simplified = FreehandCurveUtility.SimplifyPolylineRdp(s.path, tolerance);
            if (simplified.Count >= s.path.Length)
            {
                simplified = FreehandCurveUtility.SimplifyPolylineRdp(s.path, tolerance * 1.8f);
            }
            if (simplified.Count < 2) return;

            PushUndoState();
            s.handles = null;
            s.path = simplified.ToArray();
            s.controlPos = s.path[s.path.Length / 2];
            _level.strands[strandIdx] = s;
            MarkModified(recomputeOnly: false);
        }

        private void SimplifyToEditableHandles(int strandIdx, int maxHandles)
        {
            YarnStrandData s = _level.strands[strandIdx];
            if (!s.HasPath || s.path.Length <= 2) return;

            Vector2[] src = s.HasHandles ? s.handles : s.path;
            List<Vector2> reduced = FreehandCurveUtility.SimplifyToTargetCount(src, maxHandles);
            if (reduced.Count < 2) return;

            PushUndoState();
            s.handles = reduced.ToArray();
            RebuildSplineFromHandles(ref s);
            _level.strands[strandIdx] = s;
            MarkModified(recomputeOnly: false);
        }

        private void ConvertHandlesToSharpPoly(int strandIdx)
        {
            YarnStrandData s = _level.strands[strandIdx];
            if (!s.HasHandles) return;

            PushUndoState();
            s.path = (Vector2[])s.handles.Clone();
            s.handles = null;
            s.controlPos = s.path[s.path.Length / 2];
            _level.strands[strandIdx] = s;
            MarkModified(recomputeOnly: false);
        }

        private void ConvertSharpPolyToHandles(int strandIdx)
        {
            YarnStrandData s = _level.strands[strandIdx];
            if (!s.HasPath || s.path.Length < 3) return;

            PushUndoState();
            s.handles = (Vector2[])s.path.Clone();
            RebuildSplineFromHandles(ref s);
            _level.strands[strandIdx] = s;
            MarkModified(recomputeOnly: false);
        }

        private void SmoothStrandPath(int strandIdx)
        {
            YarnStrandData s = _level.strands[strandIdx];
            if (!s.HasPath || s.path.Length < 3) return;

            Vector2[] smoothed = FreehandCurveUtility.SmoothExistingPath(s.path, strength01: 0.70f);
            if (smoothed == null || smoothed.Length < 2) return;

            PushUndoState();
            s.handles = null;
            s.path = smoothed;
            s.controlPos = s.path[s.path.Length / 2];
            _level.strands[strandIdx] = s;
            MarkModified(recomputeOnly: false);
        }

        private void SmoothSelectedBoxArea()
        {
            if (!_hasSmoothBox || _level == null) return;
            if (_selectedStrandId < 0 || !TryFindStrandIndex(_selectedStrandId, out int idx))
            {
                int bestId = FindBestStrandInBox(_smoothBoxWorldMin, _smoothBoxWorldMax, out _);
                if (bestId < 0 || !TryFindStrandIndex(bestId, out idx))
                {
                    ShowNotification(new GUIContent("No curve points found inside selection box."));
                    return;
                }
                SelectStrand(bestId);
            }

            YarnStrandData s = _level.strands[idx];
            if (!s.HasPath || s.path.Length < 3)
            {
                ShowNotification(new GUIContent("Selected strand is already a simple smooth Bezier curve."));
                return;
            }

            Vector2[] patched = FreehandCurveUtility.SmoothPathInBox(
                s.path,
                _smoothBoxWorldMin,
                _smoothBoxWorldMax,
                _boxSmoothStrength,
                out int hitPts,
                out int spans);
            if (hitPts == 0 || spans == 0 || patched == null || patched.Length < 2)
            {
                ShowNotification(new GUIContent("Box didn't catch enough curve segments — draw slightly wider around the bend."));
                return;
            }

            PushUndoState();
            s.handles = null;
            s.path = patched;
            s.controlPos = s.path[s.path.Length / 2];
            _level.strands[idx] = s;
            MarkModified(recomputeOnly: false);
        }

        private void FinishSmoothBoxDrag(Vector2 center, float pxPerUnit)
        {
            Vector2 pA = _smoothBoxDragStartWorld;
            Vector2 pB = _dragCursorWorld;
            Vector2 wMin = new Vector2(Mathf.Min(pA.x, pB.x), Mathf.Min(pA.y, pB.y));
            Vector2 wMax = new Vector2(Mathf.Max(pA.x, pB.x), Mathf.Max(pA.y, pB.y));

            Vector2 gA = WorldToGui(wMin, center, pxPerUnit);
            Vector2 gB = WorldToGui(wMax, center, pxPerUnit);
            if (Mathf.Abs(gB.x - gA.x) < 10f && Mathf.Abs(gB.y - gA.y) < 10f)
            {
                _hasSmoothBox = false;
                return;
            }

            _smoothBoxWorldMin = wMin;
            _smoothBoxWorldMax = wMax;
            _hasSmoothBox = true;

            int bestId = -1;
            int currentHits = 0;
            if (_selectedStrandId >= 0 && TryFindStrand(_selectedStrandId, out YarnStrandData cur) && cur.HasPath)
            {
                currentHits = CountVerticesInBoxForStrand(cur, wMin, wMax);
                if (currentHits > 0) bestId = cur.id;
            }

            if (bestId < 0)
            {
                bestId = FindBestStrandInBox(wMin, wMax, out currentHits);
                if (bestId >= 0) SelectStrand(bestId);
            }

            if (bestId < 0 || currentHits == 0)
            {
                _hasSmoothBox = false;
                ShowNotification(new GUIContent("No curve points inside box — drag a square over any kink/loop."));
            }
        }

        private int FindBestStrandInBox(Vector2 boxMin, Vector2 boxMax, out int maxHits)
        {
            maxHits = 0;
            int bestId = -1;
            if (_level == null || _level.strands == null) return -1;

            for (int i = 0; i < _level.strands.Count; i++)
            {
                YarnStrandData s = _level.strands[i];
                if (!s.HasPath) continue;
                int hits = CountVerticesInBoxForStrand(s, boxMin, boxMax);
                if (hits > maxHits)
                {
                    maxHits = hits;
                    bestId = s.id;
                }
            }
            return bestId;
        }

        private int CountVerticesInBoxForStrand(in YarnStrandData s, Vector2 boxMin, Vector2 boxMax)
        {
            if (!s.HasPath) return 0;
            if (_boxMaskCache.Length < s.path.Length)
            {
                _boxMaskCache = new bool[Mathf.NextPowerOfTwo(s.path.Length)];
            }
            return FreehandCurveUtility.CollectVerticesInBox(s.path, boxMin, boxMax, _boxMaskCache);
        }

        private bool TryGetActiveSmoothBoxWorld(out Vector2 wMin, out Vector2 wMax)
        {
            if (_dragMode == DragMode.DrawSmoothBox)
            {
                wMin = new Vector2(Mathf.Min(_smoothBoxDragStartWorld.x, _dragCursorWorld.x), Mathf.Min(_smoothBoxDragStartWorld.y, _dragCursorWorld.y));
                wMax = new Vector2(Mathf.Max(_smoothBoxDragStartWorld.x, _dragCursorWorld.x), Mathf.Max(_smoothBoxDragStartWorld.y, _dragCursorWorld.y));
                return true;
            }
            if (_hasSmoothBox)
            {
                wMin = _smoothBoxWorldMin;
                wMax = _smoothBoxWorldMax;
                return true;
            }
            wMin = Vector2.zero;
            wMax = Vector2.zero;
            return false;
        }

        private void DrawSmoothBoxOverlay(Vector2 localOrigin, float pxPerUnit)
        {
            if (!TryGetActiveSmoothBoxWorld(out Vector2 wMin, out Vector2 wMax)) return;

            // 1. Highlight captured curve spans in cyan so user sees exact region that will be smoothed
            YarnStrandData targetStrand = default;
            bool hasTarget = false;
            if (_selectedStrandId >= 0 && TryFindStrand(_selectedStrandId, out targetStrand) && targetStrand.HasPath &&
                CountVerticesInBoxForStrand(targetStrand, wMin, wMax) > 0)
            {
                hasTarget = true;
            }
            else if (_dragMode == DragMode.DrawSmoothBox)
            {
                int candId = FindBestStrandInBox(wMin, wMax, out int hits);
                if (candId >= 0 && hits > 0 && TryFindStrand(candId, out targetStrand))
                {
                    hasTarget = true;
                }
            }

            if (hasTarget && targetStrand.HasPath)
            {
                int hits = CountVerticesInBoxForStrand(targetStrand, wMin, wMax);
                if (hits > 0)
                {
                    Handles.color = new Color(0.15f, 0.88f, 1.0f, 0.92f);
                    Vector2[] pts = targetStrand.path;
                    for (int i = 0; i < pts.Length - 1; i++)
                    {
                        if (_boxMaskCache[i] || _boxMaskCache[i + 1])
                        {
                            Vector2 g0 = WorldToGui(pts[i], localOrigin, pxPerUnit);
                            Vector2 g1 = WorldToGui(pts[i + 1], localOrigin, pxPerUnit);
                            Handles.DrawAAPolyLine(Mathf.Clamp(pxPerUnit * 0.24f, 6f, 14f), g0, g1);
                        }
                    }

                    for (int i = 0; i < pts.Length; i++)
                    {
                        if (_boxMaskCache[i])
                        {
                            Vector2 g = WorldToGui(pts[i], localOrigin, pxPerUnit);
                            Handles.color = Color.white;
                            Handles.DrawSolidDisc(g, Vector3.forward, 3.6f);
                            Handles.color = new Color(0.05f, 0.68f, 0.95f);
                            Handles.DrawSolidDisc(g, Vector3.forward, 2.3f);
                        }
                    }
                }
            }

            // 2. Screenshot-style marquee selection box
            Vector2 topLeft = WorldToGui(new Vector2(wMin.x, wMax.y), localOrigin, pxPerUnit);
            Vector2 botRight = WorldToGui(new Vector2(wMax.x, wMin.y), localOrigin, pxPerUnit);
            Rect boxGui = new Rect(topLeft.x, topLeft.y, Mathf.Max(2f, botRight.x - topLeft.x), Mathf.Max(2f, botRight.y - topLeft.y));

            Handles.DrawSolidRectangleWithOutline(boxGui, new Color(0.15f, 0.72f, 1.0f, 0.11f), new Color(0.22f, 0.86f, 1.0f, 0.95f));
            Handles.color = Color.white;
            DrawDottedRect(boxGui, 4f);

            // Corner handles for crisp screenshot look
            DrawMarqueeCornerDot(new Vector2(boxGui.xMin, boxGui.yMin));
            DrawMarqueeCornerDot(new Vector2(boxGui.xMax, boxGui.yMin));
            DrawMarqueeCornerDot(new Vector2(boxGui.xMin, boxGui.yMax));
            DrawMarqueeCornerDot(new Vector2(boxGui.xMax, boxGui.yMax));
        }

        private static void DrawMarqueeCornerDot(Vector2 pos)
        {
            Handles.color = Color.white;
            Handles.DrawSolidDisc(pos, Vector3.forward, 4.2f);
            Handles.color = new Color(0.12f, 0.68f, 0.98f);
            Handles.DrawSolidDisc(pos, Vector3.forward, 2.6f);
        }

        private void DrawCanvasBoxSmoothFloatingControls(Rect canvasRect, Vector2 originGui, float pxPerUnit)
        {
            if (!_hasSmoothBox || _dragMode == DragMode.DrawSmoothBox) return;

            int hitPts = 0;
            if (_selectedStrandId >= 0 && TryFindStrand(_selectedStrandId, out YarnStrandData sel) && sel.HasPath)
            {
                hitPts = CountVerticesInBoxForStrand(sel, _smoothBoxWorldMin, _smoothBoxWorldMax);
            }

            Vector2 topLeft = WorldToGui(new Vector2(_smoothBoxWorldMin.x, _smoothBoxWorldMax.y), originGui, pxPerUnit);
            Vector2 botRight = WorldToGui(new Vector2(_smoothBoxWorldMax.x, _smoothBoxWorldMin.y), originGui, pxPerUnit);

            const float pillW = 204f;
            const float pillH = 26f;
            float pillX = Mathf.Clamp((topLeft.x + botRight.x) * 0.5f - pillW * 0.5f, canvasRect.x + 8f, canvasRect.xMax - pillW - 8f);
            float preferBelow = botRight.y + 8f;
            float preferAbove = topLeft.y - pillH - 8f;
            float pillY = preferBelow + pillH <= canvasRect.yMax - 8f
                ? preferBelow
                : Mathf.Max(canvasRect.y + 38f, preferAbove);

            Rect pillRect = new Rect(pillX, pillY, pillW, pillH);
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(pillRect, new Color(0.10f, 0.12f, 0.15f, 0.90f));
            }

            Color prevColor = GUI.color;
            GUI.color = Color.white;
            GUI.Label(new Rect(pillRect.x + 6f, pillRect.y + 4f, 52f, 18f), $"{hitPts} pts", EditorStyles.whiteMiniLabel);
            GUI.color = prevColor;

            Color prevBg = GUI.backgroundColor;
            GUI.enabled = hitPts > 0;
            GUI.backgroundColor = new Color(0.45f, 0.94f, 0.64f);
            if (GUI.Button(new Rect(pillRect.x + 56f, pillRect.y + 3f, 94f, 20f), "Smooth Area", EditorStyles.miniButton))
            {
                SmoothSelectedBoxArea();
            }
            GUI.enabled = true;
            GUI.backgroundColor = prevBg;

            if (GUI.Button(new Rect(pillRect.x + 154f, pillRect.y + 3f, 44f, 20f), "Clear", EditorStyles.miniButton))
            {
                _hasSmoothBox = false;
                Repaint();
            }
        }

        private static bool TryFindClosestBezierPoint(in YarnStrandData sel, Vector2 cursorWorld, float maxWorldDist, out float bestT, out Vector2 closestPt)
        {
            bestT = 0.5f;
            closestPt = sel.startPos;
            const int Steps = 28;
            float bestSq = maxWorldDist * maxWorldDist;
            bool found = false;

            for (int i = 0; i <= Steps; i++)
            {
                float t = (float)i / Steps;
                Vector2 pt = BezierUtility.Evaluate(sel, t);
                float dSq = (cursorWorld - pt).sqrMagnitude;
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    bestT = t;
                    closestPt = pt;
                    found = true;
                }
            }
            return found;
        }

        private int ConvertBezierAndInsertPoint(int strandIdx, float clickedT, Vector2 clickedPt)
        {
            YarnStrandData s = _level.strands[strandIdx];
            Vector2 chordMid = (s.startPos + s.endPos) * 0.5f;
            bool nearlyStraight = Vector2.Distance(s.controlPos, chordMid) < 0.06f;

            var handleList = new List<Vector2>(6);
            int targetIdx;
            if (nearlyStraight)
            {
                handleList.Add(s.startPos);
                handleList.Add(clickedPt);
                handleList.Add(s.endPos);
                targetIdx = 1;
            }
            else if (Mathf.Abs(clickedT - 0.5f) <= 0.12f)
            {
                handleList.Add(s.startPos);
                handleList.Add(BezierUtility.Evaluate(s, 0.25f));
                handleList.Add(clickedPt);
                handleList.Add(BezierUtility.Evaluate(s, 0.75f));
                handleList.Add(s.endPos);
                targetIdx = 2;
            }
            else
            {
                Vector2 origMid = BezierUtility.Evaluate(s, 0.5f);
                handleList.Add(s.startPos);
                if (clickedT < 0.5f)
                {
                    handleList.Add(clickedPt);
                    handleList.Add(origMid);
                    targetIdx = 1;
                }
                else
                {
                    handleList.Add(origMid);
                    handleList.Add(clickedPt);
                    targetIdx = 2;
                }
                handleList.Add(s.endPos);
            }

            s.handles = handleList.ToArray();
            RebuildSplineFromHandles(ref s);
            _level.strands[strandIdx] = s;
            MarkModified(recomputeOnly: false);
            return targetIdx;
        }

        private void ConvertBezierToPoly(int strandIdx, int pointCount)
        {
            YarnStrandData s = _level.strands[strandIdx];
            if (s.HasPath) return;

            int count = Mathf.Max(3, pointCount);
            var pts = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)(count - 1);
                pts[i] = BezierUtility.Evaluate(s, t);
            }
            pts[0] = s.startPos;
            pts[count - 1] = s.endPos;

            PushUndoState();
            s.handles = pts;
            RebuildSplineFromHandles(ref s);
            _level.strands[strandIdx] = s;
            MarkModified(recomputeOnly: false);
        }

        private void ConvertPolyToBezier(int strandIdx)
        {
            YarnStrandData s = _level.strands[strandIdx];
            if (!s.HasPath) return;

            PushUndoState();
            Vector2 mid = BezierUtility.Evaluate(s, 0.5f);
            Vector2 chordMid = (s.startPos + s.endPos) * 0.5f;
            s.controlPos = chordMid + (mid - chordMid) * 2f;
            s.path = null;
            s.handles = null;
            _level.strands[strandIdx] = s;
            MarkModified(recomputeOnly: false);
        }

        private void DrawModifierSection(ref YarnStrandData sel, int selIdx)
        {
            StrandModifierType curMod = sel.EffectiveModifierType;
            EditorGUI.BeginChangeCheck();
            var nextMod = (StrandModifierType)EditorGUILayout.EnumPopup("Modifier", curMod);
            if (EditorGUI.EndChangeCheck() && nextMod != curMod)
            {
                PushUndoState();
                sel.modifierType = (int)nextMod;
                if (nextMod == StrandModifierType.None)
                {
                    sel.hasUnlockDependency = false;
                    sel.unlockedBy = 0;
                    sel.hasUnlockTarget = false;
                    sel.unlockTargetId = 0;
                    sel.modifierColor = null;
                    sel.iceCount = 0;
                }
                else if (nextMod == StrandModifierType.Lock)
                {
                    sel.iceCount = 0;
                    sel.hasUnlockTarget = false;
                    if (string.IsNullOrEmpty(sel.modifierColor)) sel.modifierColor = "green";
                    if (!sel.hasUnlockDependency)
                    {
                        int fallbackKey = _level.strands.Count > 1 ? _level.strands[selIdx == 0 ? 1 : 0].id : 0;
                        sel.unlockedBy = fallbackKey;
                        sel.hasUnlockDependency = _level.strands.Count > 1;
                    }
                }
                else if (nextMod == StrandModifierType.Key)
                {
                    sel.iceCount = 0;
                    sel.hasUnlockDependency = false;
                    if (string.IsNullOrEmpty(sel.modifierColor)) sel.modifierColor = "green";
                }
                else if (nextMod == StrandModifierType.Ice)
                {
                    sel.hasUnlockDependency = false;
                    sel.unlockedBy = 0;
                    sel.hasUnlockTarget = false;
                    sel.unlockTargetId = 0;
                    sel.modifierColor = null;
                    if (sel.iceCount <= 0) sel.iceCount = 1;
                }

                _level.strands[selIdx] = sel;
                MarkModified(recomputeOnly: false);
                return;
            }

            if (curMod == StrandModifierType.Lock || curMod == StrandModifierType.Key)
            {
                string[] colorKeys = { "red", "green", "blue" };
                int curColorIdx = Array.IndexOf(colorKeys, (sel.modifierColor ?? "").Trim().ToLowerInvariant());
                if (curColorIdx < 0) curColorIdx = 0;
                int nextColorIdx = EditorGUILayout.Popup("Key/Lock Color", curColorIdx, colorKeys);
                if (nextColorIdx != curColorIdx || string.IsNullOrEmpty(sel.modifierColor))
                {
                    PushUndoState();
                    sel.modifierColor = colorKeys[nextColorIdx];
                    _level.strands[selIdx] = sel;
                    MarkModified(recomputeOnly: false);
                }

                if (curMod == StrandModifierType.Lock)
                {
                    int nextKey = EditorGUILayout.IntField("Unlocked By ID", sel.unlockedBy);
                    if (nextKey != sel.unlockedBy || !sel.hasUnlockDependency)
                    {
                        PushUndoState();
                        sel.unlockedBy = Mathf.Max(0, nextKey);
                        sel.hasUnlockDependency = true;
                        _level.strands[selIdx] = sel;
                        MarkModified(recomputeOnly: false);
                    }
                }
                else
                {
                    int nextTarget = EditorGUILayout.IntField("Unlocks Lock ID", sel.unlockTargetId);
                    if (nextTarget != sel.unlockTargetId || !sel.hasUnlockTarget)
                    {
                        PushUndoState();
                        sel.unlockTargetId = Mathf.Max(0, nextTarget);
                        sel.hasUnlockTarget = true;
                        _level.strands[selIdx] = sel;
                        MarkModified(recomputeOnly: false);
                    }
                }
            }
            else if (curMod == StrandModifierType.Ice)
            {
                int nextIce = Mathf.Clamp(EditorGUILayout.IntField("Clear Count", Mathf.Max(1, sel.iceCount)), 1, 99);
                if (nextIce != sel.iceCount)
                {
                    PushUndoState();
                    sel.modifierType = (int)StrandModifierType.Ice;
                    sel.iceCount = nextIce;
                    _level.strands[selIdx] = sel;
                    MarkModified(recomputeOnly: false);
                }
            }
        }

        private void DeleteStrand(int strandId)
        {
            if (!TryFindStrandIndex(strandId, out int idx)) return;
            PushUndoState();
            _level.strands.RemoveAt(idx);
            for (int i = 0; i < _level.strands.Count; i++)
            {
                YarnStrandData s = _level.strands[i];
                bool changed = false;
                if (s.hasUnlockDependency && s.unlockedBy == strandId)
                {
                    s.hasUnlockDependency = false;
                    s.unlockedBy = 0;
                    if (s.EffectiveModifierType == StrandModifierType.Lock) s.modifierType = (int)StrandModifierType.None;
                    changed = true;
                }
                if (s.hasUnlockTarget && s.unlockTargetId == strandId)
                {
                    s.hasUnlockTarget = false;
                    s.unlockTargetId = 0;
                    changed = true;
                }
                if (changed) _level.strands[i] = s;
            }
            if (_selectedStrandId == strandId)
            {
                _selectedStrandId = _level.strands.Count > 0 ? _level.strands[0].id : -1;
            }
            MarkModified(recomputeOnly: false);
        }

        private void MoveStrandInLayerStack(int strandId, int delta)
        {
            if (_level == null || _level.strands.Count == 0 || delta == 0) return;

            PushUndoState();

            var sorted = new List<int>(_level.strands.Count);
            for (int i = 0; i < _level.strands.Count; i++) sorted.Add(i);
            sorted.Sort((a, b) =>
            {
                int cmp = _level.strands[a].layerOrder.CompareTo(_level.strands[b].layerOrder);
                return cmp != 0 ? cmp : _level.strands[a].id.CompareTo(_level.strands[b].id);
            });

            // Normalize silently so step Up/Down always swaps cleanly
            for (int i = 0; i < sorted.Count; i++)
            {
                YarnStrandData s = _level.strands[sorted[i]];
                s.layerOrder = i;
                _level.strands[sorted[i]] = s;
            }

            int pos = -1;
            for (int i = 0; i < sorted.Count; i++)
            {
                if (_level.strands[sorted[i]].id == strandId)
                {
                    pos = i;
                    break;
                }
            }
            if (pos < 0) return;

            int targetPos = Mathf.Clamp(pos + (delta > 0 ? 1 : -1), 0, sorted.Count - 1);
            if (targetPos != pos)
            {
                int idxA = sorted[pos];
                int idxB = sorted[targetPos];
                YarnStrandData a = _level.strands[idxA];
                YarnStrandData b = _level.strands[idxB];
                int tmp = a.layerOrder;
                a.layerOrder = b.layerOrder;
                b.layerOrder = tmp;
                _level.strands[idxA] = a;
                _level.strands[idxB] = b;
            }

            _dirty = true;
            RecomputeValidation();
        }

        private void PlaceStrandRelativeTo(int strandId, int targetStrandId, bool putOver)
        {
            if (_level == null || _level.strands.Count < 2 || strandId == targetStrandId) return;

            PushUndoState();

            var ordered = new List<YarnStrandData>(_level.strands);
            ordered.Sort((a, b) =>
            {
                int cmp = a.layerOrder.CompareTo(b.layerOrder);
                return cmp != 0 ? cmp : a.id.CompareTo(b.id);
            });

            int srcIdx = ordered.FindIndex(s => s.id == strandId);
            if (srcIdx < 0) return;
            YarnStrandData moving = ordered[srcIdx];
            ordered.RemoveAt(srcIdx);

            int dstIdx = ordered.FindIndex(s => s.id == targetStrandId);
            if (dstIdx < 0) return;
            int insertIdx = putOver ? dstIdx + 1 : dstIdx;
            ordered.Insert(insertIdx, moving);

            for (int i = 0; i < ordered.Count; i++)
            {
                YarnStrandData s = ordered[i];
                s.layerOrder = i;
                if (TryFindStrandIndex(s.id, out int origIdx))
                {
                    _level.strands[origIdx] = s;
                }
            }

            _dirty = true;
            RecomputeValidation();
        }

        private void MoveStrandToLayerExtreme(int strandId, bool toTop)
        {
            if (_level == null || _level.strands.Count == 0) return;
            if (!TryFindStrandIndex(strandId, out int idx)) return;

            PushUndoState();
            int extreme = _level.strands[idx].layerOrder;
            for (int i = 0; i < _level.strands.Count; i++)
            {
                if (i == idx) continue;
                int l = _level.strands[i].layerOrder;
                extreme = toTop ? Mathf.Max(extreme, l) : Mathf.Min(extreme, l);
            }

            YarnStrandData s = _level.strands[idx];
            if (toTop)
            {
                s.layerOrder = extreme + 1;
            }
            else if (extreme > 0)
            {
                s.layerOrder = extreme - 1;
            }
            else
            {
                for (int i = 0; i < _level.strands.Count; i++)
                {
                    if (i == idx) continue;
                    YarnStrandData other = _level.strands[i];
                    other.layerOrder++;
                    _level.strands[i] = other;
                }
                s.layerOrder = 0;
            }
            _level.strands[idx] = s;
            _dirty = true;
            RecomputeValidation();
        }

        private void AutoAssignDistinctColors()
        {
            if (_level.strands.Count == 0) return;
            PushUndoState();
            for (int i = 0; i < _level.strands.Count; i++)
            {
                YarnStrandData s = _level.strands[i];
                s.colorIndex = i % YarnColorPalette.Count;
                _level.strands[i] = s;
            }
            _dirty = true;
            _gamePreviewDirty = true;
        }

        private void RecomputeValidation()
        {
            if (_level == null) return;
            _isSolvable = BlockingSolver.IsLevelSolvable(_level, _solveOrder);
            _blockedAtStart.Clear();

            foreach (YarnStrandData s in _level.strands)
            {
                if (BlockingSolver.IsStrandBlocked(s.id, _level.strands, _emptyCleared, null, _level.blockRadius, _level.layerBlocking, _level.upperLayerOnlyBlocking))
                {
                    _blockedAtStart.Add(s.id);
                }
            }
            RefreshSelectedBlockers();
            SetPreviewStep(Mathf.Clamp(_previewStep, 0, _solveOrder.Count));
            _gamePreviewDirty = true;
        }

        private void RefreshSelectedBlockers()
        {
            _selectedBlockersCache.Clear();
            _crossingStrandsCache.Clear();
            if (_level != null && _selectedStrandId >= 0)
            {
                BlockingSolver.IsStrandBlocked(_selectedStrandId, _level.strands, _emptyCleared, _selectedBlockersCache, _level.blockRadius, _level.layerBlocking, _level.upperLayerOnlyBlocking);
                if (TryFindStrand(_selectedStrandId, out YarnStrandData sel))
                {
                    RefreshCrossingListFor(sel, _crossingStrandsCache);
                }
            }
        }

        private void SetPreviewStep(int step)
        {
            _previewStep = Mathf.Clamp(step, 0, _solveOrder.Count);
            _previewCleared.Clear();
            for (int i = 0; i < _previewStep; i++)
            {
                _previewCleared.Add(_solveOrder[i]);
            }
            _gamePreviewDirty = true;
        }

        private void MarkModified(bool recomputeOnly)
        {
            _dirty = true;
            _gamePreviewDirty = true;
            RecomputeValidation();
            if (!recomputeOnly) Repaint();
        }

        private float GetRelativeCatScale()
        {
            float def = _gameSettings != null ? _gameSettings.catBaseScale : 0.78f;
            float catScale = (_level != null && _level.nodeScale > 0f) ? _level.nodeScale : def;
            return def > 0.01f ? (catScale / def) : 1f;
        }

        private bool TryHitStrandElement(Vector2 mouseGui, Vector2 center, float pxPerUnit, out int strandId, out DragMode dragMode)
        {
            float relScale = GetRelativeCatScale();
            float catRadius = Mathf.Clamp(pxPerUnit * 0.27f * Mathf.Lerp(1f, relScale, 0.72f), 8f, 24f);
            _orderedStrandsCache.Clear();
            _orderedStrandsCache.AddRange(_level.strands);
            _orderedStrandsCache.Sort((a, b) => a.layerOrder.CompareTo(b.layerOrder));

            for (int i = _orderedStrandsCache.Count - 1; i >= 0; i--)
            {
                YarnStrandData s = _orderedStrandsCache[i];
                if (s.HasPath || (_previewStep > 0 && _previewCleared.Contains(s.id))) continue;

                Vector2 midGui = WorldToGui(BezierUtility.Evaluate(s, 0.5f), center, pxPerUnit);
                if (Vector2.Distance(mouseGui, midGui) <= 11f)
                {
                    strandId = s.id;
                    dragMode = DragMode.MoveControl;
                    return true;
                }
            }

            for (int i = _orderedStrandsCache.Count - 1; i >= 0; i--)
            {
                YarnStrandData s = _orderedStrandsCache[i];
                if (_previewStep > 0 && _previewCleared.Contains(s.id)) continue;

                if (Vector2.Distance(mouseGui, WorldToGui(s.startPos, center, pxPerUnit)) <= catRadius)
                {
                    strandId = s.id;
                    dragMode = DragMode.MoveStartCat;
                    return true;
                }
                if (Vector2.Distance(mouseGui, WorldToGui(s.endPos, center, pxPerUnit)) <= catRadius)
                {
                    strandId = s.id;
                    dragMode = DragMode.MoveEndCat;
                    return true;
                }
            }

            Vector2 mouseWorld = GuiToWorld(mouseGui, center, pxPerUnit);
            float curveHitDist = 0.22f * Mathf.Lerp(1f, relScale, 0.65f);
            for (int i = _orderedStrandsCache.Count - 1; i >= 0; i--)
            {
                YarnStrandData s = _orderedStrandsCache[i];
                if (_previewStep > 0 && _previewCleared.Contains(s.id)) continue;

                int sampleSegs = s.HasPath ? Mathf.Clamp(s.path.Length - 1, 24, 180) : 24;
                BezierUtility.SampleCurve(s, sampleSegs, _hitPolyCache);
                if (BezierUtility.DistancePointToPolyline(mouseWorld, _hitPolyCache) <= curveHitDist)
                {
                    strandId = s.id;
                    dragMode = s.HasPath ? DragMode.None : DragMode.MoveControl;
                    return true;
                }
            }

            strandId = -1;
            dragMode = DragMode.None;
            return false;
        }

        private void GetMatPadding(out float padX, out float padY)
        {
            padX = _gameSettings != null ? _gameSettings.matPadding.x : 1.65f;
            padY = _gameSettings != null ? _gameSettings.matPadding.y : 1.65f;
        }

        private Bounds GetActiveEditorBoardBounds()
        {
            if (_dragMode != DragMode.None && _hasLockedDragBounds)
            {
                return _lockedDragBounds;
            }
            if (_level != null && _level.freePlacement)
            {
                return ComputeLevelWorldBounds(_level);
            }

            float gridHalfW = ((_gridCols - 1) * 0.5f) * LevelCatalog.GridStep;
            float gridHalfH = ((_gridRows - 1) * 0.5f) * LevelCatalog.GridStep;
            if (_level != null && _level.strands.Count > 0)
            {
                Bounds b = ComputeLevelWorldBounds(_level);
                gridHalfW = Mathf.Max(gridHalfW, Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)));
                gridHalfH = Mathf.Max(gridHalfH, Mathf.Max(Mathf.Abs(b.min.y), Mathf.Abs(b.max.y)));
            }
            return new Bounds(Vector3.zero, new Vector3(gridHalfW * 2f, gridHalfH * 2f, 0f));
        }

        private void ComputePhoneCameraFrame(
            Bounds boardBounds,
            out Vector2 camCenter,
            out float orthoSize,
            out float aspect,
            out float zoomRatio)
        {
            const float ReferenceHalfWidth = 3.55f;
            const float ReferenceHalfHeight = 4.60f;
            const float padX = 1.35f;
            const float padY = 2.02f;

            aspect = PhoneAspectRatio;
            float halfW = boardBounds.extents.x + padX;
            float halfH = boardBounds.extents.y + padY;
            float constantOrtho = Mathf.Max(ReferenceHalfHeight, ReferenceHalfWidth / aspect);
            float fullFitOrtho = Mathf.Max(constantOrtho, Mathf.Max(halfH, halfW / aspect));
            bool fitBoard = _gamePreviewEnabled
                ? _gamePreviewFitBoard
                : (_gameSettings == null || _gameSettings.fitBoardToScreen);

            orthoSize = fitBoard ? fullFitOrtho : constantOrtho;
            zoomRatio = constantOrtho / Mathf.Max(0.01f, orthoSize);
            camCenter = new Vector2(boardBounds.center.x, boardBounds.center.y - 0.12f);
        }

        private void DrawFreeShapeCarpetControls()
        {
            GUILayout.Space(4f);
            EditorGUILayout.LabelField("Carpet & Phone 9:16 Area", EditorStyles.miniBoldLabel);

            bool isAuto = _level.boardWidth <= 0.01f || _level.boardHeight <= 0.01f;
            EditorGUILayout.BeginHorizontal();
            DrawFreeAreaPresetButton("Small", 3.8f, 5.2f, !isAuto && Mathf.Abs(_level.boardWidth - 3.8f) < 0.06f && Mathf.Abs(_level.boardHeight - 5.2f) < 0.06f, EditorStyles.miniButtonLeft);
            DrawFreeAreaPresetButton("Phone", DefaultFreeAreaWidth, DefaultFreeAreaHeight, !isAuto && Mathf.Abs(_level.boardWidth - DefaultFreeAreaWidth) < 0.06f && Mathf.Abs(_level.boardHeight - DefaultFreeAreaHeight) < 0.06f, EditorStyles.miniButtonMid);
            DrawFreeAreaPresetButton("Tall", 5.2f, 8.2f, !isAuto && Mathf.Abs(_level.boardWidth - 5.2f) < 0.06f && Mathf.Abs(_level.boardHeight - 8.2f) < 0.06f, EditorStyles.miniButtonMid);
            DrawFreeAreaPresetButton("Auto Fit", 0f, 0f, isAuto, EditorStyles.miniButtonRight);
            EditorGUILayout.EndHorizontal();

            if (isAuto)
            {
                EditorGUILayout.LabelField("Mode: Auto Fit (carpet wraps strands tightly; empty = 4.8×6.8)", EditorStyles.miniLabel);
            }

            Bounds boardBounds = ComputeLevelWorldBounds(_level);
            GetMatPadding(out float padX, out float padY);
            float matW = Mathf.Max(4.80f, boardBounds.size.x + padX);
            float matH = Mathf.Max(3.55f, boardBounds.size.y + padY);
            ComputePhoneCameraFrame(boardBounds, out Vector2 phoneCenter, out float phoneOrtho, out float phoneAspect, out float zoomRatio);
            float phoneW = phoneOrtho * phoneAspect * 2f;
            float phoneH = phoneOrtho * 2f;

            bool exceedsFixed = !isAuto && (boardBounds.size.x > _level.boardWidth + 0.05f || boardBounds.size.y > _level.boardHeight + 0.05f);
            bool fitsScreen = matW <= phoneW + 0.05f && matH <= phoneH + 0.05f;
            string statusLine = $"Carpet: {matW:0.0}×{matH:0.0}  •  Phone 9:16: {Mathf.RoundToInt(zoomRatio * 100f)}%{(fitsScreen ? " (fits)" : " (CROPPED)")}";
            EditorGUILayout.LabelField(statusLine, EditorStyles.miniLabel);
            if (exceedsFixed)
            {
                EditorGUILayout.HelpBox($"Strands ({boardBounds.size.x:0.0}×{boardBounds.size.y:0.0}) go beyond {_level.boardWidth:0.0}×{_level.boardHeight:0.0}, so carpet expanded to keep them inside.", MessageType.Info);
            }

            if (_level.strands.Count > 0)
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Center Drawing", EditorStyles.miniButtonLeft, GUILayout.Height(20f)))
                {
                    CenterFreeShapeStrands();
                }
                if (GUILayout.Button("Match Area to Drawing", EditorStyles.miniButtonRight, GUILayout.Height(20f)))
                {
                    MatchAreaToStrands();
                }
                EditorGUILayout.EndHorizontal();
            }
        }

        private void DrawFreeAreaPresetButton(string label, float w, float h, bool active, GUIStyle style)
        {
            Color prev = GUI.backgroundColor;
            if (active) GUI.backgroundColor = new Color(0.68f, 0.90f, 1.0f);
            if (GUILayout.Button(label, style, GUILayout.Height(20f)))
            {
                if (Mathf.Abs(_level.boardWidth - w) > 0.01f || Mathf.Abs(_level.boardHeight - h) > 0.01f)
                {
                    PushUndoState();
                    _level.boardWidth = w;
                    _level.boardHeight = h;
                    MarkModified(recomputeOnly: false);
                }
            }
            GUI.backgroundColor = prev;
        }

        private void CenterFreeShapeStrands()
        {
            if (_level == null || _level.strands == null || _level.strands.Count == 0) return;
            BezierUtility.ComputeBoardExtents(
                _level,
                out Vector2 strandCenter,
                out _,
                LevelCatalog.GridStep,
                DefaultFreeAreaWidth,
                DefaultFreeAreaHeight,
                includeFixedFrame: false);

            if (strandCenter.sqrMagnitude < 1e-6f) return;

            PushUndoState();
            for (int i = 0; i < _level.strands.Count; i++)
            {
                YarnStrandData s = _level.strands[i];
                s.startPos -= strandCenter;
                s.controlPos -= strandCenter;
                s.endPos -= strandCenter;
                if (s.path != null)
                {
                    for (int p = 0; p < s.path.Length; p++)
                    {
                        s.path[p] -= strandCenter;
                    }
                }
                if (s.handles != null)
                {
                    for (int h = 0; h < s.handles.Length; h++)
                    {
                        s.handles[h] -= strandCenter;
                    }
                }
                _level.strands[i] = s;
            }
            MarkModified(recomputeOnly: false);
        }

        private void MatchAreaToStrands()
        {
            if (_level == null || _level.strands == null || _level.strands.Count == 0) return;
            CenterFreeShapeStrands();
            BezierUtility.ComputeBoardExtents(
                _level,
                out _,
                out Vector2 size,
                LevelCatalog.GridStep,
                DefaultFreeAreaWidth,
                DefaultFreeAreaHeight,
                includeFixedFrame: false);

            PushUndoState();
            _level.boardWidth = Mathf.Clamp(Mathf.Round(size.x * 10f) * 0.1f, 2.4f, 9.0f);
            _level.boardHeight = Mathf.Clamp(Mathf.Round(size.y * 10f) * 0.1f, 2.4f, 11.0f);
            MarkModified(recomputeOnly: false);
        }

        private void DrawFreeShapeBoardAndPhoneGuides(Rect localCanvasRect, Rect localMatRect, Vector2 localOrigin, float pxPerUnit)
        {
            if (_guideLabelStyle == null)
            {
                _guideLabelStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    fontSize = 10,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft
                };
            }

            // Subtle stitched inner mat border like runtime knitted carpet
            float stitchInset = Mathf.Clamp(0.14f * pxPerUnit, 5f, 12f);
            Rect stitchRect = new Rect(
                localMatRect.x + stitchInset,
                localMatRect.y + stitchInset,
                Mathf.Max(4f, localMatRect.width - stitchInset * 2f),
                Mathf.Max(4f, localMatRect.height - stitchInset * 2f));
            Handles.color = new Color(0.74f, 0.65f, 0.54f, 0.55f);
            DrawDottedRect(stitchRect, 4f);

            // Inner chosen Playable Area box (boardWidth x boardHeight)
            if (_level.boardWidth > 0.01f && _level.boardHeight > 0.01f)
            {
                float hw = _level.boardWidth * 0.5f;
                float hh = _level.boardHeight * 0.5f;
                Vector2 areaTopLeft = WorldToGui(new Vector2(-hw, hh), localOrigin, pxPerUnit);
                Rect areaRect = new Rect(areaTopLeft.x, areaTopLeft.y, _level.boardWidth * pxPerUnit, _level.boardHeight * pxPerUnit);
                Handles.color = new Color(0.45f, 0.62f, 0.78f, 0.60f);
                DrawDottedRect(areaRect, 4f);

                _guideLabelStyle.normal.textColor = new Color(0.32f, 0.50f, 0.68f, 0.85f);
                GUI.Label(new Rect(areaRect.x + 6f, areaRect.y + 3f, 140f, 16f), $"Area {_level.boardWidth:0.#}×{_level.boardHeight:0.#}", _guideLabelStyle);
            }

            // Exact 9:16 Phone viewport & HUD safe zones
            if (_showPhoneFrameGuide)
            {
                Bounds boardBounds = GetActiveEditorBoardBounds();
                ComputePhoneCameraFrame(boardBounds, out Vector2 phoneCenter, out float phoneOrtho, out float phoneAspect, out float zoomRatio);
                float phoneHalfW = phoneOrtho * phoneAspect;
                float phoneHalfH = phoneOrtho;

                Vector2 phoneTopLeft = WorldToGui(new Vector2(phoneCenter.x - phoneHalfW, phoneCenter.y + phoneHalfH), localOrigin, pxPerUnit);
                Rect phoneRect = new Rect(
                    phoneTopLeft.x,
                    phoneTopLeft.y,
                    phoneHalfW * 2f * pxPerUnit,
                    phoneHalfH * 2f * pxPerUnit);

                // Mild dim outside the 9:16 phone viewport so cropping/margins are obvious at a glance
                Color shadeCol = new Color(0.08f, 0.06f, 0.04f, 0.28f);
                FillGuideShadeRect(0f, 0f, localCanvasRect.width, Mathf.Min(localCanvasRect.height, phoneRect.y), shadeCol);
                float by = Mathf.Max(0f, phoneRect.yMax);
                FillGuideShadeRect(0f, by, localCanvasRect.width, localCanvasRect.height - by, shadeCol);
                float midY = Mathf.Max(0f, phoneRect.y);
                float midH = Mathf.Max(0f, Mathf.Min(localCanvasRect.height, phoneRect.yMax) - midY);
                FillGuideShadeRect(0f, midY, Mathf.Min(localCanvasRect.width, phoneRect.x), midH, shadeCol);
                float rx = Mathf.Max(0f, phoneRect.xMax);
                FillGuideShadeRect(rx, midY, localCanvasRect.width - rx, midH, shadeCol);

                Handles.color = new Color(0.95f, 0.90f, 0.78f, 0.85f);
                DrawDottedRect(phoneRect, 5f);

                // Top HUD & Bottom action bar zones (matching TabletopBackground 0.18*ortho & 0.21*ortho)
                float hudTopY = phoneRect.y + phoneOrtho * 0.18f * pxPerUnit;
                float hudBotY = phoneRect.yMax - phoneOrtho * 0.21f * pxPerUnit;
                Handles.color = new Color(1f, 0.85f, 0.45f, 0.38f);
                Handles.DrawDottedLine(new Vector2(phoneRect.x, hudTopY), new Vector2(phoneRect.xMax, hudTopY), 4f);
                Handles.DrawDottedLine(new Vector2(phoneRect.x, hudBotY), new Vector2(phoneRect.xMax, hudBotY), 4f);

                _guideLabelStyle.normal.textColor = new Color(0.98f, 0.94f, 0.84f, 0.92f);
                GUI.Label(new Rect(phoneRect.x + 6f, phoneRect.y + 4f, 165f, 16f), $"Phone 9:16  •  {Mathf.RoundToInt(zoomRatio * 100f)}%", _guideLabelStyle);
                _guideLabelStyle.normal.textColor = new Color(1f, 0.86f, 0.50f, 0.72f);
                GUI.Label(new Rect(phoneRect.xMax - 64f, hudTopY - 15f, 60f, 14f), "HUD Zone", _guideLabelStyle);
                GUI.Label(new Rect(phoneRect.xMax - 68f, hudBotY + 2f, 64f, 14f), "Bottom UI", _guideLabelStyle);
            }
        }

        private static void FillGuideShadeRect(float x, float y, float w, float h, Color fill)
        {
            if (w <= 0.5f || h <= 0.5f) return;
            Handles.DrawSolidRectangleWithOutline(new Rect(x, y, w, h), fill, Color.clear);
        }

        private static void DrawDottedRect(Rect r, float dashSize)
        {
            Vector3 tl = new Vector3(r.xMin, r.yMin, 0f);
            Vector3 tr = new Vector3(r.xMax, r.yMin, 0f);
            Vector3 br = new Vector3(r.xMax, r.yMax, 0f);
            Vector3 bl = new Vector3(r.xMin, r.yMax, 0f);
            Handles.DrawDottedLine(tl, tr, dashSize);
            Handles.DrawDottedLine(tr, br, dashSize);
            Handles.DrawDottedLine(br, bl, dashSize);
            Handles.DrawDottedLine(bl, tl, dashSize);
        }

        private void ComputeCanvasLayout(Rect rect, out Vector2 originGui, out float pxPerUnit, out Rect matRect)
        {
            Bounds boardBounds = GetActiveEditorBoardBounds();
            Vector2 worldCenter = new Vector2(boardBounds.center.x, boardBounds.center.y);
            GetMatPadding(out float padX, out float padY);
            float matHalfUnitsW = Mathf.Max(2.40f, boardBounds.extents.x + padX * 0.5f);
            float matHalfUnitsH = Mathf.Max(1.775f, boardBounds.extents.y + padY * 0.5f);

            Vector2 viewCenter = worldCenter;
            float fitHalfW = matHalfUnitsW;
            float fitHalfH = matHalfUnitsH;

            if (_level != null && _level.freePlacement && _showPhoneFrameGuide)
            {
                ComputePhoneCameraFrame(boardBounds, out Vector2 phoneCenter, out float phoneOrtho, out float phoneAspect, out _);
                float phoneHalfW = phoneOrtho * phoneAspect;
                float phoneHalfH = phoneOrtho;

                float minX = Mathf.Min(worldCenter.x - matHalfUnitsW, phoneCenter.x - phoneHalfW) - 0.18f;
                float maxX = Mathf.Max(worldCenter.x + matHalfUnitsW, phoneCenter.x + phoneHalfW) + 0.18f;
                float minY = Mathf.Min(worldCenter.y - matHalfUnitsH, phoneCenter.y - phoneHalfH) - 0.18f;
                float maxY = Mathf.Max(worldCenter.y + matHalfUnitsH, phoneCenter.y + phoneHalfH) + 0.18f;

                viewCenter = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
                fitHalfW = Mathf.Max(2.40f, (maxX - minX) * 0.5f);
                fitHalfH = Mathf.Max(2.40f, (maxY - minY) * 0.5f);
            }

            const float sideMargin = 18f;
            const float topMargin = 40f;
            const float bottomMargin = 18f;

            float availW = Mathf.Max(40f, rect.width - sideMargin * 2f);
            float availH = Mathf.Max(40f, rect.height - (topMargin + bottomMargin));
            float scaleX = availW / (fitHalfW * 2f);
            float scaleY = availH / (fitHalfH * 2f);
            pxPerUnit = Mathf.Clamp(Mathf.Min(scaleX, scaleY), 16f, 110f);

            float viewCenterX = rect.x + rect.width * 0.5f;
            float viewCenterY = rect.y + topMargin + availH * 0.5f;
            originGui = new Vector2(
                viewCenterX - viewCenter.x * pxPerUnit,
                viewCenterY + viewCenter.y * pxPerUnit);

            Vector2 matTopLeft = WorldToGui(new Vector2(worldCenter.x - matHalfUnitsW, worldCenter.y + matHalfUnitsH), originGui, pxPerUnit);
            matRect = new Rect(
                matTopLeft.x,
                matTopLeft.y,
                matHalfUnitsW * 2f * pxPerUnit,
                matHalfUnitsH * 2f * pxPerUnit);
        }

        private static Bounds ComputeLevelWorldBounds(LevelData level)
        {
            BezierUtility.ComputeBoardExtents(
                level,
                out Vector2 center,
                out Vector2 size,
                LevelCatalog.GridStep,
                DefaultFreeAreaWidth,
                DefaultFreeAreaHeight);
            return new Bounds(center, new Vector3(size.x, size.y, 0f));
        }

        private static Vector2 WorldToGui(Vector2 world, Vector2 center, float pxPerUnit)
        {
            return new Vector2(center.x + world.x * pxPerUnit, center.y - world.y * pxPerUnit);
        }

        private static Vector2 GuiToWorld(Vector2 gui, Vector2 center, float pxPerUnit)
        {
            return new Vector2((gui.x - center.x) / pxPerUnit, (center.y - gui.y) / pxPerUnit);
        }

        private Vector2 GridIndexToWorld(int col, int row)
        {
            float x = (col - (_gridCols - 1) * 0.5f) * LevelCatalog.GridStep;
            float y = (row - (_gridRows - 1) * 0.5f) * LevelCatalog.GridStep;
            return new Vector2(x, y);
        }

        private bool TryGetClosestGridDot(Vector2 world, float maxWorldDist, out int col, out int row)
        {
            float halfCols = (_gridCols - 1) * 0.5f;
            float halfRows = (_gridRows - 1) * 0.5f;
            col = Mathf.Clamp(Mathf.RoundToInt(world.x / LevelCatalog.GridStep + halfCols), 0, _gridCols - 1);
            row = Mathf.Clamp(Mathf.RoundToInt(world.y / LevelCatalog.GridStep + halfRows), 0, _gridRows - 1);
            return Vector2.Distance(world, GridIndexToWorld(col, row)) <= maxWorldDist;
        }

        private bool IsDotOccupied(int col, int row)
        {
            Vector2 dotPos = GridIndexToWorld(col, row);
            for (int i = 0; i < _level.strands.Count; i++)
            {
                YarnStrandData s = _level.strands[i];
                if (Vector2.Distance(s.startPos, dotPos) < 0.10f || Vector2.Distance(s.endPos, dotPos) < 0.10f)
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsDotOccupiedByOther(int col, int row, int movingStrandId, bool movingStart)
        {
            Vector2 dotPos = GridIndexToWorld(col, row);
            for (int i = 0; i < _level.strands.Count; i++)
            {
                YarnStrandData s = _level.strands[i];
                bool skipStart = s.id == movingStrandId && movingStart;
                bool skipEnd = s.id == movingStrandId && !movingStart;
                if (!skipStart && Vector2.Distance(s.startPos, dotPos) < 0.10f) return true;
                if (!skipEnd && Vector2.Distance(s.endPos, dotPos) < 0.10f) return true;
            }
            return false;
        }

        private bool TryFindStrand(int id, out YarnStrandData strand)
        {
            if (TryFindStrandIndex(id, out int idx))
            {
                strand = _level.strands[idx];
                return true;
            }
            strand = default;
            return false;
        }

        private bool TryFindStrandIndex(int id, out int index)
        {
            for (int i = 0; i < _level.strands.Count; i++)
            {
                if (_level.strands[i].id == id)
                {
                    index = i;
                    return true;
                }
            }
            index = -1;
            return false;
        }

        private static void InferGridSize(LevelData lvl, out int cols, out int rows)
        {
            if (lvl != null && lvl.gridCols >= 3 && lvl.gridRows >= 3)
            {
                cols = Mathf.Clamp(lvl.gridCols, 3, 25);
                rows = Mathf.Clamp(lvl.gridRows, 3, 25);
                return;
            }

            if (lvl != null && lvl.gridRx >= 2 && lvl.gridRy >= 2)
            {
                cols = Mathf.Clamp(lvl.gridRx * 2 + 1, 3, 25);
                rows = Mathf.Clamp(lvl.gridRy * 2 + 1, 3, 25);
                return;
            }

            int maxHalfX = 2;
            int maxHalfY = 2;
            if (lvl != null)
            {
                foreach (YarnStrandData s in lvl.strands)
                {
                    maxHalfX = Mathf.Max(maxHalfX, Mathf.CeilToInt(Mathf.Abs(s.startPos.x) / LevelCatalog.GridStep));
                    maxHalfX = Mathf.Max(maxHalfX, Mathf.CeilToInt(Mathf.Abs(s.endPos.x) / LevelCatalog.GridStep));
                    maxHalfY = Mathf.Max(maxHalfY, Mathf.CeilToInt(Mathf.Abs(s.startPos.y) / LevelCatalog.GridStep));
                    maxHalfY = Mathf.Max(maxHalfY, Mathf.CeilToInt(Mathf.Abs(s.endPos.y) / LevelCatalog.GridStep));
                }
            }
            cols = Mathf.Clamp(maxHalfX * 2 + 1, 5, 25);
            rows = Mathf.Clamp(maxHalfY * 2 + 1, 5, 25);
        }

        private static LevelData CloneLevelData(LevelData src)
        {
            var copy = new LevelData(src.stageNumber, src.stageName, FixedLives)
            {
                gridCols = src.gridCols,
                gridRows = src.gridRows,
                gridRx = src.gridRx,
                gridRy = src.gridRy,
                blockRadius = src.blockRadius,
                nodeScale = src.nodeScale,
                freePlacement = src.freePlacement,
                layerBlocking = src.layerBlocking,
                upperLayerOnlyBlocking = src.upperLayerOnlyBlocking,
                boardWidth = src.boardWidth,
                boardHeight = src.boardHeight
            };
            if (src.strands != null)
            {
                for (int i = 0; i < src.strands.Count; i++)
                {
                    YarnStrandData s = src.strands[i];
                    if (s.path != null)
                    {
                        s.path = (Vector2[])s.path.Clone();
                    }
                    if (s.handles != null)
                    {
                        s.handles = (Vector2[])s.handles.Clone();
                    }
                    copy.strands.Add(s);
                }
            }
            return copy;
        }

        private EditorUndoState CaptureSnapshot()
        {
            var snap = new EditorUndoState
            {
                stageName = _level.stageName,
                gridCols = _gridCols,
                gridRows = _gridRows,
                blockRadius = _level.blockRadius,
                nodeScale = _level.nodeScale,
                freePlacement = _level.freePlacement,
                layerBlocking = _level.layerBlocking,
                upperLayerOnlyBlocking = _level.upperLayerOnlyBlocking,
                boardWidth = _level.boardWidth,
                boardHeight = _level.boardHeight
            };
            for (int i = 0; i < _level.strands.Count; i++)
            {
                YarnStrandData s = _level.strands[i];
                snap.strands.Add(new StrandSnapshot
                {
                    id = s.id,
                    colorIndex = s.colorIndex,
                    startPos = s.startPos,
                    controlPos = s.controlPos,
                    endPos = s.endPos,
                    layerOrder = s.layerOrder,
                    path = s.path != null ? (Vector2[])s.path.Clone() : null,
                    handles = s.handles != null ? (Vector2[])s.handles.Clone() : null,
                    hasUnlockDependency = s.hasUnlockDependency,
                    unlockedBy = s.unlockedBy,
                    modifierType = s.modifierType,
                    modifierColor = s.modifierColor,
                    unlockTargetId = s.unlockTargetId,
                    hasUnlockTarget = s.hasUnlockTarget,
                    iceCount = s.iceCount
                });
            }
            return snap;
        }

        private void RestoreSnapshot(EditorUndoState snap)
        {
            _level.stageName = snap.stageName;
            _level.maxLives = FixedLives;
            _gridCols = snap.gridCols;
            _gridRows = snap.gridRows;
            _level.gridCols = snap.gridCols;
            _level.gridRows = snap.gridRows;
            _level.blockRadius = snap.blockRadius;
            _level.nodeScale = snap.nodeScale;
            _level.freePlacement = snap.freePlacement;
            _level.layerBlocking = snap.layerBlocking;
            _level.upperLayerOnlyBlocking = snap.upperLayerOnlyBlocking;
            _level.boardWidth = snap.boardWidth;
            _level.boardHeight = snap.boardHeight;
            _level.strands.Clear();
            for (int i = 0; i < snap.strands.Count; i++)
            {
                StrandSnapshot st = snap.strands[i];
                var strand = new YarnStrandData(st.id, st.colorIndex, st.startPos, st.controlPos, st.endPos, st.layerOrder)
                {
                    path = st.path != null ? (Vector2[])st.path.Clone() : null,
                    handles = st.handles != null ? (Vector2[])st.handles.Clone() : null,
                    hasUnlockDependency = st.hasUnlockDependency,
                    unlockedBy = st.unlockedBy,
                    modifierType = st.modifierType,
                    modifierColor = st.modifierColor,
                    unlockTargetId = st.unlockTargetId,
                    hasUnlockTarget = st.hasUnlockTarget,
                    iceCount = st.iceCount
                };
                _level.strands.Add(strand);
            }
            _dirty = true;
            RecomputeValidation();
        }

        private void PushUndoState()
        {
            CommitUndoSnapshot(CaptureSnapshot());
        }

        private void CommitUndoSnapshot(EditorUndoState snap)
        {
            if (snap == null) return;
            _undoStack.Push(snap);
            _redoStack.Clear();
        }

        private void Undo()
        {
            if (_undoStack.Count == 0) return;
            _redoStack.Push(CaptureSnapshot());
            RestoreSnapshot(_undoStack.Pop());
        }

        private void Redo()
        {
            if (_redoStack.Count == 0) return;
            _undoStack.Push(CaptureSnapshot());
            RestoreSnapshot(_redoStack.Pop());
        }

        private void SelectStrand(int strandId)
        {
            if (_selectedStrandId == strandId) return;
            _selectedStrandId = strandId;
            RefreshSelectedBlockers();
            _gamePreviewDirty = true;
        }

        private void RefreshGamePreviewIfNeeded()
        {
            if (!_gamePreviewEnabled || _level == null) return;
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                CleanupGamePreview();
                return;
            }

            if (_gamePreview == null)
            {
                _gamePreview = new UntangleLevelGamePreview();
            }

            HashSet<int> hidden = _previewStep > 0 ? _previewCleared : null;
            _gamePreview.Render(_level, _gameSettings, hidden, _selectedStrandId, _gamePreviewFitBoard);
            _gamePreviewDirty = false;
        }

        private void EnsureGameSettingsLoaded()
        {
            if (_gameSettings == null)
            {
                _gameSettings = AssetDatabase.LoadAssetAtPath<GameSettings>(DefaultGameSettingsPath);
                if (_gameSettings == null)
                {
                    string[] guids = AssetDatabase.FindAssets("t:GameSettings");
                    if (guids.Length > 0)
                    {
                        _gameSettings = AssetDatabase.LoadAssetAtPath<GameSettings>(AssetDatabase.GUIDToAssetPath(guids[0]));
                    }
                }
            }

            if (_gameSettings != null)
            {
                if (_gameSettings.yarnPalettes == null || _gameSettings.yarnPalettes.Count == 0)
                {
                    _gameSettings.ResetYarnPalettesToDefaults();
                    EditorUtility.SetDirty(_gameSettings);
                }
                YarnColorPalette.SetActivePalettes(_gameSettings.yarnPalettes);
            }
        }

        private void DrawColorPaletteSection(ref YarnStrandData sel, int selIdx)
        {
            DrawPaletteHeaderAndForm(selIdx);

            int count = YarnColorPalette.Count;
            const int cols = 3;
            int rows = Mathf.CeilToInt(count / (float)cols);

            if (_swatchLabelStyle == null)
            {
                _swatchLabelStyle = new GUIStyle(EditorStyles.miniBoldLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    clipping = TextClipping.Clip,
                    padding = new RectOffset(2, 2, 0, 0)
                };
            }

            const float rowH = 24f;
            const float gapX = 4f;
            const float gapY = 3f;
            float totalH = rows * rowH + Mathf.Max(0, rows - 1) * gapY;
            Rect gridRect = GUILayoutUtility.GetRect(10f, totalH, GUILayout.ExpandWidth(true));
            float colW = (gridRect.width - gapX * (cols - 1)) / cols;

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int cIdx = r * cols + c;
                    if (cIdx >= count) break;

                    YarnColorPalette.PaletteEntry pal = YarnColorPalette.Get(cIdx);
                    bool isSelected = ((sel.colorIndex % count) + count) % count == cIdx;

                    Rect box = new Rect(
                        gridRect.x + c * (colW + gapX),
                        gridRect.y + r * (rowH + gapY),
                        colW,
                        rowH);

                    EditorGUI.DrawRect(box, isSelected ? Color.white : pal.YarnOutline);
                    float pad = isSelected ? 2f : 1.5f;
                    Rect inner = new Rect(box.x + pad, box.y + pad, box.width - pad * 2f, box.height - pad * 2f);
                    EditorGUI.DrawRect(inner, pal.YarnMain);

                    string name = GetPaletteDisplayName(pal, cIdx);
                    string text = isSelected ? "✓ " + name : name;
                    float lum = pal.YarnMain.r * 0.299f + pal.YarnMain.g * 0.587f + pal.YarnMain.b * 0.114f;
                    _swatchLabelStyle.normal.textColor = lum > 0.58f ? new Color(0.10f, 0.08f, 0.08f) : Color.white;
                    GUI.Label(inner, text, _swatchLabelStyle);

                    Event ev = Event.current;
                    if (ev.type == EventType.MouseDown && box.Contains(ev.mousePosition))
                    {
                        if (ev.button == 0)
                        {
                            PushUndoState();
                            sel.colorIndex = cIdx;
                            _level.strands[selIdx] = sel;
                            _dirty = true;
                            _gamePreviewDirty = true;
                            ev.Use();
                        }
                        else if (ev.button == 1)
                        {
                            ShowSwatchContextMenu(cIdx, selIdx);
                            ev.Use();
                        }
                    }
                }
            }
            GUILayout.Space(2f);
        }

        private void DrawPaletteHeaderAndForm(int selectedStrandIndex)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"Yarn & Cat Color ({YarnColorPalette.Count})", EditorStyles.miniLabel);
            if (_gameSettings != null)
            {
                string btnLabel = (_showColorForm && _editingColorIndex < 0) ? "Close" : "+ Add Color";
                if (GUILayout.Button(btnLabel, EditorStyles.miniButton, GUILayout.Width(86f)))
                {
                    if (_showColorForm && _editingColorIndex < 0)
                    {
                        _showColorForm = false;
                    }
                    else
                    {
                        _editingColorIndex = -1;
                        _colorFormName = $"Color {YarnColorPalette.Count + 1}";
                        _colorFormMain = Color.HSVToRGB((YarnColorPalette.Count * 0.17f) % 1f, 0.80f, 0.92f);
                        _showColorForm = true;
                    }
                }
            }
            EditorGUILayout.EndHorizontal();

            if (!_showColorForm || _gameSettings == null) return;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField(_editingColorIndex >= 0 ? $"Edit Color #{_editingColorIndex}" : "Add New Palette Color", EditorStyles.miniBoldLabel);
            _colorFormName = EditorGUILayout.TextField("Name", _colorFormName);
            _colorFormMain = EditorGUILayout.ColorField("Main Color", _colorFormMain);
            EditorGUILayout.LabelField("Outline & cat shades auto-match Main Color.", EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(_editingColorIndex >= 0 ? "Save Color" : "Add & Apply", GUILayout.Height(20f)))
            {
                SaveColorFormToGameSettings(selectedStrandIndex);
            }
            if (GUILayout.Button("Cancel", GUILayout.Width(60f), GUILayout.Height(20f)))
            {
                _showColorForm = false;
                _editingColorIndex = -1;
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
            GUILayout.Space(3f);
        }

        private void ShowSwatchContextMenu(int colorIdx, int selectedStrandIndex)
        {
            var menu = new GenericMenu();
            if (selectedStrandIndex >= 0 && selectedStrandIndex < _level.strands.Count)
            {
                menu.AddItem(new GUIContent("Assign to Selected Strand"), false, () =>
                {
                    PushUndoState();
                    YarnStrandData s = _level.strands[selectedStrandIndex];
                    s.colorIndex = colorIdx;
                    _level.strands[selectedStrandIndex] = s;
                    _dirty = true;
                    _gamePreviewDirty = true;
                    Repaint();
                });
            }

            if (_gameSettings != null)
            {
                menu.AddItem(new GUIContent("Edit Color..."), false, () =>
                {
                    YarnColorPalette.PaletteEntry pal = YarnColorPalette.Get(colorIdx);
                    _editingColorIndex = colorIdx;
                    _colorFormName = GetPaletteDisplayName(pal, colorIdx);
                    _colorFormMain = pal.YarnMain;
                    _showColorForm = true;
                    Repaint();
                });

                if (YarnColorPalette.Count > 1)
                {
                    menu.AddItem(new GUIContent("Delete Color"), false, () => DeleteColorFromGameSettings(colorIdx));
                }
            }
            menu.ShowAsContext();
        }

        private void SaveColorFormToGameSettings(int selectedStrandIndex)
        {
            if (_gameSettings == null) return;
            string cleanName = string.IsNullOrWhiteSpace(_colorFormName)
                ? $"Color {_gameSettings.yarnPalettes.Count + 1}"
                : _colorFormName.Trim();

            Color main = _colorFormMain;
            main.a = 1f;
            var entry = new YarnColorPalette.PaletteEntry
            {
                Name = cleanName,
                YarnMain = main,
                YarnOutline = Color.Lerp(main, Color.black, 0.36f),
                CatFur = Color.Lerp(main, Color.white, 0.24f),
                CatAccent = Color.Lerp(main, Color.white, 0.72f)
            };
            entry.YarnOutline.a = 1f;
            entry.CatFur.a = 1f;
            entry.CatAccent.a = 1f;

            UnityEditor.Undo.RecordObject(_gameSettings, "Modify Yarn Color Palette");
            int targetIdx;
            if (_editingColorIndex >= 0 && _editingColorIndex < _gameSettings.yarnPalettes.Count)
            {
                _gameSettings.yarnPalettes[_editingColorIndex] = entry;
                targetIdx = _editingColorIndex;
            }
            else
            {
                _gameSettings.yarnPalettes.Add(entry);
                targetIdx = _gameSettings.yarnPalettes.Count - 1;
            }

            EditorUtility.SetDirty(_gameSettings);
            AssetDatabase.SaveAssets();
            YarnColorPalette.SetActivePalettes(_gameSettings.yarnPalettes);

            if (selectedStrandIndex >= 0 && selectedStrandIndex < _level.strands.Count)
            {
                PushUndoState();
                YarnStrandData s = _level.strands[selectedStrandIndex];
                s.colorIndex = targetIdx;
                _level.strands[selectedStrandIndex] = s;
                _dirty = true;
            }

            _showColorForm = false;
            _editingColorIndex = -1;
            _gamePreviewDirty = true;
            Repaint();
        }

        private void DeleteColorFromGameSettings(int colorIdx)
        {
            if (_gameSettings == null || _gameSettings.yarnPalettes.Count <= 1) return;
            if (colorIdx < 0 || colorIdx >= _gameSettings.yarnPalettes.Count) return;

            YarnColorPalette.PaletteEntry pal = _gameSettings.yarnPalettes[colorIdx];
            string name = GetPaletteDisplayName(pal, colorIdx);
            if (!EditorUtility.DisplayDialog("Delete Palette Color", $"Remove '{name}' from GameSettings palette? Strands using it in this stage will switch to color #0.", "Delete", "Cancel"))
            {
                return;
            }

            UnityEditor.Undo.RecordObject(_gameSettings, "Delete Yarn Color");
            _gameSettings.yarnPalettes.RemoveAt(colorIdx);
            EditorUtility.SetDirty(_gameSettings);
            AssetDatabase.SaveAssets();
            YarnColorPalette.SetActivePalettes(_gameSettings.yarnPalettes);

            if (_level != null)
            {
                PushUndoState();
                for (int i = 0; i < _level.strands.Count; i++)
                {
                    YarnStrandData s = _level.strands[i];
                    if (s.colorIndex == colorIdx) s.colorIndex = 0;
                    else if (s.colorIndex > colorIdx) s.colorIndex--;
                    _level.strands[i] = s;
                }
                _dirty = true;
            }
            _gamePreviewDirty = true;
            Repaint();
        }

        private void DrawYarnOverlapSection(YarnStrandData sel)
        {
            EditorGUILayout.LabelField("Yarn Overlap  (Which yarn draws on top)", EditorStyles.miniLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("To Back", EditorStyles.miniButtonLeft))
            {
                MoveStrandToLayerExtreme(sel.id, toTop: false);
                return;
            }
            if (GUILayout.Button("▼ Under", EditorStyles.miniButtonMid))
            {
                MoveStrandInLayerStack(sel.id, -1);
                return;
            }
            if (GUILayout.Button("▲ Over", EditorStyles.miniButtonMid))
            {
                MoveStrandInLayerStack(sel.id, +1);
                return;
            }
            if (GUILayout.Button("To Front", EditorStyles.miniButtonRight))
            {
                MoveStrandToLayerExtreme(sel.id, toTop: true);
                return;
            }
            EditorGUILayout.EndHorizontal();

            if (_crossingStrandsCache.Count == 0)
            {
                EditorGUILayout.LabelField("Crosses no other yarns.", EditorStyles.miniLabel);
                return;
            }

            if (_rowLabelStyle == null)
            {
                _rowLabelStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            }

            GUILayout.Space(2f);
            EditorGUILayout.LabelField("Crossing Yarns (1-click Over / Under):", EditorStyles.miniLabel);
            for (int i = 0; i < _crossingStrandsCache.Count; i++)
            {
                int otherId = _crossingStrandsCache[i];
                if (!TryFindStrand(otherId, out YarnStrandData other)) continue;

                YarnColorPalette.PaletteEntry pal = YarnColorPalette.Get(other.colorIndex);
                string otherColor = GetPaletteDisplayName(pal, other.colorIndex);
                bool selIsOver = IsStrandDrawnOver(sel, other);

                EditorGUILayout.BeginHorizontal(GUILayout.Height(20f));
                Rect chip = GUILayoutUtility.GetRect(12f, 12f, GUILayout.Width(12f), GUILayout.Height(20f));
                chip.y += 4f;
                chip.height = 12f;
                EditorGUI.DrawRect(chip, pal.YarnOutline);
                EditorGUI.DrawRect(new Rect(chip.x + 1f, chip.y + 1f, 10f, 10f), pal.YarnMain);

                string stateLabel = selIsOver ? "is under this" : "is over this";
                GUILayout.Label($"#{other.id} {otherColor} ({stateLabel})", _rowLabelStyle, GUILayout.ExpandWidth(true), GUILayout.Height(20f));

                string btnText = selIsOver ? "Put Under" : "Put Over";
                if (GUILayout.Button(btnText, EditorStyles.miniButton, GUILayout.Width(70f), GUILayout.Height(18f)))
                {
                    PlaceStrandRelativeTo(sel.id, other.id, putOver: !selIsOver);
                    EditorGUILayout.EndHorizontal();
                    return;
                }
                EditorGUILayout.EndHorizontal();
            }
        }

        private static bool IsStrandDrawnOver(in YarnStrandData a, in YarnStrandData b)
        {
            if (a.layerOrder != b.layerOrder) return a.layerOrder > b.layerOrder;
            return a.id > b.id;
        }

        private void RefreshCrossingListFor(in YarnStrandData target, List<int> outIds)
        {
            outIds.Clear();
            if (_level == null) return;

            BezierUtility.SampleCurve(target, 24, _crossPolyA);
            for (int i = 0; i < _level.strands.Count; i++)
            {
                YarnStrandData other = _level.strands[i];
                if (other.id == target.id) continue;
                BezierUtility.SampleCurve(other, 24, _crossPolyB);
                if (BezierUtility.PolylinesOverlap(_crossPolyA, _crossPolyB, 0f))
                {
                    outIds.Add(other.id);
                }
            }
        }

        private string FormatBlockerList(List<int> blockerIds)
        {
            var parts = new List<string>(blockerIds.Count);
            for (int i = 0; i < blockerIds.Count; i++)
            {
                int bId = blockerIds[i];
                if (TryFindStrand(bId, out YarnStrandData b))
                {
                    string cName = GetPaletteDisplayName(YarnColorPalette.Get(b.colorIndex), b.colorIndex);
                    parts.Add($"Cat #{bId} ({cName})");
                }
                else
                {
                    parts.Add($"Cat #{bId}");
                }
            }
            return string.Join(", ", parts);
        }

        private static string GetPaletteDisplayName(YarnColorPalette.PaletteEntry pal, int index)
        {
            return string.IsNullOrEmpty(pal.Name) ? $"Color {index + 1}" : pal.Name;
        }

        private string SuggestNewDatabaseName()
        {
            int index = _allDatabasesCache.Count + 1;
            string candidate = $"LevelPack_{index}";
            while (File.Exists($"{LevelsRootDir}/{candidate}.asset"))
            {
                index++;
                candidate = $"LevelPack_{index}";
            }
            return candidate;
        }

        private static string SanitizeAssetName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            var chars = new List<char>(raw.Length);
            foreach (char c in raw.Trim())
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-')
                {
                    chars.Add(c);
                }
                else if (c == ' ')
                {
                    chars.Add('_');
                }
            }
            return new string(chars.ToArray()).Trim('_');
        }

        private static string GetDatabaseFolder(LevelDatabase db)
        {
            if (db == null) return LevelsRootDir;
            string dbPath = AssetDatabase.GetAssetPath(db);
            if (string.IsNullOrEmpty(dbPath)) return LevelsRootDir;
            string dir = Path.GetDirectoryName(dbPath).Replace('\\', '/');
            string nameNoExt = Path.GetFileNameWithoutExtension(dbPath);
            return $"{dir}/{nameNoExt}";
        }

        private static TextAsset CreateStageJsonAsset(LevelDatabase db, LevelData data, int preferredNumber)
        {
            string folder = GetDatabaseFolder(db);
            EnsureFolderExists(folder);
            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/Level_{preferredNumber:000}.json");
            data.stageNumber = preferredNumber;
            data.maxLives = FixedLives;
            File.WriteAllText(path, JsonUtility.ToJson(data, true));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<TextAsset>(path);
        }

        private static void SyncStageNumbersInDatabase(LevelDatabase db)
        {
            if (db == null) return;
            for (int i = 0; i < db.Count; i++)
            {
                TextAsset asset = db.GetLevelAsset(i);
                if (asset == null || string.IsNullOrEmpty(asset.text)) continue;
                string path = AssetDatabase.GetAssetPath(asset);
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;

                LevelData raw = JsonUtility.FromJson<LevelData>(asset.text);
                if (raw != null && raw.stageNumber == i + 1) continue;

                LevelData parsed = LevelCatalog.ParseLevelAsset(asset, i + 1);
                if (parsed == null) continue;
                File.WriteAllText(path, JsonUtility.ToJson(parsed, true));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
        }

        private bool IsAssetReferencedByOtherDatabase(TextAsset asset, LevelDatabase excludeDb)
        {
            if (asset == null) return false;
            RefreshDatabaseList();
            for (int i = 0; i < _allDatabasesCache.Count; i++)
            {
                LevelDatabase db = _allDatabasesCache[i];
                if (db != null && db != excludeDb && db.Contains(asset))
                {
                    return true;
                }
            }
            return false;
        }

        private static void EnsureFolderExists(string folderPath)
        {
            string normalized = folderPath.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(normalized)) return;

            int slash = normalized.LastIndexOf('/');
            if (slash <= 0) return;

            string parent = normalized.Substring(0, slash);
            string leaf = normalized.Substring(slash + 1);
            EnsureFolderExists(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
