# Unity 2D Slot Machine

A 3-reel, 4-symbol 2D slot machine built with Unity 6 (`6000.7.1f1`, Universal 2D) and targeting WebGL.

## Features

- 3-reel center-payline slot machine with ease-in/ease-out scroll animation and staggered stops
- Unbiased outcome selection using `System.Security.Cryptography.RandomNumberGenerator`
- Configurable bet levels (`10`, `25`, `50`, `100`), clickable cabinet lever, auto-spin, and keyboard shortcuts (`Space` to spin/slam-stop/dismiss, `Esc` to close popups)
- `Lucky 7` bet-scaled progressive mini-jackpot on natural `3x Lucky 7` (seed `5,000`, +`5%` of each paid bet)
- `Triple BAR` free spins bonus (`+3` free spins on natural 3-of-a-kind)
- Exact 3-of-a-kind payouts only (no wild substitution or partial pays)
- Reel 3 anticipation based only on reels 1 and 2
- Out-of-credits refill popup (`+500`), paytable, session stats with last 5 spins, and reset option
- Procedural retro sound effects fallback (`AudioClip.Create`) with a mute toggle
- `PlayerPrefs` save persistence for balance, bet, jackpot pool, mute state, and stats

## Symbols & Payouts

| Symbol | Asset | 3-of-a-Kind | Weight | Notes |
| :--- | :--- | :---: | :---: | :--- |
| Cherry | `Symbol_1.asset` | `3x` | 45 | Standard |
| Bell | `Symbol_2.asset` | `5x` | 30 | Standard |
| Triple BAR | `Symbol_3.asset` | `12x` | 20 | Natural `3x` grants `+3` free spins |
| Lucky 7 | `Symbol_4.asset` | `30x` | 5 | Natural `3x` wins bet-scaled mini-jackpot |

## Project Structure

```text
Assets/
├── Data/Symbols/          # SymbolData ScriptableObjects
├── Prefabs/               # SymbolSlot.prefab
├── Scenes/                # SlotMachine.unity
├── Scripts/
│   ├── Core/              # SlotMachineManager, GameState, RNG, audio, save service
│   ├── Data/              # SymbolData
│   ├── Economy/           # CurrencyManager, PayoutEvaluator, JackpotTracker, SessionStatsTracker
│   ├── Editor/            # SlotMachineSceneSetup, WebGLBuildTool
│   ├── Reels/             # ReelController, ReelSymbolView
│   └── UI/                # UIManager, LeverAnimator, PopupController, CelebrationPopupController, CoinBurstVfx
├── TextMesh Pro/          # TMP resources and LiberationSans SDF font
└── UI/                    # Game sprites and UI artwork
Build/
└── WebGL/                 # Prebuilt uncompressed WebGL output
```

## How to Run

### Option 1: Run the Prebuilt WebGL Build (No Unity Required)

Browsers block WebGL loaded from `file://`, so serve `Build/WebGL` over HTTP:

```bash
cd "Build/WebGL"
python3 -m http.server 8000
```

Then open `http://localhost:8000` in your browser.

### Option 2: Run in Unity Editor

1. Open the `Universal 2D` folder in **Unity `6000.7.1f1`** (with **Web Build Support** installed if you want to rebuild WebGL).
2. Open `Assets/Scenes/SlotMachine.unity`.
3. Press **Play** (click **Spin**, click the red lever, or press **Space**).

To rebuild the scene and assets from scratch:
`Tools -> Slot Machine -> Build Complete Scene and Assets`

To rebuild WebGL:
`Tools -> Slot Machine -> Build WebGL` (outputs to `Build/WebGL`).
