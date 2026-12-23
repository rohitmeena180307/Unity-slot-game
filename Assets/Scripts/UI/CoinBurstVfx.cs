using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SlotMachine.UI
{
    /// <summary>
    /// Self-contained procedural UI coin-burst VFX using pooled <see cref="Image"/> elements.
    /// Generates a crisp 32x32 shaded gold coin sprite at runtime so it requires zero external
    /// assets or ParticleSystem shaders and works identically in Editor and WebGL.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoinBurstVfx : MonoBehaviour
    {
        private const int CoinTextureSize = 32;

        [Tooltip("Parent RectTransform where pooled coin images are spawned (defaults to this RectTransform).")]
        [SerializeField] private RectTransform container = null;

        [Tooltip("Maximum number of pooled coin images allocated at startup.")]
        [Min(4)]
        [SerializeField] private int poolSize = 48;

        [Tooltip("Downward gravitational acceleration applied to coins in UI pixels/sec^2.")]
        [Min(0f)]
        [SerializeField] private float gravity = 1150f;

        private struct CoinParticle
        {
            public RectTransform Rect;
            public Image Image;
            public Vector2 Position;
            public Vector2 Velocity;
            public float Rotation;
            public float AngularSpeed;
            public float BaseScale;
            public float SpinPhase;
            public float SpinSpeed;
            public float Life;
            public float MaxLife;
            public bool Active;
        }

        private readonly List<CoinParticle> particles = new List<CoinParticle>();
        private Texture2D coinTexture;
        private Sprite coinSprite;
        private Coroutine burstCoroutine;
        private uint rngState = 0x9E3779B9u;

        private void Awake()
        {
            if (container == null)
            {
                container = GetComponent<RectTransform>();
            }

            CreateCoinSprite();
            BuildPool();
        }

        private void OnDisable()
        {
            StopAndClear();
        }

        private void OnDestroy()
        {
            StopAndClear();

            if (coinSprite != null)
            {
                Destroy(coinSprite);
                coinSprite = null;
            }

            if (coinTexture != null)
            {
                Destroy(coinTexture);
                coinTexture = null;
            }
        }

        private void OnValidate()
        {
            if (poolSize < 4)
            {
                poolSize = 4;
            }

            if (gravity < 0f)
            {
                gravity = 0f;
            }
        }

        /// <summary>
        /// Launches a radial coin fountain burst animated with unscaled time so it plays smoothly
        /// even during modal popups or paused gameplay.
        /// </summary>
        /// <param name="count">Number of coins to emit (clamped to pool size).</param>
        /// <param name="duration">Base lifetime in seconds for each emitted coin.</param>
        /// <param name="speedMultiplier">Multiplier applied to launch velocity.</param>
        public void PlayBurst(int count = 28, float duration = 1.6f, float speedMultiplier = 1f)
        {
            if (container == null || particles.Count == 0 || !isActiveAndEnabled)
            {
                return;
            }

            StopAndClear();

            int emitCount = Mathf.Clamp(count, 1, particles.Count);
            float safeDuration = Mathf.Max(0.25f, duration);
            float safeSpeed = Mathf.Max(0.2f, speedMultiplier);

            for (int i = 0; i < emitCount; i++)
            {
                CoinParticle p = particles[i];
                // Fan coins upward in a celebratory arc around 90 degrees (25..155 deg) plus subtle jitter.
                float angleDeg = NextRange(25f, 155f);
                float angleRad = angleDeg * Mathf.Deg2Rad;
                float speed = NextRange(460f, 880f) * safeSpeed;

                p.Position = new Vector2(NextRange(-28f, 28f), NextRange(-16f, 22f));
                p.Velocity = new Vector2(Mathf.Cos(angleRad) * speed, Mathf.Sin(angleRad) * speed);
                p.Rotation = NextRange(0f, 360f);
                p.AngularSpeed = NextRange(-320f, 320f);
                p.BaseScale = NextRange(0.75f, 1.35f);
                p.SpinPhase = NextRange(0f, Mathf.PI * 2f);
                p.SpinSpeed = NextRange(8f, 16f);
                p.Life = 0f;
                p.MaxLife = safeDuration * NextRange(0.72f, 1.15f);
                p.Active = true;

                p.Rect.anchoredPosition = p.Position;
                p.Rect.localRotation = Quaternion.Euler(0f, 0f, p.Rotation);
                p.Rect.localScale = new Vector3(p.BaseScale, p.BaseScale, 1f);
                p.Image.color = Color.white;
                p.Rect.gameObject.SetActive(true);
                particles[i] = p;
            }

            burstCoroutine = StartCoroutine(BurstRoutine());
        }

        /// <summary>
        /// Stops any active burst animation and immediately hides all pooled coin particles.
        /// </summary>
        public void StopAndClear()
        {
            if (burstCoroutine != null)
            {
                StopCoroutine(burstCoroutine);
                burstCoroutine = null;
            }

            for (int i = 0; i < particles.Count; i++)
            {
                CoinParticle p = particles[i];
                p.Active = false;
                if (p.Rect != null)
                {
                    p.Rect.gameObject.SetActive(false);
                }

                particles[i] = p;
            }
        }

        private IEnumerator BurstRoutine()
        {
            bool anyActive = true;

            while (anyActive)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                anyActive = false;

                for (int i = 0; i < particles.Count; i++)
                {
                    CoinParticle p = particles[i];
                    if (!p.Active)
                    {
                        continue;
                    }

                    p.Life += dt;
                    if (p.Life >= p.MaxLife)
                    {
                        p.Active = false;
                        p.Rect.gameObject.SetActive(false);
                        particles[i] = p;
                        continue;
                    }

                    anyActive = true;
                    p.Velocity.y -= gravity * dt;
                    p.Position += p.Velocity * dt;
                    p.Rotation += p.AngularSpeed * dt;
                    p.SpinPhase += p.SpinSpeed * dt;

                    float normalizedLife = p.Life / p.MaxLife;
                    // Fade out smoothly over the final 35% of lifetime.
                    float alpha = normalizedLife > 0.65f
                        ? Mathf.Clamp01(1f - (normalizedLife - 0.65f) / 0.35f)
                        : 1f;

                    // Horizontal cosine wobble fakes a tumbling 3D coin spin in 2D UI.
                    float flipWidth = Mathf.Lerp(0.28f, 1f, Mathf.Abs(Mathf.Cos(p.SpinPhase)));
                    p.Rect.anchoredPosition = p.Position;
                    p.Rect.localRotation = Quaternion.Euler(0f, 0f, p.Rotation);
                    p.Rect.localScale = new Vector3(p.BaseScale * flipWidth, p.BaseScale, 1f);
                    p.Image.color = new Color(1f, 1f, 1f, alpha);

                    particles[i] = p;
                }

                yield return null;
            }

            burstCoroutine = null;
        }

        private void CreateCoinSprite()
        {
            coinTexture = new Texture2D(CoinTextureSize, CoinTextureSize, TextureFormat.RGBA32, mipChain: false);
            coinTexture.name = "ProceduralCoinTex";
            coinTexture.wrapMode = TextureWrapMode.Clamp;
            coinTexture.filterMode = FilterMode.Bilinear;

            float center = (CoinTextureSize - 1) * 0.5f;
            float outerRadius = center - 0.8f;
            float rimRadius = outerRadius - 3.2f;

            Color rimColor = new Color(0.76f, 0.48f, 0.06f, 1f);
            Color baseGold = new Color(1f, 0.82f, 0.18f, 1f);
            Color brightHighlight = new Color(1f, 0.97f, 0.68f, 1f);

            Color[] pixels = new Color[CoinTextureSize * CoinTextureSize];
            for (int y = 0; y < CoinTextureSize; y++)
            {
                for (int x = 0; x < CoinTextureSize; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    if (dist > outerRadius + 0.8f)
                    {
                        pixels[y * CoinTextureSize + x] = Color.clear;
                        continue;
                    }

                    // Soft 1px edge anti-aliasing.
                    float edgeAlpha = Mathf.Clamp01((outerRadius + 0.8f - dist) / 1.2f);
                    Color color;

                    if (dist > rimRadius)
                    {
                        color = Color.Lerp(baseGold, rimColor, 0.65f);
                    }
                    else
                    {
                        // Top-left specular shading for a crisp metallic look.
                        float light = Mathf.Clamp01(0.55f + (-dx + dy) / (CoinTextureSize * 0.8f));
                        color = Color.Lerp(rimColor, baseGold, Mathf.Clamp01(0.45f + light * 0.6f));
                        if (light > 0.72f)
                        {
                            color = Color.Lerp(color, brightHighlight, (light - 0.72f) / 0.28f);
                        }
                    }

                    color.a = edgeAlpha;
                    pixels[y * CoinTextureSize + x] = color;
                }
            }

            coinTexture.SetPixels(pixels);
            coinTexture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            coinSprite = Sprite.Create(
                coinTexture,
                new Rect(0f, 0f, CoinTextureSize, CoinTextureSize),
                new Vector2(0.5f, 0.5f),
                100f);
            coinSprite.name = "ProceduralCoinSprite";
        }

        private void BuildPool()
        {
            if (container == null)
            {
                return;
            }

            for (int i = 0; i < poolSize; i++)
            {
                GameObject go = new GameObject($"Coin_{i}", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(container, false);
                go.SetActive(false);

                RectTransform rect = go.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(36f, 36f);

                Image img = go.GetComponent<Image>();
                img.sprite = coinSprite;
                img.raycastTarget = false;
                img.preserveAspect = true;

                particles.Add(new CoinParticle
                {
                    Rect = rect,
                    Image = img,
                    Active = false
                });
            }
        }

        private float NextRange(float min, float max)
        {
            rngState ^= rngState << 13;
            rngState ^= rngState >> 17;
            rngState ^= rngState << 5;
            float unit = (rngState & 0xFFFFFFu) / (float)0x1000000u;
            return min + (max - min) * unit;
        }
    }
}
