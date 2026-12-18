using System.Collections.Generic;
using UnityEngine;
using UntangleCat.Data;

namespace UntangleCat.Core
{
    /// <summary>
    /// Determines whether a yarn strand is blocked by any other active cat node overlapping its path or ends,
    /// or by an uncleared dependency lock, ignoring pure yarn-on-yarn crossings.
    /// Provides hint candidates and validates full-level solvability.
    /// </summary>
    public static class BlockingSolver
    {
        public const float CatVisualRadius = 0.26f;
        public const float YarnHalfWidth = 0.098f;
        public const float CatOnYarnBlockRadius = 0.48f;
        public const float CatOnCatBlockRadius = 0.50f;
        private const float CatOnYarnBlockRadiusSq = CatOnYarnBlockRadius * CatOnYarnBlockRadius;
        private const float CatOnCatBlockRadiusSq = CatOnCatBlockRadius * CatOnCatBlockRadius;
        private const int SampleSegments = 28;

        private static readonly List<Vector2> _polyBuffer = new List<Vector2>(SampleSegments + 1);
        private static readonly List<Vector2> _otherPolyBuffer = new List<Vector2>(SampleSegments + 1);
        private static readonly List<YarnStrandData> _activeBlockersBuffer = new List<YarnStrandData>(32);
        private static readonly List<List<Vector2>> _higherPolyPool = new List<List<Vector2>>(16);
        private static readonly List<(YarnStrandData strand, List<Vector2> poly)> _higherLayerBuffer = new List<(YarnStrandData, List<Vector2>)>(16);

        public static bool IsStrandLocked(in YarnStrandData strand, HashSet<int> clearedIds)
        {
            return strand.hasUnlockDependency && (clearedIds == null || !clearedIds.Contains(strand.unlockedBy));
        }

        public static int GetRemainingIceCount(in YarnStrandData strand, HashSet<int> clearedIds)
        {
            if (!strand.IsIceModifier) return 0;
            int clearedOtherCount = 0;
            if (clearedIds != null)
            {
                clearedOtherCount = clearedIds.Contains(strand.id) ? Mathf.Max(0, clearedIds.Count - 1) : clearedIds.Count;
            }
            return Mathf.Max(0, strand.iceCount - clearedOtherCount);
        }

        public static bool IsStrandFrozen(in YarnStrandData strand, HashSet<int> clearedIds)
        {
            return GetRemainingIceCount(strand, clearedIds) > 0;
        }

        public static bool DoesUpperBlockLower(
            in YarnStrandData otherCatOwner,
            in YarnStrandData target,
            float blockRadius = 0f,
            bool layerBlocking = false,
            bool upperLayerOnly = false)
        {
            if (otherCatOwner.id == target.id)
            {
                return false;
            }

            if (upperLayerOnly && otherCatOwner.layerOrder <= target.layerOrder)
            {
                return false;
            }

            if (blockRadius > 0f)
            {
                float rSq = blockRadius * blockRadius;
                BezierUtility.SampleCurve(target, SampleSegments, _polyBuffer);
                if (BezierUtility.DistancePointToPolylineSq(otherCatOwner.startPos, _polyBuffer) <= rSq ||
                    BezierUtility.DistancePointToPolylineSq(otherCatOwner.endPos, _polyBuffer) <= rSq)
                {
                    return true;
                }
            }
            else
            {
                if ((otherCatOwner.startPos - target.startPos).sqrMagnitude < CatOnCatBlockRadiusSq ||
                    (otherCatOwner.startPos - target.endPos).sqrMagnitude < CatOnCatBlockRadiusSq ||
                    (otherCatOwner.endPos - target.startPos).sqrMagnitude < CatOnCatBlockRadiusSq ||
                    (otherCatOwner.endPos - target.endPos).sqrMagnitude < CatOnCatBlockRadiusSq)
                {
                    return true;
                }

                BezierUtility.SampleCurve(target, SampleSegments, _polyBuffer);

                if (BezierUtility.DistancePointToPolylineSq(otherCatOwner.startPos, _polyBuffer) < CatOnYarnBlockRadiusSq ||
                    BezierUtility.DistancePointToPolylineSq(otherCatOwner.endPos, _polyBuffer) < CatOnYarnBlockRadiusSq)
                {
                    return true;
                }
            }

            if (layerBlocking && otherCatOwner.layerOrder > target.layerOrder)
            {
                BezierUtility.SampleCurve(otherCatOwner, SampleSegments, _otherPolyBuffer);
                return BezierUtility.PolylinesOverlap(_polyBuffer, _otherPolyBuffer, 0f);
            }

            return false;
        }

        public struct BlockingHitInfo
        {
            public bool IsBlocked;
            public bool IsLockedByDependency;
            public bool IsFrozenByIce;
            public bool IsBlockedByLayer;
            public int RemainingIceCount;
            public float InwardT;        // 0..0.5 travel distance from each end toward midpoint
            public int BlockerStrandId;
            public bool HitBlockerStartCat;
            public bool HitBlockerEndCat;
            public Vector2 ImpactPosition;
        }

        public static BlockingHitInfo FindFirstBlockingHit(
            int targetStrandId,
            IReadOnlyList<YarnStrandData> allStrands,
            HashSet<int> clearedIds,
            float blockRadius = 0f,
            HashSet<int> mergedIds = null,
            bool layerBlocking = false,
            bool upperLayerOnly = false)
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

            HashSet<int> modifierCleared = mergedIds ?? clearedIds;
            if (IsStrandLocked(target, modifierCleared))
            {
                Vector2 lockImpact = BezierUtility.Evaluate(target, 0.06f);
                for (int i = 0; i < allStrands.Count; i++)
                {
                    if (allStrands[i].id == target.unlockedBy)
                    {
                        lockImpact = allStrands[i].startPos;
                        break;
                    }
                }
                return new BlockingHitInfo
                {
                    IsBlocked = true,
                    IsLockedByDependency = true,
                    InwardT = 0.06f,
                    BlockerStrandId = target.unlockedBy,
                    HitBlockerStartCat = true,
                    HitBlockerEndCat = true,
                    ImpactPosition = lockImpact
                };
            }

            int remainingIce = GetRemainingIceCount(target, modifierCleared);
            if (remainingIce > 0)
            {
                return new BlockingHitInfo
                {
                    IsBlocked = true,
                    IsFrozenByIce = true,
                    RemainingIceCount = remainingIce,
                    InwardT = 0.05f,
                    BlockerStrandId = -1,
                    ImpactPosition = BezierUtility.Evaluate(target, 0.05f)
                };
            }

            // Collect all active other strands so any overlapping cat face blocks regardless of layer order;
            // pure yarn-on-yarn crossings are ignored.
            _activeBlockersBuffer.Clear();
            _higherLayerBuffer.Clear();
            for (int i = 0; i < allStrands.Count; i++)
            {
                YarnStrandData other = allStrands[i];
                if (other.id == targetStrandId) continue;
                if (clearedIds != null && clearedIds.Contains(other.id)) continue;
                if (upperLayerOnly && other.layerOrder <= target.layerOrder) continue;
                _activeBlockersBuffer.Add(other);

                if (layerBlocking && other.layerOrder > target.layerOrder)
                {
                    int poolIdx = _higherLayerBuffer.Count;
                    while (_higherPolyPool.Count <= poolIdx) _higherPolyPool.Add(new List<Vector2>(SampleSegments + 1));
                    List<Vector2> poly = _higherPolyPool[poolIdx];
                    BezierUtility.SampleCurve(other, SampleSegments, poly);
                    _higherLayerBuffer.Add((other, poly));
                }
            }

            if (_activeBlockersBuffer.Count == 0)
            {
                return default;
            }

            float hitRadiusSq = blockRadius > 0f ? blockRadius * blockRadius : CatOnCatBlockRadiusSq;
            int marchSteps = target.HasPath ? Mathf.Clamp(target.path.Length, 40, 180) : 40;
            Vector2 prevA = target.startPos;
            Vector2 prevB = target.endPos;

            for (int i = 0; i <= marchSteps; i++)
            {
                float inwardT = (i / (float)marchSteps) * 0.5f;
                Vector2 ptA = BezierUtility.Evaluate(target, inwardT);
                Vector2 ptB = BezierUtility.Evaluate(target, 1f - inwardT);

                for (int b = 0; b < _activeBlockersBuffer.Count; b++)
                {
                    YarnStrandData other = _activeBlockersBuffer[b];
                    float dAStartSq = (ptA - other.startPos).sqrMagnitude;
                    float dAEndSq = (ptA - other.endPos).sqrMagnitude;
                    float dBStartSq = (ptB - other.startPos).sqrMagnitude;
                    float dBEndSq = (ptB - other.endPos).sqrMagnitude;

                    float minStartSq = dAStartSq < dBStartSq ? dAStartSq : dBStartSq;
                    float minEndSq = dAEndSq < dBEndSq ? dAEndSq : dBEndSq;
                    float minDSq = minStartSq < minEndSq ? minStartSq : minEndSq;
                    if (blockRadius > 0f ? minDSq <= hitRadiusSq : minDSq < hitRadiusSq)
                    {
                        bool hitStart = minStartSq <= minEndSq;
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

                if (i > 0 && _higherLayerBuffer.Count > 0)
                {
                    for (int h = 0; h < _higherLayerBuffer.Count; h++)
                    {
                        List<Vector2> higherPoly = _higherLayerBuffer[h].poly;
                        if (TrySegmentCrossesPolyline(prevA, ptA, higherPoly, out Vector2 crossPt) ||
                            TrySegmentCrossesPolyline(prevB, ptB, higherPoly, out crossPt))
                        {
                            return new BlockingHitInfo
                            {
                                IsBlocked = true,
                                IsBlockedByLayer = true,
                                InwardT = Mathf.Clamp(inwardT, 0.08f, 0.44f),
                                BlockerStrandId = _higherLayerBuffer[h].strand.id,
                                ImpactPosition = crossPt
                            };
                        }
                    }
                }

                prevA = ptA;
                prevB = ptB;
            }

            // Fallback in case endpoint/polyline proximity or sharp crossing fell between march steps
            for (int b = 0; b < _activeBlockersBuffer.Count; b++)
            {
                YarnStrandData other = _activeBlockersBuffer[b];
                if (DoesUpperBlockLower(other, target, blockRadius, layerBlocking, upperLayerOnly))
                {
                    BezierUtility.SampleCurve(target, SampleSegments, _polyBuffer);
                    bool catBlocked = blockRadius > 0f
                        ? (BezierUtility.DistancePointToPolylineSq(other.startPos, _polyBuffer) <= hitRadiusSq ||
                           BezierUtility.DistancePointToPolylineSq(other.endPos, _polyBuffer) <= hitRadiusSq)
                        : (DoesUpperBlockLower(other, target, 0f, false));
                    if (catBlocked)
                    {
                        bool hitStart = BezierUtility.DistancePointToPolylineSq(other.startPos, _polyBuffer) <=
                                        BezierUtility.DistancePointToPolylineSq(other.endPos, _polyBuffer);
                        return new BlockingHitInfo
                        {
                            IsBlocked = true,
                            InwardT = 0.14f,
                            BlockerStrandId = other.id,
                            HitBlockerStartCat = hitStart,
                            HitBlockerEndCat = !hitStart,
                            ImpactPosition = hitStart ? other.startPos : other.endPos
                        };
                    }

                    BezierUtility.SampleCurve(other, SampleSegments, _otherPolyBuffer);
                    BezierUtility.TryFindFirstPolylineCrossing(_polyBuffer, _otherPolyBuffer, out Vector2 fallbackCross);
                    return new BlockingHitInfo
                    {
                        IsBlocked = true,
                        IsBlockedByLayer = true,
                        InwardT = 0.22f,
                        BlockerStrandId = other.id,
                        ImpactPosition = fallbackCross
                    };
                }
            }

            return default;
        }

        private static bool TrySegmentCrossesPolyline(Vector2 segA, Vector2 segB, List<Vector2> poly, out Vector2 crossing)
        {
            for (int j = 0; j < poly.Count - 1; j++)
            {
                if (BezierUtility.TryFindSegmentCrossing(segA, segB, poly[j], poly[j + 1], out crossing))
                {
                    return true;
                }
            }
            crossing = default;
            return false;
        }

        public static bool IsStrandBlocked(
            int targetStrandId,
            IReadOnlyList<YarnStrandData> allStrands,
            HashSet<int> clearedIds,
            List<int> outBlockingIds = null,
            float blockRadius = 0f,
            bool layerBlocking = false,
            bool upperLayerOnly = false)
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
            if (IsStrandLocked(target, clearedIds))
            {
                blocked = true;
                if (outBlockingIds == null) return true;
                outBlockingIds.Add(target.unlockedBy);
            }

            if (IsStrandFrozen(target, clearedIds))
            {
                blocked = true;
                if (outBlockingIds == null) return true;
            }

            for (int i = 0; i < allStrands.Count; i++)
            {
                YarnStrandData other = allStrands[i];
                if (other.id == targetStrandId) continue;
                if (clearedIds != null && clearedIds.Contains(other.id)) continue;

                if (DoesUpperBlockLower(other, target, blockRadius, layerBlocking, upperLayerOnly))
                {
                    blocked = true;
                    if (outBlockingIds == null) return true;
                    if (!outBlockingIds.Contains(other.id))
                    {
                        outBlockingIds.Add(other.id);
                    }
                }
            }

            return blocked;
        }

        public static int FindHintStrandId(
            IReadOnlyList<YarnStrandData> allStrands,
            HashSet<int> clearedIds,
            float blockRadius = 0f,
            bool layerBlocking = false,
            bool upperLayerOnly = false)
        {
            int bestId = -1;
            int bestLayer = int.MinValue;

            for (int i = 0; i < allStrands.Count; i++)
            {
                YarnStrandData candidate = allStrands[i];
                if (clearedIds != null && clearedIds.Contains(candidate.id)) continue;

                if (!IsStrandBlocked(candidate.id, allStrands, clearedIds, null, blockRadius, layerBlocking, upperLayerOnly))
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
                int nextId = FindHintStrandId(level.strands, cleared, level.blockRadius, level.layerBlocking, level.upperLayerOnlyBlocking);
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
