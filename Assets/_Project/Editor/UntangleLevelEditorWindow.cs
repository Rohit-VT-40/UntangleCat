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
        private const string ResourcesLevelsDir = "Assets/_Project/Resources/Levels";
        private const string EditorPlayPrefKey = "UntangleCat_EditorPlayStage";
        private const int FixedLives = 3;
        private const float InspectorWidth = 276f;

        private enum DragMode
        {
            None,
            NewStrand,
            MoveStartCat,
            MoveEndCat,
            MoveControl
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
        }

        [Serializable]
        private class EditorUndoState
        {
            public string stageName;
            public int gridCols;
            public int gridRows;
            public List<StrandSnapshot> strands = new List<StrandSnapshot>();
        }

        private LevelData _level;
        private int _stageNumber = 1;
        private int _gridCols = 7;
        private int _gridRows = 7;
        private int _selectedStrandId = -1;
        private bool _snapToGrid = true;
        private bool _dirty;

        private DragMode _dragMode = DragMode.None;
        private int _dragStrandId = -1;
        private (int col, int row) _newStartDot;
        private Vector2 _dragCursorWorld;

        private readonly List<int> _solveOrder = new List<int>();
        private readonly HashSet<int> _emptyCleared = new HashSet<int>();
        private readonly HashSet<int> _previewCleared = new HashSet<int>();
        private readonly HashSet<int> _blockedAtStart = new HashSet<int>();
        private bool _isSolvable = true;
        private int _previewStep;

        private readonly Stack<EditorUndoState> _undoStack = new Stack<EditorUndoState>();
        private readonly Stack<EditorUndoState> _redoStack = new Stack<EditorUndoState>();
        private EditorUndoState _pendingDragUndo;

        private Vector2 _inspectorScroll;
        private string _jumpStageInput = "1";
        private bool _showHelpTips = true;

        private static GUIStyle _badgeStyle;
        private static GUIStyle _cardBoxStyle;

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
            LoadStageIntoEditor(Mathf.Clamp(_stageNumber, 1, LevelCatalog.TotalStages), clearUndo: true);
        }

        private void OnGUI()
        {
            if (_level == null)
            {
                LoadStageIntoEditor(Mathf.Clamp(_stageNumber, 1, LevelCatalog.TotalStages), clearUndo: true);
            }

            HandleKeyboardShortcuts();
            DrawTopToolbar();

            EditorGUILayout.BeginHorizontal();
            Rect canvasRect = GUILayoutUtility.GetRect(10f, 10000f, 10f, 10000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            DrawBoardCanvas(canvasRect);
            DrawRightInspector();
            EditorGUILayout.EndHorizontal();

            if (Event.current.type == EventType.MouseMove || _dragMode != DragMode.None)
            {
                Repaint();
            }
        }

        private void HandleKeyboardShortcuts()
        {
            Event e = Event.current;
            if (e.type != EventType.KeyDown) return;

            if (e.keyCode == KeyCode.Escape && _dragMode != DragMode.None)
            {
                CancelActiveDrag();
                e.Use();
                return;
            }

            if ((e.control || e.command) && e.keyCode == KeyCode.S)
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

            if ((e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace) && GUIUtility.keyboardControl == 0 && _selectedStrandId >= 0)
            {
                DeleteStrand(_selectedStrandId);
                e.Use();
            }
        }

        private void DrawTopToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            GUI.enabled = _stageNumber > 1;
            if (GUILayout.Button("◀", EditorStyles.toolbarButton, GUILayout.Width(26f)))
            {
                TrySwitchStage(_stageNumber - 1);
            }
            GUI.enabled = true;

            int total = LevelCatalog.TotalStages;
            if (GUILayout.Button(BuildStageDropdownLabel(_stageNumber), EditorStyles.toolbarDropDown, GUILayout.Width(210f)))
            {
                ShowStageSelectorMenu(total);
            }

            GUI.enabled = _stageNumber < total;
            if (GUILayout.Button("▶", EditorStyles.toolbarButton, GUILayout.Width(26f)))
            {
                TrySwitchStage(_stageNumber + 1);
            }
            GUI.enabled = true;

            GUILayout.Space(4f);
            _jumpStageInput = GUILayout.TextField(_jumpStageInput, EditorStyles.toolbarTextField, GUILayout.Width(36f));
            if (GUILayout.Button("Go", EditorStyles.toolbarButton, GUILayout.Width(30f)))
            {
                if (int.TryParse(_jumpStageInput, out int target))
                {
                    TrySwitchStage(Mathf.Clamp(target, 1, total));
                }
            }

            GUILayout.Space(6f);
            if (GUILayout.Button("+ New", EditorStyles.toolbarButton, GUILayout.Width(50f)))
            {
                CreateNewStage();
            }

            GUILayout.FlexibleSpace();

            GUI.enabled = _undoStack.Count > 0;
            if (GUILayout.Button("Undo", EditorStyles.toolbarButton, GUILayout.Width(44f))) Undo();
            GUI.enabled = _redoStack.Count > 0;
            if (GUILayout.Button("Redo", EditorStyles.toolbarButton, GUILayout.Width(44f))) Redo();
            GUI.enabled = true;

            GUILayout.Space(4f);
            if (GUILayout.Button("Locate", EditorStyles.toolbarButton, GUILayout.Width(52f)))
            {
                LocateCurrentStageFile();
            }

            if (GUILayout.Button("Revert", EditorStyles.toolbarButton, GUILayout.Width(50f)))
            {
                RevertOrResetStage();
            }

            Color prevBg = GUI.backgroundColor;
            if (_dirty) GUI.backgroundColor = new Color(0.45f, 0.92f, 0.55f);
            if (GUILayout.Button(_dirty ? "Save *" : "Save", EditorStyles.toolbarButton, GUILayout.Width(56f)))
            {
                SaveCurrentStageToJson();
            }
            GUI.backgroundColor = prevBg;

            GUI.backgroundColor = new Color(0.98f, 0.78f, 0.35f);
            if (GUILayout.Button("Play", EditorStyles.toolbarButton, GUILayout.Width(44f)))
            {
                PlayCurrentStageInEditor();
            }
            GUI.backgroundColor = prevBg;

            if (GUILayout.Button("Tools ▾", EditorStyles.toolbarDropDown, GUILayout.Width(58f)))
            {
                ShowUtilityMenu();
            }

            EditorGUILayout.EndHorizontal();
        }

        private string BuildStageDropdownLabel(int stage)
        {
            string tag = HasJsonFileOnDisk(stage) ? "[JSON]" : "[Built-in]";
            string star = _dirty ? " *" : "";
            string title = _level != null ? _level.stageName : LevelCatalog.GetStageName(stage);
            return $"#{stage:00} {title} {tag}{star}";
        }

        private void ShowStageSelectorMenu(int total)
        {
            var menu = new GenericMenu();
            for (int i = 1; i <= total; i++)
            {
                int stage = i;
                string tag = HasJsonFileOnDisk(stage) ? "JSON" : "Built-in";
                string label = $"Level {stage:000} - {LevelCatalog.GetStageName(stage)}  [{tag}]";
                menu.AddItem(new GUIContent(label), stage == _stageNumber, () => TrySwitchStage(stage));
            }
            menu.ShowAsContext();
        }

        private void ShowUtilityMenu()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Export All Built-in (1-30) to JSON"), false, ExportAllBuiltInToJson);
            if (_stageNumber <= LevelCatalog.BuiltInStageCount && HasJsonFileOnDisk(_stageNumber))
            {
                menu.AddItem(new GUIContent($"Delete Level_{_stageNumber:000}.json (Use Built-in)"), false, DeleteJsonOverride);
            }
            else if (_stageNumber > LevelCatalog.BuiltInStageCount && _stageNumber == LevelCatalog.TotalStages && HasJsonFileOnDisk(_stageNumber))
            {
                menu.AddItem(new GUIContent($"Delete Last Stage Level_{_stageNumber:000}.json"), false, DeleteTrailingCustomStage);
            }
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Open Levels Folder"), false, () =>
            {
                EnsureLevelsFolderExists();
                var folderObj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(ResourcesLevelsDir);
                if (folderObj != null) EditorGUIUtility.PingObject(folderObj);
            });
            menu.ShowAsContext();
        }

        private void DrawBoardCanvas(Rect rect)
        {
            if (rect.width < 40f || rect.height < 40f) return;

            EditorGUI.DrawRect(rect, new Color(0.68f, 0.45f, 0.25f));

            ComputeCanvasTransform(rect, out Vector2 center, out float pxPerUnit);

            float matHalfW = (((_gridCols - 1) * 0.5f) * LevelCatalog.GridStep + 0.65f) * pxPerUnit;
            float matHalfH = (((_gridRows - 1) * 0.5f) * LevelCatalog.GridStep + 0.65f) * pxPerUnit;
            Rect matRect = new Rect(center.x - matHalfW, center.y - matHalfH, matHalfW * 2f, matHalfH * 2f);
            Rect shadowRect = new Rect(matRect.x + 4f, matRect.y + 6f, matRect.width, matRect.height);

            EditorGUI.DrawRect(shadowRect, new Color(0f, 0f, 0f, 0.18f));
            EditorGUI.DrawRect(matRect, new Color(0.98f, 0.95f, 0.89f));
            Handles.BeginGUI();
            Handles.color = new Color(0.84f, 0.78f, 0.68f);
            Handles.DrawSolidRectangleWithOutline(matRect, Color.clear, new Color(0.82f, 0.75f, 0.64f));

            // Draw exact gridCols x gridRows dots
            for (int row = 0; row < _gridRows; row++)
            {
                for (int col = 0; col < _gridCols; col++)
                {
                    Vector2 world = GridIndexToWorld(col, row);
                    Vector2 gui = WorldToGui(world, center, pxPerUnit);
                    bool occupied = IsDotOccupied(col, row);
                    Handles.color = occupied ? new Color(0.62f, 0.56f, 0.48f, 0.35f) : new Color(0.70f, 0.64f, 0.54f, 0.75f);
                    Handles.DrawSolidDisc(gui, Vector3.forward, occupied ? 2.5f : 3.4f);
                }
            }

            var ordered = new List<YarnStrandData>(_level.strands);
            ordered.Sort((a, b) => a.layerOrder.CompareTo(b.layerOrder));

            for (int i = 0; i < ordered.Count; i++)
            {
                YarnStrandData s = ordered[i];
                bool inPreviewCleared = _previewStep > 0 && _previewCleared.Contains(s.id);
                DrawStrandCurve(s, center, pxPerUnit, inPreviewCleared);
            }

            if (_dragMode == DragMode.NewStrand)
            {
                Vector2 pStart = GridIndexToWorld(_newStartDot.col, _newStartDot.row);
                Vector2 pEnd = _dragCursorWorld;
                Vector2 ctrl = (pStart + pEnd) * 0.5f;
                var preview = new YarnStrandData(-99, _level.strands.Count % YarnColorPalette.Count, pStart, ctrl, pEnd, 999);
                DrawStrandCurve(preview, center, pxPerUnit, false, isPreview: true);
                DrawCatDisc(pStart, YarnColorPalette.Get(preview.colorIndex), center, pxPerUnit, 14f, "?", false, false);
                DrawCatDisc(pEnd, YarnColorPalette.Get(preview.colorIndex), center, pxPerUnit, 13f, "+", false, false);
            }

            for (int i = 0; i < ordered.Count; i++)
            {
                YarnStrandData s = ordered[i];
                if (_previewStep > 0 && _previewCleared.Contains(s.id)) continue;

                YarnColorPalette.PaletteEntry pal = YarnColorPalette.Get(s.colorIndex);
                bool selected = s.id == _selectedStrandId;
                bool isFree = !_blockedAtStart.Contains(s.id);
                float radius = Mathf.Clamp(pxPerUnit * 0.25f, 11f, 22f);

                DrawCatDisc(s.startPos, pal, center, pxPerUnit, radius, s.id.ToString(), selected, isFree);
                DrawCatDisc(s.endPos, pal, center, pxPerUnit, radius, s.id.ToString(), selected, isFree);
            }

            for (int i = 0; i < ordered.Count; i++)
            {
                YarnStrandData s = ordered[i];
                if (_previewStep > 0 && _previewCleared.Contains(s.id)) continue;

                bool selected = s.id == _selectedStrandId;
                Vector2 midPos = BezierUtility.Evaluate(s, 0.5f);
                Vector2 guiMid = WorldToGui(midPos, center, pxPerUnit);
                Vector2 guiCtrl = WorldToGui(s.controlPos, center, pxPerUnit);

                if (selected)
                {
                    Handles.color = new Color(0.25f, 0.20f, 0.16f, 0.45f);
                    Handles.DrawDottedLine(WorldToGui(s.startPos, center, pxPerUnit), guiCtrl, 3f);
                    Handles.DrawDottedLine(WorldToGui(s.endPos, center, pxPerUnit), guiCtrl, 3f);

                    Handles.color = Color.white;
                    Handles.DrawSolidDisc(guiCtrl, Vector3.forward, 6.5f);
                    Handles.color = new Color(0.15f, 0.55f, 0.95f);
                    Handles.DrawSolidDisc(guiCtrl, Vector3.forward, 4.5f);
                }
                else
                {
                    Handles.color = new Color(1f, 1f, 1f, 0.65f);
                    Handles.DrawSolidDisc(guiMid, Vector3.forward, 3.6f);
                }
            }

            if (_selectedStrandId >= 0 && TryFindStrand(_selectedStrandId, out YarnStrandData sel))
            {
                DrawBlockingIndicators(sel, center, pxPerUnit);
            }

            Handles.EndGUI();

            DrawCanvasLegend(rect);
            HandleCanvasMouse(rect, center, pxPerUnit);
        }

        private void DrawStrandCurve(YarnStrandData s, Vector2 center, float pxPerUnit, bool ghosted, bool isPreview = false)
        {
            const int segs = 22;
            var pts = new Vector3[segs + 1];
            for (int k = 0; k <= segs; k++)
            {
                float t = (float)k / segs;
                pts[k] = WorldToGui(BezierUtility.Evaluate(s, t), center, pxPerUnit);
            }

            YarnColorPalette.PaletteEntry pal = YarnColorPalette.Get(s.colorIndex);
            bool selected = s.id == _selectedStrandId;
            bool isStuck = !_isSolvable && !_solveOrder.Contains(s.id) && !isPreview;
            float alpha = ghosted ? 0.14f : (isPreview ? 0.72f : 1f);

            float baseWidth = Mathf.Clamp(pxPerUnit * 0.135f, 5f, 12f);

            if (isStuck && !ghosted)
            {
                Handles.color = new Color(0.95f, 0.15f, 0.15f, 0.9f);
                Handles.DrawAAPolyLine(baseWidth + 5f, pts);
            }
            else if (selected && !ghosted)
            {
                Handles.color = new Color(1f, 0.90f, 0.25f, 0.95f);
                Handles.DrawAAPolyLine(baseWidth + 4.5f, pts);
            }

            Color outline = pal.YarnOutline;
            outline.a = alpha;
            Handles.color = outline;
            Handles.DrawAAPolyLine(baseWidth + 2.2f, pts);

            Color main = pal.YarnMain;
            main.a = alpha;
            Handles.color = main;
            Handles.DrawAAPolyLine(baseWidth, pts);
        }

        private void DrawCatDisc(
            Vector2 worldPos,
            YarnColorPalette.PaletteEntry pal,
            Vector2 center,
            float pxPerUnit,
            float radius,
            string label,
            bool selected,
            bool isFree)
        {
            Vector2 gui = WorldToGui(worldPos, center, pxPerUnit);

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
            else if (isFree)
            {
                Handles.color = new Color(0.18f, 0.78f, 0.36f, 0.85f);
                Handles.DrawSolidDisc(gui, Vector3.forward, radius + 2.5f);
            }

            Handles.color = pal.YarnOutline;
            Handles.DrawSolidDisc(gui, Vector3.forward, radius);
            Handles.color = new Color(1f, 0.99f, 0.97f);
            Handles.DrawSolidDisc(gui, Vector3.forward, radius * 0.82f);

            var lblStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = Mathf.Clamp(Mathf.RoundToInt(radius * 0.68f), 9, 13)
            };
            lblStyle.normal.textColor = new Color(0.18f, 0.14f, 0.12f);
            GUI.Label(new Rect(gui.x - radius, gui.y - radius, radius * 2f, radius * 2f), label, lblStyle);
        }

        private void DrawBlockingIndicators(YarnStrandData target, Vector2 center, float pxPerUnit)
        {
            var pts = new List<Vector2>(29);
            BezierUtility.SampleCurve(target, 28, pts);
            Vector2 targetMid = WorldToGui(BezierUtility.Evaluate(target, 0.5f), center, pxPerUnit);

            foreach (YarnStrandData other in _level.strands)
            {
                if (other.id == target.id) continue;
                if (_previewStep > 0 && _previewCleared.Contains(other.id)) continue;

                float d1 = BezierUtility.DistancePointToPolyline(other.startPos, pts);
                float d2 = BezierUtility.DistancePointToPolyline(other.endPos, pts);
                if (d1 < BlockingSolver.CatOnYarnBlockRadius)
                {
                    Handles.color = new Color(0.95f, 0.25f, 0.20f, 0.9f);
                    Handles.DrawDottedLine(WorldToGui(other.startPos, center, pxPerUnit), targetMid, 4f);
                }
                if (d2 < BlockingSolver.CatOnYarnBlockRadius)
                {
                    Handles.color = new Color(0.95f, 0.25f, 0.20f, 0.9f);
                    Handles.DrawDottedLine(WorldToGui(other.endPos, center, pxPerUnit), targetMid, 4f);
                }
            }
        }

        private void DrawCanvasLegend(Rect rect)
        {
            Rect pill = new Rect(rect.x + 10f, rect.y + 8f, 270f, 24f);
            EditorGUI.DrawRect(pill, new Color(0.12f, 0.10f, 0.09f, 0.72f));
            var st = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter };
            st.normal.textColor = _isSolvable ? new Color(0.55f, 0.98f, 0.62f) : new Color(1f, 0.45f, 0.45f);
            string msg = _isSolvable
                ? $"SOLVABLE  |  Grid {_gridCols}×{_gridRows}  |  Free: {_level.strands.Count - _blockedAtStart.Count}/{_level.strands.Count}"
                : $"DEADLOCK  |  {_level.strands.Count - _solveOrder.Count} strands stuck";
            GUI.Label(pill, msg, st);
        }

        private void HandleCanvasMouse(Rect rect, Vector2 center, float pxPerUnit)
        {
            Event e = Event.current;
            if (!rect.Contains(e.mousePosition) && _dragMode == DragMode.None) return;

            Vector2 cursorWorld = GuiToWorld(e.mousePosition, center, pxPerUnit);

            if (e.type == EventType.MouseDown && e.button == 1)
            {
                if (TryHitStrandElement(e.mousePosition, center, pxPerUnit, out int hitId, out _))
                {
                    _selectedStrandId = hitId;
                    ShowStrandContextMenu(hitId);
                    e.Use();
                }
                else if (_dragMode != DragMode.None)
                {
                    CancelActiveDrag();
                    e.Use();
                }
                return;
            }

            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
            {
                GUIUtility.keyboardControl = 0;

                if (_selectedStrandId >= 0 && TryFindStrand(_selectedStrandId, out YarnStrandData sel))
                {
                    Vector2 guiCtrl = WorldToGui(sel.controlPos, center, pxPerUnit);
                    if (Vector2.Distance(e.mousePosition, guiCtrl) <= 13f)
                    {
                        _pendingDragUndo = CaptureSnapshot();
                        _dragMode = DragMode.MoveControl;
                        _dragStrandId = sel.id;
                        e.Use();
                        return;
                    }
                }

                if (TryHitStrandElement(e.mousePosition, center, pxPerUnit, out int hitStrandId, out DragMode hitMode))
                {
                    _selectedStrandId = hitStrandId;
                    _pendingDragUndo = CaptureSnapshot();
                    _dragMode = hitMode;
                    _dragStrandId = hitStrandId;
                    e.Use();
                    return;
                }

                if (TryGetClosestGridDot(cursorWorld, 0.36f, out int col, out int row) && !IsDotOccupied(col, row))
                {
                    _pendingDragUndo = CaptureSnapshot();
                    _dragMode = DragMode.NewStrand;
                    _newStartDot = (col, row);
                    _dragCursorWorld = GridIndexToWorld(col, row);
                    e.Use();
                    return;
                }

                _selectedStrandId = -1;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && e.button == 0 && _dragMode != DragMode.None)
            {
                if (_dragMode == DragMode.NewStrand)
                {
                    _dragCursorWorld = cursorWorld;
                    if (TryGetClosestGridDot(cursorWorld, 0.36f, out int col, out int row) &&
                        (col != _newStartDot.col || row != _newStartDot.row) && !IsDotOccupied(col, row))
                    {
                        _dragCursorWorld = GridIndexToWorld(col, row);
                    }
                    e.Use();
                }
                else if (TryFindStrandIndex(_dragStrandId, out int idx))
                {
                    YarnStrandData s = _level.strands[idx];
                    if (_dragMode == DragMode.MoveControl)
                    {
                        s.controlPos = cursorWorld;
                        _level.strands[idx] = s;
                        MarkModified(recomputeOnly: true);
                    }
                    else if (_dragMode == DragMode.MoveStartCat || _dragMode == DragMode.MoveEndCat)
                    {
                        Vector2 targetPos = cursorWorld;
                        if (_snapToGrid && !e.alt)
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

                        if (_dragMode == DragMode.MoveStartCat) s.startPos = targetPos;
                        else s.endPos = targetPos;

                        _level.strands[idx] = s;
                        MarkModified(recomputeOnly: true);
                    }
                    e.Use();
                }
            }
            else if (e.type == EventType.MouseUp && e.button == 0 && _dragMode != DragMode.None)
            {
                if (_dragMode == DragMode.NewStrand)
                {
                    if (TryGetClosestGridDot(cursorWorld, 0.42f, out int endCol, out int endRow) &&
                        (endCol != _newStartDot.col || endRow != _newStartDot.row) &&
                        !IsDotOccupied(endCol, endRow))
                    {
                        CommitUndoSnapshot(_pendingDragUndo);
                        AddNewStrand(_newStartDot, (endCol, endRow));
                    }
                }
                else if (_pendingDragUndo != null)
                {
                    CommitUndoSnapshot(_pendingDragUndo);
                }

                _pendingDragUndo = null;
                _dragMode = DragMode.None;
                _dragStrandId = -1;
                RecomputeValidation();
                e.Use();
            }
        }

        private void CancelActiveDrag()
        {
            if (_pendingDragUndo != null && _dragMode != DragMode.NewStrand)
            {
                RestoreSnapshot(_pendingDragUndo);
            }
            _pendingDragUndo = null;
            _dragMode = DragMode.None;
            _dragStrandId = -1;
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

            _showHelpTips = EditorGUILayout.Foldout(_showHelpTips, "Quick Controls", true);
            if (_showHelpTips)
            {
                EditorGUILayout.HelpBox(
                    "• Drag Empty Dot -> Dot: Create strand\n" +
                    "• Drag Cat Head: Move on grid\n" +
                    "• Drag Curve / Blue Handle: Bend yarn\n" +
                    "• Right-Click / Del: Edit or delete",
                    MessageType.None);
            }

            EditorGUILayout.BeginVertical(_cardBoxStyle);
            EditorGUILayout.LabelField($"Stage #{_stageNumber:00}", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            string newName = EditorGUILayout.TextField("Name", _level.stageName);
            int newCols = EditorGUILayout.IntSlider("Grid Dots X", _gridCols, 3, 13);
            int newRows = EditorGUILayout.IntSlider("Grid Dots Y", _gridRows, 3, 11);
            if (EditorGUI.EndChangeCheck())
            {
                PushUndoState();
                _level.stageName = newName;
                _level.maxLives = FixedLives;
                _gridCols = newCols;
                _gridRows = newRows;
                _level.gridCols = newCols;
                _level.gridRows = newRows;
                _dirty = true;
            }

            _snapToGrid = EditorGUILayout.Toggle("Snap Cats to Grid", _snapToGrid);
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
                bool blocked = _blockedAtStart.Contains(sel.id);
                EditorGUILayout.LabelField($"Selected Strand #{sel.id}  ({(blocked ? "Blocked at Start" : "Free at Start")})", EditorStyles.boldLabel);

                EditorGUILayout.LabelField("Yarn & Cat Color", EditorStyles.miniLabel);
                for (int row = 0; row < 2; row++)
                {
                    EditorGUILayout.BeginHorizontal();
                    for (int col = 0; col < 5; col++)
                    {
                        int cIdx = row * 5 + col;
                        if (cIdx >= YarnColorPalette.Count) break;
                        Color c = YarnColorPalette.Get(cIdx).YarnMain;
                        Color prevBg = GUI.backgroundColor;
                        GUI.backgroundColor = c;
                        string mark = sel.colorIndex == cIdx ? "✓" : "";
                        if (GUILayout.Button(mark, GUILayout.Height(22f)))
                        {
                            PushUndoState();
                            sel.colorIndex = cIdx;
                            _level.strands[selIdx] = sel;
                            _dirty = true;
                        }
                        GUI.backgroundColor = prevBg;
                    }
                    EditorGUILayout.EndHorizontal();
                }

                GUILayout.Space(4f);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"Layer Order: {sel.layerOrder}", GUILayout.Width(105f));
                if (GUILayout.Button("▼ Down")) ShiftStrandLayer(selIdx, -1);
                if (GUILayout.Button("▲ Up")) ShiftStrandLayer(selIdx, +1);
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Straighten Curve"))
                {
                    PushUndoState();
                    sel.controlPos = (sel.startPos + sel.endPos) * 0.5f;
                    _level.strands[selIdx] = sel;
                    MarkModified(recomputeOnly: false);
                }
                if (GUILayout.Button("Flip Curve"))
                {
                    PushUndoState();
                    Vector2 mid = (sel.startPos + sel.endPos) * 0.5f;
                    sel.controlPos = mid - (sel.controlPos - mid);
                    _level.strands[selIdx] = sel;
                    MarkModified(recomputeOnly: false);
                }
                EditorGUILayout.EndHorizontal();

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
                EditorGUILayout.LabelField("Click any strand/cat on the board to edit its color, layer, or curve.", EditorStyles.wordWrappedMiniLabel);
            }
            EditorGUILayout.EndVertical();

            GUILayout.Space(4f);

            EditorGUILayout.BeginVertical(_cardBoxStyle);
            EditorGUILayout.LabelField("Board Helpers", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Auto Colors")) AutoAssignDistinctColors();
            if (GUILayout.Button("Normalize Layers")) NormalizeLayerOrders();
            EditorGUILayout.EndHorizontal();

            if (GUILayout.Button("Clear All Strands"))
            {
                if (_level.strands.Count > 0 && EditorUtility.DisplayDialog("Clear All Strands", $"Remove all {_level.strands.Count} strands from Stage #{_stageNumber}?", "Clear", "Cancel"))
                {
                    PushUndoState();
                    _level.strands.Clear();
                    _selectedStrandId = -1;
                    MarkModified(recomputeOnly: false);
                }
            }
            EditorGUILayout.EndVertical();

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private void ShowStrandContextMenu(int strandId)
        {
            var menu = new GenericMenu();
            if (TryFindStrandIndex(strandId, out int idx))
            {
                menu.AddItem(new GUIContent("Bring Layer Up"), false, () => ShiftStrandLayer(idx, +1));
                menu.AddItem(new GUIContent("Send Layer Down"), false, () => ShiftStrandLayer(idx, -1));
                menu.AddItem(new GUIContent("Straighten Curve"), false, () =>
                {
                    PushUndoState();
                    YarnStrandData s = _level.strands[idx];
                    s.controlPos = (s.startPos + s.endPos) * 0.5f;
                    _level.strands[idx] = s;
                    MarkModified(recomputeOnly: false);
                });
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Delete Strand"), false, () => DeleteStrand(strandId));
            }
            menu.ShowAsContext();
        }

        private void LoadStageIntoEditor(int stageNumber, bool clearUndo)
        {
            _stageNumber = Mathf.Max(1, stageNumber);
            _jumpStageInput = _stageNumber.ToString();

            LevelCatalog.ClearCache(_stageNumber);
            LevelData src = LevelCatalog.GetLevel(_stageNumber);
            _level = CloneLevelData(src);
            _level.maxLives = FixedLives;

            InferGridSize(_level, out _gridCols, out _gridRows);
            _selectedStrandId = _level.strands.Count > 0 ? _level.strands[0].id : -1;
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
            if (_dirty)
            {
                int choice = EditorUtility.DisplayDialogComplex(
                    "Unsaved Changes",
                    $"Stage #{_stageNumber} has unsaved changes. Save before switching to Stage #{nextStage}?",
                    "Save & Switch",
                    "Cancel",
                    "Discard Changes");
                if (choice == 1) return;
                if (choice == 0) SaveCurrentStageToJson();
            }
            LoadStageIntoEditor(nextStage, clearUndo: true);
        }

        private void CreateNewStage()
        {
            if (_dirty)
            {
                int choice = EditorUtility.DisplayDialogComplex(
                    "Unsaved Changes",
                    $"Save changes to Stage #{_stageNumber} before creating a new stage?",
                    "Save",
                    "Cancel",
                    "Discard");
                if (choice == 1) return;
                if (choice == 0) SaveCurrentStageToJson();
            }

            int nextStage = LevelCatalog.TotalStages + 1;
            _stageNumber = nextStage;
            _jumpStageInput = _stageNumber.ToString();
            _gridCols = 7;
            _gridRows = 7;
            _level = new LevelData(nextStage, $"Stage {nextStage}", FixedLives)
            {
                gridCols = _gridCols,
                gridRows = _gridRows
            };
            _selectedStrandId = -1;
            _undoStack.Clear();
            _redoStack.Clear();
            _previewStep = 0;
            SaveCurrentStageToJson();
            RecomputeValidation();
        }

        private void SaveCurrentStageToJson()
        {
            if (_level == null) return;
            EnsureLevelsFolderExists();
            _level.stageNumber = _stageNumber;
            _level.maxLives = FixedLives;
            _level.gridCols = _gridCols;
            _level.gridRows = _gridRows;

            string path = GetJsonAssetPath(_stageNumber);
            string json = JsonUtility.ToJson(_level, true);
            File.WriteAllText(path, json);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            LevelCatalog.ClearCache(_stageNumber);
            _dirty = false;

            if (Application.isPlaying && GameManager.Instance != null && GameManager.CurrentStageStatic == _stageNumber)
            {
                GameManager.Instance.LoadStage(_stageNumber);
            }
        }

        private void LocateCurrentStageFile()
        {
            string path = GetJsonAssetPath(_stageNumber);
            if (!File.Exists(path))
            {
                if (EditorUtility.DisplayDialog(
                    "No Custom JSON Yet",
                    $"Stage #{_stageNumber} is currently using built-in code.\nSave it to {path} so you can locate & edit the file?",
                    "Save JSON File",
                    "Cancel"))
                {
                    SaveCurrentStageToJson();
                }
                else
                {
                    return;
                }
            }

            var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
            if (obj != null)
            {
                Selection.activeObject = obj;
                EditorGUIUtility.PingObject(obj);
            }
        }

        private void RevertOrResetStage()
        {
            if (EditorUtility.DisplayDialog("Revert Stage", $"Reload Stage #{_stageNumber} from saved state (discard unsaved edits)?", "Revert", "Cancel"))
            {
                LoadStageIntoEditor(_stageNumber, clearUndo: false);
            }
        }

        private void DeleteJsonOverride()
        {
            string path = GetJsonAssetPath(_stageNumber);
            if (File.Exists(path) && EditorUtility.DisplayDialog(
                "Delete JSON Override",
                $"Delete {path} and revert Stage #{_stageNumber} back to built-in C# definition?",
                "Delete JSON",
                "Cancel"))
            {
                AssetDatabase.DeleteAsset(path);
                LevelCatalog.ClearCache(_stageNumber);
                LoadStageIntoEditor(_stageNumber, clearUndo: true);
            }
        }

        private void DeleteTrailingCustomStage()
        {
            string path = GetJsonAssetPath(_stageNumber);
            if (File.Exists(path) && EditorUtility.DisplayDialog(
                "Delete Custom Stage",
                $"Permanently delete Stage #{_stageNumber} ({path})?",
                "Delete",
                "Cancel"))
            {
                AssetDatabase.DeleteAsset(path);
                LevelCatalog.ClearCache();
                LoadStageIntoEditor(_stageNumber - 1, clearUndo: true);
            }
        }

        private void ExportAllBuiltInToJson()
        {
            EnsureLevelsFolderExists();
            for (int s = 1; s <= LevelCatalog.BuiltInStageCount; s++)
            {
                string path = GetJsonAssetPath(s);
                LevelData lvl = LevelCatalog.GetBuiltInLevel(s);
                lvl.maxLives = FixedLives;
                InferGridSize(lvl, out int cols, out int rows);
                lvl.gridCols = cols;
                lvl.gridRows = rows;
                File.WriteAllText(path, JsonUtility.ToJson(lvl, true));
            }
            AssetDatabase.Refresh();
            LevelCatalog.ClearCache();
            LoadStageIntoEditor(_stageNumber, clearUndo: false);
            EditorUtility.DisplayDialog("Export Complete", $"Exported Levels 001–{LevelCatalog.BuiltInStageCount:000} to {ResourcesLevelsDir}.", "OK");
        }

        private void PlayCurrentStageInEditor()
        {
            if (_dirty || _stageNumber > LevelCatalog.BuiltInStageCount)
            {
                SaveCurrentStageToJson();
            }

            if (Application.isPlaying)
            {
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.LoadStage(_stageNumber);
                }
                return;
            }

            EditorPrefs.SetInt(EditorPlayPrefKey, _stageNumber);
            EditorApplication.isPlaying = true;
        }

        private void AddNewStrand((int col, int row) a, (int col, int row) b)
        {
            int nextId = 0;
            int maxLayer = -1;
            foreach (YarnStrandData s in _level.strands)
            {
                if (s.id >= nextId) nextId = s.id + 1;
                if (s.layerOrder > maxLayer) maxLayer = s.layerOrder;
            }

            Vector2 p1 = GridIndexToWorld(a.col, a.row);
            Vector2 p2 = GridIndexToWorld(b.col, b.row);
            Vector2 mid = (p1 + p2) * 0.5f;
            int colorIdx = nextId % YarnColorPalette.Count;

            _level.strands.Add(new YarnStrandData(nextId, colorIdx, p1, mid, p2, maxLayer + 1));
            _selectedStrandId = nextId;
            MarkModified(recomputeOnly: false);
        }

        private void DeleteStrand(int strandId)
        {
            if (!TryFindStrandIndex(strandId, out int idx)) return;
            PushUndoState();
            _level.strands.RemoveAt(idx);
            if (_selectedStrandId == strandId)
            {
                _selectedStrandId = _level.strands.Count > 0 ? _level.strands[0].id : -1;
            }
            MarkModified(recomputeOnly: false);
        }

        private void ShiftStrandLayer(int idx, int delta)
        {
            if (idx < 0 || idx >= _level.strands.Count) return;
            PushUndoState();
            YarnStrandData target = _level.strands[idx];
            target.layerOrder = Mathf.Max(0, target.layerOrder + delta);
            _level.strands[idx] = target;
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
        }

        private void NormalizeLayerOrders()
        {
            if (_level.strands.Count == 0) return;
            PushUndoState();
            _level.strands.Sort((a, b) => a.layerOrder.CompareTo(b.layerOrder));
            for (int i = 0; i < _level.strands.Count; i++)
            {
                YarnStrandData s = _level.strands[i];
                s.layerOrder = i;
                _level.strands[i] = s;
            }
            _dirty = true;
        }

        private void RecomputeValidation()
        {
            if (_level == null) return;
            _isSolvable = BlockingSolver.IsLevelSolvable(_level, _solveOrder);
            _blockedAtStart.Clear();
            foreach (YarnStrandData s in _level.strands)
            {
                if (BlockingSolver.IsStrandBlocked(s.id, _level.strands, _emptyCleared))
                {
                    _blockedAtStart.Add(s.id);
                }
            }
            SetPreviewStep(Mathf.Clamp(_previewStep, 0, _solveOrder.Count));
        }

        private void SetPreviewStep(int step)
        {
            _previewStep = Mathf.Clamp(step, 0, _solveOrder.Count);
            _previewCleared.Clear();
            for (int i = 0; i < _previewStep; i++)
            {
                _previewCleared.Add(_solveOrder[i]);
            }
        }

        private void MarkModified(bool recomputeOnly)
        {
            _dirty = true;
            RecomputeValidation();
            if (!recomputeOnly) Repaint();
        }

        private bool TryHitStrandElement(Vector2 mouseGui, Vector2 center, float pxPerUnit, out int strandId, out DragMode dragMode)
        {
            float catRadius = Mathf.Clamp(pxPerUnit * 0.27f, 13f, 24f);
            var ordered = new List<YarnStrandData>(_level.strands);
            ordered.Sort((a, b) => b.layerOrder.CompareTo(a.layerOrder));

            for (int i = 0; i < ordered.Count; i++)
            {
                YarnStrandData s = ordered[i];
                if (_previewStep > 0 && _previewCleared.Contains(s.id)) continue;

                Vector2 midGui = WorldToGui(BezierUtility.Evaluate(s, 0.5f), center, pxPerUnit);
                if (Vector2.Distance(mouseGui, midGui) <= 11f)
                {
                    strandId = s.id;
                    dragMode = DragMode.MoveControl;
                    return true;
                }
            }

            for (int i = 0; i < ordered.Count; i++)
            {
                YarnStrandData s = ordered[i];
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

            for (int i = 0; i < ordered.Count; i++)
            {
                YarnStrandData s = ordered[i];
                if (_previewStep > 0 && _previewCleared.Contains(s.id)) continue;

                var poly = new List<Vector2>(25);
                BezierUtility.SampleCurve(s, 24, poly);
                Vector2 mouseWorld = GuiToWorld(mouseGui, center, pxPerUnit);
                if (BezierUtility.DistancePointToPolyline(mouseWorld, poly) <= 0.22f)
                {
                    strandId = s.id;
                    dragMode = DragMode.MoveControl;
                    return true;
                }
            }

            strandId = -1;
            dragMode = DragMode.None;
            return false;
        }

        private void ComputeCanvasTransform(Rect rect, out Vector2 center, out float pxPerUnit)
        {
            center = rect.center;
            float boardUnitsW = ((_gridCols - 1) * LevelCatalog.GridStep) + 1.8f;
            float boardUnitsH = ((_gridRows - 1) * LevelCatalog.GridStep) + 1.9f;
            float scaleX = (rect.width - 36f) / Mathf.Max(2f, boardUnitsW);
            float scaleY = (rect.height - 46f) / Mathf.Max(2f, boardUnitsH);
            pxPerUnit = Mathf.Clamp(Mathf.Min(scaleX, scaleY), 28f, 110f);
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
                cols = Mathf.Clamp(lvl.gridCols, 3, 13);
                rows = Mathf.Clamp(lvl.gridRows, 3, 11);
                return;
            }

            if (lvl != null && lvl.gridRx >= 2 && lvl.gridRy >= 2)
            {
                cols = Mathf.Clamp(lvl.gridRx * 2 + 1, 3, 13);
                rows = Mathf.Clamp(lvl.gridRy * 2 + 1, 3, 11);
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
            cols = Mathf.Clamp(maxHalfX * 2 + 1, 5, 13);
            rows = Mathf.Clamp(maxHalfY * 2 + 1, 5, 11);
        }

        private static LevelData CloneLevelData(LevelData src)
        {
            var copy = new LevelData(src.stageNumber, src.stageName, FixedLives)
            {
                gridCols = src.gridCols,
                gridRows = src.gridRows,
                gridRx = src.gridRx,
                gridRy = src.gridRy
            };
            if (src.strands != null)
            {
                for (int i = 0; i < src.strands.Count; i++)
                {
                    copy.strands.Add(src.strands[i]);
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
                gridRows = _gridRows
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
                    layerOrder = s.layerOrder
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
            _level.strands.Clear();
            for (int i = 0; i < snap.strands.Count; i++)
            {
                StrandSnapshot st = snap.strands[i];
                _level.strands.Add(new YarnStrandData(st.id, st.colorIndex, st.startPos, st.controlPos, st.endPos, st.layerOrder));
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

        private static string GetJsonAssetPath(int stageNumber) => $"{ResourcesLevelsDir}/Level_{stageNumber:000}.json";

        private static bool HasJsonFileOnDisk(int stageNumber) => File.Exists(GetJsonAssetPath(stageNumber));

        private static void EnsureLevelsFolderExists()
        {
            if (!AssetDatabase.IsValidFolder(ResourcesLevelsDir))
            {
                Directory.CreateDirectory(ResourcesLevelsDir);
                AssetDatabase.Refresh();
            }
        }
    }
}
