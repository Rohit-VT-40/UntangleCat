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
                ? Mathf.Lerp(0.010f, 0.022f, s)
                : Mathf.Lerp(0.008f, 0.016f, s);
            float maxTargetTurnDeg = preserveCorners
                ? Mathf.Lerp(22f, 12f, s)
                : Mathf.Lerp(18f, 9f, s);
            float safeOutStep = Mathf.Max(0.03f, outputStep);

            var finalPts = new List<Vector2>(dense.Count);
            for (int seg = 0; seg < splitIndices.Count - 1; seg++)
            {
                int iStart = splitIndices[seg];
                int iEnd = splitIndices[seg + 1];
                List<Vector2> span = FitSmoothSpan(dense, iStart, iEnd, smoothPasses, rdpEps, safeOutStep, maxTargetTurnDeg, preserveCorners);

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
        /// Applies a progressive non-shrinking smoothing pass to an existing path.
        /// </summary>
        public static Vector2[] SmoothExistingPath(
            Vector2[] path,
            float strength01 = 0.70f,
            float outputStep = DefaultOutputStep)
        {
            if (path == null || path.Length < 3) return path;

            var cleaned = BuildCleanedInput(path, null, null, minSpacing: 0.012f);
            if (cleaned.Count < 3) return cleaned.ToArray();

            float s = Mathf.Clamp01(strength01);
            float safeOutStep = Mathf.Max(0.03f, outputStep);
            List<Vector2> dense = ResamplePolyline(cleaned, Mathf.Min(safeOutStep, 0.052f), maxPoints: 720);
            int passes = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(6f, 14f, s)), 6, 14);
            ApplyTaubinSmoothing(dense, 0, dense.Count - 1, passes);
            ApplyLaplacianSmoothing(dense, 0, dense.Count - 1, Mathf.Max(2, passes / 3), weight: 0.35f);

            List<Vector2> anchors = ExtractCurvatureAnchors(dense, Mathf.Lerp(0.012f, 0.022f, s));
            float rdpEps = Mathf.Lerp(0.012f, 0.022f, s);
            float maxTurnDeg = Mathf.Lerp(14f, 9f, s);
            List<Vector2> result = anchors.Count >= 3
                ? FitSplineAndFair(dense, anchors, safeOutStep, maxTurnDeg, chaikinPasses: 2)
                : FitSmoothSpan(dense, 0, dense.Count - 1, smoothPasses: 0, rdpEps, safeOutStep, maxTurnDeg, preserveCorners: false);
            EnsureExactEndpoints(result, path[0], path[path.Length - 1]);
            CleanMicroReversals(result, 0.018f);
            return result.ToArray();
        }

        /// <summary>
        /// Marks all vertices in a path whose positions or adjacent segments enter a world-space box.
        /// Returns total number of marked vertices.
        /// </summary>
        public static int CollectVerticesInBox(IReadOnlyList<Vector2> path, Vector2 boxMin, Vector2 boxMax, bool[] outInBox)
        {
            if (path == null || outInBox == null || outInBox.Length < path.Count) return 0;

            int n = path.Count;
            Vector2 min = new Vector2(Mathf.Min(boxMin.x, boxMax.x), Mathf.Min(boxMin.y, boxMax.y));
            Vector2 max = new Vector2(Mathf.Max(boxMin.x, boxMax.x), Mathf.Max(boxMin.y, boxMax.y));
            int count = 0;

            for (int i = 0; i < n; i++)
            {
                outInBox[i] = PointInBox(path[i], min, max);
            }

            // Include segment endpoints only when an entire segment passes across the box without interior vertices
            for (int i = 0; i < n - 1; i++)
            {
                if (!outInBox[i] && !outInBox[i + 1] && SegmentIntersectsBox(path[i], path[i + 1], min, max))
                {
                    outInBox[i] = true;
                    outInBox[i + 1] = true;
                }
            }

            for (int i = 0; i < n; i++)
            {
                if (outInBox[i]) count++;
            }
            return count;
        }

        /// <summary>
        /// Smooths only the contiguous spans of an existing path that lie inside the specified box,
        /// leaving all points outside the box untouched and preserving seamless boundary tangents.
        /// </summary>
        public static Vector2[] SmoothPathInBox(
            Vector2[] path,
            Vector2 boxMin,
            Vector2 boxMax,
            float strength01,
            out int affectedSourceCount,
            out int spanCount,
            float outputStep = DefaultOutputStep)
        {
            affectedSourceCount = 0;
            spanCount = 0;
            if (path == null || path.Length < 3) return path;

            int n = path.Length;
            Vector2 min = new Vector2(Mathf.Min(boxMin.x, boxMax.x), Mathf.Min(boxMin.y, boxMax.y));
            Vector2 max = new Vector2(Mathf.Max(boxMin.x, boxMax.x), Mathf.Max(boxMin.y, boxMax.y));

            bool[] inBox = new bool[n];
            affectedSourceCount = CollectVerticesInBox(path, min, max, inBox);
            if (affectedSourceCount == 0) return path;

            // Never freeze isolated 1-point unselected islands between two selected segments of the same loop
            for (int i = 1; i < n - 1; i++)
            {
                if (!inBox[i] && inBox[i - 1] && inBox[i + 1])
                {
                    inBox[i] = true;
                    affectedSourceCount++;
                }
            }

            float s = Mathf.Clamp01(strength01);
            float safeOutStep = Mathf.Max(0.03f, outputStep);
            var output = new List<Vector2>(n + 32);
            int cursor = 0;

            int idx = 0;
            while (idx < n)
            {
                if (!inBox[idx])
                {
                    idx++;
                    continue;
                }

                int spanStart = idx;
                while (idx + 1 < n && inBox[idx + 1]) idx++;
                int spanEnd = idx;
                idx++;

                // Include 1 anchor on each side so the splice connects cleanly onto untouched geometry
                int anchorStart = Mathf.Max(0, spanStart - 1);
                int anchorEnd = Mathf.Min(n - 1, spanEnd + 1);
                if (anchorEnd - anchorStart < 2) continue;

                // Append untouched prefix points strictly before anchorStart
                while (cursor < anchorStart)
                {
                    output.Add(path[cursor]);
                    cursor++;
                }

                // If anchor segment is long (coarse polygon), split outside portion so straight outside lines stay straight
                List<Vector2> localSlice = BuildClippedLocalSlice(path, anchorStart, anchorEnd, min, max, out bool clippedStart, out bool clippedEnd);
                Vector2? leftGuide = clippedStart
                    ? (Vector2?)path[anchorStart]
                    : (anchorStart > 0 ? (Vector2?)path[anchorStart - 1] : null);
                Vector2? rightGuide = clippedEnd
                    ? (Vector2?)path[anchorEnd]
                    : (anchorEnd < n - 1 ? (Vector2?)path[anchorEnd + 1] : null);

                if (clippedStart) output.Add(path[anchorStart]);
                List<Vector2> smoothedSpan = SmoothLocalSpanWithGuides(localSlice, leftGuide, rightGuide, s, safeOutStep);
                for (int k = 0; k < smoothedSpan.Count; k++)
                {
                    if (output.Count == 0 || Vector2.Distance(output[output.Count - 1], smoothedSpan[k]) >= 0.008f)
                    {
                        output.Add(smoothedSpan[k]);
                    }
                }
                if (clippedEnd && (output.Count == 0 || Vector2.Distance(output[output.Count - 1], path[anchorEnd]) >= 0.008f))
                {
                    output.Add(path[anchorEnd]);
                }

                cursor = anchorEnd + 1;
                spanCount++;
            }

            while (cursor < n)
            {
                output.Add(path[cursor]);
                cursor++;
            }

            if (output.Count < 2) return path;
            EnsureExactEndpoints(output, path[0], path[n - 1]);
            CleanMicroReversals(output, 0.015f);
            return output.ToArray();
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
            float maxTargetTurnDeg,
            bool preserveCorners)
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
                ApplyTaubinSmoothing(span, 0, span.Count - 1, smoothPasses);
                ApplyLaplacianSmoothing(span, 0, span.Count - 1, Mathf.Max(2, smoothPasses / 3), weight: 0.35f);
            }

            List<Vector2> anchors = preserveCorners
                ? SimplifyPolylineRdp(span, rdpEps)
                : ExtractCurvatureAnchors(span, rdpEps);

            if (anchors.Count == 2 && span.Count >= 5)
            {
                // Preserve gentle arcs if simplification collapsed a curved span
                Vector2 midPt = span[span.Count / 2];
                float dev = DistancePointToSegment(midPt, anchors[0], anchors[1]);
                if (dev > 0.015f)
                {
                    anchors = new List<Vector2>(3) { anchors[0], midPt, anchors[1] };
                }
            }

            if (anchors.Count <= 2) return anchors;

            int chaikinPasses = preserveCorners ? 1 : 2;
            return FitSplineAndFair(span, anchors, outputStep, maxTargetTurnDeg, chaikinPasses);
        }

        private static List<Vector2> FitSplineAndFair(
            List<Vector2> sourceSpan,
            List<Vector2> anchors,
            float outputStep,
            float maxTargetTurnDeg,
            int chaikinPasses)
        {
            List<Vector2> spline = SampleCentripetalCatmullRom(anchors, subStepsPerSegment: 10);
            float spanLen = ComputeArcLength(sourceSpan);
            return FairResampledSpline(spline, spanLen, sourceSpan[0], sourceSpan[sourceSpan.Count - 1], outputStep, maxTargetTurnDeg, chaikinPasses);
        }

        private static List<Vector2> FairResampledSpline(
            List<Vector2> spline,
            float referenceLength,
            Vector2 exactStart,
            Vector2 exactEnd,
            float outputStep,
            float maxTargetTurnDeg,
            int chaikinPasses)
        {
            float safeStep = Mathf.Max(0.03f, outputStep);
            int dynamicMaxPts = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(referenceLength, ComputeArcLength(spline)) / safeStep) + 2, 12, 720);
            List<Vector2> curve = ResamplePolyline(spline, safeStep, maxPoints: dynamicMaxPts);
            if (chaikinPasses > 0 && curve.Count >= 4)
            {
                ApplyChaikinSmoothing(curve, chaikinPasses);
                curve = ResamplePolyline(curve, safeStep, maxPoints: dynamicMaxPts);
            }
            RelaxSharpTurns(curve, maxTargetTurnDeg, maxPasses: 28);
            if (curve.Count >= 5)
            {
                curve = ResamplePolyline(curve, safeStep, maxPoints: dynamicMaxPts);
                RelaxSharpTurns(curve, Mathf.Max(12f, maxTargetTurnDeg), maxPasses: 16);
            }
            EnsureExactEndpoints(curve, exactStart, exactEnd);
            return curve;
        }

        private static List<Vector2> ExtractCurvatureAnchors(List<Vector2> span, float rdpEps)
        {
            int n = span.Count;
            if (n <= 4) return new List<Vector2>(span);

            // Blend curvature-aware spacing with gentle denoising so hand tremor never creates zig-zag knots while loops stay round
            var anchors = new List<Vector2>(n / 3 + 2) { span[0] };
            float arcAccum = 0f;
            float angleAccum = 0f;

            for (int i = 1; i < n - 1; i++)
            {
                float step = Vector2.Distance(span[i - 1], span[i]);
                arcAccum += step;

                Vector2 vIn = span[i] - span[i - 1];
                Vector2 vOut = span[i + 1] - span[i];
                if (vIn.sqrMagnitude > 1e-7f && vOut.sqrMagnitude > 1e-7f)
                {
                    angleAccum += Vector2.Angle(vIn, vOut);
                }

                float remaining = Vector2.Distance(span[i], span[n - 1]);
                if (remaining < 0.08f) continue;

                // Keep tight loops well-supported (8-14 anchors) while smoothing out fine mouse tremor
                bool needByTurn = arcAccum >= 0.175f && angleAccum >= 24f;
                bool needByLength = arcAccum >= 0.30f;
                if (needByTurn || needByLength)
                {
                    anchors.Add(span[i]);
                    arcAccum = 0f;
                    angleAccum = 0f;
                }
            }

            anchors.Add(span[n - 1]);
            return SimplifyPolylineRdp(anchors, Mathf.Min(rdpEps, 0.012f));
        }

        private static List<Vector2> BuildClippedLocalSlice(
            Vector2[] path,
            int anchorStart,
            int anchorEnd,
            Vector2 boxMin,
            Vector2 boxMax,
            out bool clippedStart,
            out bool clippedEnd)
        {
            clippedStart = false;
            clippedEnd = false;

            float margin = 0.16f;
            Vector2 padMin = new Vector2(boxMin.x - margin, boxMin.y - margin);
            Vector2 padMax = new Vector2(boxMax.x + margin, boxMax.y + margin);

            var slice = new List<Vector2>(anchorEnd - anchorStart + 3);
            Vector2 a0 = path[anchorStart];
            Vector2 a1 = path[anchorStart + 1];
            if (Vector2.Distance(a0, a1) > 0.26f && !PointInBox(a0, padMin, padMax) && TryClipSegmentEntry(a0, a1, padMin, padMax, out float tEnter))
            {
                clippedStart = true;
                slice.Add(Vector2.Lerp(a0, a1, Mathf.Max(0f, tEnter)));
            }
            else
            {
                slice.Add(a0);
            }

            for (int k = anchorStart + 1; k < anchorEnd; k++)
            {
                slice.Add(path[k]);
            }

            Vector2 b0 = path[anchorEnd - 1];
            Vector2 b1 = path[anchorEnd];
            if (Vector2.Distance(b0, b1) > 0.26f && !PointInBox(b1, padMin, padMax) && TryClipSegmentEntry(b1, b0, padMin, padMax, out float tExitFromEnd))
            {
                clippedEnd = true;
                slice.Add(Vector2.Lerp(b1, b0, Mathf.Max(0f, tExitFromEnd)));
            }
            else
            {
                slice.Add(b1);
            }

            return slice;
        }

        private static List<Vector2> SmoothLocalSpanWithGuides(
            List<Vector2> slice,
            Vector2? leftGuide,
            Vector2? rightGuide,
            float strength01,
            float outputStep)
        {
            if (slice.Count <= 2) return slice;

            float localStep = Mathf.Clamp(outputStep, 0.032f, 0.048f);
            float sliceLen = ComputeArcLength(slice);
            int maxPts = Mathf.Clamp(Mathf.CeilToInt(sliceLen / localStep) + 2, 12, 320);

            List<Vector2> dense = ResamplePolyline(slice, localStep, maxPts);
            if (dense.Count <= 3) return dense;

            int passes = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(6f, 16f, strength01)), 6, 16);
            ApplyTaubinSmoothing(dense, 0, dense.Count - 1, passes);
            ApplyLaplacianSmoothing(dense, 0, dense.Count - 1, Mathf.Max(2, passes / 3), weight: 0.35f);

            List<Vector2> anchors = ExtractCurvatureAnchors(dense, 0.012f);
            if (anchors.Count <= 2 && slice.Count >= 3)
            {
                Vector2 mid = dense[dense.Count / 2];
                if (DistancePointToSegment(mid, anchors[0], anchors[anchors.Count - 1]) > 0.012f)
                {
                    anchors = new List<Vector2>(3) { anchors[0], mid, anchors[anchors.Count - 1] };
                }
            }

            List<Vector2> fitted = anchors.Count >= 3
                ? SampleCentripetalCatmullRomWithGuides(anchors, leftGuide, rightGuide, subStepsPerSegment: 10)
                : anchors;

            return FairResampledSpline(
                fitted,
                sliceLen,
                slice[0],
                slice[slice.Count - 1],
                localStep,
                maxTargetTurnDeg: Mathf.Lerp(14f, 8.5f, strength01),
                chaikinPasses: 2);
        }

        private static List<Vector2> SampleCentripetalCatmullRomWithGuides(
            List<Vector2> anchors,
            Vector2? leftGuide,
            Vector2? rightGuide,
            int subStepsPerSegment)
        {
            int count = anchors.Count;
            if (count <= 2) return new List<Vector2>(anchors);

            Vector2 gLeft = leftGuide ?? (anchors[0] * 2f - anchors[1]);
            Vector2 gRight = rightGuide ?? (anchors[count - 1] * 2f - anchors[count - 2]);
            if (Vector2.Distance(gLeft, anchors[0]) < 0.015f) gLeft = anchors[0] * 2f - anchors[1];
            if (Vector2.Distance(gRight, anchors[count - 1]) < 0.015f) gRight = anchors[count - 1] * 2f - anchors[count - 2];

            var padded = new List<Vector2>(count + 2) { gLeft };
            padded.AddRange(anchors);
            padded.Add(gRight);

            int steps = Mathf.Max(4, subStepsPerSegment);
            var outPts = new List<Vector2>((count - 1) * steps + 1) { anchors[0] };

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

        private static bool PointInBox(Vector2 p, Vector2 min, Vector2 max)
        {
            return p.x >= min.x && p.x <= max.x && p.y >= min.y && p.y <= max.y;
        }

        private static bool TryClipSegmentEntry(Vector2 a, Vector2 b, Vector2 min, Vector2 max, out float tEnter)
        {
            tEnter = 0f;
            Vector2 d = b - a;
            float t0 = 0f;
            float t1 = 1f;
            if (!ClipSlab(d.x, min.x - a.x, max.x - a.x, ref t0, ref t1)) return false;
            if (!ClipSlab(d.y, min.y - a.y, max.y - a.y, ref t0, ref t1)) return false;
            tEnter = t0;
            return t1 >= t0;
        }

        private static bool SegmentIntersectsBox(Vector2 a, Vector2 b, Vector2 min, Vector2 max)
        {
            Vector2 d = b - a;
            float t0 = 0f;
            float t1 = 1f;
            if (!ClipSlab(d.x, min.x - a.x, max.x - a.x, ref t0, ref t1)) return false;
            if (!ClipSlab(d.y, min.y - a.y, max.y - a.y, ref t0, ref t1)) return false;
            return t1 >= t0;
        }

        private static bool ClipSlab(float p, float qMin, float qMax, ref float t0, ref float t1)
        {
            if (Mathf.Abs(p) < 1e-6f)
            {
                return qMin <= 0f && qMax >= 0f;
            }
            float rMin = qMin / p;
            float rMax = qMax / p;
            if (p < 0f)
            {
                if (rMax > t0) t0 = rMax;
                if (rMin < t1) t1 = rMin;
            }
            else
            {
                if (rMin > t0) t0 = rMin;
                if (rMax < t1) t1 = rMax;
            }
            return t0 <= t1;
        }

        private static void ApplyChaikinSmoothing(List<Vector2> pts, int passes)
        {
            for (int p = 0; p < passes && pts.Count >= 3; p++)
            {
                int n = pts.Count;
                var next = new List<Vector2>(n * 2);
                next.Add(pts[0]);
                for (int i = 0; i < n - 1; i++)
                {
                    Vector2 a = pts[i];
                    Vector2 b = pts[i + 1];
                    next.Add(Vector2.Lerp(a, b, 0.25f));
                    next.Add(Vector2.Lerp(a, b, 0.75f));
                }
                next.Add(pts[n - 1]);
                pts.Clear();
                pts.AddRange(next);
            }
        }

        private static void ApplyTaubinSmoothing(List<Vector2> pts, int startIdx, int endIdx, int passes)
        {
            if (endIdx - startIdx < 2) return;
            var scratch = new List<Vector2>(pts);
            const float Lambda = 0.50f;
            const float Mu = -0.45f;

            for (int pass = 0; pass < passes; pass++)
            {
                ApplyWeightedPass(pts, scratch, startIdx, endIdx, Lambda);
                ApplyWeightedPass(pts, scratch, startIdx, endIdx, Mu);
            }
        }

        private static void ApplyWeightedPass(List<Vector2> pts, List<Vector2> scratch, int startIdx, int endIdx, float weight)
        {
            for (int i = startIdx + 1; i < endIdx; i++)
            {
                Vector2 avgNeighbors = (pts[i - 1] + pts[i + 1]) * 0.5f;
                scratch[i] = pts[i] + (avgNeighbors - pts[i]) * weight;
            }
            for (int i = startIdx + 1; i < endIdx; i++)
            {
                pts[i] = scratch[i];
            }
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
