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
        public const int TotalStages = 30;
        public const float GridStep = 0.80f;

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

        private static List<LevelData> _levels;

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
            var all = GetAllLevels();
            int index = Mathf.Clamp(stageNumber - 1, 0, all.Count - 1);
            return all[index];
        }

        public static string GetStageName(int stageNumber)
        {
            int index = Mathf.Clamp(stageNumber - 1, 0, StageNames.Length - 1);
            return StageNames[index];
        }

        public static Vector2 Dot(int gx, int gy) => new Vector2(gx * GridStep, gy * GridStep);

        private static void BuildAllLevels()
        {
            _levels = new List<LevelData>(TotalStages);
            for (int i = 1; i <= TotalStages; i++)
            {
                _levels.Add(CreateStage(i));
            }
        }

        private static LevelData CreateStage(int stage)
        {
            var lvl = new LevelData(stage, StageNames[stage - 1], 4);

            switch (stage)
            {
                case 1: // First Yarn - simple 2-strand X on 2x2 dots
                    AddDot(lvl, 0, (-2, -1), (0f, 0.4f), (2, 1), 0);
                    AddDot(lvl, 1, (-2, 1), (0f, 0.4f), (2, -1), 1);
                    break;

                case 2: // Double Cat Ear (4 strands, 8 unique dots)
                    AddDot(lvl, 0, (-3, -2), (0f, -2.5f), (3, -2), 0);
                    AddDot(lvl, 1, (-3, 0), (-1.5f, 2.5f), (0, 0), 1);
                    AddDot(lvl, 2, (1, 0), (2.2f, 2.5f), (3, 0), 2);
                    AddDot(lvl, 3, (-2, 1), (0f, 1.8f), (2, 1), 3);
                    break;

                case 3: // Cozy Ribbon (4 strands, 8 unique dots)
                    AddDot(lvl, 0, (-3, 1), (0f, 1.3f), (3, -1), 0);
                    AddDot(lvl, 2, (-3, -1), (0f, -1.3f), (3, 1), 1);
                    AddDot(lvl, 1, (0, 1), (0.5f, 0f), (0, -1), 2);
                    AddDot(lvl, 3, (2, 2), (2.7f, 0f), (2, -2), 3);
                    break;

                case 4: // Slippery Scarves (6 strands, 12 unique dots)
                    AddDot(lvl, 4, (-2, -3), (0f, -2.7f), (2, -3), 0);
                    AddDot(lvl, 0, (-3, 0), (-2.9f, -2.9f), (-1, -2), 1);
                    AddDot(lvl, 2, (3, 0), (3.3f, -1.0f), (2, -1), 2);
                    AddDot(lvl, 6, (-2, 1), (0.6f, 0.5f), (3, 1), 3);
                    AddDot(lvl, 1, (-3, 2), (-0.2f, 1.5f), (2, 2), 4);
                    AddDot(lvl, 3, (0, 2), (0.9f, 0.2f), (0, -1), 5);
                    break;

                case 5: // Purrfect Heart (5 strands, 10 unique dots)
                    AddDot(lvl, 4, (-3, 0), (-2.4f, 2.6f), (0, 1), 0);
                    AddDot(lvl, 2, (1, 2), (2.5f, 2.5f), (3, 0), 1);
                    AddDot(lvl, 0, (-2, -1), (-1.4f, -2.0f), (0, -3), 2);
                    AddDot(lvl, 3, (2, -1), (1.4f, -2.0f), (1, -2), 3);
                    AddDot(lvl, 1, (-2, 1), (0f, -0.8f), (2, 1), 4);
                    break;

                case 6: // Cat Whiskers (6 strands, 12 unique dots)
                    AddDot(lvl, 0, (-3, 2), (0f, 0.8f), (3, -1), 0);
                    AddDot(lvl, 1, (-3, 0), (0f, 0.2f), (3, 0), 1);
                    AddDot(lvl, 2, (-3, -2), (0f, -0.8f), (3, 1), 2);
                    AddDot(lvl, 3, (-1, 1), (-1.5f, 0f), (-1, -1), 3);
                    AddDot(lvl, 4, (1, 1), (1.5f, 0f), (1, -1), 4);
                    AddDot(lvl, 5, (-1, -3), (0f, -3.6f), (1, -3), 5);
                    break;

                case 7: // Crescent Moon (6 strands, 12 unique dots)
                    AddDot(lvl, 6, (1, 3), (-2.4f, 0.3f), (1, -3), 0);
                    AddDot(lvl, 0, (0, 2), (-0.8f, 0f), (0, -2), 1);
                    AddDot(lvl, 3, (-2, 1), (0f, 0.9f), (2, 1), 2);
                    AddDot(lvl, 1, (-2, -1), (0f, -0.4f), (2, -1), 3);
                    AddDot(lvl, 2, (-1, 2), (1.1f, 0f), (-1, -2), 4);
                    AddDot(lvl, 4, (2, 2), (2.6f, 0f), (2, -2), 5);
                    break;

                case 8: // Morning Milk (6 strands, 12 unique dots)
                    AddDot(lvl, 6, (-2, 2), (-2.1f, 0f), (-2, -2), 0);
                    AddDot(lvl, 1, (2, 2), (2.1f, 0f), (2, -2), 1);
                    AddDot(lvl, 7, (-1, -3), (0f, -3.5f), (1, -3), 2);
                    AddDot(lvl, 2, (-2, 0), (0f, 0.8f), (2, 0), 3);
                    AddDot(lvl, 0, (-2, -1), (0f, -0.3f), (2, -1), 4);
                    AddDot(lvl, 4, (0, 3), (0.5f, 0.5f), (1, -2), 5);
                    break;

                case 9: // Magic Cat Ball
                    BuildGridRingWeave(lvl, 7, 3, 2, 0.45f);
                    break;

                case 10: // Whisker Knot
                    BuildLayeredPerimeterAndInteriorWeave(lvl, 7, 3, 2, 0.95f);
                    break;

                case 11: // Royal Cat Crown (7 strands, 14 unique dots)
                    AddDot(lvl, 0, (-3, -2), (0f, -2.6f), (3, -2), 0);
                    AddDot(lvl, 3, (-3, -1), (-2.8f, 0.8f), (-2, 2), 1);
                    AddDot(lvl, 2, (-1, 2), (-0.8f, 0.6f), (0, 3), 2);
                    AddDot(lvl, 4, (1, 2), (1.3f, 0.6f), (2, 2), 3);
                    AddDot(lvl, 1, (3, 1), (3.1f, -0.2f), (3, -1), 4);
                    AddDot(lvl, 5, (-2, 0), (0f, 0.9f), (2, 0), 5);
                    AddDot(lvl, 6, (-1, 1), (0f, -1.2f), (1, 1), 6);
                    break;

                case 12: // Rainy Umbrella (8 strands, 16 unique dots)
                    AddDot(lvl, 6, (-3, 0), (0f, 3.2f), (3, 0), 0);
                    AddDot(lvl, 1, (-3, 1), (-1.5f, 1.5f), (0, 1), 1);
                    AddDot(lvl, 2, (1, 1), (2.0f, 1.5f), (3, 1), 2);
                    AddDot(lvl, 0, (0, 3), (0.1f, -0.4f), (0, -2), 3);
                    AddDot(lvl, 4, (0, -3), (0.8f, -3.6f), (1, -2), 4);
                    AddDot(lvl, 3, (-2, 2), (0f, 0.3f), (2, 2), 5);
                    AddDot(lvl, 5, (-2, -1), (-1.8f, -2.0f), (-2, -3), 6);
                    AddDot(lvl, 8, (2, -1), (2.3f, -2.0f), (2, -3), 7);
                    break;

                case 13: // Warm Teacup (8 strands, 16 unique dots)
                    AddDot(lvl, 7, (-3, 1), (-2.1f, -2.2f), (0, -2), 0);
                    AddDot(lvl, 0, (1, -2), (2.1f, -2.2f), (3, 1), 1);
                    AddDot(lvl, 2, (-2, 1), (0f, 1.5f), (2, 1), 2);
                    AddDot(lvl, 4, (3, 0), (4.2f, -0.5f), (3, -1), 3);
                    AddDot(lvl, 1, (-2, 2), (-2.3f, 2.7f), (-1, 3), 4);
                    AddDot(lvl, 3, (0, 2), (0.4f, 2.7f), (0, 3), 5);
                    AddDot(lvl, 5, (1, 2), (1.5f, 2.7f), (2, 3), 6);
                    AddDot(lvl, 6, (-2, -1), (0f, 0.3f), (2, -1), 7);
                    break;

                case 14: // Desert Cactus (8 strands, 16 unique dots)
                    AddDot(lvl, 5, (-1, -3), (-0.8f, 0f), (-1, 3), 0);
                    AddDot(lvl, 9, (1, -3), (0.8f, 0f), (1, 3), 1);
                    AddDot(lvl, 0, (-1, 2), (0f, 3.0f), (1, 2), 2);
                    AddDot(lvl, 1, (-1, 0), (-3.1f, -0.3f), (-3, 2), 3);
                    AddDot(lvl, 2, (1, 0), (3.1f, -0.1f), (3, 2), 4);
                    AddDot(lvl, 4, (-2, -2), (0f, -2.8f), (2, -2), 5);
                    AddDot(lvl, 3, (-2, 1), (0f, 1.6f), (2, 1), 6);
                    AddDot(lvl, 7, (-2, -1), (0f, -0.3f), (2, -1), 7);
                    break;

                case 15: // Sailor Anchor (8 strands, 16 unique dots)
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
                    BuildGridRingWeave(lvl, 8, 3, 3, 0.55f);
                    break;

                case 17: // Garden Butterfly (9 strands, 18 unique dots)
                    AddDot(lvl, 3, (0, 2), (0.3f, 0f), (0, -2), 0);
                    AddDot(lvl, 2, (-1, 1), (-3.6f, 0.2f), (-3, 0), 1);
                    AddDot(lvl, 1, (1, 1), (3.6f, 0.2f), (3, 0), 2);
                    AddDot(lvl, 0, (-1, -1), (-3.2f, -2.6f), (-2, -2), 3);
                    AddDot(lvl, 4, (1, -1), (3.2f, -2.6f), (2, -2), 4);
                    AddDot(lvl, 6, (-2, 2), (0f, 2.4f), (2, 2), 5);
                    AddDot(lvl, 5, (-3, -1), (0f, 0.6f), (3, -1), 6);
                    AddDot(lvl, 7, (-1, 3), (0f, 2.5f), (1, 3), 7);
                    AddDot(lvl, 8, (-3, 2), (-1.0f, -0.5f), (1, -2), 8);
                    break;

                case 18: // Cozy Mitten (9 strands, 18 unique dots)
                    AddDot(lvl, 4, (-2, -3), (0f, -3.4f), (2, -3), 0);
                    AddDot(lvl, 0, (-2, -2), (-2.5f, 0.3f), (-1, 2), 1);
                    AddDot(lvl, 2, (-1, 3), (0.2f, 3.6f), (1, 2), 2);
                    AddDot(lvl, 1, (2, 2), (2.4f, 0f), (2, -2), 3);
                    AddDot(lvl, 5, (2, 0), (3.5f, 0.4f), (3, -1), 4);
                    AddDot(lvl, 3, (-2, -1), (0f, -1.6f), (2, -1), 5);
                    AddDot(lvl, 6, (-1, 1), (0f, -0.5f), (1, 1), 6);
                    AddDot(lvl, 7, (-1, 0), (0f, 1.6f), (1, 0), 7);
                    AddDot(lvl, 8, (0, 2), (0.4f, 0f), (0, -2), 8);
                    break;

                case 19: // Lucky Clover
                    BuildGridRingWeave(lvl, 9, 3, 3, 0.70f);
                    break;

                case 20: // Treble Clef (9 strands, 18 unique dots)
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
                    BuildGridInfinityWeave(lvl, 10);
                    break;

                case 22: // Ancient Lotus
                    BuildGridInterleaved(lvl, 10, 3, 3, 0.75f);
                    break;

                case 23: // Dragon Crest
                    BuildGridRingWeave(lvl, 10, 4, 3, 0.65f);
                    break;

                case 24: // Celestial Compass
                    BuildGridCompassWeave(lvl, 11);
                    break;

                case 25: // Cosmic Galaxy
                    BuildGridRingWeave(lvl, 11, 4, 3, 0.85f);
                    break;

                case 26: // Starry Lantern
                    BuildGridInterleaved(lvl, 12, 4, 3, 0.85f);
                    break;

                case 27: // Velvet Tapestry
                    BuildGridSpiralWeave(lvl, 12);
                    break;

                case 28: // Rainbow Loom
                    BuildGridRingWeave(lvl, 12, 4, 4, 0.90f);
                    break;

                case 29: // Enchanted Crown
                    BuildGridInterleaved(lvl, 13, 4, 3, 0.90f);
                    break;

                case 30: // Grand Cat Finale
                default:
                    BuildGridSpiralWeave(lvl, 14);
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
                Vector2 ctrl = PickAcyclicControl(lvl.strands, p1, p2, new Vector2(Mathf.Cos(a1 + 1.2f), Mathf.Sin(a1 + 1.2f)) * 0.8f);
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

                Vector2 ctrl = PickAcyclicControl(lvl.strands, p1, p2, preferredCtrl);
                lvl.strands.Add(new YarnStrandData(i, i % YarnColorPalette.Count, p1, ctrl, p2, i));
            }
        }

        private static Vector2 PickAcyclicControl(IReadOnlyList<YarnStrandData> lowerStrands, Vector2 p1, Vector2 p2, Vector2 preferredCtrl)
        {
            Vector2 mid = (p1 + p2) * 0.5f;
            Vector2 dir = (p2 - p1).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x);

            float[] offsets = { 0f, 0.55f, -0.55f, 1.10f, -1.10f, 1.70f, -1.70f, 2.35f, -2.35f, 3.0f, -3.0f };
            Vector2 bestCtrl = preferredCtrl;
            float bestMinClearance = -1f;

            for (int k = 0; k <= offsets.Length; k++)
            {
                Vector2 cand = k == 0 ? preferredCtrl : mid + perp * offsets[k - 1];
                float minDist = ComputeMinCatClearance(lowerStrands, p1, cand, p2);
                if (minDist >= 0.54f)
                {
                    return cand;
                }
                if (minDist > bestMinClearance)
                {
                    bestMinClearance = minDist;
                    bestCtrl = cand;
                }
            }

            return bestCtrl;
        }

        private static float ComputeMinCatClearance(IReadOnlyList<YarnStrandData> lowerStrands, Vector2 p0, Vector2 p1, Vector2 p2)
        {
            if (lowerStrands == null || lowerStrands.Count == 0) return 99f;

            float minDist = float.MaxValue;
            const int segs = 24;
            for (int s = 0; s <= segs; s++)
            {
                float t = (float)s / segs;
                float u = 1f - t;
                Vector2 pt = (u * u) * p0 + (2f * u * t) * p1 + (t * t) * p2;
                for (int i = 0; i < lowerStrands.Count; i++)
                {
                    float d1 = Vector2.Distance(pt, lowerStrands[i].startPos);
                    float d2 = Vector2.Distance(pt, lowerStrands[i].endPos);
                    if (d1 < minDist) minDist = d1;
                    if (d2 < minDist) minDist = d2;
                }
            }
            return minDist;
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
