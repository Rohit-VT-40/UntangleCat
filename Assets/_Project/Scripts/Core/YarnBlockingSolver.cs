using System.Collections.Generic;
using UnityEngine;
using UntangleCat.Data;

namespace UntangleCat.Core
{
    /// <summary>
    /// Determines whether a yarn strand is blocked by any other active cat node overlapping its path or ends,
    /// ignoring pure yarn-on-yarn crossings, provides hint candidates, and validates full-level solvability.
    /// </summary>
    public static class BlockingSolver
    {
        public const float CatVisualRadius = 0.26f;
        public const float YarnHalfWidth = 0.098f;
        public const float CatOnYarnBlockRadius = 0.48f;
        public const float CatOnCatBlockRadius = 0.50f;
        private const int SampleSegments = 28;

        public static bool DoesUpperBlockLower(in YarnStrandData otherCatOwner, in YarnStrandData target)
        {
            if (otherCatOwner.id == target.id)
            {
                return false;
            }

            if (Vector2.Distance(otherCatOwner.startPos, target.startPos) < CatOnCatBlockRadius ||
                Vector2.Distance(otherCatOwner.startPos, target.endPos) < CatOnCatBlockRadius ||
                Vector2.Distance(otherCatOwner.endPos, target.startPos) < CatOnCatBlockRadius ||
                Vector2.Distance(otherCatOwner.endPos, target.endPos) < CatOnCatBlockRadius)
            {
                return true;
            }

            var targetPoly = new List<Vector2>(SampleSegments + 1);
            BezierUtility.SampleCurve(target, SampleSegments, targetPoly);

            return BezierUtility.DistancePointToPolyline(otherCatOwner.startPos, targetPoly) < CatOnYarnBlockRadius ||
                   BezierUtility.DistancePointToPolyline(otherCatOwner.endPos, targetPoly) < CatOnYarnBlockRadius;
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

            // Collect all active other strands so any overlapping cat face blocks regardless of layer order;
            // pure yarn-on-yarn crossings are ignored.
            var activeBlockers = new List<YarnStrandData>();
            for (int i = 0; i < allStrands.Count; i++)
            {
                YarnStrandData other = allStrands[i];
                if (other.id == targetStrandId) continue;
                if (clearedIds != null && clearedIds.Contains(other.id)) continue;
                activeBlockers.Add(other);
            }

            if (activeBlockers.Count == 0)
            {
                return default;
            }

            const int marchSteps = 40;
            for (int i = 0; i <= marchSteps; i++)
            {
                float inwardT = (i / (float)marchSteps) * 0.5f;
                Vector2 ptA = BezierUtility.Evaluate(target, inwardT);
                Vector2 ptB = BezierUtility.Evaluate(target, 1f - inwardT);

                for (int b = 0; b < activeBlockers.Count; b++)
                {
                    YarnStrandData other = activeBlockers[b];
                    float dAStart = Vector2.Distance(ptA, other.startPos);
                    float dAEnd = Vector2.Distance(ptA, other.endPos);
                    float dBStart = Vector2.Distance(ptB, other.startPos);
                    float dBEnd = Vector2.Distance(ptB, other.endPos);

                    float minD = Mathf.Min(Mathf.Min(dAStart, dAEnd), Mathf.Min(dBStart, dBEnd));
                    if (minD < CatOnCatBlockRadius)
                    {
                        bool hitStart = Mathf.Min(dAStart, dBStart) <= Mathf.Min(dAEnd, dBEnd);
                        float clampedT = Mathf.Clamp(inwardT, 0.08f, 0.44f);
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
            }

            // Fallback in case endpoint/polyline proximity triggered DoesUpperBlockLower between march steps
            for (int b = 0; b < activeBlockers.Count; b++)
            {
                YarnStrandData other = activeBlockers[b];
                if (DoesUpperBlockLower(other, target))
                {
                    var targetPoly = new List<Vector2>(SampleSegments + 1);
                    BezierUtility.SampleCurve(target, SampleSegments, targetPoly);
                    bool hitStart = BezierUtility.DistancePointToPolyline(other.startPos, targetPoly) <=
                                    BezierUtility.DistancePointToPolyline(other.endPos, targetPoly);
                    float clampedT = 0.14f;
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
