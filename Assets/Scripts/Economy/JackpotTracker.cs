using System;

namespace SlotMachine.Economy
{
    /// <summary>
    /// Tracks the progressive mini-jackpot pool using double-precision storage so small bets
    /// accumulate fractional contributions accurately without integer truncation loss.
    /// </summary>
    public sealed class JackpotTracker
    {
        private readonly int seedAmount;
        private readonly double contributionRate;
        private double rawPool;

        /// <summary>
        /// Raised whenever the displayed integer <see cref="CurrentPool"/> changes.
        /// </summary>
        public event Action<int> OnJackpotChanged;

        /// <summary>
        /// Gets the baseline seed amount restored after a jackpot claim or reset.
        /// </summary>
        public int SeedAmount => seedAmount;

        /// <summary>
        /// Gets the exact fractional pool total accumulated in memory.
        /// </summary>
        public double RawPool => rawPool;

        /// <summary>
        /// Gets the floored integer jackpot payout currently displayed to players.
        /// </summary>
        public int CurrentPool
        {
            get
            {
                double floored = Math.Floor(rawPool);
                if (floored <= 0d)
                {
                    return 0;
                }

                return floored > int.MaxValue ? int.MaxValue : (int)floored;
            }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="JackpotTracker"/>.
        /// </summary>
        /// <param name="seedAmount">Starting and post-claim reset value for the pool (clamped to &gt;= 0).</param>
        /// <param name="contributionRate">Fraction of each paid bet added to the pool (e.g., 0.05 = 5%).</param>
        public JackpotTracker(int seedAmount = 5000, double contributionRate = 0.05d)
        {
            this.seedAmount = Math.Max(0, seedAmount);
            this.contributionRate = contributionRate > 0d && !double.IsNaN(contributionRate) && !double.IsInfinity(contributionRate)
                ? contributionRate
                : 0d;
            rawPool = this.seedAmount;
        }

        /// <summary>
        /// Adds <c>betAmount * contributionRate</c> to the internal fractional pool.
        /// Raises <see cref="OnJackpotChanged"/> only when the integer display value changes.
        /// </summary>
        /// <param name="betAmount">Paid wager amount (ignored when &lt;= 0).</param>
        public void Contribute(int betAmount)
        {
            if (betAmount <= 0 || contributionRate <= 0d)
            {
                return;
            }

            int previousDisplay = CurrentPool;
            double delta = betAmount * contributionRate;
            rawPool = rawPool > int.MaxValue - delta ? int.MaxValue : rawPool + delta;

            int updatedDisplay = CurrentPool;
            if (updatedDisplay != previousDisplay)
            {
                OnJackpotChanged?.Invoke(updatedDisplay);
            }
        }

        /// <summary>
        /// Claims a bet-scaled share of the jackpot pool, clamping <paramref name="payoutShare"/>
        /// to [0, 1]. Reduces the pool by the paid amount without dropping below <see cref="SeedAmount"/>,
        /// and raises <see cref="OnJackpotChanged"/> if the displayed integer pool changed.
        /// </summary>
        /// <param name="payoutShare">Fraction of the pool awarded (1.0 = max bet / full pool).</param>
        /// <returns>The claimed jackpot credit payout (at least 1 when pool &gt; 0 and share &gt; 0).</returns>
        public int ClaimJackpot(float payoutShare = 1f)
        {
            float clampedShare = double.IsNaN(payoutShare) || double.IsInfinity(payoutShare)
                ? 0f
                : Math.Max(0f, Math.Min(1f, payoutShare));

            int previousDisplay = CurrentPool;
            int paid = Math.Max(1, (int)Math.Round(rawPool * clampedShare));
            if (paid > previousDisplay && previousDisplay > 0)
            {
                paid = previousDisplay;
            }

            rawPool = Math.Max(seedAmount, rawPool - paid);

            int updatedDisplay = CurrentPool;
            if (updatedDisplay != previousDisplay)
            {
                OnJackpotChanged?.Invoke(updatedDisplay);
            }

            return paid;
        }

        /// <summary>
        /// Restores a previously saved pool value, enforcing a minimum floor of <see cref="SeedAmount"/>.
        /// </summary>
        /// <param name="savedPool">Saved double-precision pool value.</param>
        public void RestorePool(double savedPool)
        {
            int previousDisplay = CurrentPool;
            bool isValid = !double.IsNaN(savedPool) && !double.IsInfinity(savedPool);
            rawPool = isValid ? Math.Max(seedAmount, Math.Min(savedPool, int.MaxValue)) : seedAmount;

            if (CurrentPool != previousDisplay)
            {
                OnJackpotChanged?.Invoke(CurrentPool);
            }
        }

        /// <summary>
        /// Resets the jackpot pool back to <see cref="SeedAmount"/>.
        /// </summary>
        public void ResetPool()
        {
            int previousDisplay = CurrentPool;
            rawPool = seedAmount;

            if (CurrentPool != previousDisplay)
            {
                OnJackpotChanged?.Invoke(CurrentPool);
            }
        }
    }
}
