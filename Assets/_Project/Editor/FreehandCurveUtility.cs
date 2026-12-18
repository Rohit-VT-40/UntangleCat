using System.Collections.Generic;
using UnityEngine;

namespace UntangleCat.Editor
{
    /// <summary>
    /// Smoothing, resampling, and centripetal Catmull-Rom spline fitting for freehand
    /// and poly-curve strands in the Level Editor.
    /// </summary>
    public static class FreehandCurveUtility
    {
        public const float DefaultOutputStep = 0.055f;
        private const float UniformSampleStep = 0.055f;
        private const float CornerLookaheadDist = 0.30f;
        private const float CornerSuppressionDist = 0.30f;

        /// <summary>
        /// Smooths a raw freehand mouse stroke while optionally preserving sharp shape corners
        /// and exact start/end anchor points.
        /// </summary>
        public static List<Vector2> SmoothFreehandStroke(
            IReadOnlyList<Vector2> rawPoints,
            float smoothness01,
            bool preserveCorners = false,
            float cornerAngleDeg = 72f,
            float outputStep = DefaultOutputStep,
            Vector2? snapStart = null,
            Vector2? snapEnd = null)
        {
            var cleaned = BuildCleanedInput(rawPoints, snapStart, snapEnd, minSpacing: 0.012f);
            if (cleaned.Count <= 2) return cleaned;

            float s = Mathf.Clamp01(smoothness01);
            if (s <= 0.01f)
            {
                CleanMicroReversals(cleaned, 0.02f);
                return cleaned;
            }

            float totalLen = ComputeArcLength(cleaned);
            if (totalLen < 0.14f) return cleaned;

            List<Vector2> dense = ResamplePolyline(cleaned, UniformSampleStep, maxPoints: 700);
            if (dense.Count <= 2) return dense;

            List<int> splitIndices = DetectCornerIndices(dense, preserveCorners, cornerAngleDeg);

            int smoothPasses = preserveCorners
                ? Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 10f, s)), 1, 10)
                : Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(3f, 20f, s)), 3, 20);
            float rdpEps = preserveCorners
                ? Mathf.Lerp(0.012f, 0.042f, s)
                : Mathf.Lerp(0.015f, 0.038f, s);
            float maxTargetTurnDeg = Mathf.Lerp(45f, 18f, s);
            float safeOutStep = Mathf.Max(0.03f, outputStep);

            var finalPts = new List<Vector2>(dense.Count);
            for (int seg = 0; seg < splitIndices.Count - 1; seg++)
            {
                int iStart = splitIndices[seg];
                int iEnd = splitIndices[seg + 1];
                List<Vector2> span = FitSmoothSpan(dense, iStart, iEnd, smoothPasses, rdpEps, safeOutStep, maxTargetTurnDeg);

                int appendFrom = seg == 0 ? 0 : 1;
                for (int k = appendFrom; k < span.Count; k++)
                {
                    if (finalPts.Count == 0 || Vector2.Distance(finalPts[finalPts.Count - 1], span[k]) >= 0.008f)
                    {
                        finalPts.Add(span[k]);
                    }
                }
            }

            EnsureExactEndpoints(finalPts, cleaned[0], cleaned[cleaned.Count - 1]);
            CleanMicroReversals(finalPts, 0.02f);
            return finalPts;
        }

        /// <summary>
        /// Generates a smooth centripetal Catmull-Rom curve passing cleanly through clicked waypoints.
        /// </summary>
        public static List<Vector2> FitSplineThroughAnchors(
            IReadOnlyList<Vector2> anchors,
            float outputStep = DefaultOutputStep)
        {
            var cleaned = BuildCleanedInput(anchors, null, null, minSpacing: 0.015f);
            if (cleaned.Count <= 2) return cleaned;

            List<Vector2> spline = SampleCentripetalCatmullRom(cleaned, subStepsPerSegment: 14);
            List<Vector2> resampled = ResamplePolyline(spline, Mathf.Max(0.03f, outputStep), maxPoints: 700);
            RelaxSharpTurns(resampled, maxAngleDeg: 18f, maxPasses: 8);
            EnsureExactEndpoints(resampled, cleaned[0], cleaned[cleaned.Count - 1]);
            return resampled;
        }

        /// <summary>
        /// Applies a progressive smoothing pass to an existing path without ballooning point count.
        /// </summary>
        public static Vector2[] SmoothExistingPath(
            Vector2[] path,
            float strength01 = 0.70f,
            float outputStep = DefaultOutputStep)
        {
            if (path == null || path.Length < 3) return path;

            var cleaned = BuildCleanedInput(path, null, null, minSpacing: 0.012f);
            if (cleaned.Count < 3) return cleaned.ToArray();

            List<Vector2> dense = ResamplePolyline(cleaned, UniformSampleStep, maxPoints: 700);
            float s = Mathf.Clamp01(strength01);
            int passes = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(6f, 18f, s)), 6, 18);
            ApplyLaplacianSmoothing(dense, 0, dense.Count - 1, passes, weight: 0.5f);

            float rdpEps = Mathf.Lerp(0.018f, 0.036f, s);
            List<Vector2> result = FitSmoothSpan(dense, 0, dense.Count - 1, smoothPasses: 0, rdpEps, Mathf.Max(0.03f, outputStep), maxTargetTurnDeg: 18f);
            EnsureExactEndpoints(result, path[0], path[path.Length - 1]);
            CleanMicroReversals(result, 0.02f);
            return result.ToArray();
        }

        /// <summary>
        /// Lightweight preview smoothing used during active mouse drag to keep strokes responsive.
        /// </summary>
        public static void BuildLiveFreehandPreview(
            IReadOnlyList<Vector2> rawPoints,
            Vector2 cursorWorld,
            float smoothness01,
            bool preserveCorners,
            List<Vector2> output)
        {
            output.Clear();
            if (rawPoints == null || rawPoints.Count == 0) return;

            var tmp = new List<Vector2>(rawPoints.Count + 1);
            tmp.AddRange(rawPoints);
            if (Vector2.Distance(tmp[tmp.Count - 1], cursorWorld) >= 0.02f)
            {
                tmp.Add(cursorWorld);
            }

            if (tmp.Count <= 2 || smoothness01 <= 0.01f)
            {
                output.AddRange(tmp);
                return;
            }

            List<Vector2> smoothed = SmoothFreehandStroke(tmp, smoothness01, preserveCorners, outputStep: 0.065f);
            output.AddRange(smoothed);
        }

        private static List<Vector2> FitSmoothSpan(
            List<Vector2> dense,
            int iStart,
            int iEnd,
            int smoothPasses,
            float rdpEps,
            float outputStep,
            float maxTargetTurnDeg)
        {
            int len = iEnd - iStart + 1;
            var span = new List<Vector2>(len);
            for (int i = iStart; i <= iEnd; i++)
            {
                span.Add(dense[i]);
            }

            if (span.Count <= 2) return span;

            if (smoothPasses > 0)
            {
                ApplyLaplacianSmoothing(span, 0, span.Count - 1, smoothPasses, weight: 0.5f);
            }

            List<Vector2> anchors = SimplifyPolylineRdp(span, rdpEps);
            if (anchors.Count == 2 && span.Count >= 5)
            {
                // Preserve gentle arcs if RDP collapsed a curved span below epsilon
                Vector2 midPt = span[span.Count / 2];
                float dev = DistancePointToSegment(midPt, anchors[0], anchors[1]);
                if (dev > 0.018f)
                {
                    anchors = new List<Vector2>(3) { anchors[0], midPt, anchors[1] };
                }
            }

            if (anchors.Count <= 2) return anchors;

            List<Vector2> spline = SampleCentripetalCatmullRom(anchors, subStepsPerSegment: 10);
            List<Vector2> resampled = ResamplePolyline(spline, outputStep, maxPoints: 360);
            RelaxSharpTurns(resampled, maxTargetTurnDeg, maxPasses: 10);
            if (resampled.Count >= 5)
            {
                resampled = ResamplePolyline(resampled, outputStep, maxPoints: 360);
            }
            EnsureExactEndpoints(resampled, span[0], span[span.Count - 1]);
            return resampled;
        }

        private static void RelaxSharpTurns(List<Vector2> pts, float maxAngleDeg, int maxPasses)
        {
            if (pts.Count < 4) return;
            var updated = new List<Vector2>(pts);

            for (int pass = 0; pass < maxPasses; pass++)
            {
                bool anyHigh = false;
                for (int i = 0; i < pts.Count; i++) updated[i] = pts[i];

                for (int i = 1; i < pts.Count - 1; i++)
                {
                    Vector2 vIn = pts[i] - pts[i - 1];
                    Vector2 vOut = pts[i + 1] - pts[i];
                    if (vIn.sqrMagnitude < 1e-7f || vOut.sqrMagnitude < 1e-7f) continue;

                    float ang = Vector2.Angle(vIn, vOut);
                    if (ang <= maxAngleDeg) continue;

                    anyHigh = true;
                    float blend = Mathf.Clamp01((ang - maxAngleDeg * 0.7f) / 45f) * 0.55f;
                    updated[i] = Vector2.Lerp(pts[i], (pts[i - 1] + pts[i + 1]) * 0.5f, Mathf.Max(0.28f, blend));

                    if (i - 1 >= 1)
                    {
                        updated[i - 1] = Vector2.Lerp(updated[i - 1], (pts[i - 2] + pts[i]) * 0.5f, 0.25f);
                    }
                    if (i + 1 <= pts.Count - 2)
                    {
                        updated[i + 1] = Vector2.Lerp(updated[i + 1], (pts[i] + pts[i + 2]) * 0.5f, 0.25f);
                    }
                }

                if (!anyHigh) break;
                for (int i = 1; i < pts.Count - 1; i++) pts[i] = updated[i];
            }
        }

        private static List<int> DetectCornerIndices(List<Vector2> dense, bool preserveCorners, float cornerAngleDeg)
        {
            int n = dense.Count;
            var result = new List<int>(8) { 0 };

            if (!preserveCorners || n < 9)
            {
                result.Add(n - 1);
                return result;
            }

            // Measure corner angles on a lightly pre-denoised copy so raw mouse jitter
            // doesn't trigger false corners inside smooth arcs.
            var probe = new List<Vector2>(dense);
            ApplyLaplacianSmoothing(probe, 0, n - 1, passes: 4, weight: 0.5f);

            float[] angles = new float[n];
            for (int i = 1; i < n - 1; i++)
            {
                Vector2 backPt = WalkByDistance(probe, i, -1, CornerLookaheadDist);
                Vector2 fwdPt = WalkByDistance(probe, i, +1, CornerLookaheadDist);
                Vector2 vIn = probe[i] - backPt;
                Vector2 vOut = fwdPt - probe[i];
                if (vIn.sqrMagnitude < 1e-6f || vOut.sqrMagnitude < 1e-6f) continue;
                angles[i] = Vector2.Angle(vIn.normalized, vOut.normalized);
            }

            float minEdgeDist = CornerSuppressionDist;
            for (int i = 2; i < n - 2; i++)
            {
                if (angles[i] < cornerAngleDeg) continue;

                bool isLocalPeak = true;
                float accumBack = 0f;
                for (int j = i - 1; j >= 1 && accumBack < CornerSuppressionDist; j--)
                {
                    accumBack += Vector2.Distance(probe[j + 1], probe[j]);
                    if (angles[j] > angles[i])
                    {
                        isLocalPeak = false;
                        break;
                    }
                }
                if (!isLocalPeak) continue;

                float accumFwd = 0f;
                for (int j = i + 1; j < n - 1 && accumFwd < CornerSuppressionDist; j++)
                {
                    accumFwd += Vector2.Distance(probe[j - 1], probe[j]);
                    if (angles[j] >= angles[i])
                    {
                        isLocalPeak = false;
                        break;
                    }
                }
                if (!isLocalPeak) continue;

                if (Vector2.Distance(dense[i], dense[0]) < minEdgeDist ||
                    Vector2.Distance(dense[i], dense[n - 1]) < minEdgeDist)
                {
                    continue;
                }

                result.Add(i);
            }

            result.Add(n - 1);
            return result;
        }

        private static Vector2 WalkByDistance(List<Vector2> pts, int startIdx, int dir, float targetDist)
        {
            float walked = 0f;
            int idx = startIdx;
            int next = idx + dir;
            while (next >= 0 && next < pts.Count)
            {
                float d = Vector2.Distance(pts[idx], pts[next]);
                if (walked + d >= targetDist && d > 1e-6f)
                {
                    float frac = (targetDist - walked) / d;
                    return Vector2.Lerp(pts[idx], pts[next], frac);
                }
                walked += d;
                idx = next;
                next += dir;
            }
            return pts[idx];
        }

        private static void ApplyLaplacianSmoothing(List<Vector2> pts, int startIdx, int endIdx, int passes, float weight)
        {
            if (endIdx - startIdx < 2) return;
            var scratch = new List<Vector2>(pts);
            for (int pass = 0; pass < passes; pass++)
            {
                for (int i = startIdx + 1; i < endIdx; i++)
                {
                    Vector2 avgNeighbors = (pts[i - 1] + pts[i + 1]) * 0.5f;
                    scratch[i] = Vector2.Lerp(pts[i], avgNeighbors, weight);
                }
                for (int i = startIdx + 1; i < endIdx; i++)
                {
                    pts[i] = scratch[i];
                }
            }
        }

        private static List<Vector2> SampleCentripetalCatmullRom(List<Vector2> anchors, int subStepsPerSegment)
        {
            int count = anchors.Count;
            if (count <= 2) return new List<Vector2>(anchors);

            // Reflect ends cleanly so endpoint tangents match incoming/outgoing chord without hooks
            var padded = new List<Vector2>(count + 2)
            {
                anchors[0] * 2f - anchors[1]
            };
            padded.AddRange(anchors);
            padded.Add(anchors[count - 1] * 2f - anchors[count - 2]);

            int steps = Mathf.Max(4, subStepsPerSegment);
            var outPts = new List<Vector2>((count - 1) * steps + 1);
            outPts.Add(anchors[0]);

            for (int i = 0; i < count - 1; i++)
            {
                Vector2 p0 = padded[i];
                Vector2 p1 = padded[i + 1];
                Vector2 p2 = padded[i + 2];
                Vector2 p3 = padded[i + 3];

                float t0 = 0f;
                float t1 = t0 + CentripetalStep(p0, p1);
                float t2 = t1 + CentripetalStep(p1, p2);
                float t3 = t2 + CentripetalStep(p2, p3);

                for (int s = 1; s <= steps; s++)
                {
                    float u = (float)s / steps;
                    float t = Mathf.Lerp(t1, t2, u);
                    outPts.Add(EvaluateCatmullRom(p0, p1, p2, p3, t0, t1, t2, t3, t));
                }
            }

            return outPts;
        }

        private static float CentripetalStep(Vector2 a, Vector2 b)
        {
            float dist = Vector2.Distance(a, b);
            return Mathf.Max(0.001f, Mathf.Sqrt(dist)); // alpha = 0.5 -> d^0.5
        }

        private static Vector2 EvaluateCatmullRom(
            Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3,
            float t0, float t1, float t2, float t3, float t)
        {
            Vector2 a1 = SafeLerp(p0, p1, t0, t1, t);
            Vector2 a2 = SafeLerp(p1, p2, t1, t2, t);
            Vector2 a3 = SafeLerp(p2, p3, t2, t3, t);

            Vector2 b1 = SafeLerp(a1, a2, t0, t2, t);
            Vector2 b2 = SafeLerp(a2, a3, t1, t3, t);

            return SafeLerp(b1, b2, t1, t2, t);
        }

        private static Vector2 SafeLerp(Vector2 a, Vector2 b, float ta, float tb, float t)
        {
            float denom = tb - ta;
            if (Mathf.Abs(denom) < 1e-6f) return a;
            return ((tb - t) / denom) * a + ((t - ta) / denom) * b;
        }

        public static List<Vector2> ResamplePolyline(IReadOnlyList<Vector2> pts, float step, int maxPoints)
        {
            int count = pts.Count;
            var resampled = new List<Vector2>(Mathf.Min(maxPoints, count * 2));
            if (count == 0) return resampled;

            float totalLen = ComputeArcLength(pts);
            if (totalLen < 1e-4f || count == 1)
            {
                resampled.Add(pts[0]);
                if (count > 1) resampled.Add(pts[count - 1]);
                return resampled;
            }

            int segments = Mathf.Clamp(Mathf.RoundToInt(totalLen / Mathf.Max(0.015f, step)), 1, Mathf.Max(2, maxPoints - 1));
            float exactStep = totalLen / segments;

            resampled.Add(pts[0]);
            float nextSampleAt = exactStep;
            float accum = 0f;

            for (int i = 0; i < count - 1 && resampled.Count < segments; i++)
            {
                Vector2 a = pts[i];
                Vector2 b = pts[i + 1];
                float segLen = Vector2.Distance(a, b);
                if (segLen < 1e-6f) continue;

                while (accum + segLen >= nextSampleAt && resampled.Count < segments)
                {
                    float frac = (nextSampleAt - accum) / segLen;
                    resampled.Add(Vector2.Lerp(a, b, frac));
                    nextSampleAt += exactStep;
                }
                accum += segLen;
            }

            resampled.Add(pts[count - 1]);
            return resampled;
        }

        /// <summary>
        /// Simplifies a dense path down to at most targetMaxPoints key control handles via adaptive RDP.
        /// </summary>
        public static List<Vector2> SimplifyToTargetCount(
            IReadOnlyList<Vector2> pts,
            int targetMaxPoints,
            float startEpsilon = 0.05f)
        {
            if (pts == null || pts.Count <= Mathf.Max(2, targetMaxPoints))
            {
                return pts != null ? new List<Vector2>(pts) : new List<Vector2>();
            }

            int cap = Mathf.Max(3, targetMaxPoints);
            float eps = Mathf.Max(0.02f, startEpsilon);
            List<Vector2> best = SimplifyPolylineRdp(pts, eps);

            for (int iter = 0; iter < 12 && best.Count > cap; iter++)
            {
                eps *= 1.38f;
                List<Vector2> candidate = SimplifyPolylineRdp(pts, eps);
                if (candidate.Count < 2) break;
                best = candidate;
            }

            return best;
        }

        public static List<Vector2> SimplifyPolylineRdp(IReadOnlyList<Vector2> pts, float epsilon)
        {
            int n = pts.Count;
            var copy = new List<Vector2>(n);
            for (int i = 0; i < n; i++) copy.Add(pts[i]);
            if (n <= 2 || epsilon <= 0f) return copy;

            bool[] keep = new bool[n];
            keep[0] = true;
            keep[n - 1] = true;
            RdpRecursive(copy, 0, n - 1, epsilon * epsilon, keep);

            var result = new List<Vector2>(n);
            for (int i = 0; i < n; i++)
            {
                if (keep[i]) result.Add(copy[i]);
            }
            return result;
        }

        private static void RdpRecursive(List<Vector2> pts, int first, int last, float epsSq, bool[] keep)
        {
            if (last - first <= 1) return;

            Vector2 a = pts[first];
            Vector2 b = pts[last];
            Vector2 ab = b - a;
            float abLenSq = ab.sqrMagnitude;

            float maxDistSq = -1f;
            int splitIdx = -1;
            for (int i = first + 1; i < last; i++)
            {
                Vector2 p = pts[i];
                float dSq;
                if (abLenSq <= 1e-8f)
                {
                    dSq = (p - a).sqrMagnitude;
                }
                else
                {
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / abLenSq);
                    Vector2 proj = a + ab * t;
                    dSq = (p - proj).sqrMagnitude;
                }
                if (dSq > maxDistSq)
                {
                    maxDistSq = dSq;
                    splitIdx = i;
                }
            }

            if (splitIdx > first && maxDistSq > epsSq)
            {
                keep[splitIdx] = true;
                RdpRecursive(pts, first, splitIdx, epsSq, keep);
                RdpRecursive(pts, splitIdx, last, epsSq, keep);
            }
        }

        private static void CleanMicroReversals(List<Vector2> pts, float minSpacing)
        {
            for (int pass = 0; pass < 3 && pts.Count > 2; pass++)
            {
                bool changed = false;
                for (int i = 1; i < pts.Count - 1; i++)
                {
                    Vector2 vIn = pts[i] - pts[i - 1];
                    Vector2 vOut = pts[i + 1] - pts[i];
                    float lenIn = vIn.magnitude;
                    float lenOut = vOut.magnitude;

                    if (lenIn < minSpacing || lenOut < minSpacing)
                    {
                        pts.RemoveAt(i);
                        i--;
                        changed = true;
                        continue;
                    }

                    // Remove degenerate hairpin zig-zags smaller than normal sample spacing
                    if (Mathf.Min(lenIn, lenOut) < 0.065f && Vector2.Dot(vIn / lenIn, vOut / lenOut) < -0.85f)
                    {
                        pts.RemoveAt(i);
                        i--;
                        changed = true;
                    }
                }
                if (!changed) break;
            }
        }

        private static List<Vector2> BuildCleanedInput(
            IReadOnlyList<Vector2> rawPoints,
            Vector2? snapStart,
            Vector2? snapEnd,
            float minSpacing)
        {
            var cleaned = new List<Vector2>(rawPoints != null ? rawPoints.Count : 0);
            if (rawPoints == null || rawPoints.Count == 0) return cleaned;

            Vector2 first = snapStart ?? rawPoints[0];
            cleaned.Add(first);

            for (int i = 1; i < rawPoints.Count - 1; i++)
            {
                Vector2 pt = rawPoints[i];
                if (Vector2.Distance(cleaned[cleaned.Count - 1], pt) >= minSpacing)
                {
                    cleaned.Add(pt);
                }
            }

            if (rawPoints.Count > 1)
            {
                Vector2 last = snapEnd ?? rawPoints[rawPoints.Count - 1];
                if (cleaned.Count > 1 && Vector2.Distance(cleaned[cleaned.Count - 1], last) < minSpacing)
                {
                    cleaned[cleaned.Count - 1] = last;
                }
                else
                {
                    cleaned.Add(last);
                }
            }

            return cleaned;
        }

        private static void EnsureExactEndpoints(List<Vector2> pts, Vector2 start, Vector2 end)
        {
            if (pts.Count == 0)
            {
                pts.Add(start);
                pts.Add(end);
                return;
            }
            pts[0] = start;
            if (pts.Count == 1) pts.Add(end);
            else pts[pts.Count - 1] = end;
        }

        private static float ComputeArcLength(IReadOnlyList<Vector2> pts)
        {
            float sum = 0f;
            for (int i = 1; i < pts.Count; i++)
            {
                sum += Vector2.Distance(pts[i - 1], pts[i]);
            }
            return sum;
        }

        private static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-8f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
