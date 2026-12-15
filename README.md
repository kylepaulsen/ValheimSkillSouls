# SkillSouls

A **Valheim** client-side BepInEx mod that replaces standard skill grinding with a **Souls-like experience (XP) system**. Defeat creatures to gather souls, spend them to level up skills, and risk losing unspent souls on death—with a chance to reclaim them from your tombstone before dying again. Level up skills by opening the standard skills dialog.

| Earn souls | Level up |
| :--        |      --: |
| ![Earn Souls](https://i.imgur.com/5Q8EVv6.gif) | ![Level up](https://i.imgur.com/WT3Gw20.gif) |

| Lose souls | Reclaim souls |
| :--        |           --: |
| ![Lose souls](https://i.imgur.com/MsBdybX.gif) | ![Reclaim souls](https://i.imgur.com/gdnQa3d.gif) |

## Features

* **Souls-Based Progression:** Suppresses default vanilla skill XP gain so progression centers on collecting souls from slain creatures.
* **Death & Soul Recovery:** Dying drops your current unspent souls into your tombstone. Interacting with your tombstone reclaims those souls, while dying again before reclaiming forfeits the previous unspent souls.
* **Configurable Progression:** Adjust soul gain rates and whether resting near a fire is required to level up via BepInEx configuration.
* **Multiplayer Friendly?:** (Untested) Designed so clients with the mod installed can track their own soul XP and tombstone recovery independently.

## Requirements & Installation

1. Install **BepInEx** for Valheim.
2. Place `SkillSouls.dll` into `Valheim/BepInEx/plugins/`.
3. Launch Valheim once to generate the config file (`BepInEx/config/com.kylepaulsen.valheim.SkillSouls.cfg`).

## Configuration

Generated under the `[General]` section of your BepInEx config file:

| Setting | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `RestingRequiredToLevelUp` | `bool` | `true` | Requires being rested near a fire to level up. |
| `SoulsGainMultiplier` | `float` | `1.0` | Multiplies earned souls (`0.0` or higher). Values below `1.0` require more grinding. |

## Development

Open source at https://github.com/kylepaulsen/ValheimSkillSouls

### Prerequisites

* **.NET SDK** targeting `net48` (`win-x64`)
* **Valheim** installed locally (for managed assemblies and the `BepInEx/plugins` target folder)

### Build Script (`build.sh`)

The repository includes a `build.sh` script (default task: `buildinstall`, default config: `Debug`). You can pass `--debug` (`debug`) or `--release` (`release`) to tasks that build or install.
You may need to edit this script to adjust paths.

| Command | Description |
| :--- | :--- |
| `./build.sh` | Runs the default task (`buildinstall` in `Debug` mode). |
| `./build.sh setup` | Creates `libs/` and copies DLLs from `Valheim/valheim_Data/Managed`. |
| `./build.sh build [--debug\|--release]` | Builds `SkillSouls.csproj` (`net48`, `win-x64`). |
| `./build.sh install [--debug\|--release]` | Copies the built `SkillSouls.dll` to the Valheim `BepInEx/plugins` folder. |
| `./build.sh buildinstall [--debug\|--release]` | Builds the project and immediately installs the DLL to `BepInEx/plugins`. |
| `./build.sh clean` | Removes `bin/` and `obj/` directories inside the project folder. |
