using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UntangleCat.Core;
using UntangleCat.Data;

namespace UntangleCat.Editor
{
    /// <summary>
    /// Editor utility to validate that all 30 stages in LevelCatalog are solvable,
    /// cleanly aligned to board grid dots, and have zero duplicate cat placements.
    /// </summary>
    public static class LevelValidatorMenu
    {
        [MenuItem("Tools/UntangleCat/Validate All 30 Levels")]
        public static void ValidateAllLevels()
        {
            var levels = LevelCatalog.GetAllLevels();
            int passed = 0;
            var order = new List<int>();

            for (int i = 0; i < levels.Count; i++)
            {
                LevelData lvl = levels[i];
                bool solvable = BlockingSolver.IsLevelSolvable(lvl, order);
                bool gridOk = VerifyGridDots(lvl, out string gridErr);

                if (solvable && gridOk)
                {
                    passed++;
                    Debug.Log($"[UntangleCat] Stage #{lvl.stageNumber} '{lvl.stageName}' OK ({lvl.strands.Count} yarns, grid-aligned).");
                }
                else
                {
                    Debug.LogError($"[UntangleCat] Stage #{lvl.stageNumber} '{lvl.stageName}' FAILED! Solvable={solvable}, GridOk={gridOk} {gridErr}");
                }
            }

            EditorUtility.DisplayDialog(
                "UntangleCat Level Validator",
                $"Validated {levels.Count} stages:\n{passed} / {levels.Count} passed solvability & grid alignment.",
                "OK");
        }

        private static bool VerifyGridDots(LevelData lvl, out string error)
        {
            var seen = new HashSet<(int, int)>();
            foreach (YarnStrandData s in lvl.strands)
            {
                if (!IsOnDot(s.startPos, out var a) || !IsOnDot(s.endPos, out var b))
                {
                    error = $"Strand {s.id} endpoint not on grid dot.";
                    return false;
                }
                if (!seen.Add(a))
                {
                    error = $"Duplicate cat dot at {a} on strand {s.id} start.";
                    return false;
                }
                if (!seen.Add(b))
                {
                    error = $"Duplicate cat dot at {b} on strand {s.id} end.";
                    return false;
                }
            }
            error = string.Empty;
            return true;
        }

        private static bool IsOnDot(Vector2 pos, out (int, int) grid)
        {
            int hx = Mathf.RoundToInt((pos.x / LevelCatalog.GridStep) * 2f);
            int hy = Mathf.RoundToInt((pos.y / LevelCatalog.GridStep) * 2f);
            grid = (hx, hy);
            Vector2 snapped = new Vector2((hx * 0.5f) * LevelCatalog.GridStep, (hy * 0.5f) * LevelCatalog.GridStep);
            return Vector2.Distance(pos, snapped) < 0.001f;
        }

        [MenuItem("Tools/UntangleCat/Unlock All 30 Stages (Test)")]
        public static void UnlockAllStages()
        {
            for (int i = 1; i <= LevelCatalog.TotalStages; i++)
            {
                if (ProgressService.GetStars(i) == 0)
                {
                    ProgressService.RecordStageClear(i, 3);
                }
            }
            Debug.Log("[UntangleCat] Unlocked all 30 stages for testing.");
        }

        [MenuItem("Tools/UntangleCat/Reset Save Progress")]
        public static void ResetProgress()
        {
            ProgressService.ResetAllProgress();
            Debug.Log("[UntangleCat] Save progress reset to Stage #1.");
        }
    }
}
