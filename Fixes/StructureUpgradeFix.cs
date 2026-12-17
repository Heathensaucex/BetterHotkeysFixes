using KingArt.BattleLib.Data;
using KingArt.Data;
using KingArt.UI.ViewModels;
using System;
using System.Reflection;
using Assets.Code.UI.com.kingart.dow.ui.DataBindingItems.InGameHud.Upgrades;
using BepInEx.Configuration;
using BetterHotkeys;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using KingArt.BattleLib.Abilities;
using KingArt.Ui.Public.MVVM;

namespace BetterHotkeysFixes.Fixes
{
    public sealed class StructureUpgradeButton : IHudButton
    {
        public readonly StructureUpgradeSlotViewModel Vm;
        public readonly StructureAbilityUpgradeSlotViewModel AbilityVm;

        public StructureUpgradeButton(StructureUpgradeSlotViewModel vm)
        {
            Vm = vm;
            AbilityVm = vm?.TryCast<StructureAbilityUpgradeSlotViewModel>();
        }

        public IntPtr Ptr => Vm.Pointer;

        public BaseInteractableViewModel View => Vm;

        public bool Alive =>
            Vm != null
            && !Vm.WasCollected
            && Vm._hotkeyRegistered
            && !string.IsNullOrEmpty(Vm._actionId);

        public int EntityId =>
            (AbilityVm != null && AbilityVm._entityId > 0)
                ? AbilityVm._entityId
                : Vm._entityId;

        public string InputAction => Vm._actionId;

        public string Kind => "structure-upgrade";

        public AbstractAbilityData Ability => AbilityVm?._ability;

        public string OrderId
        {
            get
            {
                if (AbilityVm != null && AbilityVm._ability != null)
                {
                    return HudIds.Real(AbilityVm.AbilityIdentifier)
                        ?? HudIds.Real(AbilityVm._abilityIdentifier)
                        ?? HudIds.Real(AbilityVm._ability.Identifier)
                        ?? Engine.SlotName(InputAction);
                }

                return HudIds.Real(Vm.UpgradeIdentifier)
                    ?? HudIds.Real(Vm.Identifier)
                    ?? HudIds.Real(Vm._identifier)
                    ?? HudIds.Real(Vm._upgradeData?.Identifier)
                    ?? Engine.SlotName(InputAction);
            }
        }

        public bool Filling => Vm.UpgradeIdentifier == "-" || Vm.Identifier == "-";

        public bool IsAutoExecuting =>
            Ability != null && AutoCastState.Get(EntityId, Ability.Identifier);

        public string Icon => AbilityVm?._ability?.Icon ?? Vm._upgradeData?.Icon;

        public void Hotkey(bool down)
        {
            Vm.OnHotkeyPressed(down, false);
        }
    }

    internal static class StructureBridge
    {
        private static readonly Type GameStateType = AccessTools.TypeByName("BetterHotkeys.GameState");
        private static readonly MethodInfo TrackMethod = GameStateType != null
            ? AccessTools.Method(GameStateType, "Track", new[] { typeof(IHudButton) })
            : null;
        private static readonly FieldInfo EngineEnabledField =
            AccessTools.Field(typeof(Plugin), "EngineEnabled");

        internal static bool EngineEnabled =>
            (EngineEnabledField?.GetValue(null) as ConfigEntry<bool>)?.Value ?? true;

        internal static void TrackSlot(StructureUpgradeSlotViewModel vm)
        {
            if (vm == null || vm.WasCollected || TrackMethod == null) return;
            if (string.IsNullOrEmpty(vm._actionId)) return;

            TrackMethod.Invoke(null, new object[] { new StructureUpgradeButton(vm) });
            Engine.ForceRebuild();
        }
    }

    [HarmonyPatch(typeof(StructureUpgradeSlotViewModel), "RegisterHotkey")]
    internal static class Patch_StructureUpgradeRegisterHotkey
    {
        private static void Postfix(StructureUpgradeSlotViewModel __instance)
        {
            try { StructureBridge.TrackSlot(__instance); }
            catch (Exception ex) { FixPlugin.LogSrc?.LogError($"Structure RegisterHotkey fix failed: {ex}"); }
        }
    }

    [HarmonyPatch(typeof(StructureUpgradeSlotViewModel), "Setup")]
    internal static class Patch_StructureUpgradeSetup
    {
        private static void Postfix(StructureUpgradeSlotViewModel __instance)
        {
            try { StructureBridge.TrackSlot(__instance); }
            catch (Exception ex) { FixPlugin.LogSrc?.LogError($"Structure Setup fix failed: {ex}"); }
        }
    }

    [HarmonyPatch(typeof(StructureAbilityUpgradeSlotViewModel), "Setup")]
    internal static class Patch_StructureAbilityUpgradeSetup
    {
        private static void Postfix(StructureAbilityUpgradeSlotViewModel __instance)
        {
            try { StructureBridge.TrackSlot(__instance); }
            catch (Exception ex) { FixPlugin.LogSrc?.LogError($"StructureAbility Setup fix failed: {ex}"); }
        }
    }

    [HarmonyPatch(typeof(StructureUpgradeSlotViewModel), "OnHotkeyPressed")]
    internal static class Patch_StructureUpgradeOnHotkeyPressed
    {
        private static bool Prefix(StructureUpgradeSlotViewModel __instance, bool value, bool handled, ref bool __result)
        {
            if (__instance == null || __instance.WasCollected)
                return true;

            if (Engine.Dispatching || !StructureBridge.EngineEnabled || !Engine.IsManaged(__instance.Pointer))
                return true;

            if (Engine.GameHotkey(__instance.Pointer, value))
                return true;

            __result = handled;
            return false;
        }
    }
}

