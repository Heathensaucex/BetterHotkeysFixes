using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BetterHotkeys;
using HarmonyLib;

namespace BetterHotkeysFixes.Fixes
{
    /// <summary>
    /// Fix 1: Stops BetterHotkeys from blocking vanilla non-keyboard binds (like Mouse4 Attack-Move).
    /// Fix 2: Separates conflict checks by action map so Wargear keys do not suppress Unit Ability keys.
    /// </summary>
    [HarmonyPatch(typeof(Engine), "CheckConflicts")]
    internal static class Patch_EngineCheckConflicts
    {
        private static string GetScope(CardEntry entry)
        {
            if (entry.Button != null)
            {
                if (entry.Button.Kind == "upgrade-menu") return "wargear_menu";
                if (entry.Button.Kind == "production") return "production";

                string action = entry.Button.InputAction ?? "";
                int slash = action.IndexOf('/');
                if (slash > 0)
                    return action.Substring(0, slash).ToLowerInvariant();
            }

            if (entry.Slot != null && entry.Slot.StartsWith("Wargear_Slot", StringComparison.OrdinalIgnoreCase))
                return "wargear_menu";

            return "unit_card";
        }

        private static bool Prefix()
        {
            Modifier autoCastMod = Modifier.Parse(Engine.Profile.AutoCastToggleModifier);
            var seenInScope = new Dictionary<(string scope, Chord chord), CardEntry>();

            foreach (CardEntry entry in Engine.Card)
            {
                // Non-keyboard bindings (such as Mouse4) parse to Key.None (Chord.Valid == false).
                // When the user has no BetterHotkeys override, hand control back to the game.
                if (!entry.FromProfile && !entry.Chord.Valid)
                {
                    entry.GameOwned = true;
                    entry.Blocked = false;
                    continue;
                }

                if (!entry.Chord.Valid)
                    continue;

                string scope = GetScope(entry);
                var scopeKey = (scope, entry.Chord);

                // Only block duplicates that live in the SAME panel/action map
                if (seenInScope.TryGetValue(scopeKey, out CardEntry winner))
                {
                    entry.Blocked = true;
                    Engine.Report($"[{Engine.CardUnit}] {entry.OrderId} ({entry.Slot}) and {winner.OrderId} ({winner.Slot}) both use {entry.Chord} in {scope}.");
                    continue;
                }

                // Do not let global hotkeys suppress Wargear purchase keys
                if (scope != "wargear_menu")
                {
                    List<string> gameGlobals = Bindings.GlobalByChord.TryGetValue(entry.Chord, out var g) ? g : null;
                    List<string> modGlobals = GlobalHotkeys.On(entry.Chord).Select(GlobalHotkeys.Label).ToList();

                    if (((gameGlobals != null && gameGlobals.Count > 0) || modGlobals.Count > 0) && !entry.Shared)
                    {
                        if (modGlobals.Count > 0 && entry.Tier == Tier.Slot)
                        {
                            entry.Blocked = true;
                            Engine.Report($"[{Engine.CardUnit}] {entry.OrderId} ({entry.Slot}) uses {entry.Chord}, bound to global {string.Join(", ", modGlobals)}.");
                            continue;
                        }
                    }
                }

                if (autoCastMod.Valid && autoCastMod.In(entry.Chord))
                {
                    Engine.Report($"[{Engine.CardUnit}] {entry.OrderId} uses {entry.Chord}, which includes the auto-cast toggle modifier.");
                }

                seenInScope[scopeKey] = entry;
            }

            // Return false to skip BetterHotkeys' original unscoped CheckConflicts
            return false;
        }
    }

    /// <summary>
    /// Safety guard: prevents Engine.OnKeys from indexing kb[Key.None] after a Mouse4 press.
    /// </summary>
    [HarmonyPatch(typeof(Engine), "Pressed")]
    internal static class Patch_EnginePressed
    {
        private static readonly FieldInfo HeldField = AccessTools.Field(typeof(Engine), "_held");

        private static void Postfix(CardEntry e)
        {
            if (e != null && !e.Chord.Valid)
            {
                HeldField?.SetValue(null, null);
            }
        }
    }
}
