using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace UntangleCat.Data
{
    /// <summary>
    /// Ordered collection of JSON level TextAssets representing a playable pack or test database.
    /// Runtime loading reads only the active database in O(1) per stage without scanning folders.
    /// </summary>
    [CreateAssetMenu(fileName = "NewLevelDatabase", menuName = "UntangleCat/Level Database")]
    public class LevelDatabase : ScriptableObject
    {
        [Header("Database Info")]
        public string databaseName;
        [TextArea(2, 4)] public string description;

        [Header("Ordered Levels (Stage 1 -> N)")]
        [SerializeField] private List<TextAsset> _levels = new List<TextAsset>();

        public int Count => _levels != null ? _levels.Count : 0;
        public IReadOnlyList<TextAsset> Levels => _levels;
        public string DisplayName => string.IsNullOrWhiteSpace(databaseName) ? name : databaseName;

        public TextAsset GetLevelAsset(int zeroBasedIndex)
        {
            if (_levels == null || zeroBasedIndex < 0 || zeroBasedIndex >= _levels.Count)
            {
                return null;
            }
            return _levels[zeroBasedIndex];
        }

#if UNITY_EDITOR
        public int IndexOf(TextAsset asset) => _levels != null && asset != null ? _levels.IndexOf(asset) : -1;

        public bool Contains(TextAsset asset) => IndexOf(asset) >= 0;

        public void AddLevel(TextAsset asset)
        {
            if (asset == null) return;
            EnsureList();
            Undo.RecordObject(this, "Add Level to Database");
            _levels.Add(asset);
            EditorUtility.SetDirty(this);
        }

        public void InsertLevel(int index, TextAsset asset)
        {
            if (asset == null) return;
            EnsureList();
            Undo.RecordObject(this, "Insert Level into Database");
            int clamped = Mathf.Clamp(index, 0, _levels.Count);
            _levels.Insert(clamped, asset);
            EditorUtility.SetDirty(this);
        }

        public void RemoveAt(int index)
        {
            if (_levels == null || index < 0 || index >= _levels.Count) return;
            Undo.RecordObject(this, "Remove Level from Database");
            _levels.RemoveAt(index);
            EditorUtility.SetDirty(this);
        }

        public void MoveLevel(int fromIndex, int toIndex)
        {
            if (_levels == null || fromIndex < 0 || fromIndex >= _levels.Count) return;
            int clampedTo = Mathf.Clamp(toIndex, 0, _levels.Count - 1);
            if (fromIndex == clampedTo) return;

            Undo.RecordObject(this, "Reorder Level in Database");
            TextAsset item = _levels[fromIndex];
            _levels.RemoveAt(fromIndex);
            _levels.Insert(clampedTo, item);
            EditorUtility.SetDirty(this);
        }

        public void ReplaceAll(IEnumerable<TextAsset> assets)
        {
            EnsureList();
            Undo.RecordObject(this, "Update Level Database");
            _levels.Clear();
            if (assets != null)
            {
                foreach (TextAsset asset in assets)
                {
                    if (asset != null) _levels.Add(asset);
                }
            }
            EditorUtility.SetDirty(this);
        }

        private void EnsureList()
        {
            if (_levels == null) _levels = new List<TextAsset>();
        }
#endif
    }
}
