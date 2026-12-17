using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BetterHotkeys;
using HarmonyLib;

namespace BetterHotkeysFixes.Fixes
{
    /// <summary>
    /// Shared state used while Editor.WargearPanel and Editor.BuildSlotInspector run,
    /// so clicking duplicate upgrades in separate columns (like Wraith weapon slots)
    /// opens the Inspector for the exact Wargear_Slot_N you clicked.
    /// </summary>
    internal static class WargearEditorState
    {
        internal static bool InWargearPanel;
        internal static bool InSlotInspector;
        internal static int DrawIndex;
        internal static int SelectedIndex = -1;
        internal static string LastUnitId;
        internal static readonly FieldInfo EditorSlotField = AccessTools.Field(typeof(Editor), "_slot");
    }

    /// <summary>
    /// Fix 3: Replaces Editor.WargearGrid so separate Single slots with identical options
    /// (like Canoptek Wraiths' 3 weapon slots) stay separate columns instead of collapsing.
    /// Real Double slots still share a 2-column group because ReadCard shares the same List reference.
    /// </summary>
    [HarmonyPatch(typeof(Editor), "WargearGrid")]
    internal static class Patch_EditorWargearGrid
    {
        private static readonly MethodInfo VisibleSlotsMethod = AccessTools.Method(typeof(Editor), "VisibleSlots");

        private static bool Prefix(CatalogUnit unit, ref List<(CatalogUpgrade up, int col, int row)> __result)
        {
            var grid = new List<(CatalogUpgrade up, int col, int row)>();
            var visible = (List<int>)VisibleSlotsMethod.Invoke(null, new object[] { unit });
            var visitedSlots = new HashSet<int>();

            CatalogUpgrade FindUpgrade(string id) =>
                unit.Upgrades.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));

            for (int i = 0; i < visible.Count; i++)
            {
                int slotIndex = visible[i];
                if (visitedSlots.Contains(slotIndex) || unit.SlotOptions[slotIndex].Count == 0)
                    continue;

                List<string> slotOpts = unit.SlotOptions[slotIndex];

                // Group ONLY columns that share the exact same List<string> object (SlotType == Double).
                // Separate Single slots (like Canoptek Wraiths slots 1, 2, 3) have distinct List instances.
                var groupCols = new List<int>();
                for (int col = 0; col < visible.Count; col++)
                {
                    if (!visitedSlots.Contains(visible[col]) && ReferenceEquals(unit.SlotOptions[visible[col]], slotOpts))
                        groupCols.Add(col);
                }

                foreach (int col in groupCols)
                    visitedSlots.Add(visible[col]);

                // Deduplicate only within this single/double slot group, NOT across different slots
                var seenInGroup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int itemIndex = 0;

                foreach (string upgradeId in slotOpts)
                {
                    CatalogUpgrade upgrade = FindUpgrade(upgradeId);
                    if (upgrade != null && seenInGroup.Add(upgrade.Id))
                    {
                        int col = groupCols[itemIndex % groupCols.Count];
                        int row = itemIndex / groupCols.Count;
                        grid.Add((upgrade, col, row));
                        itemIndex++;
                    }
                }
            }

            // Append any extra non-research upgrades not present in any visible slot
            int extraStartRow = grid.Count == 0 ? 0 : grid.Max(g => g.row) + 1;
            int extraIndex = 0;

            foreach (CatalogUpgrade upgrade in unit.Upgrades)
            {
                if (!upgrade.IsResearch && !grid.Any(g => string.Equals(g.up.Id, upgrade.Id, StringComparison.OrdinalIgnoreCase)))
                {
                    grid.Add((upgrade, extraIndex % 5, extraStartRow + extraIndex / 5));
                    extraIndex++;
                }
            }

            __result = grid;
            return false; // Skip BetterHotkeys' original WargearGrid
        }
    }

    [HarmonyPatch(typeof(Editor), "WargearPanel")]
    internal static class Patch_EditorWargearPanel
    {
        private static void Prefix(CatalogUnit unit)
        {
            if (unit?.Id != WargearEditorState.LastUnitId)
            {
                WargearEditorState.LastUnitId = unit?.Id;
                WargearEditorState.SelectedIndex = -1;
            }

            WargearEditorState.InWargearPanel = true;
            WargearEditorState.DrawIndex = 0;
        }

        private static Exception Finalizer(Exception __exception)
        {
            WargearEditorState.InWargearPanel = false;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Editor), "HudSlot")]
    internal static class Patch_EditorHudSlot
    {
        private static void Prefix(string name, ref Action click, ref string selectId)
        {
            if (!WargearEditorState.InWargearPanel || name != "Option" || string.IsNullOrEmpty(selectId) || !selectId.StartsWith("opt:"))
                return;

            int myIndex = WargearEditorState.DrawIndex++;

            if (click != null)
            {
                Action originalClick = click;
                click = () =>
                {
                    WargearEditorState.SelectedIndex = myIndex;
                    originalClick();
                };
            }

            // Highlight only the exact column button that was clicked
            string currentSlot = WargearEditorState.EditorSlotField?.GetValue(null) as string;
            if (currentSlot == selectId && WargearEditorState.SelectedIndex >= 0 && myIndex != WargearEditorState.SelectedIndex)
            {
                selectId = null;
            }
        }
    }

    [HarmonyPatch(typeof(Editor), "BuildSlotInspector")]
    internal static class Patch_EditorBuildSlotInspector
    {
        private static void Prefix() => WargearEditorState.InSlotInspector = true;

        private static Exception Finalizer(Exception __exception)
        {
            WargearEditorState.InSlotInspector = false;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Editor), "WargearOptions")]
    internal static class Patch_EditorWargearOptions
    {
        private static void Postfix(CatalogUnit unit, List<(CatalogUpgrade up, bool pre)> __result)
        {
            if (!WargearEditorState.InSlotInspector || unit == null || unit.IsBuilding || __result == null)
                return;

            int targetIndex = WargearEditorState.SelectedIndex;
            if (targetIndex <= 0 || targetIndex >= __result.Count)
                return;

            string currentSlot = WargearEditorState.EditorSlotField?.GetValue(null) as string;
            string targetId = __result[targetIndex].up?.Id;
            if (string.IsNullOrEmpty(targetId) || !string.Equals(currentSlot, "opt:" + targetId, StringComparison.OrdinalIgnoreCase))
                return;

            // Mask earlier duplicate IDs in this temporary list so FindIndex lands on targetIndex
            for (int i = 0; i < targetIndex; i++)
            {
                if (string.Equals(__result[i].up?.Id, targetId, StringComparison.OrdinalIgnoreCase))
                {
                    __result[i] = (new CatalogUpgrade { Id = "" }, false);
                }
            }
        }
    }
}
