using System.Collections.Generic;
using UnityEngine;
using UntangleCat.Data;

namespace UntangleCat.Core
{
    /// <summary>
    /// Math helpers for quadratic Bezier yarn curves, sampling, distances, and intersections.
    /// </summary>
    public static class BezierUtility
    {
        public static Vector2 Evaluate(Vector2 p0, Vector2 p1, Vector2 p2, float t)
        {
            float u = 1f - t;
            return (u * u) * p0 + (2f * u * t) * p1 + (t * t) * p2;
        }

        public static Vector2 Evaluate(in YarnStrandData strand, float t)
        {
            if (strand.HasPath)
            {
                return EvaluatePath(strand.path, t);
            }
            return Evaluate(strand.startPos, strand.controlPos, strand.endPos, t);
        }

        public static Vector2 EvaluateTangent(Vector2 p0, Vector2 p1, Vector2 p2, float t)
        {
            float u = 1f - t;
            Vector2 d = 2f * u * (p1 - p0) + 2f * t * (p2 - p1);
            return d.sqrMagnitude > 0.00001f ? d.normalized : (p2 - p0).normalized;
        }

        public static Vector2 EvaluateTangent(in YarnStrandData strand, float t)
        {
            if (strand.HasPath)
            {
                return EvaluatePathTangent(strand.path, t, strand.startPos, strand.endPos);
            }
            return EvaluateTangent(strand.startPos, strand.controlPos, strand.endPos, t);
        }

        public static void SampleCurve(in YarnStrandData strand, int segmentCount, List<Vector2> output)
        {
            output.Clear();
            if (strand.HasPath)
            {
                output.AddRange(strand.path);
                return;
            }

            int steps = Mathf.Max(2, segmentCount);
            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                output.Add(Evaluate(strand.startPos, strand.controlPos, strand.endPos, t));
            }
        }

        public static void SampleSubCurve(
            in YarnStrandData strand,
            float tStart,
            float tEnd,
            int segmentCount,
            List<Vector3> output,
            float zOffset = 0f)
        {
            output.Clear();
            int steps = Mathf.Max(2, segmentCount);
            for (int i = 0; i <= steps; i++)
            {
                float frac = (float)i / steps;
                float t = Mathf.Lerp(tStart, tEnd, frac);
                Vector2 pt = Evaluate(strand.startPos, strand.controlPos, strand.endPos, t);
                output.Add(new Vector3(pt.x, pt.y, zOffset));
            }
        }

        public static float EstimateLength(in YarnStrandData strand, int steps = 24)
        {
            float length = 0f;
            if (strand.HasPath)
            {
                Vector2[] pts = strand.path;
                for (int i = 1; i < pts.Length; i++)
                {
                    length += Vector2.Distance(pts[i - 1], pts[i]);
                }
                return length;
            }

            Vector2 prev = strand.startPos;
            for (int i = 1; i <= steps; i++)
            {
                Vector2 curr = Evaluate(strand, (float)i / steps);
                length += Vector2.Distance(prev, curr);
                prev = curr;
            }
            return length;
        }

        private static Vector2 EvaluatePath(Vector2[] path, float t)
        {
            int last = path.Length - 1;
            float f = Mathf.Clamp01(t) * last;
            int idx = Mathf.Min(last - 1, Mathf.FloorToInt(f));
            float frac = f - idx;
            return Vector2.Lerp(path[idx], path[idx + 1], frac);
        }

        private static Vector2 EvaluatePathTangent(Vector2[] path, float t, Vector2 fallbackStart, Vector2 fallbackEnd)
        {
            int last = path.Length - 1;
            float f = Mathf.Clamp01(t) * last;
            int idx = Mathf.Min(last - 1, Mathf.FloorToInt(f));
            Vector2 d = path[idx + 1] - path[idx];
            if (d.sqrMagnitude > 1e-8f) return d.normalized;

            for (int offset = 1; offset <= last; offset++)
            {
                if (idx + 1 + offset <= last)
                {
                    d = path[idx + 1 + offset] - path[idx + offset];
                    if (d.sqrMagnitude > 1e-8f) return d.normalized;
                }
                if (idx - offset >= 0)
                {
                    d = path[idx + 1 - offset] - path[idx - offset];
                    if (d.sqrMagnitude > 1e-8f) return d.normalized;
                }
            }

            Vector2 span = fallbackEnd - fallbackStart;
            return span.sqrMagnitude > 1e-8f ? span.normalized : Vector2.right;
        }

        public static float DistancePointToSegmentSq(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-8f)
            {
                return (p - a).sqrMagnitude;
            }
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            Vector2 proj = a + ab * t;
            return (p - proj).sqrMagnitude;
        }

        public static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            return Mathf.Sqrt(DistancePointToSegmentSq(p, a, b));
        }

        public static float DistancePointToPolylineSq(Vector2 p, IReadOnlyList<Vector2> poly)
        {
            float minSq = float.MaxValue;
            int last = poly.Count - 1;
            for (int i = 0; i < last; i++)
            {
                float dSq = DistancePointToSegmentSq(p, poly[i], poly[i + 1]);
                if (dSq < minSq) minSq = dSq;
            }
            return minSq;
        }

        public static float DistancePointToPolyline(Vector2 p, IReadOnlyList<Vector2> poly)
        {
            return Mathf.Sqrt(DistancePointToPolylineSq(p, poly));
        }

        public static bool SegmentsIntersect(Vector2 a1, Vector2 a2, Vector2 b1, Vector2 b2)
        {
            float d1 = Cross(b2 - b1, a1 - b1);
            float d2 = Cross(b2 - b1, a2 - b1);
            float d3 = Cross(a2 - a1, b1 - a1);
            float d4 = Cross(a2 - a1, b2 - a1);

            if (((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) &&
                ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f)))
            {
                return true;
            }

            const float eps = 1e-4f;
            if (Mathf.Abs(d1) < eps && OnSegment(b1, b2, a1)) return true;
            if (Mathf.Abs(d2) < eps && OnSegment(b1, b2, a2)) return true;
            if (Mathf.Abs(d3) < eps && OnSegment(a1, a2, b1)) return true;
            if (Mathf.Abs(d4) < eps && OnSegment(a1, a2, b2)) return true;

            return false;
        }

        public static bool TryFindSegmentCrossing(Vector2 a1, Vector2 a2, Vector2 b1, Vector2 b2, out Vector2 intersection)
        {
            if (!SegmentsIntersect(a1, a2, b1, b2))
            {
                intersection = default;
                return false;
            }

            Vector2 r = a2 - a1;
            Vector2 s = b2 - b1;
            float denom = Cross(r, s);
            if (Mathf.Abs(denom) > 1e-6f)
            {
                float t = Mathf.Clamp01(Cross(b1 - a1, s) / denom);
                intersection = a1 + r * t;
            }
            else
            {
                intersection = (a1 + a2 + b1 + b2) * 0.25f;
            }
            return true;
        }

        public static bool TryFindFirstPolylineCrossing(IReadOnlyList<Vector2> polyA, IReadOnlyList<Vector2> polyB, out Vector2 intersection)
        {
            for (int i = 0; i < polyA.Count - 1; i++)
            {
                Vector2 a1 = polyA[i];
                Vector2 a2 = polyA[i + 1];
                for (int j = 0; j < polyB.Count - 1; j++)
                {
                    if (TryFindSegmentCrossing(a1, a2, polyB[j], polyB[j + 1], out intersection))
                    {
                        return true;
                    }
                }
            }
            intersection = default;
            return false;
        }

        public static bool PolylinesOverlap(IReadOnlyList<Vector2> polyA, IReadOnlyList<Vector2> polyB, float overlapThreshold)
        {
            float threshSq = overlapThreshold * overlapThreshold;
            for (int i = 0; i < polyA.Count - 1; i++)
            {
                Vector2 a1 = polyA[i];
                Vector2 a2 = polyA[i + 1];

                for (int j = 0; j < polyB.Count - 1; j++)
                {
                    Vector2 b1 = polyB[j];
                    Vector2 b2 = polyB[j + 1];

                    if (SegmentsIntersect(a1, a2, b1, b2))
                    {
                        return true;
                    }

                    if (overlapThreshold > 0f)
                    {
                        if (DistancePointToSegmentSq(a1, b1, b2) < threshSq ||
                            DistancePointToSegmentSq(b1, a1, a2) < threshSq)
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static bool OnSegment(Vector2 a, Vector2 b, Vector2 p)
        {
            return p.x <= Mathf.Max(a.x, b.x) + 1e-4f && p.x >= Mathf.Min(a.x, b.x) - 1e-4f &&
                   p.y <= Mathf.Max(a.y, b.y) + 1e-4f && p.y >= Mathf.Min(a.y, b.y) - 1e-4f;
        }

        /// <summary>
        /// Shared board bounds calculation for runtime camera, tabletop carpet, Game Preview, and Level Editor.
        /// Encapsulates all strands and optional fixed Free-Shape board dimensions around origin.
        /// </summary>
        public static void ComputeBoardExtents(
            LevelData level,
            out Vector2 center,
            out Vector2 size,
            float gridStep = 0.80f,
            float defaultFreeWidth = 4.8f,
            float defaultFreeHeight = 6.8f,
            bool includeFixedFrame = true)
        {
            if (level == null)
            {
                center = Vector2.zero;
                size = new Vector2(defaultFreeWidth, defaultFreeHeight);
                return;
            }

            bool hasFixedFrame = includeFixedFrame && level.freePlacement && level.boardWidth > 0.01f && level.boardHeight > 0.01f;
            float minX = 0f, maxX = 0f, minY = 0f, maxY = 0f;
            bool hasBounds = false;

            if (hasFixedFrame)
            {
                float hw = level.boardWidth * 0.5f;
                float hh = level.boardHeight * 0.5f;
                minX = -hw;
                maxX = hw;
                minY = -hh;
                maxY = hh;
                hasBounds = true;
            }

            if (level.strands != null && level.strands.Count > 0)
            {
                for (int i = 0; i < level.strands.Count; i++)
                {
                    YarnStrandData s = level.strands[i];
                    if (s.HasPath)
                    {
                        for (int p = 0; p < s.path.Length; p++)
                        {
                            EncapsulatePoint(s.path[p], ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                        }
                    }
                    else
                    {
                        EncapsulatePoint(s.startPos, ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                        EncapsulatePoint(s.endPos, ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                        EncapsulatePoint(Evaluate(s, 0.25f), ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                        EncapsulatePoint(Evaluate(s, 0.50f), ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                        EncapsulatePoint(Evaluate(s, 0.75f), ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                    }
                }
            }

            if (!hasBounds)
            {
                center = Vector2.zero;
                if (level.freePlacement)
                {
                    size = new Vector2(defaultFreeWidth, defaultFreeHeight);
                }
                else
                {
                    float w = Mathf.Max(2f, (Mathf.Max(3, level.gridCols) - 1) * gridStep);
                    float h = Mathf.Max(2f, (Mathf.Max(3, level.gridRows) - 1) * gridStep);
                    size = new Vector2(w, h);
                }
                return;
            }

            center = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            size = new Vector2(Mathf.Max(0.1f, maxX - minX), Mathf.Max(0.1f, maxY - minY));
        }

        private static void EncapsulatePoint(Vector2 pt, ref float minX, ref float maxX, ref float minY, ref float maxY, ref bool hasBounds)
        {
            if (!hasBounds)
            {
                minX = maxX = pt.x;
                minY = maxY = pt.y;
                hasBounds = true;
                return;
            }
            if (pt.x < minX) minX = pt.x;
            if (pt.x > maxX) maxX = pt.x;
            if (pt.y < minY) minY = pt.y;
            if (pt.y > maxY) maxY = pt.y;
        }
    }

    /// <summary>
    /// Builds anti-bowtie ribbon geometry with smooth round joins at sharp bends,
    /// shared by runtime YarnView and editor Game Preview.
    /// </summary>
    public static class YarnRibbonBuilder
    {
        private static readonly List<Vector2> RawPts = new List<Vector2>(256);
        private static readonly List<Vector2> CleanPts = new List<Vector2>(256);
        private static readonly List<float> ArcLengths = new List<float>(256);

        public static void BuildRibbon(
            in YarnStrandData strand,
            float tStart,
            float tEnd,
            int curveSegments,
            float halfWidth,
            float shadowOffsetX,
            float shadowOffsetY,
            List<Vector3> verts,
            List<Vector2> uvs,
            List<int> tris,
            List<Vector3> shadowPoints)
        {
            verts.Clear();
            uvs.Clear();
            tris.Clear();
            shadowPoints.Clear();

            float clampedStart = Mathf.Clamp01(tStart);
            float clampedEnd = Mathf.Clamp01(tEnd);
            if (clampedEnd - clampedStart < 0.005f) return;

            ExtractVisualPoints(strand, clampedStart, clampedEnd, curveSegments, halfWidth, CleanPts);
            int m = CleanPts.Count;
            if (m < 2) return;

            ArcLengths.Clear();
            ArcLengths.Add(0f);
            shadowPoints.Add(new Vector3(CleanPts[0].x + shadowOffsetX, CleanPts[0].y + shadowOffsetY, 0f));
            for (int i = 1; i < m; i++)
            {
                float seg = Vector2.Distance(CleanPts[i - 1], CleanPts[i]);
                ArcLengths.Add(ArcLengths[i - 1] + seg);
                shadowPoints.Add(new Vector3(CleanPts[i].x + shadowOffsetX, CleanPts[i].y + shadowOffsetY, 0f));
            }

            Vector2 d0 = (CleanPts[1] - CleanPts[0]).normalized;
            Vector2 n0 = new Vector2(-d0.y, d0.x);
            int prevSlice = AddSlice(verts, uvs, CleanPts[0] + n0 * halfWidth, CleanPts[0], CleanPts[0] - n0 * halfWidth, ArcLengths[0]);

            for (int i = 1; i < m - 1; i++)
            {
                Vector2 vInSeg = CleanPts[i] - CleanPts[i - 1];
                Vector2 vOutSeg = CleanPts[i + 1] - CleanPts[i];
                float lenIn = vInSeg.magnitude;
                float lenOut = vOutSeg.magnitude;
                if (lenIn < 1e-5f || lenOut < 1e-5f) continue;

                Vector2 dIn = vInSeg / lenIn;
                Vector2 dOut = vOutSeg / lenOut;
                Vector2 nIn = new Vector2(-dIn.y, dIn.x);
                Vector2 nOut = new Vector2(-dOut.y, dOut.x);
                float dot = Vector2.Dot(dIn, dOut);

                if (dot >= 0.965f)
                {
                    Vector2 nSum = nIn + nOut;
                    Vector2 nAvg = nSum.sqrMagnitude > 1e-6f ? nSum.normalized : nIn;
                    float miter = 1f / Mathf.Max(0.75f, Vector2.Dot(nAvg, nIn));
                    float w = halfWidth * miter;
                    int nextSlice = AddSlice(verts, uvs, CleanPts[i] + nAvg * w, CleanPts[i], CleanPts[i] - nAvg * w, ArcLengths[i]);
                    ConnectSlices(tris, prevSlice, nextSlice);
                    prevSlice = nextSlice;
                }
                else
                {
                    float cross = dIn.x * dOut.y - dIn.y * dOut.x;
                    bool leftTurn = cross >= 0f;

                    Vector2 innerDirIn = leftTurn ? nIn : -nIn;
                    Vector2 innerDirOut = leftTurn ? nOut : -nOut;
                    Vector2 bSum = innerDirIn + innerDirOut;
                    Vector2 bDir = bSum.sqrMagnitude > 1e-6f ? bSum.normalized : innerDirIn;
                    float denom = Mathf.Max(0.58f, Vector2.Dot(bDir, innerDirIn));
                    // Never shrink innerDist below ~halfWidth (collapsing it pulls uv.y=0/1 white halo inward as a cutout notch)
                    float innerDist = Mathf.Clamp(halfWidth / denom, halfWidth * 0.96f, halfWidth * 1.28f);
                    Vector2 innerPt = CleanPts[i] + bDir * innerDist;

                    Vector2 outerStartDir = -innerDirIn;
                    Vector2 outerEndDir = -innerDirOut;
                    Vector2 outerInPt = CleanPts[i] + outerStartDir * halfWidth;
                    Vector2 outerOutPt = CleanPts[i] + outerEndDir * halfWidth;

                    int endSlice = leftTurn
                        ? AddSlice(verts, uvs, innerPt, CleanPts[i], outerInPt, ArcLengths[i])
                        : AddSlice(verts, uvs, outerInPt, CleanPts[i], innerPt, ArcLengths[i]);
                    ConnectSlices(tris, prevSlice, endSlice);

                    // Sweep smooth circular join around the outer side of the bend
                    int centerVert = endSlice + 1;
                    float outerUvY = leftTurn ? 0f : 1f;
                    float signedAngle = Vector2.SignedAngle(outerStartDir, outerEndDir);
                    int fanSteps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(signedAngle) / 20f), 2, 9);
                    int prevOuterVert = leftTurn ? (endSlice + 2) : (endSlice + 0);

                    for (int s = 1; s < fanSteps; s++)
                    {
                        float angRad = signedAngle * ((float)s / fanSteps) * Mathf.Deg2Rad;
                        Vector2 dir = Rotate2D(outerStartDir, angRad);
                        Vector2 pt = CleanPts[i] + dir * halfWidth;
                        int nextVert = verts.Count;
                        verts.Add(new Vector3(pt.x, pt.y, 0f));
                        uvs.Add(new Vector2(ArcLengths[i], outerUvY));

                        tris.Add(centerVert);
                        tris.Add(prevOuterVert);
                        tris.Add(nextVert);
                        prevOuterVert = nextVert;
                    }

                    int outStartSlice = leftTurn
                        ? AddSlice(verts, uvs, innerPt, CleanPts[i], outerOutPt, ArcLengths[i])
                        : AddSlice(verts, uvs, outerOutPt, CleanPts[i], innerPt, ArcLengths[i]);
                    int outOuterVert = leftTurn ? (outStartSlice + 2) : (outStartSlice + 0);

                    tris.Add(centerVert);
                    tris.Add(prevOuterVert);
                    tris.Add(outOuterVert);

                    prevSlice = outStartSlice;
                }
            }

            Vector2 dLast = (CleanPts[m - 1] - CleanPts[m - 2]).normalized;
            Vector2 nLast = new Vector2(-dLast.y, dLast.x);
            int lastSlice = AddSlice(verts, uvs, CleanPts[m - 1] + nLast * halfWidth, CleanPts[m - 1], CleanPts[m - 1] - nLast * halfWidth, ArcLengths[m - 1]);
            ConnectSlices(tris, prevSlice, lastSlice);
        }

        private static void ExtractVisualPoints(in YarnStrandData strand, float tStart, float tEnd, int curveSegments, float halfWidth, List<Vector2> outPts)
        {
            outPts.Clear();
            RawPts.Clear();

            if (strand.HasPath)
            {
                Vector2[] path = strand.path;
                int lastIdx = path.Length - 1;
                float fStart = tStart * lastIdx;
                float fEnd = tEnd * lastIdx;

                RawPts.Add(BezierUtility.Evaluate(strand, tStart));
                int firstInt = Mathf.FloorToInt(fStart) + 1;
                int lastInt = Mathf.CeilToInt(fEnd) - 1;
                for (int i = firstInt; i <= lastInt; i++)
                {
                    if (i > 0 && i < lastIdx)
                    {
                        Vector2 p = path[i];
                        if (Vector2.Distance(RawPts[RawPts.Count - 1], p) > 1e-4f)
                        {
                            RawPts.Add(p);
                        }
                    }
                }
                Vector2 endPt = BezierUtility.Evaluate(strand, tEnd);
                if (Vector2.Distance(RawPts[RawPts.Count - 1], endPt) > 1e-4f)
                {
                    RawPts.Add(endPt);
                }

                if (RawPts.Count <= 2)
                {
                    outPts.AddRange(RawPts);
                    return;
                }

                // Collapse tiny needle reversals (< ~0.85x halfWidth) so extreme hairpin noise doesn't twist ribbon quads
                float minNeedleSpan = Mathf.Max(0.01f, halfWidth * 0.85f);
                outPts.Add(RawPts[0]);
                for (int i = 1; i < RawPts.Count - 1; i++)
                {
                    Vector2 prev = outPts[outPts.Count - 1];
                    Vector2 curr = RawPts[i];
                    Vector2 next = RawPts[i + 1];

                    float d1 = Vector2.Distance(prev, curr);
                    if (d1 < 0.002f) continue;

                    float d2 = Vector2.Distance(curr, next);
                    if (d1 < minNeedleSpan && d2 < minNeedleSpan)
                    {
                        Vector2 a = (curr - prev).normalized;
                        Vector2 b = (next - curr).normalized;
                        if (Vector2.Dot(a, b) < -0.25f)
                        {
                            outPts[outPts.Count - 1] = (prev + curr) * 0.5f;
                            continue;
                        }
                    }
                    outPts.Add(curr);
                }
                Vector2 finalPt = RawPts[RawPts.Count - 1];
                if (Vector2.Distance(outPts[outPts.Count - 1], finalPt) < 1e-4f && outPts.Count > 1)
                {
                    outPts[outPts.Count - 1] = finalPt;
                }
                else
                {
                    outPts.Add(finalPt);
                }
            }
            else
            {
                float span = tEnd - tStart;
                int steps = Mathf.Max(8, Mathf.CeilToInt(curveSegments * span));
                for (int i = 0; i <= steps; i++)
                {
                    float t = Mathf.Lerp(tStart, tEnd, (float)i / steps);
                    outPts.Add(BezierUtility.Evaluate(strand, t));
                }
            }
        }

        private static int AddSlice(List<Vector3> verts, List<Vector2> uvs, Vector2 left, Vector2 center, Vector2 right, float arc)
        {
            int idx = verts.Count;
            verts.Add(new Vector3(left.x, left.y, 0f));
            verts.Add(new Vector3(center.x, center.y, 0f));
            verts.Add(new Vector3(right.x, right.y, 0f));
            uvs.Add(new Vector2(arc, 1f));
            uvs.Add(new Vector2(arc, 0.5f));
            uvs.Add(new Vector2(arc, 0f));
            return idx;
        }

        private static void ConnectSlices(List<int> tris, int prev, int next)
        {
            tris.Add(prev + 0);
            tris.Add(next + 0);
            tris.Add(prev + 1);

            tris.Add(prev + 1);
            tris.Add(next + 0);
            tris.Add(next + 1);

            tris.Add(prev + 1);
            tris.Add(next + 1);
            tris.Add(prev + 2);

            tris.Add(prev + 2);
            tris.Add(next + 1);
            tris.Add(next + 2);
        }

        private static Vector2 Rotate2D(Vector2 v, float radians)
        {
            float c = Mathf.Cos(radians);
            float s = Mathf.Sin(radians);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }
    }
}
