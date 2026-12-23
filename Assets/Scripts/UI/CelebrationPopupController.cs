using System;
using System.Collections;
using SlotMachine.Economy;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SlotMachine.UI
{
    /// <summary>
    /// Gold-framed celebration modal for Jackpot, Free Spins Unlocked, and Big Win moments.
    /// Designed to live on an active UI root (such as <c>Canvas</c>) so fade, scale, rolling
    /// counter, coin-burst, and cabinet-shake coroutines run reliably while <c>celebrationRoot</c>
    /// starts inactive.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CelebrationPopupController : MonoBehaviour
    {
        [Header("Overlay References")]
        [Tooltip("Root GameObject toggled active/inactive for the celebration overlay.")]
        [SerializeField] private GameObject celebrationRoot = null;

        [Tooltip("CanvasGroup controlling fade and blocking raycasts during transitions.")]
        [SerializeField] private CanvasGroup canvasGroup = null;

        [Tooltip("Inner modal panel Transform animated with a punch scale-in.")]
        [SerializeField] private RectTransform panelTransform = null;

        [Tooltip("Headline title text (JACKPOT!, FREE SPINS UNLOCKED!, BIG WIN!).")]
        [SerializeField] private TMP_Text titleText = null;

        [Tooltip("Supporting detail text (e.g., line + jackpot breakdown or +X free spins).")]
        [SerializeField] private TMP_Text subtitleText = null;

        [Tooltip("Large animated payout counter text.")]
        [SerializeField] private TMP_Text amountText = null;

        [Header("Dismiss Button")]
        [SerializeField] private Button collectButton = null;
        [SerializeField] private TMP_Text collectButtonLabel = null;

        [Header("VFX & Shake")]
        [Tooltip("Procedural UI coin-burst VFX triggered when the celebration opens.")]
        [SerializeField] private CoinBurstVfx coinBurstVfx = null;

        [Tooltip("Optional cabinet RectTransform shaken briefly on big celebrations.")]
        [SerializeField] private RectTransform cabinetShakeTarget = null;

        [Header("Timing")]
        [Tooltip("Seconds spent fading and scaling the modal in/out.")]
        [Min(0f)]
        [SerializeField] private float animDuration = 0.22f;

        [Tooltip("Seconds spent rolling amountText from 0 up to the final payout.")]
        [Min(0f)]
        [SerializeField] private float countRollDuration = 0.9f;

        [Tooltip("Brief guard period preventing accidental immediate dismissal.")]
        [Min(0f)]
        [SerializeField] private float inputGuardSeconds = 0.35f;

        private Vector3 basePanelScale = Vector3.one;
        private bool baseScaleCached;

        private Vector2 baseCabinetPosition;
        private bool cabinetPosCached;

        private float dismissReadyTime;
        private Coroutine animCoroutine;
        private Coroutine countCoroutine;
        private Coroutine shakeCoroutine;

        /// <summary>
        /// Gets a value indicating whether the celebration modal is currently open.
        /// </summary>
        public bool IsOpen { get; private set; }

        /// <summary>
        /// Gets a value indicating whether the input guard has elapsed and the modal can be dismissed.
        /// </summary>
        public bool CanDismiss => IsOpen && Time.unscaledTime >= dismissReadyTime;

        /// <summary>
        /// Raised whenever celebration visibility changes between open (<c>true</c>) and closed (<c>false</c>).
        /// </summary>
        public event Action<bool> OnVisibilityChanged;

        private void Awake()
        {
            if (canvasGroup == null && celebrationRoot != null)
            {
                canvasGroup = celebrationRoot.GetComponent<CanvasGroup>();
            }

            CacheBaseTransforms();

            if (collectButton != null)
            {
                collectButton.onClick.AddListener(HandleCollectClicked);
            }

            if (!IsOpen)
            {
                ApplyHiddenImmediate();
            }
        }

        private void OnDisable()
        {
            StopAllAnimationsAndRestore();
        }

        private void OnDestroy()
        {
            if (collectButton != null)
            {
                collectButton.onClick.RemoveListener(HandleCollectClicked);
            }
        }

        private void OnValidate()
        {
            if (animDuration < 0f)
            {
                animDuration = 0f;
            }

            if (countRollDuration < 0f)
            {
                countRollDuration = 0f;
            }

            if (inputGuardSeconds < 0f)
            {
                inputGuardSeconds = 0f;
            }
        }

        /// <summary>
        /// Opens the celebration popup tailored to Jackpot, Free Spins Unlocked, or Big Win outcomes.
        /// Triggers rolling payout animation, coin burst VFX, and optional cabinet shake.
        /// </summary>
        /// <param name="result">Evaluated spin outcome to celebrate.</param>
        /// <param name="freeSpinsAwarded">Number of free spins awarded if <see cref="SpinResult.TriggeredBonus"/> is true.</param>
        public void ShowCelebration(SpinResult result, int freeSpinsAwarded)
        {
            CacheBaseTransforms();
            StopAllAnimationsAndRestore();

            string heading;
            string subtitle;
            Color accentColor;
            int burstCount;
            float burstDuration;
            float burstSpeed;
            float shakeDuration;
            float shakeMagnitude;

            if (result.IsJackpotWin)
            {
                heading = "JACKPOT!";
                subtitle = result.JackpotPayout > 0
                    ? $"LINE {result.BasePayout:N0} + JACKPOT {result.JackpotPayout:N0}"
                    : "TRIPLE LUCKY 7!";
                accentColor = new Color(1f, 0.88f, 0.28f, 1f);
                burstCount = 48;
                burstDuration = 2.2f;
                burstSpeed = 1.25f;
                shakeDuration = 0.7f;
                shakeMagnitude = 14f;
            }
            else if (result.TriggeredBonus)
            {
                heading = "FREE SPINS UNLOCKED!";
                // Avoid repeating "+X FREE SPINS" in both subtitle and amount when there is no credit payout.
                if (result.Payout > 0)
                {
                    subtitle = freeSpinsAwarded > 0
                        ? $"+{freeSpinsAwarded} FREE SPINS"
                        : "BONUS ROUND TRIGGERED!";
                }
                else
                {
                    subtitle = freeSpinsAwarded > 0 ? "BONUS ROUND!" : "BONUS TRIGGERED!";
                }

                accentColor = new Color(0.45f, 0.94f, 1f, 1f);
                burstCount = 32;
                burstDuration = 1.7f;
                burstSpeed = 1.05f;
                shakeDuration = 0.4f;
                shakeMagnitude = 8f;
            }
            else
            {
                heading = "BIG WIN!";
                subtitle = !string.IsNullOrEmpty(result.WinDescription)
                    ? result.WinDescription
                    : "HUGE PAYOUT!";
                accentColor = new Color(1f, 0.84f, 0.3f, 1f);
                burstCount = 36;
                burstDuration = 1.85f;
                burstSpeed = 1.12f;
                shakeDuration = 0.45f;
                shakeMagnitude = 10f;
            }

            if (titleText != null)
            {
                titleText.text = heading;
                titleText.color = accentColor;
            }

            if (subtitleText != null)
            {
                subtitleText.text = subtitle;
            }

            if (collectButtonLabel != null)
            {
                collectButtonLabel.text = "COLLECT";
            }

            if (celebrationRoot != null)
            {
                celebrationRoot.SetActive(true);
            }

            bool wasOpen = IsOpen;
            IsOpen = true;
            dismissReadyTime = Time.unscaledTime + inputGuardSeconds;

            if (canvasGroup != null)
            {
                canvasGroup.interactable = true;
                canvasGroup.blocksRaycasts = true;
            }

            if (!wasOpen)
            {
                OnVisibilityChanged?.Invoke(true);
            }

            if (isActiveAndEnabled && animDuration > 0f)
            {
                Vector3 startScale = basePanelScale * 0.8f;
                if (canvasGroup != null)
                {
                    canvasGroup.alpha = 0f;
                }

                if (panelTransform != null)
                {
                    panelTransform.localScale = startScale;
                }

                animCoroutine = StartCoroutine(FadeScaleRoutine(0f, 1f, startScale, basePanelScale, deactivateOnEnd: false));
            }
            else
            {
                if (canvasGroup != null)
                {
                    canvasGroup.alpha = 1f;
                }

                if (panelTransform != null)
                {
                    panelTransform.localScale = basePanelScale;
                }
            }

            if (amountText != null)
            {
                if (result.Payout > 0)
                {
                    bool showCreditUnit = result.TriggeredBonus && !result.IsJackpotWin;
                    string prefix = showCreditUnit ? "+" : string.Empty;
                    string suffix = showCreditUnit ? " CREDITS" : string.Empty;

                    if (isActiveAndEnabled && countRollDuration > 0f)
                    {
                        countCoroutine = StartCoroutine(RollAmountRoutine(result.Payout, prefix, suffix));
                    }
                    else
                    {
                        amountText.text = $"{prefix}{result.Payout:N0}{suffix}";
                    }
                }
                else
                {
                    amountText.text = result.TriggeredBonus && freeSpinsAwarded > 0
                        ? $"+{freeSpinsAwarded} FREE SPINS"
                        : "0";
                }
            }

            if (coinBurstVfx != null)
            {
                coinBurstVfx.PlayBurst(burstCount, burstDuration, burstSpeed);
            }

            if (cabinetShakeTarget != null && isActiveAndEnabled && shakeDuration > 0f)
            {
                shakeCoroutine = StartCoroutine(ShakeCabinetRoutine(shakeDuration, shakeMagnitude));
            }
        }

        /// <summary>
        /// Closes the celebration popup immediately stopping shake/burst effects and restoring layout.
        /// </summary>
        public void Hide()
        {
            if (!IsOpen)
            {
                return;
            }

            IsOpen = false;
            StopSecondaryAnimationsAndRestore();

            if (canvasGroup != null)
            {
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }

            OnVisibilityChanged?.Invoke(false);

            if (animCoroutine != null)
            {
                StopCoroutine(animCoroutine);
                animCoroutine = null;
            }

            if (celebrationRoot != null && celebrationRoot.activeInHierarchy && isActiveAndEnabled && animDuration > 0f)
            {
                animCoroutine = StartCoroutine(FadeScaleRoutine(
                    fromAlpha: canvasGroup != null ? canvasGroup.alpha : 1f,
                    toAlpha: 0f,
                    fromScale: panelTransform != null ? panelTransform.localScale : basePanelScale,
                    toScale: basePanelScale * 0.9f,
                    deactivateOnEnd: true));
            }
            else
            {
                ApplyHiddenImmediate();
            }
        }

        private void HandleCollectClicked()
        {
            if (!CanDismiss)
            {
                return;
            }

            Hide();
        }

        private IEnumerator FadeScaleRoutine(
            float fromAlpha,
            float toAlpha,
            Vector3 fromScale,
            Vector3 toScale,
            bool deactivateOnEnd)
        {
            float elapsed = 0f;

            while (elapsed < animDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / animDuration);
                float eased = 1f - (1f - u) * (1f - u);

                if (canvasGroup != null)
                {
                    canvasGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, eased);
                }

                if (panelTransform != null)
                {
                    panelTransform.localScale = Vector3.LerpUnclamped(fromScale, toScale, eased);
                }

                yield return null;
            }

            if (canvasGroup != null)
            {
                canvasGroup.alpha = toAlpha;
            }

            if (panelTransform != null)
            {
                panelTransform.localScale = toScale;
            }

            animCoroutine = null;

            if (deactivateOnEnd && celebrationRoot != null)
            {
                celebrationRoot.SetActive(false);
            }
        }

        private IEnumerator RollAmountRoutine(int targetAmount, string prefix, string suffix)
        {
            float elapsed = 0f;
            int lastShown = -1;

            while (elapsed < countRollDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / countRollDuration);
                float eased = 1f - Mathf.Pow(1f - u, 3f);
                int current = Mathf.RoundToInt(Mathf.Lerp(0f, targetAmount, eased));

                if (current != lastShown)
                {
                    lastShown = current;
                    amountText.text = $"{prefix}{current:N0}{suffix}";
                }

                yield return null;
            }

            amountText.text = $"{prefix}{targetAmount:N0}{suffix}";
            countCoroutine = null;
        }

        private IEnumerator ShakeCabinetRoutine(float duration, float magnitude)
        {
            float elapsed = 0f;
            uint seed = 0xA3B1C2D3u;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float damping = 1f - Mathf.Clamp01(elapsed / duration);
                float ox = NextSigned(ref seed) * magnitude * damping;
                float oy = NextSigned(ref seed) * magnitude * 0.6f * damping;

                if (cabinetShakeTarget != null)
                {
                    cabinetShakeTarget.anchoredPosition = baseCabinetPosition + new Vector2(ox, oy);
                }

                yield return null;
            }

            RestoreCabinetPosition();
            shakeCoroutine = null;
        }

        private void StopAllAnimationsAndRestore()
        {
            if (animCoroutine != null)
            {
                StopCoroutine(animCoroutine);
                animCoroutine = null;
            }

            StopSecondaryAnimationsAndRestore();
        }

        private void StopSecondaryAnimationsAndRestore()
        {
            if (countCoroutine != null)
            {
                StopCoroutine(countCoroutine);
                countCoroutine = null;
            }

            if (shakeCoroutine != null)
            {
                StopCoroutine(shakeCoroutine);
                shakeCoroutine = null;
            }

            RestoreCabinetPosition();

            if (coinBurstVfx != null)
            {
                coinBurstVfx.StopAndClear();
            }
        }

        private void ApplyHiddenImmediate()
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }

            if (panelTransform != null)
            {
                panelTransform.localScale = basePanelScale;
            }

            if (celebrationRoot != null)
            {
                celebrationRoot.SetActive(false);
            }
        }

        private void CacheBaseTransforms()
        {
            if (!baseScaleCached && panelTransform != null)
            {
                basePanelScale = panelTransform.localScale;
                baseScaleCached = true;
            }

            if (!cabinetPosCached && cabinetShakeTarget != null)
            {
                baseCabinetPosition = cabinetShakeTarget.anchoredPosition;
                cabinetPosCached = true;
            }
        }

        private void RestoreCabinetPosition()
        {
            if (cabinetPosCached && cabinetShakeTarget != null)
            {
                cabinetShakeTarget.anchoredPosition = baseCabinetPosition;
            }
        }

        private static float NextSigned(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return ((state & 0xFFFFu) / 32767.5f) - 1f;
        }
    }
}
