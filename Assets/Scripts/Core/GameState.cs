namespace SlotMachine.Core
{
    /// <summary>
    /// High-level lifecycle states for the slot machine state machine.
    /// </summary>
    public enum GameState
    {
        /// <summary>
        /// Ready to accept a spin request or bet adjustment.
        /// </summary>
        Idle = 0,

        /// <summary>
        /// Reels are actively accelerating, looping, or decelerating to their targets.
        /// </summary>
        Spinning = 1,

        /// <summary>
        /// All reels have stopped and the spin outcome is being evaluated and paid out.
        /// </summary>
        Evaluating = 2,

        /// <summary>
        /// A modal UI popup (such as Out-of-Credits refill) is blocking gameplay input.
        /// </summary>
        PopupOpen = 3
    }
}
