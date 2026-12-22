using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using SlotMachine.Data;

namespace SlotMachine.Core
{
    /// <summary>
    /// Cryptographically secure, WebGL-compatible implementation of <see cref="IRngProvider"/>.
    /// Uses <see cref="RandomNumberGenerator.GetInt32(int, int)"/> (.NET Standard 2.1),
    /// which delegates to the platform CSPRNG (e.g., Web Crypto in WebGL) without manual seeding.
    /// </summary>
    public sealed class CryptoRngProvider : IRngProvider
    {
        /// <inheritdoc />
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (minInclusive >= maxExclusive)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxExclusive),
                    maxExclusive,
                    $"{nameof(maxExclusive)} ({maxExclusive}) must be strictly greater than {nameof(minInclusive)} ({minInclusive}).");
            }

            // RandomNumberGenerator.GetInt32 uses rejection sampling internally, so the output
            // has zero modulo bias across the entire range. Because it draws directly from the
            // OS/browser CSPRNG, it also avoids seed-collision bugs common with System.Random.
            return RandomNumberGenerator.GetInt32(minInclusive, maxExclusive);
        }

        /// <inheritdoc />
        public SymbolData PickWeightedSymbol(IReadOnlyList<SymbolData> symbols)
        {
            if (symbols == null)
            {
                throw new ArgumentNullException(nameof(symbols));
            }

            if (symbols.Count == 0)
            {
                throw new ArgumentException("Symbol list must contain at least one symbol.", nameof(symbols));
            }

            // First pass: validate entries and accumulate total weight in 64-bit integer arithmetic
            // to detect accidental overflow before passing the upper bound to NextInt.
            long totalWeight = 0;
            for (int i = 0; i < symbols.Count; i++)
            {
                SymbolData symbol = symbols[i];
                if (symbol == null)
                {
                    throw new ArgumentException($"Symbol at index {i} is null.", nameof(symbols));
                }

                int weight = symbol.SpawnWeight;
                if (weight < 1)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(symbols),
                        weight,
                        $"Symbol '{symbol.DisplayName}' at index {i} must have a SpawnWeight of at least 1.");
                }

                totalWeight += weight;
                if (totalWeight > int.MaxValue)
                {
                    throw new OverflowException($"Combined symbol SpawnWeight exceeds {int.MaxValue}.");
                }
            }

            // Second pass (exact integer CDF sampling):
            // Draw a uniform ticket in [0, totalWeight). Each symbol i owns a contiguous half-open
            // interval [prefix_i, prefix_i + weight_i) of exact length weight_i, giving it an exact
            // probability of weight_i / totalWeight with no floating-point rounding drift.
            int roll = NextInt(0, (int)totalWeight);
            long cumulativeWeight = 0;
            for (int i = 0; i < symbols.Count; i++)
            {
                cumulativeWeight += symbols[i].SpawnWeight;
                if (roll < cumulativeWeight)
                {
                    return symbols[i];
                }
            }

            // Unreachable when totalWeight equals the sum of positive integer weights and 0 <= roll < totalWeight.
            throw new InvalidOperationException("Weighted symbol selection failed to resolve a symbol.");
        }
    }
}
