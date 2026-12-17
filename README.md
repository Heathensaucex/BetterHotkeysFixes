# BetterHotkeysFixes [Better Hotkey](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/99?tab=description)

Standalone Harmony patch plugin (`BetterHotkeysFixes.dll`) targeting *Better Hotkeys* v0.9.2 for *Warhammer 40,000: Dawn of War IV* (Unity IL2CPP / BepInEx).

All fixes are implemented as non-destructive Harmony patches so the original `BetterHotkeys.dll` remains untouched.

## What's Fixed

### 1. Mouse4 Passthrough & Scoped Hotkey Conflicts (`Fixes/MouseAndConflictFix.cs`)
- **Non-keyboard binding passthrough:** Stops `Engine.CheckConflicts` from blocking vanilla bindings that don't map to keyboard keys (such as `Mouse4` Attack-Move, where `Chord.Valid` is `false`). Hands ownership back to the game when no BetterHotkeys override is set.
- **Null-key guard:** Clears `Engine._held` in a `Postfix` on `Engine.Pressed` when `!e.Chord.Valid` to prevent `Engine.OnKeys` from indexing `kb[Key.None]`.
- **Scoped conflict checking:** Groups conflict checks by panel/action map (`wargear_menu`, `production`, `unit_card`, or input action prefix) so Wargear menu keys do not suppress Unit Ability keys, and global hotkeys do not block Wargear purchase keys.

### 2. Multi-Slot Wargear Grid & Inspector Tracking (`Fixes/WargearGridFix.cs`)
- **Separate Single slots stay separate:** Replaces `Editor.WargearGrid` so distinct `Single` slots sharing identical options (such as Canoptek Wraiths' weapon slots) remain in separate columns instead of collapsing together, while true `Double` slots sharing the same `List<string>` reference still group cleanly.
- **Exact slot selection in Inspector:** Tracks the clicked button index across `Editor.WargearPanel`, `Editor.HudSlot`, `Editor.BuildSlotInspector`, and `Editor.WargearOptions` so clicking a duplicate upgrade in a specific column highlights and opens the Inspector for the exact `Wargear_Slot_N` selected.

### 3. Missing Unique Units & Shared Building Upgrade Filtering (`Fixes/MissingUnitsFix.cs`)
- **Restores missing/merged unique units:** Hooks `UnitCatalog.ReadData` to re-add unique hero units (e.g., Thothmek / `chronomancuniq`) that were skipped or merged into generic units, while filtering out junk/template IDs (`_base`, `_tls`, `debug`, `_test`, `targetdummy`, `_dummy`, `_wip`).
- **Extra `UpgradeSlotsData` & runtime cache merge:** Scans all `UpgradeSlotsData` components across unit variants and hooks `UnitCatalog.Merge` and `UnitCatalog.All` to pull in live skirmish wargear and untracked runtime entities from `CardCache`.
- **Faction-specific filtering on shared structures:** Filters cross-faction upgrades (`_adm_`, `_nec_`, `_ork_`, `_spm_`) by the building's own ID prefix instead of the faction enum string, fixing the Adeptus Mechanicus Power Node displaying all 12 power generator upgrades (3 tiers × 4 factions).

### 4. Building Upgrade Hotkeys & HUD Badges (`Fixes/StructureUpgradeFix.cs`)
- **Tracks building upgrade slots:** Adds a `StructureUpgradeButton : IHudButton` wrapper for `StructureUpgradeSlotViewModel` and its subclass `StructureAbilityUpgradeSlotViewModel` (via IL2CPP `TryCast`), hooking `RegisterHotkey` and `Setup` to register them with `GameState.Track`.
- **Case-sensitive hotkey interception:** Patches `StructureUpgradeSlotViewModel.OnHotkeyPressed` (lowercase `k`, which `BetterHotkeys`'s scanner missed because it looks for `OnHotKeyPressed`). Blocks the game's original global binding (e.g., `B`) when a per-building override is active while letting BetterHotkeys' dispatched key pass through.

## Project Structure
- `Plugin.cs` — BepInEx entry point with hard dependency on `dow4.betterhotkeys`. Applies all `[HarmonyPatch]` classes via `PatchAll`.
- `BetterHotkeysFixes.csproj` — Targets `net6.0`, references BepInEx/Harmony/IL2CPP interop DLLs and `BetterHotkeys.dll`, and auto-copies the built DLL to `BepInEx\plugins` on build.
- `Fixes/` — Individual Harmony patch files listed above.

## Requirements
- *Better Hotkeys* (`BetterHotkeys.dll`) installed alongside `BetterHotkeysFixes.dll` in `BepInEx\plugins\`.
