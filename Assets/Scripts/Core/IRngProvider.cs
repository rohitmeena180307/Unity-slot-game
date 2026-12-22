using System.Collections.Generic;
using SlotMachine.Data;

namespace SlotMachine.Core
{
    /// <summary>
    /// Abstraction for random number generation and weighted symbol selection.
    /// Allows deterministic stubs in automated tests and cryptographic RNG in production.
    /// </summary>
    public interface IRngProvider
    {
        /// <summary>
        /// Returns a uniformly distributed integer in the half-open range [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>).
        /// </summary>
        /// <param name="minInclusive">Inclusive lower bound.</param>
        /// <param name="maxExclusive">Exclusive upper bound. Must be strictly greater than <paramref name="minInclusive"/>.</param>
        /// <returns>A random integer satisfying <c>minInclusive &lt;= value &lt; maxExclusive</c>.</returns>
        int NextInt(int minInclusive, int maxExclusive);

        /// <summary>
        /// Selects a single symbol from <paramref name="symbols"/> with probability proportional to each symbol's <see cref="SymbolData.SpawnWeight"/>.
        /// </summary>
        /// <param name="symbols">Non-empty list of valid symbol definitions with positive weights.</param>
        /// <returns>The randomly selected <see cref="SymbolData"/> instance.</returns>
        SymbolData PickWeightedSymbol(IReadOnlyList<SymbolData> symbols);
    }
}
