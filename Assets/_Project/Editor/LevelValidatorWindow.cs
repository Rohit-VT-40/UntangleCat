using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UntangleCat.Core;
using UntangleCat.Data;

namespace UntangleCat.Editor
{
    /// <summary>
    /// Editor utility to validate that stages in LevelDatabases are solvable,
    /// cleanly aligned to board grid dots, and have zero duplicate cat placements.
    /// </summary>
    public static class LevelValidatorMenu
    {
        [MenuItem("Tools/UntangleCat/Validate Active Database")]
        public static void ValidateActiveDatabase()
        {
            LevelCatalog.ClearCache();
            LevelDatabase activeDb = LevelCatalog.ResolveDatabase();
            if (activeDb == null)
            {
                EditorUtility.DisplayDialog("UntangleCat Level Validator", "No active LevelDatabase found.", "OK");
                return;
            }

            (int passed, int total) = ValidateDatabase(activeDb);
            EditorUtility.DisplayDialog(
                "UntangleCat Level Validator",
                $"Database '{activeDb.DisplayName}':\n{passed} / {total} stages passed solvability & grid alignment.",
                "OK");
        }

        [MenuItem("Tools/UntangleCat/Validate All Level Databases")]
        public static void ValidateAllDatabases()
        {
            string[] guids = AssetDatabase.FindAssets("t:LevelDatabase");
            if (guids.Length == 0)
            {
                EditorUtility.DisplayDialog("UntangleCat Level Validator", "No LevelDatabase assets found in project.", "OK");
                return;
            }

            int totalPassed = 0;
            int totalLevels = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                LevelDatabase db = AssetDatabase.LoadAssetAtPath<LevelDatabase>(path);
                if (db == null) continue;

                (int passed, int count) = ValidateDatabase(db);
                totalPassed += passed;
                totalLevels += count;
            }

            EditorUtility.DisplayDialog(
                "UntangleCat Level Validator",
                $"Validated {guids.Length} database(s):\n{totalPassed} / {totalLevels} stages passed solvability & grid alignment.",
                "OK");
        }

        public static (int passed, int total) ValidateDatabase(LevelDatabase db)
        {
            int passed = 0;
            int total = db.Count;
            var order = new List<int>();

            for (int i = 0; i < total; i++)
            {
                int stageNum = i + 1;
                TextAsset asset = db.GetLevelAsset(i);
                LevelData lvl = LevelCatalog.ParseLevelAsset(asset, stageNum);
                if (lvl == null)
                {
                    Debug.LogError($"[UntangleCat] [{db.DisplayName}] Stage #{stageNum} FAILED! Missing or invalid JSON asset.");
                    continue;
                }

                bool solvable = BlockingSolver.IsLevelSolvable(lvl, order);
                bool gridOk = VerifyGridDots(lvl, out string gridErr);

                if (solvable && gridOk)
                {
                    passed++;
                    Debug.Log($"[UntangleCat] [{db.DisplayName}] Stage #{lvl.stageNumber} '{lvl.stageName}' OK ({lvl.strands.Count} yarns, grid-aligned).");
                }
                else
                {
                    Debug.LogError($"[UntangleCat] [{db.DisplayName}] Stage #{lvl.stageNumber} '{lvl.stageName}' FAILED! Solvable={solvable}, GridOk={gridOk} {gridErr}");
                }
            }

            return (passed, total);
        }

        public static bool VerifyGridDots(LevelData lvl, out string error)
        {
            if (lvl != null && lvl.freePlacement)
            {
                error = string.Empty;
                return true;
            }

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

        [MenuItem("Tools/UntangleCat/Unlock All Stages (Test)")]
        public static void UnlockAllStages()
        {
            int total = LevelCatalog.TotalStages;
            if (total <= 0) return;
            for (int i = 1; i <= total; i++)
            {
                if (ProgressService.GetStars(i) == 0)
                {
                    ProgressService.RecordStageClear(i, 3);
                }
            }
            Debug.Log($"[UntangleCat] Unlocked all {total} stages in active database for testing.");
        }

        [MenuItem("Tools/UntangleCat/Reset Save Progress")]
        public static void ResetProgress()
        {
            ProgressService.ResetAllProgress();
            Debug.Log("[UntangleCat] Save progress reset to Stage #1.");
        }
    }
}
