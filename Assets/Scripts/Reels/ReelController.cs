using System;
using System.Collections;
using System.Collections.Generic;
using SlotMachine.Core;
using SlotMachine.Data;
using UnityEngine;

namespace SlotMachine.Reels
{
    /// <summary>
    /// Controls vertical scrolling, pooled symbol recycling, win highlighting, and deterministic
    /// target landing for a single UI reel column (typically clipped inside a <c>RectMask2D</c>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ReelController : MonoBehaviour
    {
        private const int MinOddPoolCount = 5;

        [Header("Pooling & Layout")]
        [Tooltip("Prefab instantiated to populate the reel when prePlacedSlots is empty.")]
        [SerializeField] private ReelSymbolView symbolSlotPrefab = null;

        [Tooltip("Optional pre-placed symbol slots under this reel. When empty, slots are spawned from symbolSlotPrefab.")]
        [SerializeField] private List<ReelSymbolView> prePlacedSlots = new List<ReelSymbolView>();

        [Tooltip("Total pooled symbol slots in the strip (enforced odd and >= 5 so buffers stay off-screen).")]
        [Min(MinOddPoolCount)]
        [SerializeField] private int visiblePoolCount = 5;

        [Tooltip("Vertical distance in UI pixels between adjacent symbol centers.")]
        [Min(1f)]
        [SerializeField] private float symbolSpacing = 105f;

        [Header("Spin Motion")]
        [Tooltip("Peak downward scroll speed in UI pixels per second.")]
        [Min(1f)]
        [SerializeField] private float maxSpinSpeed = 1800f;

        [Tooltip("Seconds spent smoothly accelerating from rest to maxSpinSpeed.")]
        [Min(0f)]
        [SerializeField] private float spinUpDuration = 0.2f;

        [Tooltip("Seconds spent decelerating and settling onto the predetermined target symbol.")]
        [Min(0.05f)]
        [SerializeField] private float decelDuration = 0.65f;

        [Tooltip("Minimum number of full symbol steps traveled during deceleration before snapping into place.")]
        [Min(1)]
        [SerializeField] private int decelSymbolsTravel = 4;

        [Tooltip("Ease-out curve with subtle overshoot/bounce controlling the final landing motion (0 -> 1).")]
        [SerializeField] private AnimationCurve settleCurve = CreateDefaultSettleCurve();

        private readonly List<ReelSymbolView> activeSlots = new List<ReelSymbolView>();
        private IReadOnlyList<SymbolData> symbolPool;
        private IRngProvider rng;

        // Ring-buffer state:
        // Visual rank r in [0, N - 1] maps from bottom (r = 0) to top (r = N - 1),
        // with center payline at r = halfCount (Y = 0 when stepOffset == 0).
        // Slot at visual rank r is activeSlots[(bottomIndex + r) % N].
        // Using a single stepOffset scalar keeps every slot locked to exact symbolSpacing apart,
        // eliminating relative floating-point drift across arbitrarily long spins.
        private int halfCount;
        private int bottomIndex;
        private float stepOffset;

        private bool isInitialized;
        private bool isStopping;
        private Coroutine motionCoroutine;

        /// <summary>
        /// Gets a value indicating whether the reel is currently spinning or decelerating to a stop.
        /// </summary>
        public bool IsSpinning { get; private set; }

        /// <summary>
        /// Gets the <see cref="SymbolData"/> currently occupying the center payline slot (Y = 0).
        /// </summary>
        public SymbolData CenterSymbol
        {
            get
            {
                ReelSymbolView centerSlot = GetCenterSlot();
                return centerSlot != null ? centerSlot.CurrentSymbol : null;
            }
        }

        private void OnValidate()
        {
            visiblePoolCount = NormalizePoolCount(visiblePoolCount);

            if (symbolSpacing < 1f)
            {
                symbolSpacing = 1f;
            }

            if (maxSpinSpeed < 1f)
            {
                maxSpinSpeed = 1f;
            }

            if (spinUpDuration < 0f)
            {
                spinUpDuration = 0f;
            }

            if (decelDuration < 0.05f)
            {
                decelDuration = 0.05f;
            }

            if (decelSymbolsTravel < 1)
            {
                decelSymbolsTravel = 1;
            }

            if (settleCurve == null || settleCurve.length < 2)
            {
                settleCurve = CreateDefaultSettleCurve();
            }
        }

        private void OnDisable()
        {
            if (motionCoroutine != null)
            {
                StopCoroutine(motionCoroutine);
                motionCoroutine = null;
            }

            IsSpinning = false;
            isStopping = false;
        }

        /// <summary>
        /// Initializes the reel's pooled symbol slots centered around local Y = 0 and fills them
        /// with weighted random symbols from <paramref name="symbols"/>.
        /// </summary>
        /// <param name="symbols">Non-empty symbol table used when populating and recycling reel slots.</param>
        /// <param name="rngProvider">RNG provider used to select weighted symbols.</param>
        public void Initialize(IReadOnlyList<SymbolData> symbols, IRngProvider rngProvider)
        {
            if (symbols == null || symbols.Count == 0)
            {
                throw new ArgumentException("Symbol pool must contain at least one symbol.", nameof(symbols));
            }

            if (rngProvider == null)
            {
                throw new ArgumentNullException(nameof(rngProvider));
            }

            symbolPool = symbols;
            rng = rngProvider;
            visiblePoolCount = NormalizePoolCount(visiblePoolCount);

            BuildOrReuseSlotPool();

            halfCount = activeSlots.Count / 2;
            bottomIndex = 0;
            stepOffset = 0f;

            ClearAllHighlights();

            for (int i = 0; i < activeSlots.Count; i++)
            {
                activeSlots[i].SetSymbol(PickNextSymbol());
            }

            ApplySlotPositions(0f);
            isInitialized = true;
        }

        /// <summary>
        /// Clears win highlights, smoothly accelerates the reel downward over <see cref="spinUpDuration"/>,
        /// and continuously loops symbols while recycling bottom-exiting slots back to the top buffer.
        /// </summary>
        public void StartSpin()
        {
            EnsureInitialized();

            if (IsSpinning)
            {
                return;
            }

            ClearAllHighlights();
            isStopping = false;
            IsSpinning = true;

            if (motionCoroutine != null)
            {
                StopCoroutine(motionCoroutine);
            }

            motionCoroutine = StartCoroutine(SpinRoutine());
        }

        /// <summary>
        /// Deterministically schedules <paramref name="targetSymbol"/> onto the exact pooled slot that
        /// will arrive at Y = 0 after decelerating across <see cref="decelSymbolsTravel"/> symbol steps.
        /// Snaps all slots to exact multiples of <see cref="symbolSpacing"/> upon completion so there is
        /// zero floating-point drift and <see cref="CenterSymbol"/> matches <paramref name="targetSymbol"/>.
        /// </summary>
        /// <param name="targetSymbol">The predetermined RNG symbol that must land at the center row.</param>
        /// <param name="onStopped">Optional callback invoked immediately after the reel snaps to a stop.</param>
        public void StopOnSymbol(SymbolData targetSymbol, Action onStopped = null)
        {
            EnsureInitialized();

            if (targetSymbol == null)
            {
                throw new ArgumentNullException(nameof(targetSymbol));
            }

            if (isStopping)
            {
                return;
            }

            if (!IsSpinning)
            {
                // Safe fallback if called while idle: place the target at center and notify caller.
                ReelSymbolView centerSlot = GetCenterSlot();
                if (centerSlot != null)
                {
                    centerSlot.SetSymbol(targetSymbol);
                }

                stepOffset = 0f;
                ApplySlotPositions(0f);
                onStopped?.Invoke();
                return;
            }

            isStopping = true;

            if (motionCoroutine != null)
            {
                StopCoroutine(motionCoroutine);
            }

            motionCoroutine = StartCoroutine(DecelerateAndLandRoutine(targetSymbol, onStopped));
        }

        /// <summary>
        /// Toggles the win-highlight pulse on the slot currently resting at the center payline.
        /// </summary>
        /// <param name="active"><c>true</c> to pulse the center symbol; <c>false</c> to clear all highlights.</param>
        public void HighlightCenterSymbol(bool active)
        {
            ClearAllHighlights();

            if (!active)
            {
                return;
            }

            ReelSymbolView centerSlot = GetCenterSlot();
            if (centerSlot != null)
            {
                centerSlot.SetWinHighlight(true);
            }
        }

        private IEnumerator SpinRoutine()
        {
            float elapsed = 0f;

            while (true)
            {
                float dt = Time.deltaTime;
                elapsed += dt;

                // Smooth ease-in speed ramp from 0 to maxSpinSpeed using quadratic acceleration.
                float speed;
                if (spinUpDuration > 0f && elapsed < spinUpDuration)
                {
                    float u = elapsed / spinUpDuration;
                    speed = maxSpinSpeed * (u * u);
                }
                else
                {
                    speed = maxSpinSpeed;
                }

                AdvanceFreeSpin(speed * dt);
                yield return null;
            }
        }

        private void AdvanceFreeSpin(float deltaY)
        {
            if (activeSlots.Count == 0 || deltaY <= 0f)
            {
                return;
            }

            stepOffset += deltaY;

            // Recycle every slot that scrolls a full symbolSpacing below the bottom buffer back to the top.
            // Advancing bottomIndex promotes that recycled slot to visual rank (N - 1), directly above
            // the previous top buffer, preserving gap-free continuity.
            while (stepOffset >= symbolSpacing)
            {
                stepOffset -= symbolSpacing;
                activeSlots[bottomIndex].SetSymbol(PickNextSymbol());
                bottomIndex = (bottomIndex + 1) % activeSlots.Count;
            }

            ApplySlotPositions(stepOffset);
        }

        private IEnumerator DecelerateAndLandRoutine(SymbolData targetSymbol, Action onStopped)
        {
            int count = activeSlots.Count;
            int startBottomIndex = bottomIndex;
            float startOffset = stepOffset;

            // Travel decelSymbolsTravel full symbol steps while finishing the current partial step,
            // guaranteeing exact alignment on a symbol boundary (stepOffset == 0) when curve reaches 1.
            // Total distance from the current instant is:
            //   totalDistance = stepsToComplete * symbolSpacing - startOffset.
            int stepsToComplete = decelSymbolsTravel + (startOffset > 0f ? 1 : 0);
            float totalDistance = stepsToComplete * symbolSpacing - startOffset;

            // Deterministic landing math:
            // After S step wraps, the bottom visual slot becomes:
            //   finalBottomIndex = (startBottomIndex + S) % N
            // So the exact slot that will finish at center (visual rank halfCount, Y = 0) is:
            //   targetSlotIndex = (finalBottomIndex + halfCount) % N
            int finalBottomIndex = (startBottomIndex + stepsToComplete) % count;
            int targetSlotIndex = (finalBottomIndex + halfCount) % count;

            // Wrap step k (1-based, 1..S) recycles slot (startBottomIndex + k - 1) % N from bottom to top.
            // Solving (startBottomIndex + k - 1) ≡ targetSlotIndex (mod N) with N = 2 * halfCount + 1 gives:
            //   k = S - halfCount.
            // If k >= 1, we stamp targetSymbol onto that slot the moment it wraps off-screen into the top buffer.
            // If k <= 0, the target slot is already at the top buffer or above center, so stamp it immediately.
            int targetWrapStep = stepsToComplete - halfCount;
            if (targetWrapStep <= 0)
            {
                activeSlots[targetSlotIndex].SetSymbol(targetSymbol);
            }

            int wrapsDone = 0;
            float elapsed = 0f;

            while (elapsed < decelDuration)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / decelDuration);
                float curved = settleCurve != null ? settleCurve.Evaluate(u) : u;

                float logicalProgress = startOffset + totalDistance * curved;

                // Clamp logical wraps to stepsToComplete so overshoot (> 1.0) applies a subtle visual
                // dip past Y = 0 without accidentally recycling an extra symbol off the bottom.
                int desiredWraps = Mathf.Clamp(Mathf.FloorToInt(logicalProgress / symbolSpacing), 0, stepsToComplete);
                while (wrapsDone < desiredWraps)
                {
                    wrapsDone++;
                    SymbolData nextSymbol = wrapsDone == targetWrapStep ? targetSymbol : PickNextSymbol();
                    activeSlots[bottomIndex].SetSymbol(nextSymbol);
                    bottomIndex = (bottomIndex + 1) % count;
                }

                float visualOffset = logicalProgress - wrapsDone * symbolSpacing;
                ApplySlotPositions(visualOffset);
                yield return null;
            }

            // Guarantee all scheduled wraps are finalized regardless of frame hitching or curve endpoints.
            while (wrapsDone < stepsToComplete)
            {
                wrapsDone++;
                SymbolData nextSymbol = wrapsDone == targetWrapStep ? targetSymbol : PickNextSymbol();
                activeSlots[bottomIndex].SetSymbol(nextSymbol);
                bottomIndex = (bottomIndex + 1) % count;
            }

            // Final safeguard: enforce exact symbol identity and exact integer multiples of symbolSpacing.
            bottomIndex = finalBottomIndex;
            activeSlots[targetSlotIndex].SetSymbol(targetSymbol);
            stepOffset = 0f;
            ApplySlotPositions(0f);

            IsSpinning = false;
            isStopping = false;
            motionCoroutine = null;

            onStopped?.Invoke();
        }

        private void ApplySlotPositions(float currentOffset)
        {
            int count = activeSlots.Count;
            for (int rank = 0; rank < count; rank++)
            {
                int slotIndex = (bottomIndex + rank) % count;
                RectTransform rect = activeSlots[slotIndex].RectTransform;
                if (rect == null)
                {
                    continue;
                }

                // Visual rank r occupies base Y = (r - halfCount) * symbolSpacing, shifted downward by currentOffset.
                float y = (rank - halfCount) * symbolSpacing - currentOffset;
                Vector2 pos = rect.anchoredPosition;
                pos.x = 0f;
                pos.y = y;
                rect.anchoredPosition = pos;
            }
        }

        private void BuildOrReuseSlotPool()
        {
            // Reuse already-built pool if Initialize is called again at runtime.
            if (activeSlots.Count > 0)
            {
                return;
            }

            if (prePlacedSlots != null && prePlacedSlots.Count > 0)
            {
                for (int i = 0; i < prePlacedSlots.Count; i++)
                {
                    if (prePlacedSlots[i] != null)
                    {
                        activeSlots.Add(prePlacedSlots[i]);
                    }
                }

                if (activeSlots.Count < MinOddPoolCount || activeSlots.Count % 2 == 0)
                {
                    throw new InvalidOperationException(
                        $"Reel '{name}' prePlacedSlots must contain an odd count of at least {MinOddPoolCount} non-null slots (found {activeSlots.Count}).");
                }

                return;
            }

            if (symbolSlotPrefab == null)
            {
                throw new InvalidOperationException(
                    $"Reel '{name}' requires either prePlacedSlots or symbolSlotPrefab to be assigned before Initialize().");
            }

            for (int i = 0; i < visiblePoolCount; i++)
            {
                ReelSymbolView slot = Instantiate(symbolSlotPrefab, transform, false);
                slot.name = $"SymbolSlot_{i}";
                slot.RectTransform.localScale = Vector3.one;
                activeSlots.Add(slot);
            }
        }

        private ReelSymbolView GetCenterSlot()
        {
            if (activeSlots.Count == 0)
            {
                return null;
            }

            int centerIndex = (bottomIndex + halfCount) % activeSlots.Count;
            return activeSlots[centerIndex];
        }

        private void ClearAllHighlights()
        {
            for (int i = 0; i < activeSlots.Count; i++)
            {
                if (activeSlots[i] != null)
                {
                    activeSlots[i].SetWinHighlight(false);
                }
            }
        }

        private SymbolData PickNextSymbol()
        {
            return rng.PickWeightedSymbol(symbolPool);
        }

        private void EnsureInitialized()
        {
            if (!isInitialized)
            {
                throw new InvalidOperationException($"Reel '{name}' must be initialized via Initialize() before use.");
            }
        }

        private static int NormalizePoolCount(int count)
        {
            if (count < MinOddPoolCount)
            {
                return MinOddPoolCount;
            }

            return count % 2 == 0 ? count + 1 : count;
        }

        private static AnimationCurve CreateDefaultSettleCurve()
        {
            // Ease-out continuation from spin speed into a gentle ~5% overshoot, then clean snap to 1.0.
            Keyframe start = new Keyframe(0f, 0f, 2.0f, 2.0f);
            Keyframe overshoot = new Keyframe(0.78f, 1.05f, 0f, 0f);
            Keyframe settle = new Keyframe(1f, 1f, 0f, 0f);
            return new AnimationCurve(start, overshoot, settle);
        }
    }
}
