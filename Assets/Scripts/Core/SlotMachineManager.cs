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

        private IRngProvider rng;
        private CurrencyManager currencyManager;
        private PayoutEvaluator payoutEvaluator;

        private bool isInitialized;
        private bool isPopupOpen;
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
        }

        private void Start()
        {
            InitializeSystems();
        }

        private void OnDisable()
        {
            StopSpinSequence();
            StopAutoSpinDelay();
        }

        private void OnDestroy()
        {
            if (currencyManager != null)
            {
                currencyManager.OnBalanceChanged -= HandleBalanceChanged;
                currencyManager.OnBetChanged -= HandleBetChanged;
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
            if (FreeSpinsRemaining > 0)
            {
                FreeSpinsRemaining--;
                OnFreeSpinsChanged?.Invoke(FreeSpinsRemaining);
            }
            else if (!currencyManager.TryDeductBet())
            {
                SetAutoSpin(false);
                OnInsufficientFunds?.Invoke();
                return;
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
                audioManager.PlaySpinStart();
            }

            for (int i = 0; i < reels.Count; i++)
            {
                reels[i].StartSpin();
            }

            spinSequenceCoroutine = StartCoroutine(SpinSequenceRoutine(targetSymbols, wageredBet));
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

            IReadOnlyList<int> configuredSteps = betSteps != null && betSteps.Length > 0 ? betSteps : null;
            currencyManager = new CurrencyManager(startingCredits, configuredSteps, 0);
            currencyManager.OnBalanceChanged += HandleBalanceChanged;
            currencyManager.OnBetChanged += HandleBetChanged;

            for (int i = 0; i < reels.Count; i++)
            {
                reels[i].Initialize(symbols, rng);
            }

            isInitialized = true;

            // Emit initial values so listeners subscribed in OnEnable() synchronize immediately.
            OnBalanceChanged?.Invoke(Balance);
            OnBetChanged?.Invoke(CurrentBet);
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

        private IEnumerator SpinSequenceRoutine(SymbolData[] targetSymbols, int wageredBet)
        {
            if (initialSpinDuration > 0f)
            {
                yield return new WaitForSeconds(initialSpinDuration);
            }

            // Staggered stop synchronization:
            // Kick off StopOnSymbol left-to-right spaced by reelStopStagger seconds.
            // Each reel signals completion via the callback counter so we wait until the
            // very last reel finishes decelerating and snapping before evaluating wins.
            int stoppedCount = 0;
            for (int i = 0; i < reels.Count; i++)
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

                if (i < reels.Count - 1 && reelStopStagger > 0f)
                {
                    yield return new WaitForSeconds(reelStopStagger);
                }
            }

            while (stoppedCount < reels.Count)
            {
                yield return null;
            }

            // State transition: Spinning -> Evaluating.
            SetState(GameState.Evaluating);

            SpinResult result = payoutEvaluator.Evaluate(targetSymbols, wageredBet);

            if (result.IsWin)
            {
                currencyManager.AddCredits(result.PayoutAmount);

                for (int i = 0; i < reels.Count; i++)
                {
                    reels[i].HighlightCenterSymbol(true);
                }

                bool isBigWin = wageredBet > 0 &&
                                result.PayoutAmount >= (long)wageredBet * bigWinMultiplierThreshold;

                if (audioManager != null)
                {
                    audioManager.PlayWin(isBigWin);
                }
            }

            if (result.TriggeredBonus && freeSpinsRewardCount > 0)
            {
                FreeSpinsRemaining += freeSpinsRewardCount;
                OnFreeSpinsChanged?.Invoke(FreeSpinsRemaining);
            }

            OnSpinEvaluated?.Invoke(result);
            spinSequenceCoroutine = null;

            // Check isPopupOpen AFTER OnSpinEvaluated in case a UI listener opened a popup
            // (for example, an Out-of-Credits refill dialog) in response to the result.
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
    }
}
