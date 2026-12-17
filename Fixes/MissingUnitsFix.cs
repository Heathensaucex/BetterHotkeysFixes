using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Code.Data.EntityOrders;
using Assets.Code.Entities;
using BetterHotkeys;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using KingArt.Battle;
using KingArt.BattleLib;
using KingArt.BattleLib.Abilities;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Entities;
using KingArt.BattleLib.Systems;
using KingArt.Data;
using KingArt.ListWrapper;

namespace BetterHotkeysFixes.Fixes
{
    /// <summary>
    /// Fix 4: Restores missing/merged unique units (e.g., Thothmek) without showing "_base" templates,
    /// scans all UpgradeSlotsData components, and merges live skirmish wargear from CardCache.
    /// </summary>
    [HarmonyPatch(typeof(UnitCatalog), "ReadData")]
    internal static class Patch_UnitCatalogReadData
    {
        private static readonly MethodInfo ReadCardMethod = AccessTools.Method(typeof(UnitCatalog), "ReadCard");
        private static readonly MethodInfo FromAbilityMethod = AccessTools.Method(typeof(UnitCatalog), "FromAbility");
        private static readonly FieldInfo ProfileOfField = AccessTools.Field(typeof(UnitCatalog), "_profileOf");

        internal static bool IsJunk(string id)
        {
            if (string.IsNullOrEmpty(id)) return true;

            return id.EndsWith("_base", StringComparison.OrdinalIgnoreCase)
                || id.EndsWith("_tls", StringComparison.OrdinalIgnoreCase)
                || id.Contains("debug", StringComparison.OrdinalIgnoreCase)
                || id.Contains("_test", StringComparison.OrdinalIgnoreCase)
                || id.Contains("targetdummy", StringComparison.OrdinalIgnoreCase)
                || id.EndsWith("_dummy", StringComparison.OrdinalIgnoreCase)
                || id.Contains("_wip", StringComparison.OrdinalIgnoreCase);
        }

        internal static string UnitStem(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            string[] parts = id.Split('_');
            return parts.Length >= 3
                ? $"{parts[0]}_{parts[1]}_{parts[2]}".ToLowerInvariant()
                : id.ToLowerInvariant();
        }

        internal static string PrettyId(string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            var parts = id.Split('_').ToList();
            if (parts.Count > 2 && (parts[0] == "unit" || parts[0] == "bdg" || parts[0] == "upg" || parts[0] == "abi"))
                parts.RemoveRange(0, 2);

            return string.Join(" ", parts
                .Where(p => p.Length > 0)
                .Select(p => char.ToUpperInvariant(p[0]) + p.Substring(1)));
        }

        internal static Dictionary<string, UnitData> BuildUnitMap()
        {
            var map = new Dictionary<string, UnitData>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var all = AbstractScriptableData<UnitData>.AllEntries();
                if (all != null)
                {
                    var e = all.GetEnumerator();
                    while (e.MoveNext())
                    {
                        UnitData ud = e.Current;
                        if (ud != null && !ud.WasCollected && !string.IsNullOrEmpty(ud.Identifier))
                            map[ud.Identifier] = ud;
                    }
                }
            }
            catch { }
            return map;
        }

        internal static Dictionary<string, UpgradeData> BuildUpgradeMap()
        {
            var map = new Dictionary<string, UpgradeData>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var all = AbstractScriptableData<UpgradeData>.AllEntries();
                if (all != null)
                {
                    var e = all.GetEnumerator();
                    while (e.MoveNext())
                    {
                        UpgradeData up = e.Current;
                        if (up != null && !up.WasCollected && !string.IsNullOrEmpty(up.Identifier))
                            map[up.Identifier] = up;
                    }
                }
            }
            catch { }
            return map;
        }

        internal static CatalogUpgrade MakeUpgrade(UpgradeData up)
        {
            var cu = new CatalogUpgrade
            {
                Id = up.Identifier,
                Icon = up.Icon,
                Name = Loca.First(PrettyId(up.Identifier), up.Identifier + "_name", up.LocaKeyName, up.LocaKeyNameOverride)
            };

            try
            {
                var effects = up.UpgradeEffects?._list;
                if (effects != null && FromAbilityMethod != null)
                {
                    for (int i = 0; i < effects.Count; i++)
                    {
                        var assign = effects[i]?.TryCast<AssignAbilityActionConfigData>();
                        AbstractAbilityData ab = assign?.Ability;
                        if (ab != null && !ab.WasCollected)
                        {
                            var btn = (CatalogButton)FromAbilityMethod.Invoke(null, new object[] { ab, null, null });
                            if (btn != null)
                            {
                                btn.FromUpgrade = true;
                                btn.Unbought = true;
                                if (string.IsNullOrEmpty(btn.Icon)) btn.Icon = up.Icon;
                                cu.Abilities.Add(btn);
                            }
                        }
                    }
                }
            }
            catch { }

            return cu;
        }

        private static void CollectExtraUpgrades(CatalogUnit target, UnitData ud)
        {
            if (target == null || ud == null || ud.WasCollected) return;
            try
            {
                var sysList = ud.UnitySystemData?._list;
                if (sysList == null) return;

                for (int i = 0; i < sysList.Count; i++)
                {
                    var usd = sysList[i]?.TryCast<UpgradeSlotsData>();
                    var slots = usd?.UpgradeSlots?._list;
                    if (slots == null) continue;

                    for (int s = 0; s < slots.Count; s++)
                    {
                        var opts = slots[s]?.AvailableUpgradeOptions?._list;
                        if (opts == null) continue;

                        for (int o = 0; o < opts.Count; o++)
                        {
                            UpgradeData up = opts[o]?.Upgrade;
                            if (up == null || up.WasCollected || up.IsWIP || string.IsNullOrEmpty(up.Identifier))
                                continue;

                            // Filter out upgrades that belong to a different faction on shared structures (e.g., Power Nodes)
                            string factionTag = target.Faction switch
                            {
                                "Necron" => "_nec_",
                                "SpaceMarines" => "_spm_",
                                "Orks" => "_ork_",
                                "AdeptusMechanicus" => "_adm_",
                                _ => null
                            };

                            if (factionTag != null
                                && (up.Identifier.Contains("_nec_", StringComparison.OrdinalIgnoreCase)
                                 || up.Identifier.Contains("_spm_", StringComparison.OrdinalIgnoreCase)
                                 || up.Identifier.Contains("_ork_", StringComparison.OrdinalIgnoreCase)
                                 || up.Identifier.Contains("_adm_", StringComparison.OrdinalIgnoreCase))
                                && !up.Identifier.Contains(factionTag, StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            if (!target.Upgrades.Any(x => string.Equals(x.Id, up.Identifier, StringComparison.OrdinalIgnoreCase)))
                                target.Upgrades.Add(MakeUpgrade(up));
                        }
                    }
                }
            }
            catch { }
        }

        private static void Postfix(ref List<CatalogUnit> __result)
        {
            if (__result == null || ReadCardMethod == null) return;

            try
            {
                var unitMap = BuildUnitMap();
                var profileOf = ProfileOfField?.GetValue(null) as Dictionary<string, string>;

                // Track which unit stems are already primary entries in the editor sidebar
                var existingStems = new HashSet<string>(
                    __result.Where(u => !u.IsBuilding).Select(u => UnitStem(u.Id)),
                    StringComparer.OrdinalIgnoreCase);

                // Find unique hero units (e.g., chronomancuniq / Thothmek) that were skipped or merged into generic units
                var uniqueGroups = unitMap
                    .Where(kv => kv.Key.StartsWith("unit_", StringComparison.OrdinalIgnoreCase)
                              && !IsJunk(kv.Key)
                              && (kv.Key.Contains("uniq", StringComparison.OrdinalIgnoreCase)
                               || kv.Key.Contains("thothmek", StringComparison.OrdinalIgnoreCase)))
                    .GroupBy(kv => UnitStem(kv.Key), StringComparer.OrdinalIgnoreCase);

                foreach (var group in uniqueGroups)
                {
                    if (existingStems.Contains(group.Key))
                        continue;

                    // Pick the cleanest primary variant (prefer _default, then shortest ID)
                    var best = group
                        .OrderBy(kv => kv.Key.EndsWith("_default", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                        .ThenBy(kv => kv.Key.Length)
                        .First();

                    string id = best.Key;
                    UnitData ud = best.Value;
                    string faction = ud.Faction.ToString();

                    object[] args = new object[] { id, faction, ud.UnitySystemData, null, null };
                    var card = (CatalogUnit)ReadCardMethod.Invoke(null, args);
                    if (card == null) continue;

                    string locName = args[3] as string;
                    string portrait = args[4] as string;

                    card.Id = id;
                    card.Name = !string.IsNullOrWhiteSpace(locName) ? locName : Loca.First(PrettyId(id), id + "_name");
                    card.Portrait = portrait;
                    card.Role = Loca.First(null, id + "_role");
                    card.Description = Loca.Text(id + "_description");
                    card.Variants = group.Select(kv => kv.Key).OrderBy(x => x).ToList();

                    // Disambiguate only if another unit in the same faction shares this exact name
                    if (__result.Any(u => !u.IsBuilding && u.Faction == faction && string.Equals(u.Name, card.Name, StringComparison.OrdinalIgnoreCase)))
                        card.Name = $"{card.Name} ({PrettyId(id)})";

                    // Remove this hero's variants from any unrelated unit it had been merged into
                    foreach (CatalogUnit other in __result)
                        other.Variants.RemoveAll(v => card.Variants.Contains(v, StringComparer.OrdinalIgnoreCase));

                    if (profileOf != null)
                    {
                        foreach (string variantId in card.Variants)
                            profileOf[variantId] = card.Id;
                    }

                    __result.Add(card);
                    existingStems.Add(group.Key);
                }

                // Make sure any extra UpgradeSlotsData definitions across variants are registered in Upgrades
                foreach (CatalogUnit u in __result.Where(x => !x.IsBuilding))
                {
                    foreach (string vid in u.Variants.Prepend(u.Id).Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        if (unitMap.TryGetValue(vid, out UnitData ud))
                            CollectExtraUpgrades(u, ud);
                    }
                }

                // Strip cross-faction upgrades on faction-specific shared buildings (e.g., bdg_adm_powernode)
                foreach (CatalogUnit b in __result.Where(x => x.IsBuilding))
                {
                    string id = b.Id ?? "";
                    string ownTag = id.Contains("_adm_", StringComparison.OrdinalIgnoreCase) ? "_adm_"
                                  : id.Contains("_nec_", StringComparison.OrdinalIgnoreCase) ? "_nec_"
                                  : id.Contains("_ork_", StringComparison.OrdinalIgnoreCase) ? "_ork_"
                                  : id.Contains("_spm_", StringComparison.OrdinalIgnoreCase) ? "_spm_"
                                  : null;

                    if (ownTag == null || b.Upgrades == null) continue;

                    b.Upgrades.RemoveAll(up =>
                    {
                        string uid = up?.Id ?? "";
                        bool hasAnyFaction = uid.Contains("_adm_", StringComparison.OrdinalIgnoreCase)
                                          || uid.Contains("_nec_", StringComparison.OrdinalIgnoreCase)
                                          || uid.Contains("_ork_", StringComparison.OrdinalIgnoreCase)
                                          || uid.Contains("_spm_", StringComparison.OrdinalIgnoreCase);
                        return hasAnyFaction && !uid.Contains(ownTag, StringComparison.OrdinalIgnoreCase);
                    });
                }
            }
            catch (Exception ex)
            {
                FixPlugin.LogSrc?.LogError($"ReadData fix failed: {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(UnitCatalog), "Merge")]
    internal static class Patch_UnitCatalogMerge
    {
        private static Dictionary<string, UpgradeData> _upgradeMap;

        private static void Postfix(CatalogUnit u, ref CatalogUnit __result)
        {
            if (__result == null || __result.IsBuilding) return;

            try
            {
                CachedUnit cached = null;
                foreach (string vid in u.Variants.Prepend(u.Id))
                {
                    if (CardCache.Units.TryGetValue(vid, out var found) && found?.Upgrades != null && found.Upgrades.Count > 0)
                    {
                        cached = found;
                        break;
                    }
                }
                if (cached == null) return;

                List<CatalogUpgrade> cloned = null;
                foreach (CachedUpgrade cu in cached.Upgrades)
                {
                    if (string.IsNullOrEmpty(cu.Id)) continue;
                    var list = cloned ?? __result.Upgrades;
                    if (list.Any(x => string.Equals(x.Id, cu.Id, StringComparison.OrdinalIgnoreCase)))
                        continue;

                    if (cloned == null)
                        cloned = new List<CatalogUpgrade>(__result.Upgrades);

                    if (_upgradeMap == null || _upgradeMap.Count == 0)
                        _upgradeMap = Patch_UnitCatalogReadData.BuildUpgradeMap();

                    if (_upgradeMap.TryGetValue(cu.Id, out UpgradeData ud))
                    {
                        cloned.Add(Patch_UnitCatalogReadData.MakeUpgrade(ud));
                    }
                    else
                    {
                        cloned.Add(new CatalogUpgrade
                        {
                            Id = cu.Id,
                            Icon = cu.Icon,
                            Name = Loca.First(Patch_UnitCatalogReadData.PrettyId(cu.Id), cu.Id + "_name")
                        });
                    }
                }

                if (cloned != null)
                    __result.Upgrades = cloned;
            }
            catch (Exception ex)
            {
                FixPlugin.LogSrc?.LogError($"Merge wargear fix failed: {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(UnitCatalog), "All")]
    internal static class Patch_UnitCatalogAll
    {
        private static readonly FieldInfo ByIdField = AccessTools.Field(typeof(UnitCatalog), "_byId");

        private static void Postfix(ref List<CatalogUnit> __result)
        {
            if (__result == null) return;

            try
            {
                var byId = ByIdField?.GetValue(null) as Dictionary<string, CatalogUnit>;
                if (byId == null) return;

                foreach (var kv in CardCache.Units)
                {
                    string id = kv.Key;
                    CachedUnit cu = kv.Value;
                    if (Patch_UnitCatalogReadData.IsJunk(id) || byId.ContainsKey(id))
                        continue;

                    string profile = UnitCatalog.ProfileOf(id);
                    if (byId.ContainsKey(profile))
                        continue;

                    bool isBdg = id.StartsWith("bdg_", StringComparison.OrdinalIgnoreCase);
                    string faction = "Other";
                    if (id.Contains("_nec_", StringComparison.OrdinalIgnoreCase)) faction = "Necron";
                    else if (id.Contains("_sm_", StringComparison.OrdinalIgnoreCase)) faction = "SpaceMarines";
                    else if (id.Contains("_ork_", StringComparison.OrdinalIgnoreCase)) faction = "Orks";
                    else if (id.Contains("_adm_", StringComparison.OrdinalIgnoreCase)) faction = "AdeptusMechanicus";

                    var dyn = new CatalogUnit
                    {
                        Id = id,
                        Name = Loca.First(Patch_UnitCatalogReadData.PrettyId(id), id + "_name"),
                        Faction = faction,
                        IsBuilding = isBdg,
                        Seen = true,
                        Variants = new List<string> { id },
                        Buttons = cu.Buttons.Select(b => new CatalogButton
                        {
                            Slot = b.Slot,
                            OrderId = b.OrderId,
                            Icon = b.Icon,
                            Name = Loca.First(Patch_UnitCatalogReadData.PrettyId(b.OrderId), "tooltip_" + b.OrderId + "_title"),
                            IsAbility = b.IsAbility,
                            CanAutoCast = b.CanAutoCast
                        }).ToList(),
                        Upgrades = cu.Upgrades.Select(u => new CatalogUpgrade
                        {
                            Id = u.Id,
                            Icon = u.Icon,
                            Name = Loca.First(Patch_UnitCatalogReadData.PrettyId(u.Id), u.Id + "_name")
                        }).ToList()
                    };

                    __result.Add(dyn);
                    byId[id] = dyn;
                }
            }
            catch (Exception ex)
            {
                FixPlugin.LogSrc?.LogError($"Runtime unit catalog fix failed: {ex}");
            }
        }
    }
}


