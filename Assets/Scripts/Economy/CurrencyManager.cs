using System;
using System.Collections.Generic;

namespace SlotMachine.Economy
{
    /// <summary>
    /// Pure C# economy controller that manages the player's credit balance and active bet step.
    /// Decoupled from MonoBehaviour so it can be unit-tested independently and driven by any UI layer.
    /// </summary>
    public sealed class CurrencyManager
    {
        private static readonly int[] DefaultBetSteps = { 10, 25, 50, 100 };

        private readonly int[] betSteps;
        private int currentBetIndex;

        /// <summary>
        /// Raised whenever <see cref="Balance"/> changes due to a wager deduction, payout, or refill.
        /// </summary>
        public event Action<int> OnBalanceChanged;

        /// <summary>
        /// Raised whenever <see cref="CurrentBet"/> changes to a different bet step.
        /// </summary>
        public event Action<int> OnBetChanged;

        /// <summary>
        /// Gets the player's current available credit balance.
        /// </summary>
        public int Balance { get; private set; }

        /// <summary>
        /// Gets the zero-based index of the currently selected bet step.
        /// </summary>
        public int CurrentBetIndex => currentBetIndex;

        /// <summary>
        /// Gets the currently selected wager amount per spin.
        /// </summary>
        public int CurrentBet => betSteps[currentBetIndex];

        /// <summary>
        /// Gets the configured list of allowed bet steps.
        /// </summary>
        public IReadOnlyList<int> BetSteps => betSteps;

        /// <summary>
        /// Gets a value indicating whether the active bet can be stepped up.
        /// </summary>
        public bool CanIncreaseBet => currentBetIndex < betSteps.Length - 1;

        /// <summary>
        /// Gets a value indicating whether the active bet can be stepped down.
        /// </summary>
        public bool CanDecreaseBet => currentBetIndex > 0;

        /// <summary>
        /// Initializes a new instance of <see cref="CurrencyManager"/>.
        /// </summary>
        /// <param name="initialBalance">Starting credit balance. Must be non-negative.</param>
        /// <param name="betSteps">
        /// Optional ordered list of allowed bet amounts (typically ascending). Each step must be positive.
        /// Defaults to <c>10, 25, 50, 100</c> when null.
        /// </param>
        /// <param name="initialBetIndex">Zero-based index into <paramref name="betSteps"/> for the starting bet.</param>
        public CurrencyManager(
            int initialBalance = 1000,
            IReadOnlyList<int> betSteps = null,
            int initialBetIndex = 0)
        {
            if (initialBalance < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(initialBalance),
                    initialBalance,
                    "Initial balance cannot be negative.");
            }

            if (betSteps == null)
            {
                this.betSteps = (int[])DefaultBetSteps.Clone();
            }
            else
            {
                if (betSteps.Count == 0)
                {
                    throw new ArgumentException("Bet steps must contain at least one value.", nameof(betSteps));
                }

                // Defensive copy ensures external mutations cannot invalidate CurrencyManager invariants.
                this.betSteps = new int[betSteps.Count];
                for (int i = 0; i < betSteps.Count; i++)
                {
                    int step = betSteps[i];
                    if (step <= 0)
                    {
                        throw new ArgumentOutOfRangeException(
                            nameof(betSteps),
                            step,
                            $"Bet step at index {i} must be strictly positive.");
                    }

                    this.betSteps[i] = step;
                }
            }

            if (initialBetIndex < 0 || initialBetIndex >= this.betSteps.Length)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(initialBetIndex),
                    initialBetIndex,
                    $"Initial bet index must be between 0 and {this.betSteps.Length - 1}.");
            }

            Balance = initialBalance;
            currentBetIndex = initialBetIndex;
        }

        /// <summary>
        /// Checks whether the current balance is sufficient to cover <see cref="CurrentBet"/>.
        /// </summary>
        /// <returns><c>true</c> if <see cref="Balance"/> is greater than or equal to <see cref="CurrentBet"/>; otherwise <c>false</c>.</returns>
        public bool CanAffordBet()
        {
            return Balance >= CurrentBet;
        }

        /// <summary>
        /// Attempts to deduct <see cref="CurrentBet"/> from <see cref="Balance"/>.
        /// Fires <see cref="OnBalanceChanged"/> only when the deduction succeeds.
        /// </summary>
        /// <returns><c>true</c> if the bet was deducted; <c>false</c> if funds were insufficient.</returns>
        public bool TryDeductBet()
        {
            if (!CanAffordBet())
            {
                return false;
            }

            Balance -= CurrentBet;
            OnBalanceChanged?.Invoke(Balance);
            return true;
        }

        /// <summary>
        /// Adds winnings or bonus credits to <see cref="Balance"/>, clamping safely at <see cref="int.MaxValue"/> on overflow.
        /// Fires <see cref="OnBalanceChanged"/> if the balance changed.
        /// </summary>
        /// <param name="amount">Credit amount to add. Must be non-negative.</param>
        public void AddCredits(int amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), amount, "Credit amount cannot be negative.");
            }

            if (amount == 0)
            {
                return;
            }

            int updatedBalance = Balance > int.MaxValue - amount
                ? int.MaxValue
                : Balance + amount;

            if (updatedBalance == Balance)
            {
                return;
            }

            Balance = updatedBalance;
            OnBalanceChanged?.Invoke(Balance);
        }

        /// <summary>
        /// Advances <see cref="CurrentBet"/> to the next configured bet step, if available.
        /// Fires <see cref="OnBetChanged"/> when the step changes.
        /// </summary>
        public void IncreaseBet()
        {
            if (!CanIncreaseBet)
            {
                return;
            }

            currentBetIndex++;
            OnBetChanged?.Invoke(CurrentBet);
        }

        /// <summary>
        /// Lowers <see cref="CurrentBet"/> to the previous configured bet step, if available.
        /// Fires <see cref="OnBetChanged"/> when the step changes.
        /// </summary>
        public void DecreaseBet()
        {
            if (!CanDecreaseBet)
            {
                return;
            }

            currentBetIndex--;
            OnBetChanged?.Invoke(CurrentBet);
        }

        /// <summary>
        /// Grants a positive refill amount to <see cref="Balance"/> (for example, free coin top-ups when depleted).
        /// Fires <see cref="OnBalanceChanged"/> when the balance increases.
        /// </summary>
        /// <param name="amount">Positive credit amount to add to the balance.</param>
        public void RefillCredits(int amount)
        {
            if (amount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), amount, "Refill amount must be strictly positive.");
            }

            AddCredits(amount);
        }

        /// <summary>
        /// Directly assigns <see cref="Balance"/> (clamped to &gt;= 0) for save restoration or progress reset.
        /// </summary>
        public void SetBalance(int amount)
        {
            int clamped = Math.Max(0, amount);
            if (Balance == clamped)
            {
                return;
            }

            Balance = clamped;
            OnBalanceChanged?.Invoke(Balance);
        }

        /// <summary>
        /// Directly assigns the active bet step index (clamped to valid bounds) for save restoration or reset.
        /// </summary>
        public void SetBetIndex(int index)
        {
            int clamped = Math.Max(0, Math.Min(index, betSteps.Length - 1));
            if (currentBetIndex == clamped)
            {
                return;
            }

            currentBetIndex = clamped;
            OnBetChanged?.Invoke(CurrentBet);
        }
    }
}
