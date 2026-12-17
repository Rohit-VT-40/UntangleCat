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
    }
}
