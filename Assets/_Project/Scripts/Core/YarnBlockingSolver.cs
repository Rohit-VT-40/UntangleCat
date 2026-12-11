using System.Collections.Generic;
using UnityEngine;
using UntangleCat.Data;

namespace UntangleCat.Core
{
    /// <summary>
    /// Determines whether a yarn strand is blocked by any higher-layered active yarn or cat node,
    /// provides hint candidates, and validates full-level solvability.
    /// </summary>
    public static class BlockingSolver
    {
        public const float CatVisualRadius = 0.28f;
        public const float YarnHalfWidth = 0.07f;
        public const float CatOnYarnBlockRadius = 0.38f;
        public const float CatOnCatBlockRadius = 0.50f;
        public const float YarnCrossBlockRadius = 0.16f;
        private const int SampleSegments = 28;

        public static bool DoesUpperBlockLower(in YarnStrandData upper, in YarnStrandData lower)
        {
            if (upper.id == lower.id || upper.layerOrder <= lower.layerOrder)
            {
                return false;
            }

            if (Vector2.Distance(upper.startPos, lower.startPos) < CatOnCatBlockRadius ||
                Vector2.Distance(upper.startPos, lower.endPos) < CatOnCatBlockRadius ||
                Vector2.Distance(upper.endPos, lower.startPos) < CatOnCatBlockRadius ||
                Vector2.Distance(upper.endPos, lower.endPos) < CatOnCatBlockRadius)
            {
                return true;
            }

            var lowerPoly = new List<Vector2>(SampleSegments + 1);
            BezierUtility.SampleCurve(lower, SampleSegments, lowerPoly);

            if (BezierUtility.DistancePointToPolyline(upper.startPos, lowerPoly) < CatOnYarnBlockRadius ||
                BezierUtility.DistancePointToPolyline(upper.endPos, lowerPoly) < CatOnYarnBlockRadius)
            {
                return true;
            }

            var upperPoly = new List<Vector2>(SampleSegments + 1);
            BezierUtility.SampleCurve(upper, SampleSegments, upperPoly);

            return BezierUtility.PolylinesOverlap(upperPoly, lowerPoly, YarnCrossBlockRadius);
        }

        public struct BlockingHitInfo
        {
            public bool IsBlocked;
            public float InwardT;        // 0..0.5 travel distance from each end toward midpoint
            public int BlockerStrandId;
            public bool HitBlockerStartCat;
            public bool HitBlockerEndCat;
            public Vector2 ImpactPosition;
        }

        public static BlockingHitInfo FindFirstBlockingHit(
            int targetStrandId,
            IReadOnlyList<YarnStrandData> allStrands,
            HashSet<int> clearedIds)
        {
            YarnStrandData target = default;
            bool found = false;
            for (int i = 0; i < allStrands.Count; i++)
            {
                if (allStrands[i].id == targetStrandId)
                {
                    target = allStrands[i];
                    found = true;
                    break;
                }
            }

            if (!found || (clearedIds != null && clearedIds.Contains(targetStrandId)))
            {
                return default;
            }

            var activeBlockers = new List<(YarnStrandData strand, List<Vector2> poly)>();
            for (int i = 0; i < allStrands.Count; i++)
            {
                YarnStrandData other = allStrands[i];
                if (other.id == targetStrandId || other.layerOrder <= target.layerOrder) continue;
                if (clearedIds != null && clearedIds.Contains(other.id)) continue;

                var poly = new List<Vector2>(SampleSegments + 1);
                BezierUtility.SampleCurve(other, SampleSegments, poly);
                activeBlockers.Add((other, poly));
            }

            if (activeBlockers.Count == 0)
            {
                return default;
            }

            const int marchSteps = 32;
            Vector2 prevA = target.startPos;
            Vector2 prevB = target.endPos;

            for (int i = 0; i <= marchSteps; i++)
            {
                float inwardT = (i / (float)marchSteps) * 0.5f;
                Vector2 ptA = BezierUtility.Evaluate(target, inwardT);
                Vector2 ptB = BezierUtility.Evaluate(target, 1f - inwardT);

                // 1. Check blocking cat heads against both advancing cats
                for (int b = 0; b < activeBlockers.Count; b++)
                {
                    YarnStrandData other = activeBlockers[b].strand;
                    float dAStart = Vector2.Distance(ptA, other.startPos);
                    float dAEnd = Vector2.Distance(ptA, other.endPos);
                    float dBStart = Vector2.Distance(ptB, other.startPos);
                    float dBEnd = Vector2.Distance(ptB, other.endPos);

                    float minD = Mathf.Min(Mathf.Min(dAStart, dAEnd), Mathf.Min(dBStart, dBEnd));
                    if (minD < CatOnYarnBlockRadius)
                    {
                        bool hitStart = Mathf.Min(dAStart, dBStart) <= Mathf.Min(dAEnd, dBEnd);
                        float clampedT = Mathf.Clamp(inwardT, 0.09f, 0.44f);
                        return new BlockingHitInfo
                        {
                            IsBlocked = true,
                            InwardT = clampedT,
                            BlockerStrandId = other.id,
                            HitBlockerStartCat = hitStart,
                            HitBlockerEndCat = !hitStart,
                            ImpactPosition = hitStart ? other.startPos : other.endPos
                        };
                    }
                }

                // 2. Check yarn crossing collisions along both inward segments
                if (i > 0)
                {
                    for (int b = 0; b < activeBlockers.Count; b++)
                    {
                        List<Vector2> otherPoly = activeBlockers[b].poly;
                        for (int s = 0; s < otherPoly.Count - 1; s++)
                        {
                            bool hitA = BezierUtility.SegmentsIntersect(prevA, ptA, otherPoly[s], otherPoly[s + 1]) ||
                                        BezierUtility.DistancePointToSegment(ptA, otherPoly[s], otherPoly[s + 1]) < YarnCrossBlockRadius;
                            bool hitB = BezierUtility.SegmentsIntersect(prevB, ptB, otherPoly[s], otherPoly[s + 1]) ||
                                        BezierUtility.DistancePointToSegment(ptB, otherPoly[s], otherPoly[s + 1]) < YarnCrossBlockRadius;

                            if (hitA || hitB)
                            {
                                float clampedT = Mathf.Clamp(inwardT, 0.09f, 0.44f);
                                return new BlockingHitInfo
                                {
                                    IsBlocked = true,
                                    InwardT = clampedT,
                                    BlockerStrandId = activeBlockers[b].strand.id,
                                    HitBlockerStartCat = false,
                                    HitBlockerEndCat = false,
                                    ImpactPosition = hitA ? ptA : ptB
                                };
                            }
                        }
                    }
                }

                prevA = ptA;
                prevB = ptB;
            }

            // Fallback in case endpoint proximity triggered IsStrandBlocked
            for (int b = 0; b < activeBlockers.Count; b++)
            {
                if (DoesUpperBlockLower(activeBlockers[b].strand, target))
                {
                    float clampedT = 0.14f;
                    return new BlockingHitInfo
                    {
                        IsBlocked = true,
                        InwardT = clampedT,
                        BlockerStrandId = activeBlockers[b].strand.id,
                        HitBlockerStartCat = true,
                        HitBlockerEndCat = true,
                        ImpactPosition = BezierUtility.Evaluate(target, clampedT)
                    };
                }
            }

            return default;
        }

        public static bool IsStrandBlocked(
            int targetStrandId,
            IReadOnlyList<YarnStrandData> allStrands,
            HashSet<int> clearedIds,
            List<int> outBlockingIds = null)
        {
            outBlockingIds?.Clear();

            YarnStrandData target = default;
            bool found = false;
            for (int i = 0; i < allStrands.Count; i++)
            {
                if (allStrands[i].id == targetStrandId)
                {
                    target = allStrands[i];
                    found = true;
                    break;
                }
            }

            if (!found || (clearedIds != null && clearedIds.Contains(targetStrandId)))
            {
                return false;
            }

            bool blocked = false;
            for (int i = 0; i < allStrands.Count; i++)
            {
                YarnStrandData other = allStrands[i];
                if (other.id == targetStrandId) continue;
                if (clearedIds != null && clearedIds.Contains(other.id)) continue;

                if (DoesUpperBlockLower(other, target))
                {
                    blocked = true;
                    if (outBlockingIds == null) return true;
                    outBlockingIds.Add(other.id);
                }
            }

            return blocked;
        }

        public static int FindHintStrandId(IReadOnlyList<YarnStrandData> allStrands, HashSet<int> clearedIds)
        {
            int bestId = -1;
            int bestLayer = int.MinValue;

            for (int i = 0; i < allStrands.Count; i++)
            {
                YarnStrandData candidate = allStrands[i];
                if (clearedIds != null && clearedIds.Contains(candidate.id)) continue;

                if (!IsStrandBlocked(candidate.id, allStrands, clearedIds))
                {
                    if (candidate.layerOrder > bestLayer)
                    {
                        bestLayer = candidate.layerOrder;
                        bestId = candidate.id;
                    }
                }
            }

            return bestId;
        }

        /// <summary>
        /// Greedily verifies that a level can be completely cleared without deadlocks.
        /// Since removing any unblocked strand only reduces constraints on remaining strands,
        /// greedy clearing is both necessary and sufficient for solvability.
        /// </summary>
        public static bool IsLevelSolvable(LevelData level, List<int> outSolutionOrder = null)
        {
            outSolutionOrder?.Clear();
            if (level == null || level.strands == null || level.strands.Count == 0)
            {
                return false;
            }

            var cleared = new HashSet<int>();
            while (cleared.Count < level.strands.Count)
            {
                int nextId = FindHintStrandId(level.strands, cleared);
                if (nextId < 0)
                {
                    return false;
                }

                cleared.Add(nextId);
                outSolutionOrder?.Add(nextId);
            }

            return true;
        }
    }
}
