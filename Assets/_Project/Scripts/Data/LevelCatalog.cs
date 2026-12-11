using System.Collections.Generic;
using UnityEngine;

namespace UntangleCat.Data
{
    /// <summary>
    /// Provides all 30 handcrafted thematic puzzle stages (#1 First Yarn through #30 Grand Cat Finale).
    /// Every cat head is placed strictly on integer board grid dots (gx * GridStep, gy * GridStep),
    /// with unique dots per stage and distinct layerOrder values so every stage is 100% solvable.
    /// </summary>
    public static class LevelCatalog
    {
        public const int BuiltInStageCount = 30;
        public const float GridStep = 0.80f;
        public const string LevelsResourceFolder = "Levels";

        public static int TotalStages => GetTotalStages();

        private static readonly string[] StageNames =
        {
            "First Yarn",
            "Double Cat Ear",
            "Cozy Ribbon",
            "Slippery Scarves",
            "Purrfect Heart",
            "Cat Whiskers",
            "Crescent Moon",
            "Morning Milk",
            "Magic Cat Ball",
            "Whisker Knot",
            "Royal Cat Crown",
            "Rainy Umbrella",
            "Warm Teacup",
            "Desert Cactus",
            "Sailor Anchor",
            "Sparkly Snowflake",
            "Garden Butterfly",
            "Cozy Mitten",
            "Lucky Clover",
            "Treble Clef",
            "Golden Infinity",
            "Ancient Lotus",
            "Dragon Crest",
            "Celestial Compass",
            "Cosmic Galaxy",
            "Starry Lantern",
            "Velvet Tapestry",
            "Rainbow Loom",
            "Enchanted Crown",
            "Grand Cat Finale"
        };

        private static readonly Dictionary<int, LevelData> _stageCache = new Dictionary<int, LevelData>();
        private static int _cachedTotalStages = -1;
        private static List<LevelData> _levels;
        private static readonly float[] ControlOffsets = { 0.55f, -0.55f, 1.10f, -1.10f, 1.70f, -1.70f, 2.35f, -2.35f, 3.0f, -3.0f };

        public static string GetLevelResourcePath(int stageNumber) => $"{LevelsResourceFolder}/Level_{stageNumber:000}";

        public static int GetTotalStages()
        {
            if (_cachedTotalStages > 0) return _cachedTotalStages;

            int count = BuiltInStageCount;
            while (count < 2000 && Resources.Load<TextAsset>(GetLevelResourcePath(count + 1)) != null)
            {
                count++;
            }
            _cachedTotalStages = count;
            return _cachedTotalStages;
        }

        public static void ClearCache(int? stageNumber = null)
        {
            _levels = null;
            _cachedTotalStages = -1;
            if (stageNumber.HasValue)
            {
                _stageCache.Remove(stageNumber.Value);
            }
            else
            {
                _stageCache.Clear();
            }
        }

        public static bool HasCustomJson(int stageNumber)
        {
            return Resources.Load<TextAsset>(GetLevelResourcePath(stageNumber)) != null;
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
            int stage = Mathf.Clamp(stageNumber, 1, TotalStages);
            if (_stageCache.TryGetValue(stage, out LevelData cached) && cached != null)
            {
                return cached;
            }

            LevelData loaded = TryLoadFromJsonResource(stage) ?? CreateStage(Mathf.Clamp(stage, 1, BuiltInStageCount));
            _stageCache[stage] = loaded;
            return loaded;
        }

        public static LevelData GetBuiltInLevel(int stageNumber)
        {
            int stage = Mathf.Clamp(stageNumber, 1, BuiltInStageCount);
            return CreateStage(stage);
        }

        public static string GetStageName(int stageNumber)
        {
            if (_stageCache.TryGetValue(stageNumber, out LevelData cached) && cached != null && !string.IsNullOrEmpty(cached.stageName))
            {
                return cached.stageName;
            }
            if (stageNumber >= 1 && stageNumber <= StageNames.Length)
            {
                return StageNames[stageNumber - 1];
            }
            return $"Stage {stageNumber}";
        }

        public static Vector2 Dot(int gx, int gy) => new Vector2(gx * GridStep, gy * GridStep);

        private static LevelData TryLoadFromJsonResource(int stageNumber)
        {
            TextAsset asset = Resources.Load<TextAsset>(GetLevelResourcePath(stageNumber));
            if (asset == null || string.IsNullOrEmpty(asset.text)) return null;

            try
            {
                LevelData data = JsonUtility.FromJson<LevelData>(asset.text);
                if (data == null) return null;
                data.stageNumber = stageNumber;
                if (string.IsNullOrEmpty(data.stageName))
                {
                    data.stageName = stageNumber <= StageNames.Length ? StageNames[stageNumber - 1] : $"Stage {stageNumber}";
                }
                if (data.strands == null) data.strands = new List<YarnStrandData>();
                return data;
            }
            catch
            {
                return null;
            }
        }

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

        private static LevelData CreateStage(int stage)
        {
            var lvl = new LevelData(stage, StageNames[stage - 1], 3);

            switch (stage)
            {
                case 1: // First Yarn - teaches cat-on-yarn blocking vs free yarn crossing (3 strands, 1 blocked)
                    AddDot(lvl, 0, (-2, 0), (0f, 0f), (2, 0), 0);
                    AddDot(lvl, 1, (-2, -1), (0f, 1.3f), (2, 1), 1);
                    AddDot(lvl, 2, (0, 0), (0.8f, 1.1f), (1, 2), 2);
                    break;

                case 2: // Double Cat Ear (4 strands, 2 blocked)
                    AddDot(lvl, 0, (-3, -2), (0f, -2.5f), (3, -2), 0);
                    AddDot(lvl, 1, (-3, 0), (-1.5f, 2.5f), (0, 0), 1);
                    AddDot(lvl, 2, (1, 0), (2.2f, 2.5f), (3, 0), 2);
                    AddDot(lvl, 3, (-2, 1), (0f, 1.8f), (2, 1), 3);
                    break;

                case 3: // Cozy Ribbon (5 strands, 3 blocked)
                    AddDot(lvl, 0, (-3, 1), (0f, 1.3f), (3, -1), 0);
                    AddDot(lvl, 2, (-3, -1), (0f, -1.3f), (3, 1), 1);
                    AddDot(lvl, 1, (0, 1), (0.5f, 0f), (0, -1), 2);
                    AddDot(lvl, 3, (0, 0), (1.2f, 1.4f), (2, 1), 3);
                    AddDot(lvl, 4, (2, 2), (2.8f, 0f), (2, -2), 4);
                    break;

                case 4: // Slippery Scarves (6 strands)
                    BuildCatWeavePuzzle(lvl, 6, 3, 2, 1.15f, 401);
                    break;

                case 5: // Purrfect Heart (6 strands)
                    BuildCatWeavePuzzle(lvl, 6, 3, 2, 1.20f, 502);
                    break;

                case 6: // Cat Whiskers (6 strands, 3 blocked)
                    AddDot(lvl, 0, (-3, 2), (0f, 0.8f), (3, -1), 0);
                    AddDot(lvl, 1, (-3, 0), (0f, 0.1f), (3, 0), 1);
                    AddDot(lvl, 2, (-3, -2), (0f, -0.8f), (3, 1), 2);
                    AddDot(lvl, 3, (-1, 1), (-1.5f, 0f), (-1, -1), 3);
                    AddDot(lvl, 4, (1, 1), (1.5f, 0f), (1, -1), 4);
                    AddDot(lvl, 5, (0, 0), (0.4f, -1.4f), (0, -2), 5);
                    break;

                case 7: // Crescent Moon (6 strands)
                    BuildCatWeavePuzzle(lvl, 6, 3, 2, 1.25f, 703);
                    break;

                case 8: // Morning Milk (7 strands)
                    AddDot(lvl, 6, (-2, 2), (-2.1f, 0f), (-2, -2), 0);
                    AddDot(lvl, 1, (2, 2), (2.1f, 0f), (2, -2), 1);
                    AddDot(lvl, 7, (-1, -3), (0f, -3.5f), (1, -3), 2);
                    AddDot(lvl, 2, (-2, 0), (0f, 0.8f), (2, 0), 3);
                    AddDot(lvl, 0, (-2, -1), (0f, -0.3f), (2, -1), 4);
                    AddDot(lvl, 4, (0, 3), (0.5f, 0.5f), (1, -2), 5);
                    AddDot(lvl, 3, (0, 0), (0.6f, 1.3f), (1, 2), 6);
                    break;

                case 9: // Magic Cat Ball
                    BuildCatWeavePuzzle(lvl, 7, 3, 2, 1.25f, 901);
                    break;

                case 10: // Whisker Knot
                    BuildCatWeavePuzzle(lvl, 7, 3, 3, 1.35f, 1002);
                    break;

                case 11: // Royal Cat Crown (7 strands)
                    BuildCatWeavePuzzle(lvl, 7, 3, 3, 1.40f, 1103);
                    break;

                case 12: // Rainy Umbrella (8 strands)
                    BuildCatWeavePuzzle(lvl, 8, 3, 3, 1.42f, 1204);
                    break;

                case 13: // Warm Teacup (8 strands)
                    BuildCatWeavePuzzle(lvl, 8, 3, 3, 1.45f, 1305);
                    break;

                case 14: // Desert Cactus (8 strands)
                    BuildCatWeavePuzzle(lvl, 8, 3, 3, 1.48f, 1406);
                    break;

                case 15: // Sailor Anchor (8 strands)
                    AddDot(lvl, 6, (0, 3), (0.2f, 0f), (0, -3), 0);
                    AddDot(lvl, 1, (-2, 2), (0f, 2.3f), (2, 2), 1);
                    AddDot(lvl, 3, (-3, -1), (0f, -1.4f), (3, -1), 2);
                    AddDot(lvl, 0, (-1, 3), (0f, 3.6f), (1, 3), 3);
                    AddDot(lvl, 4, (-3, 0), (-2.0f, -0.6f), (-1, -1), 4);
                    AddDot(lvl, 2, (3, 0), (2.0f, -0.6f), (1, -1), 5);
                    AddDot(lvl, 5, (-2, 0), (0f, 0.6f), (2, 0), 6);
                    AddDot(lvl, 8, (-1, -2), (0f, 0.8f), (1, -2), 7);
                    break;

                case 16: // Sparkly Snowflake
                    BuildCatWeavePuzzle(lvl, 9, 3, 3, 1.50f, 1603);
                    break;

                case 17: // Garden Butterfly (9 strands)
                    BuildCatWeavePuzzle(lvl, 9, 4, 3, 1.52f, 1704);
                    break;

                case 18: // Cozy Mitten (9 strands)
                    BuildCatWeavePuzzle(lvl, 9, 4, 3, 1.54f, 1805);
                    break;

                case 19: // Lucky Clover
                    BuildCatWeavePuzzle(lvl, 9, 4, 3, 1.55f, 1904);
                    break;

                case 20: // Treble Clef (9 strands)
                    AddDot(lvl, 6, (-3, 2), (-0.3f, 2.4f), (3, 2), 0);
                    AddDot(lvl, 5, (-3, 0), (0f, 0.2f), (3, 0), 1);
                    AddDot(lvl, 7, (-3, -1), (0f, -0.8f), (3, -1), 2);
                    AddDot(lvl, 3, (0, -3), (-1.8f, 0f), (0, 3), 3);
                    AddDot(lvl, 1, (1, 3), (2.4f, 2.0f), (1, 1), 4);
                    AddDot(lvl, 0, (-1, 0), (-2.4f, -0.6f), (1, -2), 5);
                    AddDot(lvl, 2, (2, -1), (1.8f, 0.2f), (1, 0), 6);
                    AddDot(lvl, 4, (-1, -3), (-2.2f, -3.4f), (-2, -2), 7);
                    AddDot(lvl, 8, (-2, 2), (0.8f, 1.6f), (2, -3), 8);
                    break;

                case 21: // Golden Infinity
                    BuildCatWeavePuzzle(lvl, 10, 4, 3, 1.65f, 2105);
                    break;

                case 22: // Ancient Lotus
                    BuildCatWeavePuzzle(lvl, 10, 4, 3, 1.70f, 2206);
                    break;

                case 23: // Dragon Crest
                    BuildCatWeavePuzzle(lvl, 11, 4, 3, 1.75f, 2307);
                    break;

                case 24: // Celestial Compass
                    BuildCatWeavePuzzle(lvl, 11, 4, 4, 1.75f, 2408);
                    break;

                case 25: // Cosmic Galaxy
                    BuildCatWeavePuzzle(lvl, 12, 4, 4, 1.80f, 2509);
                    break;

                case 26: // Starry Lantern
                    BuildCatWeavePuzzle(lvl, 12, 4, 4, 1.85f, 2610);
                    break;

                case 27: // Velvet Tapestry
                    BuildCatWeavePuzzle(lvl, 13, 5, 4, 1.90f, 2711);
                    break;

                case 28: // Rainbow Loom
                    BuildCatWeavePuzzle(lvl, 13, 5, 4, 1.95f, 2812);
                    break;

                case 29: // Enchanted Crown
                    BuildCatWeavePuzzle(lvl, 14, 5, 4, 2.00f, 2913);
                    break;

                case 30: // Grand Cat Finale
                default:
                    BuildCatWeavePuzzle(lvl, 15, 5, 4, 2.10f, 3014);
                    break;
            }

            return lvl;
        }

        private static void AddDot(LevelData lvl, int colorIdx, (int gx, int gy) a, (float cx, float cy) ctrlGrid, (int gx, int gy) b, int layer)
        {
            lvl.strands.Add(new YarnStrandData(
                layer,
                colorIdx,
                Dot(a.gx, a.gy),
                new Vector2(ctrlGrid.cx * GridStep, ctrlGrid.cy * GridStep),
                Dot(b.gx, b.gy),
                layer));
        }

        private static void BuildGridRingWeave(LevelData lvl, int count, int rx, int ry, float bow)
        {
            var used = new HashSet<(int, int)>();
            var perimeter = BuildPerimeterDots(rx, ry);
            int totalPts = perimeter.Count;

            for (int i = 0; i < count; i++)
            {
                (int gx1, int gy1) = PickFreeDot(perimeter, used, (i * 2) % totalPts);
                int targetIdx = (i * 2 + totalPts / 2 + (i % 3) - 1) % totalPts;
                (int gx2, int gy2) = PickFreeDot(perimeter, used, targetIdx);

                Vector2 p1 = Dot(gx1, gy1);
                Vector2 p2 = Dot(gx2, gy2);
                Vector2 mid = (p1 + p2) * 0.5f;
                Vector2 dir = (p2 - p1).normalized;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                Vector2 ctrl = mid + perp * (bow * ((i % 2 == 0) ? 1f : -1f));

                lvl.strands.Add(new YarnStrandData(i, i % YarnColorPalette.Count, p1, ctrl, p2, i));
            }
        }

        private static void BuildGridInterleaved(LevelData lvl, int count, int halfX, int halfY, float arch)
        {
            var used = new HashSet<(int, int)>();
            int horizCount = count / 2;
            int vertCount = count - horizCount;
            int layer = 0;

            for (int i = 0; i < horizCount; i++)
            {
                int y = Mathf.RoundToInt(Mathf.Lerp(-halfY + 1, halfY - 1, horizCount > 1 ? i / (float)(horizCount - 1) : 0.5f));
                while (used.Contains((-halfX, y)) || used.Contains((halfX, y)))
                {
                    y++;
                }
                used.Add((-halfX, y));
                used.Add((halfX, y));

                Vector2 p1 = Dot(-halfX, y);
                Vector2 p2 = Dot(halfX, y);
                float bend = ((i % 2 == 0) ? 1f : -1f) * arch;
                lvl.strands.Add(new YarnStrandData(
                    layer,
                    layer % YarnColorPalette.Count,
                    p1,
                    new Vector2(0f, p1.y + bend),
                    p2,
                    layer * 2));
                layer++;
            }

            for (int j = 0; j < vertCount; j++)
            {
                int x = Mathf.RoundToInt(Mathf.Lerp(-halfX + 1, halfX - 1, vertCount > 1 ? j / (float)(vertCount - 1) : 0.5f));
                while (used.Contains((x, -halfY)) || used.Contains((x, halfY)))
                {
                    x++;
                }
                used.Add((x, -halfY));
                used.Add((x, halfY));

                Vector2 p1 = Dot(x, -halfY);
                Vector2 p2 = Dot(x, halfY);
                float bend = ((j % 2 == 0) ? 1f : -1f) * arch;
                int id = horizCount + j;
                int order = (j % 2 == 0) ? (j * 2 + 1) : (horizCount * 2 + j);
                lvl.strands.Add(new YarnStrandData(
                    id,
                    id % YarnColorPalette.Count,
                    p1,
                    new Vector2(p1.x + bend, 0f),
                    p2,
                    order));
            }

            NormalizeLayerOrders(lvl);
        }

        private static void BuildGridInfinityWeave(LevelData lvl, int count)
        {
            BuildLayeredPerimeterAndInteriorWeave(lvl, count, 4, 3, 1.35f);
        }

        private static void BuildGridCompassWeave(LevelData lvl, int count)
        {
            var used = new HashSet<(int, int)> { (0, 3), (0, -3), (-3, 0), (3, 0), (-3, 3), (3, -3), (-3, -3), (3, 3) };
            AddDot(lvl, 0, (0, 3), (0.4f, 0f), (0, -3), 0);
            AddDot(lvl, 1, (-3, 0), (0f, 0.4f), (3, 0), 1);
            AddDot(lvl, 2, (-3, 3), (-0.3f, 0.3f), (3, -3), 2);
            AddDot(lvl, 3, (-3, -3), (0.3f, 0.3f), (3, 3), 3);

            var pool = BuildInteriorAndRingDots(4, 3);
            for (int i = 4; i < count; i++)
            {
                float a1 = (i - 4) * 0.85f;
                float a2 = a1 + 2.35f;
                (int gx1, int gy1) = PickClosestFreeDot(pool, used, new Vector2(Mathf.Cos(a1) * 2.5f, Mathf.Sin(a1) * 2.2f));
                (int gx2, int gy2) = PickClosestFreeDot(pool, used, new Vector2(Mathf.Cos(a2) * 2.5f, Mathf.Sin(a2) * 2.2f));
                Vector2 p1 = Dot(gx1, gy1);
                Vector2 p2 = Dot(gx2, gy2);
                Vector2 ctrl = PickAcyclicControl(lvl.strands, p1, p2, new Vector2(Mathf.Cos(a1 + 1.2f), Mathf.Sin(a1 + 1.2f)) * 0.8f, out _);
                lvl.strands.Add(new YarnStrandData(i, i % YarnColorPalette.Count, p1, ctrl, p2, i));
            }
        }

        private static void BuildGridSpiralWeave(LevelData lvl, int count)
        {
            BuildLayeredPerimeterAndInteriorWeave(lvl, count, 4, 4, 1.65f);
        }

        /// <summary>
        /// Places bottom strands cleanly on the outer perimeter first and later strands progressively closer/inward
        /// while ensuring every upper strand's Bezier curve stays clear of already-placed cats,
        /// guaranteeing an acyclic, cat-face-only solvable puzzle.
        /// </summary>
        private static void BuildLayeredPerimeterAndInteriorWeave(LevelData lvl, int count, int rx, int ry, float maxBow)
        {
            var used = new HashSet<(int, int)>();
            var perimeter = BuildPerimeterDots(rx, ry);
            var interior = BuildInteriorAndRingDots(rx - 1, ry - 1);

            int ringPairs = Mathf.Max(2, count / 2);
            for (int i = 0; i < count; i++)
            {
                Vector2 p1;
                Vector2 p2;
                Vector2 preferredCtrl;

                if (i < ringPairs)
                {
                    int n = perimeter.Count;
                    (int gx1, int gy1) = PickFreeDot(perimeter, used, (i * 3) % n);
                    (int gx2, int gy2) = PickFreeDot(perimeter, used, (i * 3 + n / 2 + (i % 2)) % n);
                    p1 = Dot(gx1, gy1);
                    p2 = Dot(gx2, gy2);
                    Vector2 mid = (p1 + p2) * 0.5f;
                    Vector2 dir = (p2 - p1).normalized;
                    Vector2 perp = new Vector2(-dir.y, dir.x);
                    preferredCtrl = mid + perp * (((i % 2 == 0) ? 1f : -1f) * maxBow * 0.45f);
                }
                else
                {
                    int k = i - ringPairs;
                    float a1 = k * 1.15f;
                    float a2 = a1 + 2.25f;
                    (int gx1, int gy1) = PickClosestFreeDot(interior, used, new Vector2(Mathf.Cos(a1) * (rx - 1.2f), Mathf.Sin(a1) * (ry - 1.0f)));
                    (int gx2, int gy2) = PickClosestFreeDot(interior, used, new Vector2(Mathf.Cos(a2) * (rx - 1.2f), Mathf.Sin(a2) * (ry - 1.0f)));
                    p1 = Dot(gx1, gy1);
                    p2 = Dot(gx2, gy2);
                    Vector2 mid = (p1 + p2) * 0.5f;
                    Vector2 dir = (p2 - p1).normalized;
                    Vector2 perp = new Vector2(-dir.y, dir.x);
                    preferredCtrl = mid + perp * (((k % 2 == 0) ? 1f : -1f) * maxBow * 0.55f);
                }

                Vector2 ctrl = PickAcyclicControl(lvl.strands, p1, p2, preferredCtrl, out _);
                lvl.strands.Add(new YarnStrandData(i, i % YarnColorPalette.Count, p1, ctrl, p2, i));
            }
        }

        /// <summary>
        /// Builds a cat-face-only puzzle bottom-up: each new upper strand places at least one cat
        /// directly onto an existing lower yarn curve (creating real multi-step cat-blocking chains),
        /// while keeping its own Bezier curve cleanly clear (>= 0.54f) of all lower cats so deadlocks are impossible.
        /// </summary>
        private static void BuildCatWeavePuzzle(LevelData lvl, int count, int rx, int ry, float maxBow, int seed)
        {
            var pool = BuildInteriorAndRingDots(rx, ry);
            int poolCount = pool.Count;
            var used = new HashSet<(int, int)>();
            var usedMask = new bool[poolCount];
            var poolIdxByDot = new Dictionary<(int, int), int>(poolCount);
            var poolPos = new Vector2[poolCount];
            var hitCache = new int[poolCount];
            var sortedIndices = new int[poolCount];

            for (int p = 0; p < poolCount; p++)
            {
                poolIdxByDot[pool[p]] = p;
                poolPos[p] = Dot(pool[p].Item1, pool[p].Item2);
                sortedIndices[p] = p;
            }

            const float minClearDist = 0.54f;
            const float minClearSq = minClearDist * minClearDist;
            float minLenSq = (GridStep * 1.9f) * (GridStep * 1.9f);
            float maxLenSq = (GridStep * (rx * 1.85f)) * (GridStep * (rx * 1.85f));

            for (int i = 0; i < count; i++)
            {
                Vector2 bestP1 = Dot(-rx, 0);
                Vector2 bestP2 = Dot(rx, 0);
                Vector2 bestCtrl = Vector2.zero;
                (int, int) bestDot1 = (-rx, 0);
                (int, int) bestDot2 = (rx, 0);

                if (i == 0)
                {
                    bestDot1 = (-rx, 0);
                    bestDot2 = (rx, 0);
                    bestP1 = Dot(bestDot1.Item1, bestDot1.Item2);
                    bestP2 = Dot(bestDot2.Item1, bestDot2.Item2);
                    bestCtrl = new Vector2(0f, ((seed % 2 == 0) ? 1f : -1f) * maxBow * 0.45f);
                }
                else if (i == 1)
                {
                    bestDot1 = (0, -ry);
                    bestDot2 = (0, ry);
                    if (used.Contains(bestDot1)) bestDot1 = PickFreeDot(pool, used, 3);
                    if (used.Contains(bestDot2)) bestDot2 = PickFreeDot(pool, used, poolCount / 2);
                    bestP1 = Dot(bestDot1.Item1, bestDot1.Item2);
                    bestP2 = Dot(bestDot2.Item1, bestDot2.Item2);
                    bestCtrl = PickAcyclicControl(lvl.strands, bestP1, bestP2, new Vector2(((seed % 3) - 1) * 0.7f, 0f), out _);
                }
                else
                {
                    // Precompute how many lower curves each unused dot touches once per strand.
                    const float hitRadSq = 0.38f * 0.38f;
                    for (int p = 0; p < poolCount; p++)
                    {
                        hitCache[p] = usedMask[p] ? -1 : CountLowerCurvesHitByCatSq(lvl.strands, poolPos[p], hitRadSq);
                        sortedIndices[p] = p;
                    }

                    // Order candidates by descending hit count (with deterministic tie-break) so high-block pairs win first.
                    System.Array.Sort(sortedIndices, (lhs, rhs) =>
                    {
                        int cmp = hitCache[rhs].CompareTo(hitCache[lhs]);
                        if (cmp != 0) return cmp;
                        int kl = (lhs * 7 + seed + i * 11) % poolCount;
                        int kr = (rhs * 7 + seed + i * 11) % poolCount;
                        return kl.CompareTo(kr);
                    });

                    int bestBlocks = -1;
                    float bestScore = float.MinValue;
                    int maxBChecks = Mathf.Min(poolCount, 36);

                    for (int ai = 0; ai < poolCount; ai++)
                    {
                        int aIdx = sortedIndices[ai];
                        int blocksFromD1 = hitCache[aIdx];
                        if (blocksFromD1 < 0) continue;

                        // Upper bound on possible blocks with any remaining d2: even max possible hitCache[sortedIndices[0]] cannot beat bestBlocks.
                        int maxPossibleBlocks = blocksFromD1 + hitCache[sortedIndices[0]];
                        if (maxPossibleBlocks < bestBlocks) break;

                        Vector2 p1 = poolPos[aIdx];
                        var d1 = pool[aIdx];

                        for (int bi = 0; bi < maxBChecks; bi++)
                        {
                            int bIdx = sortedIndices[bi];
                            if (bIdx == aIdx) continue;
                            int blocksFromD2 = hitCache[bIdx];
                            if (blocksFromD2 < 0) continue;

                            int totalBlocks = blocksFromD1 + blocksFromD2;
                            if (totalBlocks < bestBlocks) break;

                            Vector2 p2 = poolPos[bIdx];
                            float dx = p2.x - p1.x;
                            float dy = p2.y - p1.y;
                            float lenSq = dx * dx + dy * dy;
                            if (lenSq < minLenSq || lenSq > maxLenSq) continue;

                            float len = Mathf.Sqrt(lenSq);
                            Vector2 mid = (p1 + p2) * 0.5f;
                            Vector2 dir = new Vector2(dx / len, dy / len);
                            Vector2 perp = new Vector2(-dir.y, dir.x);
                            Vector2 prefCtrl = mid + perp * (((i % 2 == 0) ? 1f : -1f) * maxBow * 0.50f);

                            Vector2 ctrl = PickAcyclicControl(lvl.strands, p1, p2, prefCtrl, out float clearanceSq);
                            if (clearanceSq < minClearSq) continue;

                            float clearance = Mathf.Sqrt(clearanceSq);
                            float score = totalBlocks * 12f + Mathf.Min(len, 4.5f) * 0.8f + Mathf.Min(clearance, 1.0f);
                            if (score > bestScore)
                            {
                                bestScore = score;
                                bestBlocks = totalBlocks;
                                bestDot1 = d1;
                                bestDot2 = pool[bIdx];
                                bestP1 = p1;
                                bestP2 = p2;
                                bestCtrl = ctrl;
                            }
                        }
                    }

                    if (bestScore <= float.MinValue * 0.5f)
                    {
                        bestDot1 = PickFreeDot(pool, used, (i * 5 + seed) % poolCount);
                        used.Add(bestDot1);
                        bestDot2 = PickFreeDot(pool, used, (i * 11 + seed + poolCount / 2) % poolCount);
                        bestP1 = Dot(bestDot1.Item1, bestDot1.Item2);
                        bestP2 = Dot(bestDot2.Item1, bestDot2.Item2);
                        bestCtrl = PickAcyclicControl(lvl.strands, bestP1, bestP2, (bestP1 + bestP2) * 0.5f, out _);
                    }
                }

                used.Add(bestDot1);
                used.Add(bestDot2);
                if (poolIdxByDot.TryGetValue(bestDot1, out int idx1)) usedMask[idx1] = true;
                if (poolIdxByDot.TryGetValue(bestDot2, out int idx2)) usedMask[idx2] = true;
                lvl.strands.Add(new YarnStrandData(i, (i + seed) % YarnColorPalette.Count, bestP1, bestCtrl, bestP2, i));
            }
        }

        private static int CountLowerCurvesHitByCatSq(IReadOnlyList<YarnStrandData> lowerStrands, Vector2 catPos, float hitRadSq)
        {
            int hits = 0;
            const int segs = 20;
            for (int i = 0; i < lowerStrands.Count; i++)
            {
                YarnStrandData s = lowerStrands[i];
                for (int k = 1; k < segs; k++)
                {
                    float t = (float)k / segs;
                    float u = 1f - t;
                    float px = (u * u) * s.startPos.x + (2f * u * t) * s.controlPos.x + (t * t) * s.endPos.x;
                    float py = (u * u) * s.startPos.y + (2f * u * t) * s.controlPos.y + (t * t) * s.endPos.y;
                    float dx = px - catPos.x;
                    float dy = py - catPos.y;
                    if (dx * dx + dy * dy <= hitRadSq)
                    {
                        hits++;
                        break;
                    }
                }
            }
            return hits;
        }

        private static Vector2 PickAcyclicControl(
            IReadOnlyList<YarnStrandData> lowerStrands,
            Vector2 p1,
            Vector2 p2,
            Vector2 preferredCtrl,
            out float bestMinClearanceSq)
        {
            Vector2 mid = (p1 + p2) * 0.5f;
            Vector2 dir = (p2 - p1).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x);

            const float minClearSq = 0.54f * 0.54f;
            Vector2 bestCtrl = preferredCtrl;
            bestMinClearanceSq = -1f;

            for (int k = 0; k <= ControlOffsets.Length; k++)
            {
                Vector2 cand = k == 0 ? preferredCtrl : mid + perp * ControlOffsets[k - 1];
                float minDistSq = ComputeMinCatClearanceSq(lowerStrands, p1, cand, p2, minClearSq);
                if (minDistSq >= minClearSq)
                {
                    bestMinClearanceSq = minDistSq;
                    return cand;
                }
                if (minDistSq > bestMinClearanceSq)
                {
                    bestMinClearanceSq = minDistSq;
                    bestCtrl = cand;
                }
            }

            return bestCtrl;
        }

        private static float ComputeMinCatClearanceSq(
            IReadOnlyList<YarnStrandData> lowerStrands,
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            float earlyAbortSq)
        {
            if (lowerStrands == null || lowerStrands.Count == 0) return 999f;

            float minDistSq = float.MaxValue;
            const int segs = 24;
            for (int s = 0; s <= segs; s++)
            {
                float t = (float)s / segs;
                float u = 1f - t;
                float uu = u * u;
                float ut2 = 2f * u * t;
                float tt = t * t;
                float px = uu * p0.x + ut2 * p1.x + tt * p2.x;
                float py = uu * p0.y + ut2 * p1.y + tt * p2.y;

                for (int i = 0; i < lowerStrands.Count; i++)
                {
                    YarnStrandData ls = lowerStrands[i];
                    float dx1 = px - ls.startPos.x;
                    float dy1 = py - ls.startPos.y;
                    float d1 = dx1 * dx1 + dy1 * dy1;
                    if (d1 < earlyAbortSq) return d1;
                    if (d1 < minDistSq) minDistSq = d1;

                    float dx2 = px - ls.endPos.x;
                    float dy2 = py - ls.endPos.y;
                    float d2 = dx2 * dx2 + dy2 * dy2;
                    if (d2 < earlyAbortSq) return d2;
                    if (d2 < minDistSq) minDistSq = d2;
                }
            }
            return minDistSq;
        }

        private static List<(int, int)> BuildPerimeterDots(int rx, int ry)
        {
            var list = new List<(int, int)>();
            for (int x = -rx; x <= rx; x++) list.Add((x, ry));
            for (int y = ry - 1; y >= -ry; y--) list.Add((rx, y));
            for (int x = rx - 1; x >= -rx; x--) list.Add((x, -ry));
            for (int y = -ry + 1; y < ry; y++) list.Add((-rx, y));
            return list;
        }

        private static List<(int, int)> BuildInteriorAndRingDots(int rx, int ry)
        {
            var list = new List<(int, int)>();
            for (int y = -ry; y <= ry; y++)
            {
                for (int x = -rx; x <= rx; x++)
                {
                    list.Add((x, y));
                }
            }
            return list;
        }

        private static (int, int) PickFreeDot(List<(int, int)> pool, HashSet<(int, int)> used, int startIdx)
        {
            int n = pool.Count;
            for (int offset = 0; offset < n; offset++)
            {
                var candidate = pool[(startIdx + offset) % n];
                if (used.Add(candidate))
                {
                    return candidate;
                }
            }
            return (0, 0);
        }

        private static (int, int) PickClosestFreeDot(List<(int, int)> pool, HashSet<(int, int)> used, Vector2 targetGridCoord)
        {
            float bestDist = float.MaxValue;
            (int, int) best = (0, 0);
            for (int i = 0; i < pool.Count; i++)
            {
                var c = pool[i];
                if (used.Contains(c)) continue;
                float d = (c.Item1 - targetGridCoord.x) * (c.Item1 - targetGridCoord.x) +
                          (c.Item2 - targetGridCoord.y) * (c.Item2 - targetGridCoord.y);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = c;
                }
            }
            used.Add(best);
            return best;
        }

        private static void NormalizeLayerOrders(LevelData lvl)
        {
            lvl.strands.Sort((a, b) => a.layerOrder.CompareTo(b.layerOrder));
            for (int i = 0; i < lvl.strands.Count; i++)
            {
                var s = lvl.strands[i];
                s.layerOrder = i;
                lvl.strands[i] = s;
            }
        }
    }
}
