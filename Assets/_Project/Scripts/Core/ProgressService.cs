    using System;
using UnityEngine;
using UntangleCat.Data;

namespace UntangleCat.Core
{
    /// <summary>
    /// Persists stage unlocks and best star ratings (0..3) using PlayerPrefs JSON.
    /// </summary>
    public static class ProgressService
    {
        private const string SaveKey = "UntangleCat_Progress_v1";
        private static int TotalStages => Mathf.Max(30, LevelCatalog.TotalStages);

        [Serializable]
        private class ProgressData
        {
            public int highestUnlockedStage = 1;
            public int[] starsPerStage = new int[30];
            public bool soundEnabled = true;
            public bool hapticsEnabled = true;
        }

        private static ProgressData _cached;

        private static ProgressData Data
        {
            get
            {
                if (_cached == null)
                {
                    Load();
                }
                return _cached;
            }
        }

        public static int HighestUnlockedStage => Mathf.Clamp(Data.highestUnlockedStage, 1, TotalStages);

        public static bool SoundEnabled
        {
            get => Data.soundEnabled;
            set
            {
                Data.soundEnabled = value;
                Save();
            }
        }

        public static bool HapticsEnabled
        {
            get => Data.hapticsEnabled;
            set
            {
                Data.hapticsEnabled = value;
                Save();
            }
        }

        public static bool IsStageUnlocked(int stageNumber)
        {
            return stageNumber >= 1 && stageNumber <= HighestUnlockedStage;
        }

        public static int GetStars(int stageNumber)
        {
            if (stageNumber < 1 || stageNumber > TotalStages) return 0;
            EnsureCapacity();
            return Mathf.Clamp(Data.starsPerStage[stageNumber - 1], 0, 3);
        }

        public static int GetTotalStars()
        {
            EnsureCapacity();
            int sum = 0;
            for (int i = 0; i < Data.starsPerStage.Length; i++)
            {
                sum += Mathf.Clamp(Data.starsPerStage[i], 0, 3);
            }
            return sum;
        }

        public static void RecordStageClear(int stageNumber, int earnedStars)
        {
            if (stageNumber < 1 || stageNumber > TotalStages) return;
            EnsureCapacity();

            int clampedStars = Mathf.Clamp(earnedStars, 1, 3);
            if (clampedStars > Data.starsPerStage[stageNumber - 1])
            {
                Data.starsPerStage[stageNumber - 1] = clampedStars;
            }

            if (stageNumber >= Data.highestUnlockedStage && stageNumber < TotalStages)
            {
                Data.highestUnlockedStage = stageNumber + 1;
            }

            Save();
        }

        public static void ResetAllProgress()
        {
            _cached = new ProgressData();
            Save();
        }

        private static void EnsureCapacity()
        {
            int count = TotalStages;
            if (_cached != null && (_cached.starsPerStage == null || _cached.starsPerStage.Length < count))
            {
                int[] resized = new int[count];
                if (_cached.starsPerStage != null)
                {
                    Array.Copy(_cached.starsPerStage, resized, _cached.starsPerStage.Length);
                }
                _cached.starsPerStage = resized;
            }
        }

        private static void Load()
        {
            string raw = PlayerPrefs.GetString(SaveKey, string.Empty);
            if (!string.IsNullOrEmpty(raw))
            {
                try
                {
                    _cached = JsonUtility.FromJson<ProgressData>(raw);
                }
                catch
                {
                    _cached = null;
                }
            }

            if (_cached == null)
            {
                _cached = new ProgressData();
            }

            if (_cached.starsPerStage == null || _cached.starsPerStage.Length != TotalStages)
            {
                int[] resized = new int[TotalStages];
                if (_cached.starsPerStage != null)
                {
                    int copy = Mathf.Min(resized.Length, _cached.starsPerStage.Length);
                    Array.Copy(_cached.starsPerStage, resized, copy);
                }
                _cached.starsPerStage = resized;
            }

            _cached.highestUnlockedStage = Mathf.Clamp(_cached.highestUnlockedStage, 1, TotalStages);
        }

        private static void Save()
        {
            string json = JsonUtility.ToJson(Data);
            PlayerPrefs.SetString(SaveKey, json);
            PlayerPrefs.Save();
        }
    }
}
