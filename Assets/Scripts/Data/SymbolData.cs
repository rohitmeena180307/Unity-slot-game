using UnityEngine;

namespace SlotMachine.Data
{
    /// <summary>
    /// Defines a single slot machine symbol as a reusable configuration asset.
    /// Stores identity, artwork, payout multiplier, weighted spawn chance, and special flags.
    /// </summary>
    [CreateAssetMenu(fileName = "NewSymbol", menuName = "SlotMachine/Symbol Data")]
    public sealed class SymbolData : ScriptableObject
    {
        [Tooltip("Unique stable identifier used for matching symbols and analytics.")]
        [SerializeField] private string symbolId = string.Empty;

        [Tooltip("Human-readable symbol name displayed in win messages and paytables.")]
        [SerializeField] private string displayName = string.Empty;

        [Tooltip("Visual sprite rendered on the reel strips.")]
        [SerializeField] private Sprite sprite = null;

        [Tooltip("Payout multiplier applied to the current bet when 3 matching symbols land.")]
        [Min(0)]
        [SerializeField] private int threeOfAKindMultiplier = 1;

        [Tooltip("Relative selection weight for fair weighted RNG draws. Must be at least 1.")]
        [Min(1)]
        [SerializeField] private int spawnWeight = 1;

        [Tooltip("If true, substitutes for any standard symbol to complete a 3-of-a-kind win.")]
        [SerializeField] private bool isWild = false;

        [Tooltip("If true, landing 2 or more of this symbol anywhere triggers the bonus feature.")]
        [SerializeField] private bool isBonusScatter = false;

        /// <summary>
        /// Gets the unique stable identifier for this symbol.
        /// </summary>
        public string SymbolId => symbolId;

        /// <summary>
        /// Gets the human-readable display name for this symbol.
        /// </summary>
        public string DisplayName => displayName;

        /// <summary>
        /// Gets the sprite used to draw this symbol on the reels.
        /// </summary>
        public Sprite Sprite => sprite;

        /// <summary>
        /// Gets the payout multiplier applied to the bet on a 3-of-a-kind win.
        /// </summary>
        public int ThreeOfAKindMultiplier => threeOfAKindMultiplier;

        /// <summary>
        /// Gets the relative weight used during weighted symbol selection (always at least 1).
        /// </summary>
        public int SpawnWeight => spawnWeight;

        /// <summary>
        /// Gets a value indicating whether this symbol acts as a Wild substitute.
        /// </summary>
        public bool IsWild => isWild;

        /// <summary>
        /// Gets a value indicating whether this symbol counts toward triggering a bonus scatter.
        /// </summary>
        public bool IsBonusScatter => isBonusScatter;

        private void OnValidate()
        {
            // Keep inspector values within safe runtime bounds even when modified by scripts or presets.
            if (spawnWeight < 1)
            {
                spawnWeight = 1;
            }

            if (threeOfAKindMultiplier < 0)
            {
                threeOfAKindMultiplier = 0;
            }
        }
    }
}
