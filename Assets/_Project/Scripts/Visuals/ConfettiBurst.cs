using System.Collections.Generic;
using UnityEngine;

namespace UntangleCat.Visuals
{
    /// <summary>
    /// Spawns lightweight, object-pooled star, heart, and sparkle particle bursts when yarn pairs clear or a stage finishes.
    /// Zero per-burst GameObject allocations once warmed.
    /// </summary>
    public class ConfettiBurst : MonoBehaviour
    {
        private class ParticleItem
        {
            public Transform Tr;
            public SpriteRenderer Sr;
            public Vector2 Velocity;
            public float AngularVel;
            public float Age;
            public float Lifetime;
            public float StartScale;
            public float EndScale;
            public float Gravity;
            public float DragBase;
            public bool IsRing;
            public bool PopCurve;
            public Color BaseColor;
        }

        private static readonly Color[] VictoryColors =
        {
            new Color(1f, 0.74f, 0.12f),
            new Color(0.95f, 0.35f, 0.58f),
            new Color(0.15f, 0.78f, 0.88f),
            new Color(0.56f, 0.38f, 0.96f),
            new Color(0.20f, 0.82f, 0.52f)
        };

        private static readonly Stack<ConfettiBurst> BurstPool = new Stack<ConfettiBurst>(16);
        private static readonly Stack<SpriteRenderer> RendererPool = new Stack<SpriteRenderer>(128);
        private static readonly Stack<ParticleItem> ItemPool = new Stack<ParticleItem>(128);

        private readonly List<ParticleItem> _items = new List<ParticleItem>(32);

        public static void SpawnPairClearBurst(Vector2 worldPos, Color yarnColor, Transform parent = null)
        {
            var burst = RentBurst(worldPos, parent);
            burst.EmitPairConnectCelebration(yarnColor);
        }

        public static void SpawnTrailSparkle(Vector2 worldPos, Color yarnColor, Transform parent = null)
        {
            var burst = RentBurst(worldPos, parent);
            burst.Emit(4, Color.Lerp(yarnColor, Color.white, 0.35f), 0.90f, 0.32f, rainbow: false, gravity: -0.45f, minScale: 0.09f, maxScale: 0.18f);
        }

        public static void SpawnBonkRing(Vector2 worldPos, Transform parent = null)
        {
            var burst = RentBurst(worldPos, parent);
            burst.EmitBonkRing();
        }

        public static void SpawnVictoryBurst(Vector2 worldPos, Transform parent = null)
        {
            var burst = RentBurst(worldPos, parent);
            burst.Emit(30, new Color(1f, 0.72f, 0.15f, 1f), 4.2f, 0.95f, rainbow: true);
        }

        private static ConfettiBurst RentBurst(Vector2 worldPos, Transform parent)
        {
            ConfettiBurst burst = null;
            while (BurstPool.Count > 0)
            {
                burst = BurstPool.Pop();
                if (burst != null) break;
            }

            if (burst == null)
            {
                var go = new GameObject("ConfettiBurst");
                burst = go.AddComponent<ConfettiBurst>();
            }

            Transform tr = burst.transform;
            if (tr.parent != parent)
            {
                tr.SetParent(parent, false);
            }
            tr.position = new Vector3(worldPos.x, worldPos.y, 0f);
            burst.gameObject.SetActive(true);
            return burst;
        }

        private SpriteRenderer RentRenderer(Transform parent)
        {
            SpriteRenderer sr = null;
            while (RendererPool.Count > 0)
            {
                sr = RendererPool.Pop();
                if (sr != null) break;
            }

            if (sr == null)
            {
                var go = new GameObject("P");
                sr = go.AddComponent<SpriteRenderer>();
            }

            Transform tr = sr.transform;
            if (tr.parent != parent)
            {
                tr.SetParent(parent, false);
            }
            tr.localPosition = Vector3.zero;
            tr.localRotation = Quaternion.identity;
            sr.gameObject.SetActive(true);
            return sr;
        }

        private static ParticleItem RentItem()
        {
            return ItemPool.Count > 0 ? ItemPool.Pop() : new ParticleItem();
        }

        private void ReturnAllItemsToPool()
        {
            for (int i = 0; i < _items.Count; i++)
            {
                ParticleItem item = _items[i];
                if (item.Sr != null)
                {
                    item.Sr.gameObject.SetActive(false);
                    RendererPool.Push(item.Sr);
                }
                item.Tr = null;
                item.Sr = null;
                ItemPool.Push(item);
            }
            _items.Clear();
        }

        private void EmitPairConnectCelebration(Color yarnColor)
        {
            // 1. Soft glowing flash at the connection midpoint
            SpawnExpandingSprite(
                SpriteLibrary.SoftShadow,
                Color.Lerp(yarnColor, Color.white, 0.72f),
                655,
                0.35f,
                1.55f,
                0.28f);

            // 2. Dual expanding celebration rings (yarn tint + warm cream/gold accent)
            SpawnExpandingSprite(
                SpriteLibrary.HaloRing,
                Color.Lerp(yarnColor, Color.white, 0.18f),
                660,
                0.32f,
                1.65f,
                0.48f);

            SpawnExpandingSprite(
                SpriteLibrary.HaloRing,
                new Color(1.0f, 0.92f, 0.62f, 0.95f),
                662,
                0.22f,
                1.18f,
                0.36f);

            // 3. Fast radial inner sparkle starburst
            Emit(12, Color.Lerp(yarnColor, Color.white, 0.48f), 3.7f, 0.46f, rainbow: false, gravity: -0.45f, upwardBias: 0f, minScale: 0.14f, maxScale: 0.26f, forceSparkles: true, popCurve: true);

            // 4. Floating stars & rosy hearts confetti
            Emit(14, yarnColor, 3.1f, 0.78f, rainbow: false, gravity: -1.65f, upwardBias: 0.85f, minScale: 0.20f, maxScale: 0.35f, forceSparkles: false, popCurve: true);
        }

        private void SpawnExpandingSprite(Sprite sprite, Color col, int sortOrder, float startScale, float endScale, float duration)
        {
            SpriteRenderer sr = RentRenderer(transform);
            Transform tr = sr.transform;
            sr.sprite = sprite;
            sr.sortingOrder = sortOrder;
            sr.color = col;
            tr.localScale = new Vector3(startScale, startScale, 1f);

            ParticleItem item = RentItem();
            item.Tr = tr;
            item.Sr = sr;
            item.Velocity = Vector2.zero;
            item.AngularVel = 0f;
            item.Age = 0f;
            item.Lifetime = duration;
            item.StartScale = startScale;
            item.EndScale = endScale;
            item.Gravity = 0f;
            item.DragBase = 1f;
            item.IsRing = true;
            item.PopCurve = false;
            item.BaseColor = col;
            _items.Add(item);
        }

        private void Emit(
            int count,
            Color primaryColor,
            float maxSpeed,
            float duration,
            bool rainbow = false,
            float gravity = -2.2f,
            float upwardBias = 0f,
            float minScale = 0.16f,
            float maxScale = 0.30f,
            bool forceSparkles = false,
            bool popCurve = false)
        {
            for (int i = 0; i < count; i++)
            {
                SpriteRenderer sr = RentRenderer(transform);
                Transform tr = sr.transform;

                int pick = forceSparkles ? (i % 2 == 0 ? 2 : 0) : (i % 3);
                sr.sprite = pick == 0 ? SpriteLibrary.StarFilled : (pick == 1 ? SpriteLibrary.HeartFilled : SpriteLibrary.Sparkle);
                sr.sortingOrder = 650 + (pick == 2 ? 4 : 0);

                Color col = rainbow
                    ? VictoryColors[i % VictoryColors.Length]
                    : Color.Lerp(primaryColor, Color.white, (i % 3) * 0.24f);
                if (pick == 1 && !rainbow)
                {
                    col = Color.Lerp(primaryColor, new Color(1f, 0.42f, 0.66f), 0.52f);
                }
                else if (pick == 0 && !rainbow && i % 4 == 0)
                {
                    col = new Color(1.0f, 0.84f, 0.30f, 1f);
                }

                sr.color = col;

                float angle = (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.24f, 0.24f);
                float speed = Random.Range(maxSpeed * 0.45f, maxSpeed);
                float scale = Random.Range(minScale, maxScale);

                tr.localScale = new Vector3(scale, scale, 1f);

                Vector2 vel = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;
                vel.y += upwardBias;

                ParticleItem item = RentItem();
                item.Tr = tr;
                item.Sr = sr;
                item.Velocity = vel;
                item.AngularVel = Random.Range(-380f, 380f);
                item.Age = 0f;
                item.Lifetime = Random.Range(duration * 0.75f, duration);
                item.StartScale = scale;
                item.EndScale = popCurve ? scale * 0.15f : scale * 0.35f;
                item.Gravity = gravity;
                item.DragBase = forceSparkles ? 0.06f : 0.12f;
                item.IsRing = false;
                item.PopCurve = popCurve;
                item.BaseColor = col;
                _items.Add(item);
            }
        }

        private void EmitBonkRing()
        {
            Color red = new Color(0.96f, 0.24f, 0.30f, 1f);
            SpawnExpandingSprite(SpriteLibrary.HaloRing, red, 670, 0.72f, 1.38f, 0.42f);
            Emit(6, red, 1.8f, 0.32f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            bool anyAlive = false;

            for (int i = 0; i < _items.Count; i++)
            {
                ParticleItem item = _items[i];
                if (item.Age >= item.Lifetime) continue;

                anyAlive = true;
                item.Age += dt;
                float t = Mathf.Clamp01(item.Age / item.Lifetime);

                if (item.IsRing)
                {
                    float eased = 1f - Mathf.Pow(1f - t, 3f);
                    float scale = Mathf.Lerp(item.StartScale, item.EndScale, eased);
                    item.Tr.localScale = new Vector3(scale, scale, 1f);
                }
                else
                {
                    item.Velocity *= Mathf.Pow(item.DragBase, dt);
                    item.Velocity.y += item.Gravity * dt;
                    Vector3 pos = item.Tr.localPosition;
                    pos.x += item.Velocity.x * dt;
                    pos.y += item.Velocity.y * dt;
                    item.Tr.localPosition = pos;
                    item.Tr.Rotate(0f, 0f, item.AngularVel * dt);

                    float scale;
                    if (item.PopCurve)
                    {
                        scale = t < 0.20f
                            ? Mathf.Lerp(item.StartScale * 0.45f, item.StartScale * 1.18f, t / 0.20f)
                            : Mathf.Lerp(item.StartScale * 1.18f, item.EndScale, (t - 0.20f) / 0.80f);
                    }
                    else
                    {
                        scale = Mathf.Lerp(item.StartScale, item.EndScale, t);
                    }
                    item.Tr.localScale = new Vector3(scale, scale, 1f);
                }

                Color c = item.BaseColor;
                c.a = item.BaseColor.a * (1f - t * t);
                item.Sr.color = c;
            }

            if (!anyAlive)
            {
                ReturnAllItemsToPool();
                gameObject.SetActive(false);
                BurstPool.Push(this);
            }
        }

        private void OnDestroy()
        {
            ReturnAllItemsToPool();
        }
    }
}
