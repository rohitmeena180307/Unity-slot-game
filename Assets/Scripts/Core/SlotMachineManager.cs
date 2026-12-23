using System;
using System.Collections;
using System.Collections.Generic;
using SlotMachine.Data;
using SlotMachine.Economy;
using SlotMachine.Reels;
using SlotMachine.UI;
using UnityEngine;

namespace SlotMachine.Core
{
    /// <summary>
    /// Central orchestrator coordinating the 3-reel slot machine lifecycle:
    /// wager/free-spin validation, pre-determined cryptographic RNG outcomes, staggered reel stops,
    /// payout evaluation, bonus free spins, auto-spin scheduling, lever animation, and optional audio.
    /// Communicates outward exclusively via C# events to keep UI tightly decoupled.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SlotMachineManager : MonoBehaviour
    {
        private const int ExpectedReelCount = 3;

        [Header("Scene & Data References")]
        [Tooltip("Symbol definitions available for weighted RNG draws and reel strips.")]
        [SerializeField] private List<SymbolData> symbols = new List<SymbolData>();

        [Tooltip("The 3 reel controllers ordered left-to-right.")]
        [SerializeField] private List<ReelController> reels = new List<ReelController>();

        [Tooltip("Optional cabinet lever animator triggered when a spin starts.")]
        [SerializeField] private LeverAnimator leverAnimator = null;

        [Tooltip("Optional sound-effects manager for spin, stop, win, and UI feedback.")]
        [SerializeField] private AudioManager audioManager = null;

        [Header("Economy Configuration")]
        [Tooltip("Starting player credit balance.")]
        [Min(0)]
        [SerializeField] private int startingCredits = 1000;

        [Tooltip("Allowed wager steps cycled by IncreaseBet() / DecreaseBet().")]
        [SerializeField] private int[] betSteps = { 10, 25, 50, 100 };

        [Header("Timing & Bonus Rules")]
        [Tooltip("Seconds all reels spin freely before the leftmost reel begins stopping.")]
        [Min(0f)]
        [SerializeField] private float initialSpinDuration = 1.1f;

        [Tooltip("Delay in seconds between stopping each consecutive reel left-to-right.")]
        [Min(0f)]
        [SerializeField] private float reelStopStagger = 0.35f;

        [Tooltip("Pause in seconds between completing an evaluation and launching the next auto-spin.")]
        [Min(0f)]
        [SerializeField] private float autoSpinDelay = 1.0f;

        [Tooltip("Number of free spins awarded whenever a bonus scatter triggers.")]
        [Min(0)]
        [SerializeField] private int freeSpinsRewardCount = 3;

        [Tooltip("Payout-to-bet multiplier threshold at or above which the big-win audio clip plays.")]
        [Min(1)]
        [SerializeField] private int bigWinMultiplierThreshold = 20;

        [Header("Partial Pay Rules")]
        [Tooltip("When true, awards partial payouts for 2 Cherries anywhere or 1 Cherry on Reel 0.")]
        [SerializeField] private bool enableCherryPartialPay = false;

        [Tooltip("Bet multiplier paid for 2 Cherries without a full 3-of-a-kind match.")]
        [Min(0f)]
        [SerializeField] private float twoCherryMultiplier = 0f;

        [Tooltip("Bet multiplier paid for 1 Cherry landing on Reel 0 without a higher match (0 disables).")]
        [Min(0f)]
        [SerializeField] private float oneCherryLeftReelMultiplier = 0f;

        [Header("Near-Miss Anticipation")]
        [Tooltip("When true, extends final reel spin with ticking suspense based strictly on Reels 0 & 1.")]
        [SerializeField] private bool enableAnticipation = true;

        [Tooltip("When true, Cherry + Cherry and Wild + Cherry pairs trigger a light 1.5s tease.")]
        [SerializeField] private bool includeCherryAnticipation = true;

        [Tooltip("Anticipation seconds for Cherry + Cherry or Wild + Cherry pairs.")]
        [Min(0f)]
        [SerializeField] private float cherryAnticipationDuration = 1.5f;

        [Tooltip("Anticipation seconds for Bell + Bell or Wild + Bell pairs.")]
        [Min(0f)]
        [SerializeField] private float bellAnticipationDuration = 1.8f;

        [Tooltip("Anticipation seconds for Wild + Triple BAR pairs.")]
        [Min(0f)]
        [SerializeField] private float wildBarAnticipationDuration = 2.2f;

        [Tooltip("Anticipation seconds for Triple BAR + Triple BAR pairs (Free Spins tease).")]
        [Min(0f)]
        [SerializeField] private float barPairAnticipationDuration = 2.5f;

        [Tooltip("Anticipation seconds for Lucky 7 + Lucky 7 pairs (Jackpot tease).")]
        [Min(0f)]
        [SerializeField] private float jackpotAnticipationDuration = 3.0f;

        [Tooltip("Base seconds between anticipation tick sound effects (scaled faster at higher intensity).")]
        [Min(0.05f)]
        [SerializeField] private float anticipationTickInterval = 0.14f;

        [Header("Progressive Mini-Jackpot")]
        [Tooltip("Baseline seed pool value restored after a jackpot win or progress reset.")]
        [Min(0)]
        [SerializeField] private int jackpotSeed = 5000;

        [Tooltip("Fraction of each paid bet contributed to the progressive mini-jackpot pool (e.g., 0.05 = 5%).")]
        [Range(0f, 0.5f)]
        [SerializeField] private float jackpotContributionRate = 0.05f;

        [Header("Persistence")]
        [Tooltip("When true, persists balance, bet step, jackpot pool, mute state, and stats in PlayerPrefs.")]
        [SerializeField] private bool enableSavePersistence = true;

        private IRngProvider rng;
        private CurrencyManager currencyManager;
        private PayoutEvaluator payoutEvaluator;
        private JackpotTracker jackpotTracker;
        private SessionStatsTracker sessionStats;
        private GameSaveService saveService;

        private bool isInitialized;
        private bool isPopupOpen;
        private bool skipAnticipationRequested;
        private Coroutine spinSequenceCoroutine;
        private Coroutine autoSpinCoroutine;

        /// <summary>
        /// Raised whenever <see cref="CurrentState"/> transitions to a new state.
        /// </summary>
        public event Action<GameState> OnStateChanged;

        /// <summary>
        /// Raised whenever the player's credit <see cref="Balance"/> changes.
        /// </summary>
        public event Action<int> OnBalanceChanged;

        /// <summary>
        /// Raised whenever the active wager <see cref="CurrentBet"/> changes.
        /// </summary>
        public event Action<int> OnBetChanged;

        /// <summary>
        /// Raised after all reels stop and the spin outcome has been evaluated and awarded.
        /// </summary>
        public event Action<SpinResult> OnSpinEvaluated;

        /// <summary>
        /// Raised whenever <see cref="FreeSpinsRemaining"/> is consumed or awarded.
        /// </summary>
        public event Action<int> OnFreeSpinsChanged;

        /// <summary>
        /// Raised whenever <see cref="IsAutoSpinActive"/> is toggled on or off.
        /// </summary>
        public event Action<bool> OnAutoSpinChanged;

        /// <summary>
        /// Raised when a spin cannot proceed because balance is below <see cref="CurrentBet"/>
        /// and no free spins remain.
        /// </summary>
        public event Action OnInsufficientFunds;

        /// <summary>
        /// Raised whenever the displayed integer <see cref="JackpotPool"/> changes.
        /// </summary>
        public event Action<int> OnJackpotChanged;

        /// <summary>
        /// Raised when near-miss anticipation starts (<c>true</c>) or ends (<c>false</c>) on Reel 2.
        /// </summary>
        public event Action<bool> OnAnticipationChanged;

        /// <summary>
        /// Raised alongside <see cref="OnAnticipationChanged"/> with normalized tease intensity [0..1].
        /// </summary>
        public event Action<bool, float> OnAnticipationStateChanged;

        /// <summary>
        /// Raised when the progressive mini-jackpot is won, supplying the claimed jackpot credits.
        /// </summary>
        public event Action<int> OnJackpotWon;

        /// <summary>
        /// Raised after <see cref="OnSpinEvaluated"/> on Jackpot, Bonus Unlock, or Big Win spins.
        /// </summary>
        public event Action<SpinResult> OnCelebrationTriggered;

        /// <summary>
        /// Gets the current state of the slot machine state machine.
        /// </summary>
        public GameState CurrentState { get; private set; } = GameState.Idle;

        /// <summary>
        /// Gets the player's current credit balance.
        /// </summary>
        public int Balance => currencyManager != null ? currencyManager.Balance : startingCredits;

        /// <summary>
        /// Gets the currently selected wager amount per spin.
        /// </summary>
        public int CurrentBet => currencyManager != null
            ? currencyManager.CurrentBet
            : (betSteps != null && betSteps.Length > 0 ? betSteps[0] : 0);

        /// <summary>
        /// Gets the number of bonus free spins currently available.
        /// </summary>
        public int FreeSpinsRemaining { get; private set; }

        /// <summary>
        /// Gets a value indicating whether continuous auto-spin mode is enabled.
        /// </summary>
        public bool IsAutoSpinActive { get; private set; }

        /// <summary>
        /// Gets the configured list of slot symbols.
        /// </summary>
        public IReadOnlyList<SymbolData> Symbols => symbols;

        /// <summary>
        /// Gets a value indicating whether the active bet can be stepped higher.
        /// </summary>
        public bool CanIncreaseBet => currencyManager != null && currencyManager.CanIncreaseBet;

        /// <summary>
        /// Gets a value indicating whether the active bet can be stepped lower.
        /// </summary>
        public bool CanDecreaseBet => currencyManager != null && currencyManager.CanDecreaseBet;

        /// <summary>
        /// Gets the current progressive mini-jackpot pool payout value.
        /// </summary>
        public int JackpotPool => jackpotTracker != null ? jackpotTracker.CurrentPool : jackpotSeed;

        /// <summary>
        /// Gets the live session statistics and recent-history tracker.
        /// </summary>
        public SessionStatsTracker SessionStats => sessionStats;

        /// <summary>
        /// Gets a value indicating whether near-miss anticipation suspense is currently active.
        /// </summary>
        public bool IsAnticipationActive { get; private set; }

        /// <summary>
        /// Gets the normalized intensity [0..1] of the currently active anticipation tease.
        /// </summary>
        public float CurrentAnticipationIntensity { get; private set; }

        /// <summary>
        /// Gets the configured payout-to-bet multiplier threshold for big-win celebrations.
        /// </summary>
        public int BigWinMultiplierThreshold => bigWinMultiplierThreshold;

        /// <summary>
        /// Gets a value indicating whether Cherry partial-pay payouts are enabled.
        /// </summary>
        public bool EnableCherryPartialPay => enableCherryPartialPay;

        /// <summary>
        /// Gets the configured bet multiplier for 2 Cherries partial pay.
        /// </summary>
        public float TwoCherryMultiplier => twoCherryMultiplier;

        /// <summary>
        /// Gets the configured bet multiplier for 1 Cherry on Reel 0 partial pay.
        /// </summary>
        public float OneCherryLeftReelMultiplier => oneCherryLeftReelMultiplier;

        /// <summary>
        /// Gets the percentage (0..100) of the progressive jackpot pool won at <see cref="CurrentBet"/>.
        /// </summary>
        public float CurrentJackpotSharePercent => GetJackpotShare(CurrentBet) * 100f;

        private void OnValidate()
        {
            if (startingCredits < 0)
            {
                startingCredits = 0;
            }

            if (initialSpinDuration < 0f)
            {
                initialSpinDuration = 0f;
            }

            if (reelStopStagger < 0f)
            {
                reelStopStagger = 0f;
            }

            if (autoSpinDelay < 0f)
            {
                autoSpinDelay = 0f;
            }

            if (freeSpinsRewardCount < 0)
            {
                freeSpinsRewardCount = 0;
            }

            if (bigWinMultiplierThreshold < 1)
            {
                bigWinMultiplierThreshold = 1;
            }

            if (twoCherryMultiplier < 0f)
            {
                twoCherryMultiplier = 0f;
            }

            if (oneCherryLeftReelMultiplier < 0f)
            {
                oneCherryLeftReelMultiplier = 0f;
            }

            if (cherryAnticipationDuration < 0f)
            {
                cherryAnticipationDuration = 0f;
            }

            if (bellAnticipationDuration < 0f)
            {
                bellAnticipationDuration = 0f;
            }

            if (wildBarAnticipationDuration < 0f)
            {
                wildBarAnticipationDuration = 0f;
            }

            if (barPairAnticipationDuration < 0f)
            {
                barPairAnticipationDuration = 0f;
            }

            if (jackpotAnticipationDuration < 0f)
            {
                jackpotAnticipationDuration = 0f;
            }

            if (anticipationTickInterval < 0.05f)
            {
                anticipationTickInterval = 0.05f;
            }

            if (jackpotSeed < 0)
            {
                jackpotSeed = 0;
            }
        }

        private void Start()
        {
            InitializeSystems();
        }

        private void OnDisable()
        {
            StopSpinSequence();
            StopAutoSpinDelay();
            SetAnticipationActive(false);
        }

        private void OnDestroy()
        {
            if (currencyManager != null)
            {
                currencyManager.OnBalanceChanged -= HandleBalanceChanged;
                currencyManager.OnBetChanged -= HandleBetChanged;
            }

            if (jackpotTracker != null)
            {
                jackpotTracker.OnJackpotChanged -= HandleJackpotChanged;
            }

            if (audioManager != null)
            {
                audioManager.OnMuteChanged -= HandleMuteChanged;
            }
        }

        /// <summary>
        /// Attempts to begin a new spin when in <see cref="GameState.Idle"/>.
        /// Consumes a free spin when available; otherwise deducts <see cref="CurrentBet"/>
        /// or disables auto-spin and invokes <see cref="OnInsufficientFunds"/> if unaffordable.
        /// </summary>
        public void RequestSpin()
        {
            if (!isInitialized || CurrentState != GameState.Idle)
            {
                return;
            }

            // Cancel any pending auto-spin delay if the player triggered a spin manually.
            StopAutoSpinDelay();

            int wageredBet = currencyManager.CurrentBet;
            bool usedFreeSpin = false;
            if (FreeSpinsRemaining > 0)
            {
                usedFreeSpin = true;
                FreeSpinsRemaining--;
                OnFreeSpinsChanged?.Invoke(FreeSpinsRemaining);
            }
            else if (!currencyManager.TryDeductBet())
            {
                SetAutoSpin(false);
                OnInsufficientFunds?.Invoke();
                return;
            }
            else if (jackpotTracker != null)
            {
                // Contribute only paid bets (free spins do not grow the progressive pool).
                jackpotTracker.Contribute(wageredBet);
            }

            // State transition: Idle -> Spinning.
            SetState(GameState.Spinning);

            // Pre-determine all 3 reel outcomes via unbiased CSPRNG BEFORE starting/stopping reels
            // so reel visuals reflect the exact predetermined result with zero client-side drift.
            SymbolData[] targetSymbols = new SymbolData[reels.Count];
            for (int i = 0; i < reels.Count; i++)
            {
                targetSymbols[i] = rng.PickWeightedSymbol(symbols);
                reels[i].HighlightCenterSymbol(false);
            }

            if (leverAnimator != null)
            {
                leverAnimator.PlayPullAnimation();
            }

            if (audioManager != null)
            {
                audioManager.PlayLeverPull();
                audioManager.PlaySpinStart();
            }

            for (int i = 0; i < reels.Count; i++)
            {
                reels[i].StartSpin();
            }

            spinSequenceCoroutine = StartCoroutine(SpinSequenceRoutine(targetSymbols, wageredBet, usedFreeSpin));
        }

        /// <summary>
        /// Steps the active wager up to the next configured bet level when idle.
        /// </summary>
        public void IncreaseBet()
        {
            if (!isInitialized || CurrentState != GameState.Idle)
            {
                return;
            }

            if (audioManager != null)
            {
                audioManager.PlayButtonClick();
            }

            currencyManager.IncreaseBet();
            SaveCurrentState();
        }

        /// <summary>
        /// Steps the active wager down to the previous configured bet level when idle.
        /// </summary>
        public void DecreaseBet()
        {
            if (!isInitialized || CurrentState != GameState.Idle)
            {
                return;
            }

            if (audioManager != null)
            {
                audioManager.PlayButtonClick();
            }

            currencyManager.DecreaseBet();
            SaveCurrentState();
        }

        /// <summary>
        /// Toggles automatic spinning on or off.
        /// Turning auto-spin on while idle immediately requests the first spin.
        /// </summary>
        public void ToggleAutoSpin()
        {
            if (!isInitialized)
            {
                return;
            }

            if (audioManager != null)
            {
                audioManager.PlayButtonClick();
            }

            if (IsAutoSpinActive)
            {
                SetAutoSpin(false);
                StopAutoSpinDelay();
                return;
            }

            if (isPopupOpen || CurrentState == GameState.PopupOpen)
            {
                return;
            }

            SetAutoSpin(true);

            if (CurrentState == GameState.Idle)
            {
                RequestSpin();
            }
        }

        /// <summary>
        /// Notifies the state machine whether a blocking modal popup is currently open.
        /// Opening a popup halts auto-spin and transitions to <see cref="GameState.PopupOpen"/>
        /// immediately when idle (or upon completion of an in-flight spin).
        /// </summary>
        /// <param name="isOpen"><c>true</c> when the popup opens; <c>false</c> when closed.</param>
        public void SetPopupOpen(bool isOpen)
        {
            isPopupOpen = isOpen;

            if (isOpen)
            {
                StopAutoSpinDelay();
                if (IsAutoSpinActive)
                {
                    SetAutoSpin(false);
                }

                if (CurrentState == GameState.Idle)
                {
                    SetState(GameState.PopupOpen);
                }
            }
            else if (CurrentState == GameState.PopupOpen)
            {
                SetState(GameState.Idle);
            }
        }

        /// <summary>
        /// Adds a positive refill credit amount to the player's balance.
        /// </summary>
        /// <param name="amount">Positive credit amount to grant.</param>
        public void RefillCredits(int amount)
        {
            if (!isInitialized || amount <= 0)
            {
                return;
            }

            currencyManager.RefillCredits(amount);
            SaveCurrentState();
        }

        /// <summary>
        /// Resets balance, bet step, free spins, progressive jackpot pool, session stats,
        /// and clears persisted save data.
        /// </summary>
        public void ResetProgress()
        {
            if (!isInitialized)
            {
                return;
            }

            StopAutoSpinDelay();
            SetAutoSpin(false);
            SetAnticipationActive(false);

            if (FreeSpinsRemaining != 0)
            {
                FreeSpinsRemaining = 0;
                OnFreeSpinsChanged?.Invoke(FreeSpinsRemaining);
            }

            for (int i = 0; i < reels.Count; i++)
            {
                reels[i].HighlightCenterSymbol(false);
            }

            currencyManager.SetBalance(startingCredits);
            currencyManager.SetBetIndex(0);
            jackpotTracker.ResetPool();
            sessionStats.ResetStats();
            saveService.ClearSave();
        }

        private void InitializeSystems()
        {
            if (isInitialized)
            {
                return;
            }

            if (!ValidateConfiguration())
            {
                enabled = false;
                return;
            }

            rng = new CryptoRngProvider();
            payoutEvaluator = new PayoutEvaluator();
            jackpotTracker = new JackpotTracker(jackpotSeed, jackpotContributionRate);
            sessionStats = new SessionStatsTracker();
            saveService = new GameSaveService();

            IReadOnlyList<int> configuredSteps = betSteps != null && betSteps.Length > 0 ? betSteps : null;
            currencyManager = new CurrencyManager(startingCredits, configuredSteps, 0);
            currencyManager.OnBalanceChanged += HandleBalanceChanged;
            currencyManager.OnBetChanged += HandleBetChanged;
            jackpotTracker.OnJackpotChanged += HandleJackpotChanged;

            if (enableSavePersistence && saveService.TryLoad(out SaveData saved))
            {
                currencyManager.SetBalance(Mathf.Max(0, saved.Balance));
                currencyManager.SetBetIndex(saved.BetIndex);
                jackpotTracker.RestorePool(saved.JackpotPool);
                sessionStats.RestoreTotals(
                    saved.TotalSpins,
                    saved.TotalWins,
                    saved.BiggestWin,
                    saved.TotalWagered,
                    saved.TotalReturned,
                    saved.BestWinStreak,
                    saved.TotalPartialPays);

                if (audioManager != null)
                {
                    audioManager.SetMuted(saved.IsMuted);
                }
            }

            if (audioManager != null)
            {
                audioManager.OnMuteChanged += HandleMuteChanged;
            }

            for (int i = 0; i < reels.Count; i++)
            {
                reels[i].Initialize(symbols, rng);
            }

            isInitialized = true;

            // Emit initial values so listeners subscribed in OnEnable() synchronize immediately.
            OnBalanceChanged?.Invoke(Balance);
            OnBetChanged?.Invoke(CurrentBet);
            OnJackpotChanged?.Invoke(JackpotPool);
            OnAnticipationChanged?.Invoke(false);
            OnFreeSpinsChanged?.Invoke(FreeSpinsRemaining);
            OnAutoSpinChanged?.Invoke(IsAutoSpinActive);
            OnStateChanged?.Invoke(CurrentState);
        }

        private bool ValidateConfiguration()
        {
            if (symbols == null || symbols.Count == 0)
            {
                Debug.LogError($"[{nameof(SlotMachineManager)}] Assign at least one SymbolData asset to 'symbols'.", this);
                return false;
            }

            for (int i = 0; i < symbols.Count; i++)
            {
                if (symbols[i] == null)
                {
                    Debug.LogError($"[{nameof(SlotMachineManager)}] Symbol at index {i} is null.", this);
                    return false;
                }
            }

            if (reels == null || reels.Count != ExpectedReelCount)
            {
                Debug.LogError($"[{nameof(SlotMachineManager)}] Expected exactly {ExpectedReelCount} ReelController references.", this);
                return false;
            }

            for (int i = 0; i < reels.Count; i++)
            {
                if (reels[i] == null)
                {
                    Debug.LogError($"[{nameof(SlotMachineManager)}] Reel at index {i} is null.", this);
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Requests an immediate end to the extra anticipation wait on Reel 3 so it stops cleanly
        /// on its already predetermined RNG outcome (no outcome change).
        /// </summary>
        public void RequestSkipAnticipation()
        {
            if (IsAnticipationActive)
            {
                skipAnticipationRequested = true;
            }
        }

        /// <summary>
        /// Computes tiered Reel 3 anticipation duration and normalized intensity [0.35..1.0]
        /// strictly from Reels 0 and 1. Never inspects Reel 2 to preserve strict RNG fairness.
        /// </summary>
        /// <param name="r0">Predetermined symbol on Reel 0.</param>
        /// <param name="r1">Predetermined symbol on Reel 1.</param>
        /// <param name="intensity">Output visual/audio urgency in [0.35..1.0], or 0 when inactive.</param>
        /// <returns>Extra suspense wait in seconds, or 0 for a normal stop.</returns>
        public float GetAnticipationDuration(SymbolData r0, SymbolData r1, out float intensity)
        {
            intensity = 0f;
            if (!enableAnticipation || r0 == null || r1 == null || !AreSameSymbol(r0, r1))
            {
                return 0f;
            }

            // Priority 1: Lucky 7 + Lucky 7 (Jackpot tease)
            if (r0.IsWild || string.Equals(r0.SymbolId, "sym_lucky7", StringComparison.OrdinalIgnoreCase))
            {
                intensity = 1.0f;
                return jackpotAnticipationDuration;
            }

            // Priority 2: Triple BAR + Triple BAR (Free Spins tease)
            if (r0.IsBonusScatter)
            {
                intensity = 0.85f;
                return barPairAnticipationDuration;
            }

            if (IsCherrySymbol(r0))
            {
                if (!includeCherryAnticipation)
                {
                    return 0f;
                }

                intensity = 0.35f;
                return cherryAnticipationDuration;
            }

            intensity = 0.55f;
            return bellAnticipationDuration;
        }

        private IEnumerator SpinSequenceRoutine(SymbolData[] targetSymbols, int wageredBet, bool usedFreeSpin)
        {
            skipAnticipationRequested = false;

            if (initialSpinDuration > 0f)
            {
                yield return new WaitForSeconds(initialSpinDuration);
            }

            // CRITICAL FAIRNESS RULE: Derive anticipation duration strictly from Reel 0 & Reel 1 only.
            // targetSymbols[2] is NEVER inspected here, so Reel 3 misses normally according to RNG weights.
            float anticipationIntensity = 0f;
            float anticipationDuration = reels.Count >= 3
                ? GetAnticipationDuration(targetSymbols[0], targetSymbols[1], out anticipationIntensity)
                : 0f;
            float clampedIntensity = anticipationDuration > 0f ? anticipationIntensity : 0f;
            bool triggerAnticipation = anticipationDuration > 0f;

            // Staggered stop synchronization: stop Reel 0 and Reel 1 first.
            int stoppedCount = 0;
            for (int i = 0; i < reels.Count - 1; i++)
            {
                int reelIndex = i;
                reels[reelIndex].StopOnSymbol(targetSymbols[reelIndex], () =>
                {
                    stoppedCount++;
                    if (audioManager != null)
                    {
                        audioManager.PlayReelStop();
                    }
                });

                if (reelStopStagger > 0f)
                {
                    yield return new WaitForSeconds(reelStopStagger);
                }
            }

            if (triggerAnticipation)
            {
                // Wait until Reels 0 and 1 have physically locked in so suspense aligns with the visible pair.
                while (stoppedCount < reels.Count - 1)
                {
                    yield return null;
                }

                skipAnticipationRequested = false;
                SetAnticipationActive(true, clampedIntensity);

                // Scale tick interval faster as tease intensity climbs (1.2x slower for Cherry -> 0.65x faster for Jackpot).
                float tickInterval = Mathf.Max(
                    0.05f,
                    Mathf.Lerp(anticipationTickInterval * 1.2f, anticipationTickInterval * 0.65f, clampedIntensity));

                float elapsed = 0f;
                float tickTimer = 0f;
                while (elapsed < anticipationDuration && !skipAnticipationRequested)
                {
                    if (tickTimer <= 0f)
                    {
                        if (audioManager != null)
                        {
                            audioManager.PlayAnticipationTick();
                        }

                        tickTimer = tickInterval;
                    }

                    float dt = Time.deltaTime;
                    elapsed += dt;
                    tickTimer -= dt;
                    yield return null;
                }

                skipAnticipationRequested = false;
            }

            int lastIndex = reels.Count - 1;
            reels[lastIndex].StopOnSymbol(targetSymbols[lastIndex], () =>
            {
                stoppedCount++;
                SetAnticipationActive(false);
                if (audioManager != null)
                {
                    audioManager.PlayReelStop();
                }
            });

            while (stoppedCount < reels.Count)
            {
                yield return null;
            }

            SetAnticipationActive(false);

            // State transition: Spinning -> Evaluating.
            SetState(GameState.Evaluating);

            SpinResult result = payoutEvaluator.Evaluate(
                targetSymbols,
                wageredBet,
                enableCherryPartialPay,
                twoCherryMultiplier,
                oneCherryLeftReelMultiplier);

            if (result.IsJackpotWin && jackpotTracker != null)
            {
                float payoutShare = GetJackpotShare(wageredBet);
                int jackpotPayout = jackpotTracker.ClaimJackpot(payoutShare);
                result = result.WithJackpotPayout(jackpotPayout);
            }

            bool isBigWin = wageredBet > 0 &&
                            result.PayoutAmount >= (long)wageredBet * bigWinMultiplierThreshold;

            if (result.IsWin)
            {
                currencyManager.AddCredits(result.PayoutAmount);

                for (int i = 0; i < reels.Count; i++)
                {
                    reels[i].HighlightCenterSymbol(true);
                }
            }

            if (result.TriggeredBonus && freeSpinsRewardCount > 0)
            {
                FreeSpinsRemaining += freeSpinsRewardCount;
                OnFreeSpinsChanged?.Invoke(FreeSpinsRemaining);
            }

            if (audioManager != null)
            {
                if (result.IsJackpotWin)
                {
                    audioManager.PlayJackpot();
                }
                else if (result.TriggeredBonus)
                {
                    audioManager.PlayBonusUnlock();
                }
                else if (result.IsWin)
                {
                    audioManager.PlayWin(isBigWin);
                }
            }

            if (result.IsJackpotWin)
            {
                OnJackpotWon?.Invoke(result.JackpotPayout);
            }

            if (sessionStats != null)
            {
                sessionStats.RecordSpin(usedFreeSpin ? 0 : wageredBet, result);
            }

            SaveCurrentState();

            OnSpinEvaluated?.Invoke(result);

            if (result.IsJackpotWin || result.TriggeredBonus || isBigWin)
            {
                OnCelebrationTriggered?.Invoke(result);
            }

            spinSequenceCoroutine = null;

            // Check isPopupOpen AFTER both OnSpinEvaluated and OnCelebrationTriggered in case
            // a UI listener opened a celebration or Out-of-Credits popup and needs auto-spin paused.
            if (isPopupOpen)
            {
                SetAutoSpin(false);
                SetState(GameState.PopupOpen);
                yield break;
            }

            // State transition: Evaluating -> Idle.
            SetState(GameState.Idle);

            if (IsAutoSpinActive)
            {
                if (FreeSpinsRemaining > 0 || currencyManager.CanAffordBet())
                {
                    autoSpinCoroutine = StartCoroutine(AutoSpinDelayRoutine());
                }
                else
                {
                    SetAutoSpin(false);
                    OnInsufficientFunds?.Invoke();
                }
            }
        }

        private IEnumerator AutoSpinDelayRoutine()
        {
            if (autoSpinDelay > 0f)
            {
                yield return new WaitForSeconds(autoSpinDelay);
            }

            autoSpinCoroutine = null;

            if (IsAutoSpinActive && CurrentState == GameState.Idle && !isPopupOpen)
            {
                RequestSpin();
            }
        }

        private void StopSpinSequence()
        {
            if (spinSequenceCoroutine != null)
            {
                StopCoroutine(spinSequenceCoroutine);
                spinSequenceCoroutine = null;
            }
        }

        private void StopAutoSpinDelay()
        {
            if (autoSpinCoroutine != null)
            {
                StopCoroutine(autoSpinCoroutine);
                autoSpinCoroutine = null;
            }
        }

        private void SetState(GameState newState)
        {
            if (CurrentState == newState)
            {
                return;
            }

            CurrentState = newState;
            OnStateChanged?.Invoke(CurrentState);
        }

        private void SetAutoSpin(bool active)
        {
            if (IsAutoSpinActive == active)
            {
                return;
            }

            IsAutoSpinActive = active;
            OnAutoSpinChanged?.Invoke(IsAutoSpinActive);
        }

        private void HandleBalanceChanged(int newBalance)
        {
            OnBalanceChanged?.Invoke(newBalance);
        }

        private void HandleBetChanged(int newBet)
        {
            OnBetChanged?.Invoke(newBet);
        }

        private void HandleJackpotChanged(int newPool)
        {
            OnJackpotChanged?.Invoke(newPool);
        }

        private void HandleMuteChanged(bool isMuted)
        {
            SaveCurrentState();
        }

        private void SetAnticipationActive(bool active, float intensity = 0f)
        {
            float resolvedIntensity = active ? Mathf.Clamp01(intensity) : 0f;
            if (IsAnticipationActive == active && Mathf.Approximately(CurrentAnticipationIntensity, resolvedIntensity))
            {
                return;
            }

            IsAnticipationActive = active;
            CurrentAnticipationIntensity = resolvedIntensity;
            OnAnticipationChanged?.Invoke(IsAnticipationActive);
            OnAnticipationStateChanged?.Invoke(IsAnticipationActive, CurrentAnticipationIntensity);
        }

        private float GetJackpotShare(int betAmount)
        {
            int maxBet = 1;
            if (betSteps != null && betSteps.Length > 0)
            {
                for (int i = 0; i < betSteps.Length; i++)
                {
                    if (betSteps[i] > maxBet)
                    {
                        maxBet = betSteps[i];
                    }
                }
            }

            return Mathf.Clamp01((float)Math.Max(0, betAmount) / maxBet);
        }

        private static bool AreSameSymbol(SymbolData first, SymbolData second)
        {
            if (ReferenceEquals(first, second))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(first.SymbolId) && !string.IsNullOrEmpty(second.SymbolId))
            {
                return string.Equals(first.SymbolId, second.SymbolId, StringComparison.Ordinal);
            }

            return false;
        }

        private static bool IsCherrySymbol(SymbolData symbol)
        {
            if (!string.IsNullOrEmpty(symbol.SymbolId) &&
                string.Equals(symbol.SymbolId, "sym_cherry", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return !string.IsNullOrEmpty(symbol.DisplayName) &&
                   symbol.DisplayName.IndexOf("cherry", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void SaveCurrentState()
        {
            if (!enableSavePersistence || !isInitialized || saveService == null)
            {
                return;
            }

            SaveData snapshot = new SaveData
            {
                Balance = currencyManager != null ? currencyManager.Balance : startingCredits,
                BetIndex = currencyManager != null ? currencyManager.CurrentBetIndex : 0,
                JackpotPool = jackpotTracker != null ? jackpotTracker.RawPool : jackpotSeed,
                IsMuted = audioManager != null && audioManager.IsMuted,
                TotalSpins = sessionStats != null ? sessionStats.TotalSpins : 0,
                TotalWins = sessionStats != null ? sessionStats.TotalWins : 0,
                TotalPartialPays = sessionStats != null ? sessionStats.TotalPartialPays : 0,
                BiggestWin = sessionStats != null ? sessionStats.BiggestWin : 0,
                TotalWagered = sessionStats != null ? sessionStats.TotalWagered : 0L,
                TotalReturned = sessionStats != null ? sessionStats.TotalReturned : 0L,
                BestWinStreak = sessionStats != null ? sessionStats.BestWinStreak : 0
            };

            saveService.Save(snapshot);
        }
    }
}
