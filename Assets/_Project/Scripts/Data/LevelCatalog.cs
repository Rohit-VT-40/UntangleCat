using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace UntangleCat.Data
{
    /// <summary>
    /// Runtime and editor access point for UntangleCat puzzle levels backed by an active LevelDatabase.
    /// Reads and caches individual level JSONs on demand in O(1) without scanning folders.
    /// </summary>
    public static class LevelCatalog
    {
        public const float GridStep = 0.80f;

        private static readonly Dictionary<int, LevelData> _stageCache = new Dictionary<int, LevelData>();
        private static List<LevelData> _levels;
        private static LevelDatabase _activeDatabase;

        public static LevelDatabase ActiveDatabase => ResolveDatabase();
        public static int TotalStages => ResolveDatabase() is LevelDatabase db ? db.Count : 0;

        public static void SetActiveDatabase(LevelDatabase database)
        {
            if (_activeDatabase == database) return;
            _activeDatabase = database;
            ClearCache();
        }

        public static LevelDatabase ResolveDatabase()
        {
            if (_activeDatabase != null) return _activeDatabase;

            if (GameSettings.Active != null && GameSettings.Active.activeLevelDatabase != null)
            {
                _activeDatabase = GameSettings.Active.activeLevelDatabase;
                return _activeDatabase;
            }

#if UNITY_EDITOR
            GameSettings settings = AssetDatabase.LoadAssetAtPath<GameSettings>("Assets/_Project/Settings/GameSettings.asset");
            if (settings == null)
            {
                string[] settingsGuids = AssetDatabase.FindAssets("t:GameSettings");
                if (settingsGuids.Length > 0)
                {
                    settings = AssetDatabase.LoadAssetAtPath<GameSettings>(AssetDatabase.GUIDToAssetPath(settingsGuids[0]));
                }
            }
            if (settings != null && settings.activeLevelDatabase != null)
            {
                _activeDatabase = settings.activeLevelDatabase;
                return _activeDatabase;
            }

            LevelDatabase mainDb = AssetDatabase.LoadAssetAtPath<LevelDatabase>("Assets/_Project/Levels/MainLevels.asset");
            if (mainDb == null)
            {
                string[] dbGuids = AssetDatabase.FindAssets("t:LevelDatabase");
                if (dbGuids.Length > 0)
                {
                    mainDb = AssetDatabase.LoadAssetAtPath<LevelDatabase>(AssetDatabase.GUIDToAssetPath(dbGuids[0]));
                }
            }
            if (mainDb != null)
            {
                _activeDatabase = mainDb;
                return _activeDatabase;
            }
#endif
            return null;
        }

        public static void ClearCache(int? stageNumber = null)
        {
            _levels = null;
            if (stageNumber.HasValue)
            {
                _stageCache.Remove(stageNumber.Value);
            }
            else
            {
                _stageCache.Clear();
            }
        }

        public static IReadOnlyList<LevelData> GetAllLevels()
        {
            if (_levels == null)
            {
                BuildAllLevels();
            }
            return _levels;
        }

        public static LevelData GetLevel(int stageNumber)
        {
            LevelDatabase db = ResolveDatabase();
            if (db == null || db.Count == 0)
            {
                return new LevelData(Mathf.Max(1, stageNumber), "Empty Stage", 3);
            }

            int stage = Mathf.Clamp(stageNumber, 1, db.Count);
            if (_stageCache.TryGetValue(stage, out LevelData cached) && cached != null)
            {
                return cached;
            }

            TextAsset asset = db.GetLevelAsset(stage - 1);
            LevelData loaded = ParseLevelAsset(asset, stage) ?? new LevelData(stage, $"Stage {stage}", 3);
            _stageCache[stage] = loaded;
            return loaded;
        }

        public static LevelData ParseLevelAsset(TextAsset asset, int stageNumber)
        {
            if (asset == null || string.IsNullOrEmpty(asset.text)) return null;

            try
            {
                LevelData data = JsonUtility.FromJson<LevelData>(asset.text);
                if (data == null) return null;
                data.stageNumber = stageNumber;
                if (string.IsNullOrEmpty(data.stageName))
                {
                    data.stageName = $"Stage {stageNumber}";
                }
                if (data.strands == null)
                {
                    data.strands = new List<YarnStrandData>();
                }
                return data;
            }
            catch
            {
                return null;
            }
        }

        public static string GetStageName(int stageNumber)
        {
            if (_stageCache.TryGetValue(stageNumber, out LevelData cached) && cached != null && !string.IsNullOrEmpty(cached.stageName))
            {
                return cached.stageName;
            }

            int total = TotalStages;
            if (stageNumber >= 1 && stageNumber <= total)
            {
                return GetLevel(stageNumber).stageName;
            }
            return $"Stage {stageNumber}";
        }

        public static Vector2 Dot(int gx, int gy) => new Vector2(gx * GridStep, gy * GridStep);

        private static void BuildAllLevels()
        {
            int total = TotalStages;
            var list = new List<LevelData>(total);
            for (int i = 1; i <= total; i++)
            {
                list.Add(GetLevel(i));
            }
            _levels = list;
        }
    }
}
