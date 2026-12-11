using System.Collections.Generic;
using UnityEngine;

namespace UntangleCat.Visuals
{
    /// <summary>
    /// Spawns lightweight star, heart, and sparkle particle bursts when yarn pairs clear or a stage finishes.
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
            public bool IsRing;
            public Color BaseColor;
        }

        private readonly List<ParticleItem> _items = new List<ParticleItem>();

        public static void SpawnPairClearBurst(Vector2 worldPos, Color yarnColor, Transform parent = null)
        {
            var go = new GameObject("PairClearBurst");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
            var burst = go.AddComponent<ConfettiBurst>();
            burst.Emit(14, yarnColor, 2.8f, 0.55f);
        }

        public static void SpawnTrailSparkle(Vector2 worldPos, Color yarnColor, Transform parent = null)
        {
            var go = new GameObject("TrailSparkle");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
            var burst = go.AddComponent<ConfettiBurst>();
            burst.Emit(3, yarnColor, 0.95f, 0.28f);
        }

        public static void SpawnBonkRing(Vector2 worldPos, Transform parent = null)
        {
            var go = new GameObject("BonkImpactRing");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
            var burst = go.AddComponent<ConfettiBurst>();
            burst.EmitBonkRing();
        }

        public static void SpawnVictoryBurst(Vector2 worldPos, Transform parent = null)
        {
            var go = new GameObject("VictoryBurst");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
            var burst = go.AddComponent<ConfettiBurst>();
            burst.Emit(30, new Color(1f, 0.72f, 0.15f, 1f), 4.2f, 0.95f, rainbow: true);
        }

        private void Emit(int count, Color primaryColor, float maxSpeed, float duration, bool rainbow = false)
        {
            Color[] victoryColors =
            {
                new Color(1f, 0.74f, 0.12f),
                new Color(0.95f, 0.35f, 0.58f),
                new Color(0.15f, 0.78f, 0.88f),
                new Color(0.56f, 0.38f, 0.96f),
                new Color(0.20f, 0.82f, 0.52f)
            };

            for (int i = 0; i < count; i++)
            {
                var pGo = new GameObject("P");
                pGo.transform.SetParent(transform, false);

                var sr = pGo.AddComponent<SpriteRenderer>();
                int pick = i % 3;
                sr.sprite = pick == 0 ? SpriteLibrary.StarFilled : (pick == 1 ? SpriteLibrary.HeartFilled : SpriteLibrary.Sparkle);
                sr.sortingOrder = 500;

                Color col = rainbow
                    ? victoryColors[i % victoryColors.Length]
                    : Color.Lerp(primaryColor, Color.white, (i % 3) * 0.22f);
                if (pick == 1 && !rainbow)
                {
                    col = Color.Lerp(primaryColor, new Color(1f, 0.4f, 0.65f), 0.5f);
                }

                sr.color = col;

                float angle = (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.25f, 0.25f);
                float speed = Random.Range(maxSpeed * 0.45f, maxSpeed);
                float scale = Random.Range(0.16f, 0.30f);

                pGo.transform.localScale = Vector3.one * scale;

                _items.Add(new ParticleItem
                {
                    Tr = pGo.transform,
                    Sr = sr,
                    Velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed,
                    AngularVel = Random.Range(-320f, 320f),
                    Age = 0f,
                    Lifetime = Random.Range(duration * 0.75f, duration),
                    StartScale = scale,
                    EndScale = scale * 0.35f,
                    IsRing = false,
                    BaseColor = col
                });
            }
        }

        private void EmitBonkRing()
        {
            var ringGo = new GameObject("RedRing");
            ringGo.transform.SetParent(transform, false);
            var sr = ringGo.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteLibrary.HaloRing;
            sr.sortingOrder = 520;
            Color red = new Color(0.96f, 0.24f, 0.30f, 1f);
            sr.color = red;
            ringGo.transform.localScale = Vector3.one * 0.65f;

            _items.Add(new ParticleItem
            {
                Tr = ringGo.transform,
                Sr = sr,
                Velocity = Vector2.zero,
                AngularVel = 0f,
                Age = 0f,
                Lifetime = 0.42f,
                StartScale = 0.72f,
                EndScale = 1.38f,
                IsRing = true,
                BaseColor = red
            });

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
                    item.Tr.localScale = Vector3.one * scale;
                }
                else
                {
                    item.Velocity *= Mathf.Pow(0.12f, dt);
                    item.Velocity.y -= 2.2f * dt;
                    item.Tr.localPosition += new Vector3(item.Velocity.x, item.Velocity.y, 0f) * dt;
                    item.Tr.Rotate(0f, 0f, item.AngularVel * dt);

                    float scale = Mathf.Lerp(item.StartScale, item.EndScale, t);
                    item.Tr.localScale = Vector3.one * scale;
                }

                Color c = item.BaseColor;
                c.a = 1f - t * t;
                item.Sr.color = c;
            }

            if (!anyAlive)
            {
                Destroy(gameObject);
            }
        }
    }
}
