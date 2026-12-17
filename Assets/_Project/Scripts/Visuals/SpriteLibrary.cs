using System;
using System.Collections.Generic;
using UnityEngine;
using UntangleCat.Data;
using Object = UnityEngine.Object;

namespace UntangleCat.Visuals
{
    /// <summary>
    /// Generates anti-aliased procedural sprites and textures at runtime so the game
    /// has crisp vector-like visuals with zero external asset setup required.
    /// </summary>
    public static class SpriteLibrary
    {
        private static Sprite _catBase;
        private static Sprite _catOutlineRing;
        private static Sprite _catFaceOverlay;
        private static readonly Sprite[] _catMarkings = new Sprite[4];
        private static Sprite _catEyesOpen;
        private static Sprite _catEyesBlink;
        private static Sprite _catEyesHappy;
        private static Sprite _catEyesDizzy;
        private static Sprite _softShadow;
        private static Sprite _haloRing;
        private static Sprite _roundedPanel;
        private static Sprite _roundedOutline;
        private static Sprite _starFilled;
        private static Sprite _heartFilled;
        private static Sprite _lockIcon;
        private static Sprite _keyIcon;
        private static Sprite _badgeCircle;
        private static Sprite _iceOverlay;
        private static Sprite _iceBadge;
        private static readonly Sprite[] _digitSprites = new Sprite[10];
        private static Sprite _sparkle;
        private static Texture2D _yarnTexture;
        private static Sprite _dottedBgTile;
        private static readonly List<Object> CreatedAssets = new List<Object>();
        private static readonly Dictionary<int, Color32[]> PixelBufferCache = new Dictionary<int, Color32[]>(6);

        private static Color32[] GetPixelBuffer(int pixelCount)
        {
            if (!PixelBufferCache.TryGetValue(pixelCount, out Color32[] buf))
            {
                buf = new Color32[pixelCount];
                PixelBufferCache[pixelCount] = buf;
            }
            return buf;
        }

        private static byte ToByte(float v) => (byte)(Mathf.Clamp01(v) * 255f + 0.5f);

        private static Sprite ResolveSprite(Sprite serialized, ref Sprite fallbackCache, Func<Sprite> builder)
        {
            if (serialized != null) return serialized;
            return fallbackCache != null ? fallbackCache : (fallbackCache = builder());
        }

        public static Sprite CatBase => ResolveSprite(GameSettings.Active != null ? GameSettings.Active.catBase : null, ref _catBase, BuildCatBaseSprite);
        public static Sprite CatOutlineRing => ResolveSprite(GameSettings.Active != null ? GameSettings.Active.catOutlineRing : null, ref _catOutlineRing, BuildCatOutlineRingSprite);
        public static Sprite CatFaceOverlay => ResolveSprite(GameSettings.Active != null ? GameSettings.Active.catFaceOverlay : null, ref _catFaceOverlay, BuildCatFaceOverlaySprite);

        public static Sprite GetCatMarking(int patternIndex)
        {
            int idx = ((patternIndex % _catMarkings.Length) + _catMarkings.Length) % _catMarkings.Length;
            Sprite[] arr = GameSettings.Active != null ? GameSettings.Active.catMarkings : null;
            if (arr != null && idx < arr.Length && arr[idx] != null) return arr[idx];
            return _catMarkings[idx] != null ? _catMarkings[idx] : (_catMarkings[idx] = BuildCatMarkingSprite(idx));
        }

        public static Sprite CatEyesOpen => ResolveSprite(GameSettings.Active != null ? GameSettings.Active.catEyesOpen : null, ref _catEyesOpen, () => BuildCatEyesSprite(EyeStyle.Open));
        public static Sprite CatEyesBlink => ResolveSprite(GameSettings.Active != null ? GameSettings.Active.catEyesBlink : null, ref _catEyesBlink, () => BuildCatEyesSprite(EyeStyle.Blink));
        public static Sprite CatEyesHappy => ResolveSprite(GameSettings.Active != null ? GameSettings.Active.catEyesHappy : null, ref _catEyesHappy, () => BuildCatEyesSprite(EyeStyle.Happy));
        public static Sprite CatEyesDizzy => ResolveSprite(GameSettings.Active != null ? GameSettings.Active.catEyesDizzy : null, ref _catEyesDizzy, () => BuildCatEyesSprite(EyeStyle.Dizzy));
        public static Sprite SoftShadow => ResolveSprite(GameSettings.Active != null ? GameSettings.Active.softShadow : null, ref _softShadow, BuildSoftShadowSprite);
        public static Sprite HaloRing => ResolveSprite(GameSettings.Active != null ? GameSettings.Active.haloRing : null, ref _haloRing, BuildHaloRingSprite);
        public static Sprite RoundedPanel => _roundedPanel != null ? _roundedPanel : (_roundedPanel = BuildRoundedRectSprite(64, 18f, false));
        public static Sprite RoundedOutline => _roundedOutline != null ? _roundedOutline : (_roundedOutline = BuildRoundedRectSprite(64, 18f, true));
        public static Sprite StarFilled => ResolveSprite(GameSettings.Active != null ? GameSettings.Active.starFilled : null, ref _starFilled, BuildStarSprite);
        public static Sprite HeartFilled => ResolveSprite(GameSettings.Active != null ? GameSettings.Active.heartFilled : null, ref _heartFilled, BuildHeartSprite);
        public static Sprite LockIcon => _lockIcon != null ? _lockIcon : (_lockIcon = BuildLockSprite());
        public static Sprite KeyIcon => _keyIcon != null ? _keyIcon : (_keyIcon = BuildKeySprite());
        public static Sprite BadgeCircle => _badgeCircle != null ? _badgeCircle : (_badgeCircle = BuildBadgeCircleSprite());
        public static Sprite IceOverlay => _iceOverlay != null ? _iceOverlay : (_iceOverlay = BuildIceOverlaySprite());
        public static Sprite IceBadge => _iceBadge != null ? _iceBadge : (_iceBadge = BuildIceBadgeSprite());

        public static Sprite GetDigitSprite(int digit)
        {
            int idx = Mathf.Clamp(digit, 0, _digitSprites.Length - 1);
            return _digitSprites[idx] != null ? _digitSprites[idx] : (_digitSprites[idx] = BuildDigitSprite(idx));
        }

        public static Sprite Sparkle => ResolveSprite(GameSettings.Active != null ? GameSettings.Active.sparkle : null, ref _sparkle, BuildSparkleSprite);
        public static Texture2D YarnTexture
        {
            get
            {
                Texture2D serialized = GameSettings.Active != null ? GameSettings.Active.yarnFallbackTexture : null;
                if (serialized != null) return serialized;
                return _yarnTexture != null ? _yarnTexture : (_yarnTexture = BuildYarnWeaveTexture());
            }
        }
        public static Sprite DottedBgTile => _dottedBgTile != null ? _dottedBgTile : (_dottedBgTile = BuildDottedBgTile());

        private enum EyeStyle { Open, Blink, Happy, Dizzy }

        private static Sprite CreateSprite(Texture2D tex, float ppu = 256f, Vector4? border = null)
        {
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.Apply();
            CreatedAssets.Add(tex);

            Sprite sprite = border.HasValue
                ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect, border.Value)
                : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu);
            CreatedAssets.Add(sprite);
            return sprite;
        }

        private static Sprite BuildCatBaseSprite()
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float sdf = CatHeadSdf(nx, ny);

                    float aa = 0.025f;
                    float fillAlpha = SmoothStep(-0.025f + aa, -0.025f - aa, sdf);
                    pixels[y * size + x] = new Color32(255, 255, 255, ToByte(fillAlpha));
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 256f);
        }

        private static Sprite BuildCatOutlineRingSprite()
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float sdf = CatHeadSdf(nx, ny);
                    float circleSdf = CatCircleSdf(nx, ny);

                    float aa = 0.022f;
                    float headOutline = SmoothStep(0.022f + aa, 0.022f - aa, sdf) *
                                        SmoothStep(-0.052f - aa, -0.052f + aa, sdf);
                    float circleRing = SmoothStep(0.022f + aa, 0.022f - aa, circleSdf) *
                                       SmoothStep(-0.052f - aa, -0.052f + aa, circleSdf);
                    pixels[y * size + x] = new Color32(255, 255, 255, ToByte(Mathf.Max(headOutline, circleRing)));
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 256f);
        }

        private static float CatCircleSdf(float x, float y)
        {
            return Vector2.Distance(new Vector2(x, y + 0.06f), Vector2.zero) - 0.72f;
        }

        private static float CatHeadSdf(float x, float y)
        {
            // Plump circular cat head silhouette (slightly larger & distinctly round)
            float head = CatCircleSdf(x, y);
            // Smaller, cute cat ears perched cleanly atop the circular rim
            float leftEar = RoundedTriangleSdf(
                new Vector2(x, y),
                new Vector2(-0.47f, 0.45f),
                new Vector2(-0.37f, 0.75f),
                new Vector2(-0.15f, 0.57f),
                0.045f);
            float rightEar = RoundedTriangleSdf(
                new Vector2(x, y),
                new Vector2(0.47f, 0.45f),
                new Vector2(0.37f, 0.75f),
                new Vector2(0.15f, 0.57f),
                0.045f);

            return SmoothMin(head, Mathf.Min(leftEar, rightEar), 0.025f);
        }

        private static Sprite BuildCatFaceOverlaySprite()
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            Color innerEarCol = new Color(1.0f, 0.68f, 0.76f, 0.92f);
            Color blushCol = new Color(1.0f, 0.52f, 0.62f, 0.58f);
            Color inkCol = new Color(0.24f, 0.16f, 0.14f, 1f);
            Color noseCol = new Color(0.96f, 0.46f, 0.58f, 1f);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    Color outCol = Color.clear;

                    // Inner ears (compact to fit smaller cute ears cleanly above the circle ring)
                    float dLeftEar = RoundedTriangleSdf(new Vector2(nx, ny), new Vector2(-0.39f, 0.53f), new Vector2(-0.36f, 0.69f), new Vector2(-0.22f, 0.60f), 0.022f);
                    float dRightEar = RoundedTriangleSdf(new Vector2(nx, ny), new Vector2(0.39f, 0.53f), new Vector2(0.36f, 0.69f), new Vector2(0.22f, 0.60f), 0.022f);
                    float earAlpha = SmoothStep(0.015f, -0.015f, Mathf.Min(dLeftEar, dRightEar));
                    outCol = AlphaOver(outCol, new Color(innerEarCol.r, innerEarCol.g, innerEarCol.b, innerEarCol.a * earAlpha));

                    // Rosy cheeks (neatly inside circular face)
                    float dBlushL = EllipsoidSdf(new Vector2(nx + 0.365f, ny + 0.18f), new Vector2(0.135f, 0.082f));
                    float dBlushR = EllipsoidSdf(new Vector2(nx - 0.365f, ny + 0.18f), new Vector2(0.135f, 0.082f));
                    float blushA = SmoothStep(0.04f, -0.02f, Mathf.Min(dBlushL, dBlushR));
                    outCol = AlphaOver(outCol, new Color(blushCol.r, blushCol.g, blushCol.b, blushCol.a * blushA));

                    // Cute pink nose (slightly larger & clearer)
                    float dNose = RoundedTriangleSdf(new Vector2(nx, ny), new Vector2(-0.070f, -0.12f), new Vector2(0.070f, -0.12f), new Vector2(0.0f, -0.20f), 0.024f);
                    float noseA = SmoothStep(0.015f, -0.015f, dNose);
                    outCol = AlphaOver(outCol, new Color(noseCol.r, noseCol.g, noseCol.b, noseA));

                    // Cute ":3" mouth arcs (slightly fuller)
                    float dMouthL = ArcDistance(new Vector2(nx, ny), new Vector2(-0.072f, -0.205f), 0.074f, Mathf.PI * 1.05f, Mathf.PI * 1.95f) - 0.021f;
                    float dMouthR = ArcDistance(new Vector2(nx, ny), new Vector2(0.072f, -0.205f), 0.074f, Mathf.PI * 1.05f, Mathf.PI * 1.95f) - 0.021f;
                    float mouthA = SmoothStep(0.012f, -0.012f, Mathf.Min(dMouthL, dMouthR));
                    outCol = AlphaOver(outCol, new Color(inkCol.r, inkCol.g, inkCol.b, mouthA));

                    // Whiskers tucked cleanly inside circular cheeks so the colored outline stays unbroken
                    float w1 = SegmentDist(new Vector2(nx, ny), new Vector2(-0.37f, -0.11f), new Vector2(-0.56f, -0.07f)) - 0.014f;
                    float w2 = SegmentDist(new Vector2(nx, ny), new Vector2(-0.37f, -0.21f), new Vector2(-0.56f, -0.25f)) - 0.014f;
                    float w3 = SegmentDist(new Vector2(nx, ny), new Vector2(0.37f, -0.11f), new Vector2(0.56f, -0.07f)) - 0.014f;
                    float w4 = SegmentDist(new Vector2(nx, ny), new Vector2(0.37f, -0.21f), new Vector2(0.56f, -0.25f)) - 0.014f;
                    float whiskA = SmoothStep(0.012f, -0.012f, Mathf.Min(Mathf.Min(w1, w2), Mathf.Min(w3, w4)));
                    outCol = AlphaOver(outCol, new Color(inkCol.r, inkCol.g, inkCol.b, whiskA * 0.85f));

                    pixels[y * size + x] = outCol;
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 256f);
        }

        private static Sprite BuildCatEyesSprite(EyeStyle style)
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            Color inkCol = new Color(0.20f, 0.13f, 0.12f, 1f);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    Color outCol = Color.clear;

                    if (style == EyeStyle.Open)
                    {
                        float dL = Vector2.Distance(new Vector2(nx, ny), new Vector2(-0.245f, -0.03f)) - 0.108f;
                        float dR = Vector2.Distance(new Vector2(nx, ny), new Vector2(0.245f, -0.03f)) - 0.108f;
                        float eyeA = SmoothStep(0.015f, -0.015f, Mathf.Min(dL, dR));
                        outCol = new Color(inkCol.r, inkCol.g, inkCol.b, eyeA);

                        // Cute white catchlights (primary + tiny lower sparkle)
                        float gL = Vector2.Distance(new Vector2(nx, ny), new Vector2(-0.278f, 0.015f)) - 0.038f;
                        float gR = Vector2.Distance(new Vector2(nx, ny), new Vector2(0.212f, 0.015f)) - 0.038f;
                        float gA = SmoothStep(0.012f, -0.012f, Mathf.Min(gL, gR));
                        outCol = AlphaOver(outCol, new Color(1f, 1f, 1f, gA));

                        float sL = Vector2.Distance(new Vector2(nx, ny), new Vector2(-0.210f, -0.068f)) - 0.017f;
                        float sR = Vector2.Distance(new Vector2(nx, ny), new Vector2(0.280f, -0.068f)) - 0.017f;
                        float sA = SmoothStep(0.010f, -0.010f, Mathf.Min(sL, sR));
                        outCol = AlphaOver(outCol, new Color(1f, 1f, 1f, sA * 0.88f));
                    }
                    else if (style == EyeStyle.Blink)
                    {
                        float dL = SegmentDist(new Vector2(nx, ny), new Vector2(-0.34f, -0.04f), new Vector2(-0.16f, -0.04f)) - 0.024f;
                        float dR = SegmentDist(new Vector2(nx, ny), new Vector2(0.16f, -0.04f), new Vector2(0.34f, -0.04f)) - 0.024f;
                        float a = SmoothStep(0.012f, -0.012f, Mathf.Min(dL, dR));
                        outCol = new Color(inkCol.r, inkCol.g, inkCol.b, a);
                    }
                    else if (style == EyeStyle.Happy)
                    {
                        float dL = ArcDistance(new Vector2(nx, ny), new Vector2(-0.245f, -0.08f), 0.102f, 0.25f, Mathf.PI - 0.25f) - 0.026f;
                        float dR = ArcDistance(new Vector2(nx, ny), new Vector2(0.245f, -0.08f), 0.102f, 0.25f, Mathf.PI - 0.25f) - 0.026f;
                        float a = SmoothStep(0.012f, -0.012f, Mathf.Min(dL, dR));
                        outCol = new Color(inkCol.r, inkCol.g, inkCol.b, a);
                    }
                    else // Dizzy > <
                    {
                        float l1 = SegmentDist(new Vector2(nx, ny), new Vector2(-0.33f, 0.05f), new Vector2(-0.17f, -0.03f)) - 0.025f;
                        float l2 = SegmentDist(new Vector2(nx, ny), new Vector2(-0.33f, -0.11f), new Vector2(-0.17f, -0.03f)) - 0.025f;
                        float r1 = SegmentDist(new Vector2(nx, ny), new Vector2(0.33f, 0.05f), new Vector2(0.17f, -0.03f)) - 0.025f;
                        float r2 = SegmentDist(new Vector2(nx, ny), new Vector2(0.33f, -0.11f), new Vector2(0.17f, -0.03f)) - 0.025f;
                        float a = SmoothStep(0.012f, -0.012f, Mathf.Min(Mathf.Min(l1, l2), Mathf.Min(r1, r2)));
                        outCol = new Color(inkCol.r, inkCol.g, inkCol.b, a);
                    }

                    pixels[y * size + x] = outCol;
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 256f);
        }

        private static Sprite BuildSoftShadowSprite()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = SmoothStep(0.95f, 0.15f, dist);
                    pixels[y * size + x] = new Color32(255, 255, 255, ToByte(a * a));
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 128f);
        }

        private static Sprite BuildHaloRingSprite()
        {
            const int size = 192;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float d = Mathf.Abs(r - 0.80f) - 0.07f;
                    float a = SmoothStep(0.03f, -0.02f, d);
                    pixels[y * size + x] = new Color32(255, 255, 255, ToByte(a));
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 192f);
        }

        private static Sprite BuildRoundedRectSprite(int size, float radiusPx, bool outlineOnly)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);
            float half = size * 0.5f;
            float r = Mathf.Clamp(radiusPx, 2f, half - 2f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f) - half;
                    float py = (y + 0.5f) - half;
                    Vector2 q = new Vector2(Mathf.Abs(px), Mathf.Abs(py)) - new Vector2(half - r - 1f, half - r - 1f);
                    float d = Mathf.Sqrt(Mathf.Max(q.x, 0f) * Mathf.Max(q.x, 0f) + Mathf.Max(q.y, 0f) * Mathf.Max(q.y, 0f))
                              + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;

                    float a = outlineOnly
                        ? SmoothStep(1.2f, -0.5f, Mathf.Abs(d + 1.5f) - 1.5f)
                        : SmoothStep(1.0f, -0.8f, d);

                    pixels[y * size + x] = new Color32(255, 255, 255, ToByte(a));
                }
            }

            tex.SetPixels32(pixels);
            float b = r + 2f;
            return CreateSprite(tex, 100f, new Vector4(b, b, b, b));
        }

        private static Sprite BuildStarSprite()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float d = Star5Sdf(new Vector2(nx, ny), 0.78f, 0.44f);
                    float a = SmoothStep(0.03f, -0.03f, d);
                    pixels[y * size + x] = new Color32(255, 255, 255, ToByte(a));
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 128f);
        }

        private static Sprite BuildHeartSprite()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float ax = Mathf.Abs(nx) * 0.78f;
                    float ay = (ny + 0.64f) * 0.90f;

                    float d;
                    if (ay + ax > 1.0f)
                    {
                        float dx = ax - 0.25f;
                        float dy = ay - 0.75f;
                        d = Mathf.Sqrt(dx * dx + dy * dy) - 0.35355339f;
                    }
                    else
                    {
                        float d1x = ax;
                        float d1y = ay - 1.0f;
                        float m = Mathf.Max(ax + ay, 0.0f) * 0.5f;
                        float d2x = ax - m;
                        float d2y = ay - m;
                        d = Mathf.Sqrt(Mathf.Min(d1x * d1x + d1y * d1y, d2x * d2x + d2y * d2y)) * Mathf.Sign(ax - ay);
                    }

                    d -= 0.035f;
                    float a = SmoothStep(0.025f, -0.025f, d);

                    // Soft rim depth + warm inner highlight for glossy candy heart look
                    float rim = SmoothStep(-0.14f, 0.0f, d);
                    float dome = Mathf.Clamp01(1.0f - rim * 0.14f);
                    float glow = Mathf.Exp(-((nx + 0.20f) * (nx + 0.20f) + (ny - 0.18f) * (ny - 0.18f)) * 7.5f) * 0.14f;
                    byte shade = ToByte(Mathf.Clamp(dome + glow, 0.80f, 1.06f));

                    pixels[y * size + x] = new Color32(shade, shade, shade, ToByte(a));
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 128f);
        }

        private static Sprite BuildLockSprite()
        {
            const int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    // Body rounded box
                    Vector2 qb = new Vector2(Mathf.Abs(nx), Mathf.Abs(ny + 0.24f)) - new Vector2(0.42f, 0.32f);
                    float body = Mathf.Sqrt(Mathf.Max(qb.x, 0f) * Mathf.Max(qb.x, 0f) + Mathf.Max(qb.y, 0f) * Mathf.Max(qb.y, 0f))
                                 + Mathf.Min(Mathf.Max(qb.x, qb.y), 0f) - 0.10f;
                    // Shackle arc
                    float shackle = ArcDistance(new Vector2(nx, ny), new Vector2(0f, 0.18f), 0.30f, 0f, Mathf.PI) - 0.08f;
                    float legL = SegmentDist(new Vector2(nx, ny), new Vector2(-0.30f, 0.18f), new Vector2(-0.30f, 0.02f)) - 0.08f;
                    float legR = SegmentDist(new Vector2(nx, ny), new Vector2(0.30f, 0.18f), new Vector2(0.30f, 0.02f)) - 0.08f;

                    float d = Mathf.Min(body, Mathf.Min(shackle, Mathf.Min(legL, legR)));
                    float a = SmoothStep(0.03f, -0.03f, d);
                    pixels[y * size + x] = new Color32(255, 255, 255, ToByte(a));
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 96f);
        }

        private static Sprite BuildBadgeCircleSprite()
        {
            const int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            Color fill = new Color(1f, 0.996f, 0.985f, 1f);
            Color rim = new Color(0.24f, 0.17f, 0.13f, 1f);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float outerA = SmoothStep(0.92f, 0.85f, r);
                    float innerMask = SmoothStep(0.77f, 0.71f, r);
                    Color c = Color.Lerp(rim, fill, innerMask);
                    c.a = outerA;
                    pixels[y * size + x] = c;
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 96f);
        }

        private static Sprite BuildKeySprite()
        {
            const int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            Vector2 bowCenter = new Vector2(-0.28f, 0.28f);
            Vector2 shaftStart = new Vector2(-0.08f, 0.08f);
            Vector2 shaftEnd = new Vector2(0.56f, -0.56f);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    Vector2 p = new Vector2(nx, ny);

                    float bowRing = Mathf.Abs(Vector2.Distance(p, bowCenter) - 0.24f) - 0.095f;
                    float shaft = SegmentDist(p, shaftStart, shaftEnd) - 0.075f;
                    float toothTip = SegmentDist(p, new Vector2(0.47f, -0.47f), new Vector2(0.28f, -0.66f)) - 0.068f;
                    float toothMid = SegmentDist(p, new Vector2(0.26f, -0.26f), new Vector2(0.11f, -0.41f)) - 0.064f;

                    float d = Mathf.Min(bowRing, Mathf.Min(shaft, Mathf.Min(toothTip, toothMid)));
                    float a = SmoothStep(0.03f, -0.03f, d);
                    pixels[y * size + x] = new Color32(255, 255, 255, ToByte(a));
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 96f);
        }

        private static Sprite BuildIceOverlaySprite()
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            Color glazeColor = new Color(0.56f, 0.86f, 0.99f, 1f);
            Color rimColor = new Color(0.90f, 0.97f, 1.00f, 1f);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float sdf = CatHeadSdf(nx, ny);
                    float insideMask = SmoothStep(-0.020f, -0.048f, sdf);
                    if (insideMask <= 0.001f)
                    {
                        pixels[y * size + x] = default;
                        continue;
                    }

                    // Crisp frost rim + diagonal crystalline highlights
                    float rimMask = SmoothStep(-0.15f, -0.035f, sdf);
                    float streakA = SmoothStep(0.12f, 0.02f, Mathf.Abs((nx + ny) - 0.14f));
                    float streakB = SmoothStep(0.07f, 0.01f, Mathf.Abs((nx + ny) + 0.40f)) * 0.7f;
                    float shine = Mathf.Max(streakA, streakB);

                    Color col = Color.Lerp(glazeColor, rimColor, Mathf.Clamp01(rimMask * 0.75f + shine * 0.65f));
                    float alpha = Mathf.Clamp01(0.32f + rimMask * 0.44f + shine * 0.24f) * insideMask;
                    col.a = alpha;
                    pixels[y * size + x] = col;
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 256f);
        }

        private static Sprite BuildIceBadgeSprite()
        {
            const int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            Color core = new Color(0.03f, 0.56f, 0.85f, 0.96f);
            Color innerRim = new Color(0.76f, 0.93f, 1.00f, 1f);
            Color outerBorder = new Color(0.05f, 0.34f, 0.55f, 1f);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float ax = Mathf.Abs(nx);
                    float ay = Mathf.Abs(ny);
                    // Vertical-pointed hexagon SDF
                    float hex = Mathf.Max(ax * 0.866025f + ay * 0.5f, ax) - 0.78f;

                    float outerA = SmoothStep(0.06f, 0.00f, hex);
                    float rimMask = SmoothStep(-0.04f, -0.09f, hex);
                    float coreMask = SmoothStep(-0.11f, -0.16f, hex);

                    Color col = Color.Lerp(outerBorder, innerRim, rimMask);
                    col = Color.Lerp(col, core, coreMask);
                    col.a *= outerA;
                    pixels[y * size + x] = col;
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 96f);
        }

        private static float ArcDistWrapped(Vector2 p, Vector2 center, float radius, float centerAngleRad, float halfSpanRad)
        {
            float angle = Mathf.Atan2(p.y - center.y, p.x - center.x);
            float diffDeg = Mathf.DeltaAngle(centerAngleRad * Mathf.Rad2Deg, angle * Mathf.Rad2Deg);
            float clampedAngle = centerAngleRad + Mathf.Clamp(diffDeg * Mathf.Deg2Rad, -halfSpanRad, halfSpanRad);
            Vector2 closest = center + new Vector2(Mathf.Cos(clampedAngle), Mathf.Sin(clampedAngle)) * radius;
            return Vector2.Distance(p, closest);
        }

        private static Sprite BuildDigitSprite(int digit)
        {
            const int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            const float stroke = 0.115f;
            Color fill = Color.white;
            Color outline = new Color(0.04f, 0.25f, 0.42f, 1f);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    Vector2 p = new Vector2(nx, ny);
                    float d;

                    switch (digit)
                    {
                        case 0:
                            d = Mathf.Abs(EllipsoidSdf(p, new Vector2(0.28f, 0.46f))) - stroke;
                            break;
                        case 1:
                        {
                            float stem = SegmentDist(p, new Vector2(0.03f, 0.46f), new Vector2(0.03f, -0.46f));
                            float serif = SegmentDist(p, new Vector2(0.03f, 0.46f), new Vector2(-0.22f, 0.26f));
                            float baseBar = SegmentDist(p, new Vector2(-0.22f, -0.46f), new Vector2(0.26f, -0.46f));
                            d = Mathf.Min(stem, Mathf.Min(serif, baseBar)) - stroke;
                            break;
                        }
                        case 2:
                        {
                            float topArc = ArcDistWrapped(p, new Vector2(0.00f, 0.20f), 0.25f, 0.46f * Mathf.PI, 0.54f * Mathf.PI);
                            float diag = SegmentDist(p, new Vector2(0.25f, 0.15f), new Vector2(-0.27f, -0.46f));
                            float baseBar = SegmentDist(p, new Vector2(-0.27f, -0.46f), new Vector2(0.29f, -0.46f));
                            d = Mathf.Min(topArc, Mathf.Min(diag, baseBar)) - stroke;
                            break;
                        }
                        case 3:
                        {
                            float upper = ArcDistWrapped(p, new Vector2(0.00f, 0.22f), 0.23f, 0.12f * Mathf.PI, 0.68f * Mathf.PI);
                            float lower = ArcDistWrapped(p, new Vector2(0.00f, -0.22f), 0.24f, -0.12f * Mathf.PI, 0.68f * Mathf.PI);
                            d = Mathf.Min(upper, lower) - stroke;
                            break;
                        }
                        case 4:
                        {
                            float diag = SegmentDist(p, new Vector2(0.14f, 0.46f), new Vector2(-0.29f, -0.12f));
                            float cross = SegmentDist(p, new Vector2(-0.29f, -0.12f), new Vector2(0.31f, -0.12f));
                            float vert = SegmentDist(p, new Vector2(0.14f, 0.46f), new Vector2(0.14f, -0.46f));
                            d = Mathf.Min(diag, Mathf.Min(cross, vert)) - stroke;
                            break;
                        }
                        case 5:
                        {
                            float topBar = SegmentDist(p, new Vector2(-0.22f, 0.46f), new Vector2(0.24f, 0.46f));
                            float drop = SegmentDist(p, new Vector2(-0.22f, 0.46f), new Vector2(-0.22f, 0.08f));
                            float belly = ArcDistWrapped(p, new Vector2(-0.01f, -0.18f), 0.28f, -0.10f * Mathf.PI, 0.72f * Mathf.PI);
                            d = Mathf.Min(topBar, Mathf.Min(drop, belly)) - stroke;
                            break;
                        }
                        case 6:
                        {
                            float loop = Mathf.Abs(Vector2.Distance(p, new Vector2(0.00f, -0.18f)) - 0.26f);
                            float spine = ArcDistWrapped(p, new Vector2(0.16f, -0.02f), 0.44f, 0.80f * Mathf.PI, 0.34f * Mathf.PI);
                            d = Mathf.Min(loop, spine) - stroke;
                            break;
                        }
                        case 7:
                        {
                            float topBar = SegmentDist(p, new Vector2(-0.27f, 0.46f), new Vector2(0.27f, 0.46f));
                            float diag = SegmentDist(p, new Vector2(0.27f, 0.46f), new Vector2(-0.11f, -0.46f));
                            d = Mathf.Min(topBar, diag) - stroke;
                            break;
                        }
                        case 8:
                        {
                            float upper = Mathf.Abs(Vector2.Distance(p, new Vector2(0.00f, 0.23f)) - 0.21f);
                            float lower = Mathf.Abs(Vector2.Distance(p, new Vector2(0.00f, -0.21f)) - 0.25f);
                            d = Mathf.Min(upper, lower) - stroke;
                            break;
                        }
                        default:
                        {
                            float loop = Mathf.Abs(Vector2.Distance(p, new Vector2(0.00f, 0.18f)) - 0.26f);
                            float tail = ArcDistWrapped(p, new Vector2(-0.16f, 0.02f), 0.44f, -0.20f * Mathf.PI, 0.34f * Mathf.PI);
                            d = Mathf.Min(loop, tail) - stroke;
                            break;
                        }
                    }

                    float outerA = SmoothStep(0.08f, 0.03f, d);
                    float innerMask = SmoothStep(0.02f, -0.02f, d);
                    Color col = Color.Lerp(outline, fill, innerMask);
                    col.a = outerA;
                    pixels[y * size + x] = col;
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 96f);
        }

        private static Sprite BuildSparkleSprite()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(Mathf.Abs(nx)) * 0.6f + Mathf.Sqrt(Mathf.Abs(ny)) * 0.6f - 0.55f;
                    float a = SmoothStep(0.06f, -0.08f, d);
                    pixels[y * size + x] = new Color32(255, 255, 255, ToByte(a));
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 64f);
        }

        private static Texture2D BuildYarnWeaveTexture()
        {
            const int w = 256;
            const int h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            tex.anisoLevel = 8;
            var pixels = GetPixelBuffer(w * h);

            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h; // across thickness (0 = bottom, 1 = top)
                float edgeAlpha = SmoothStep(0.00f, 0.03f, v) * SmoothStep(1.00f, 0.97f, v);
                byte edgeA = ToByte(edgeAlpha);

                // Clean silky highlight + subtle center stitch dashes (crisp vector-cozy feel)
                float sheen = Mathf.Exp(-Mathf.Pow((v - 0.68f) * 5.0f, 2f)) * 0.14f;
                float underShade = Mathf.Exp(-Mathf.Pow((v - 0.14f) * 4.5f, 2f)) * 0.07f;
                float centerBand = SmoothStep(0.09f, 0.04f, Mathf.Abs(v - 0.5f));

                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w; // along yarn length
                    // Clean crisp center dashed stitch (2 dashes per tile)
                    float dashCycle = Mathf.Repeat(u * 2f, 1f);
                    float dashMask = SmoothStep(0.14f, 0.22f, dashCycle) * SmoothStep(0.86f, 0.78f, dashCycle);
                    float stitch = centerBand * dashMask * 0.15f;

                    byte shade = ToByte(Mathf.Clamp(1.0f + sheen - underShade - stitch, 0.78f, 1.16f));
                    pixels[y * w + x] = new Color32(shade, shade, shade, edgeA);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            CreatedAssets.Add(tex);
            return tex;
        }

        private static Sprite BuildDottedBgTile()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            tex.anisoLevel = 4;
            var pixels = GetPixelBuffer(size * size);

            Color paper = new Color(1.0f, 0.984f, 0.953f, 1f); // #FFFBF3
            Color dot = new Color(0.865f, 0.785f, 0.705f, 1f);   // crisp warm board dot

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - size * 0.5f;
                    float dy = (y + 0.5f) - size * 0.5f;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = SmoothStep(6.4f, 4.4f, dist);
                    pixels[y * size + x] = Color.Lerp(paper, dot, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            CreatedAssets.Add(tex);
            Sprite s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 160f);
            CreatedAssets.Add(s);
            return s;
        }

        private static float EllipsoidSdf(Vector2 p, Vector2 r)
        {
            float k0 = new Vector2(p.x / r.x, p.y / r.y).magnitude;
            float k1 = new Vector2(p.x / (r.x * r.x), p.y / (r.y * r.y)).magnitude;
            return k1 > 1e-6f ? k0 * (k0 - 1f) / k1 : -Mathf.Min(r.x, r.y);
        }

        private static float RoundedTriangleSdf(Vector2 p, Vector2 a, Vector2 b, Vector2 c, float r)
        {
            Vector2 e0 = b - a, e1 = c - b, e2 = a - c;
            Vector2 v0 = p - a, v1 = p - b, v2 = p - c;
            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            Vector2 d = Vector2.Min(
                Vector2.Min(
                    new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
                    new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))),
                new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x)));
            return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y) - r;
        }

        private static float Star5Sdf(Vector2 p, float outerR, float innerRatio)
        {
            // Polar 5-point star distance approximation (smooth, symmetric)
            float angle = Mathf.Atan2(p.y, p.x) - Mathf.PI * 0.5f;
            float sector = (Mathf.PI * 2f) / 5f;
            float a = Mathf.Repeat(angle, sector) - sector * 0.5f;
            float r = p.magnitude;
            Vector2 q = new Vector2(Mathf.Abs(Mathf.Sin(a)), Mathf.Cos(a)) * r;

            Vector2 tip = new Vector2(0f, outerR);
            Vector2 valley = new Vector2(Mathf.Sin(sector * 0.5f), Mathf.Cos(sector * 0.5f)) * (outerR * innerRatio);
            return -SignedDistToLine(q, tip, valley) - 0.04f;
        }

        private static float SignedDistToLine(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            float dist = (pa - ba * h).magnitude;
            float side = Mathf.Sign(pa.x * ba.y - pa.y * ba.x);
            return dist * side;
        }

        private static float SegmentDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude;
        }

        private static float ArcDistance(Vector2 p, Vector2 center, float radius, float minAngle, float maxAngle)
        {
            Vector2 d = p - center;
            float ang = Mathf.Atan2(d.y, d.x);
            if (ang < 0f) ang += Mathf.PI * 2f;
            float clamped = Mathf.Clamp(ang, minAngle, maxAngle);
            Vector2 closest = center + new Vector2(Mathf.Cos(clamped), Mathf.Sin(clamped)) * radius;
            return Vector2.Distance(p, closest);
        }

        private static Sprite BuildCatMarkingSprite(int patternIdx)
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = GetPixelBuffer(size * size);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float insideMask = SmoothStep(-0.032f, -0.058f, CatHeadSdf(nx, ny));
                    if (insideMask <= 0.001f)
                    {
                        pixels[y * size + x] = default;
                        continue;
                    }

                    float alpha = 0f;
                    if (patternIdx == 0)
                    {
                        // Signature calico left ear + curved forehead patch
                        float patch = EllipsoidSdf(new Vector2(nx + 0.36f, ny - 0.36f), new Vector2(0.46f, 0.48f));
                        alpha = SmoothStep(0.025f, -0.025f, patch) * 0.92f;
                    }
                    else if (patternIdx == 1)
                    {
                        // Signature calico right ear + curved forehead patch
                        float patch = EllipsoidSdf(new Vector2(nx - 0.36f, ny - 0.36f), new Vector2(0.46f, 0.48f));
                        alpha = SmoothStep(0.025f, -0.025f, patch) * 0.92f;
                    }
                    else if (patternIdx == 2)
                    {
                        // Dual ear cap + tabby forehead stripes
                        float leftCap = EllipsoidSdf(new Vector2(nx + 0.38f, ny - 0.48f), new Vector2(0.35f, 0.38f));
                        float rightCap = EllipsoidSdf(new Vector2(nx - 0.38f, ny - 0.48f), new Vector2(0.35f, 0.38f));
                        float s1 = SegmentDist(new Vector2(nx, ny), new Vector2(0f, 0.52f), new Vector2(0f, 0.30f)) - 0.034f;
                        float s2 = SegmentDist(new Vector2(nx, ny), new Vector2(-0.13f, 0.49f), new Vector2(-0.11f, 0.31f)) - 0.026f;
                        float s3 = SegmentDist(new Vector2(nx, ny), new Vector2(0.13f, 0.49f), new Vector2(0.11f, 0.31f)) - 0.026f;
                        float d = Mathf.Min(Mathf.Min(leftCap, rightCap), Mathf.Min(s1, Mathf.Min(s2, s3)));
                        alpha = SmoothStep(0.022f, -0.022f, d) * 0.90f;
                    }
                    else
                    {
                        // Left calico patch + cute lower-right cheek spot
                        float patch = EllipsoidSdf(new Vector2(nx + 0.38f, ny - 0.38f), new Vector2(0.43f, 0.46f));
                        float cheekSpot = EllipsoidSdf(new Vector2(nx - 0.46f, ny + 0.22f), new Vector2(0.22f, 0.18f));
                        alpha = SmoothStep(0.025f, -0.025f, Mathf.Min(patch, cheekSpot)) * 0.92f;
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255, ToByte(alpha * insideMask));
                }
            }

            tex.SetPixels32(pixels);
            return CreateSprite(tex, 256f);
        }

        private static float SmoothMin(float a, float b, float k)
        {
            float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / k);
            return Mathf.Lerp(b, a, h) - k * h * (1f - h);
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static Color AlphaOver(Color dst, Color src)
        {
            float outA = src.a + dst.a * (1f - src.a);
            if (outA < 1e-5f) return Color.clear;
            Color rgb = (src * src.a + dst * dst.a * (1f - src.a)) / outA;
            return new Color(rgb.r, rgb.g, rgb.b, outA);
        }
    }
}
