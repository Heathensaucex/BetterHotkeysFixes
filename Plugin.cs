using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace BetterHotkeysFixes
{
    [BepInPlugin("heathensauce.dow4.betterhotkeysfixes", "BetterHotkeys Fixes", "1.1.0")]
    [BepInDependency("dow4.betterhotkeys", BepInDependency.DependencyFlags.HardDependency)]
    public class FixPlugin : BasePlugin
    {
        internal static ManualLogSource LogSrc;
        private Harmony _harmony;

        public override void Load()
        {
            LogSrc = Log;

            // Automatically finds and applies every [HarmonyPatch] class in the Fixes folder
            _harmony = new Harmony("heathensauce.dow4.betterhotkeysfixes");
            _harmony.PatchAll(typeof(FixPlugin).Assembly);

            Log.LogInfo("BetterHotkeys Fixes 1.1.0 loaded.");
        }
    }
}
