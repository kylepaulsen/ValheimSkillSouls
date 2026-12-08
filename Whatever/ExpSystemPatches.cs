using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Whatever {

    [HarmonyPatch]
    internal static class ZNetScene_Awake_Patch {
        private static IEnumerable<MethodInfo> TargetMethods() {
            yield return AccessTools.DeclaredMethod(typeof(ZNetScene), "Awake");
        }

        private static void BuildCreatureToMaxDamageTable(List<GameObject> prefabs) {
            Whatever.CreatureToMaxDamage.Clear();

            foreach (var prefab in prefabs) {
                if (!prefab || prefab.GetComponent<Player>() || !prefab.TryGetComponent<Humanoid>(out var h))
                    continue;

                var prefabName = Utils.GetPrefabName(prefab);
                if (Whatever.CreatureToMaxDamage.ContainsKey(prefabName) && Whatever.CreatureToMaxDamage[prefabName] > 0) {
                    continue;
                }

                int max = 0;
                void CheckItems(IEnumerable<GameObject> items) {
                    if (items == null) return;
                    foreach (var item in items) {
                        if (!item || !item.TryGetComponent<ItemDrop>(out var drop)) continue;
                        var shared = drop.m_itemData?.m_shared;
                        if (shared == null) continue;
                        var d = shared.m_damages;
                        if (d == null) continue;

                        int total = Mathf.RoundToInt(
                            d.m_damage + d.m_blunt + d.m_slash + d.m_pierce +
                            d.m_fire + d.m_frost + d.m_lightning + d.m_poison // + d.m_spirit
                        );

                        if (total > max) max = total;
                    }
                }

                CheckItems(h.m_defaultItems);
                CheckItems(h.m_randomWeapon);
                if (h.m_randomSets != null)
                    foreach (var set in h.m_randomSets)
                        CheckItems(set?.m_items);

                Whatever.CreatureToMaxDamage[Utils.GetPrefabName(prefab)] = max;
            }

            // Manual adjustments
            Whatever.CreatureToMaxDamage["DvergerMageSupport"] = 150;

            Whatever.logger.LogInfo($"=============== Creature Highest Damages ==================");
            foreach (var name in Whatever.CreatureToMaxDamage.Keys) {
                var damage = Whatever.CreatureToMaxDamage[name];
                Whatever.logger.LogInfo($"{name}: {damage}");
            }
        }

        [HarmonyPostfix]
        private static void Postfix(ZNetScene __instance) {
            if (__instance == null || __instance.m_prefabs == null)
                return;

            try {
                Whatever.logger.LogInfo($"=============== building CreatureToMaxDamageTable ==================");
                BuildCreatureToMaxDamageTable(__instance.m_prefabs);
            } catch (Exception ex) {
                Whatever.logger.LogInfo($"Failed to build creature max damage table: {ex}");
            }
        }
    }

    [HarmonyPatch]
    internal static class Game_Start_Patch {
        private static IEnumerable<MethodInfo> TargetMethods() {
            yield return AccessTools.DeclaredMethod(typeof(Game), "Start");
        }

        [HarmonyPostfix]
        private static void Postfix() {
            if (ZRoutedRpc.instance == null) return;

            ZRoutedRpc.instance.Register<int, Vector3>("OnCreatureDeathXP", RPC_OnCreatureDeathXP);
        }

        private static void RPC_OnCreatureDeathXP(long senderPeerId, int exp, Vector3 deathPos) {
            Player localPlayer = Player.m_localPlayer;
            if (localPlayer == null) return;

            if (Vector3.Distance(localPlayer.transform.position, deathPos) > 150f)
                return;

            int currentXP = 0;
            if (localPlayer.m_customData.TryGetValue(Whatever.PlayerXPKey, out string raw)) {
                int.TryParse(raw, out currentXP);
            }

            int newXP = exp + currentXP;
            Whatever.logger.LogInfo($"Awarding XP: {exp}, NewXP: {newXP}");
            localPlayer.m_customData[Whatever.PlayerXPKey] = newXP.ToString();
        }
    }

    [HarmonyPatch]
    internal static class Character_OnDeath_Patch  {
        private static IEnumerable<MethodInfo> TargetMethods() {
            yield return AccessTools.DeclaredMethod(typeof(Character), "OnDeath");
        }

        /*
        Vector3 position = ((Component)mob).transform.position;
        ZDO val = (((Object)(object)mob.m_nview != (Object)null && mob.m_nview.IsValid()) ? mob.m_nview.GetZDO() : null);
        if (val != null && val.GetBool(ZDOVars.s_eventCreature, false) && RaidBiomes.TryGet(val.GetPrefab(), out var biome))
        {
            return biome;
        }
        Vector3 val2 = ((val != null) ? val.GetVec3(ZDOVars.s_spawnPoint, position) : position);
        Biome val3 = (Biome)((WorldGenerator.instance != null) ? ((int)WorldGenerator.instance.GetBiome(val2)) : 0);
        return ((int)val3 != 0) ? val3 : Heightmap.FindBiome(position);
        */

        private static Dictionary<string, double> creatureAdjustments = new Dictionary<string, double> {
            ["Blob"] = 0.5,
            ["Leech"] = 0.5,
            ["Writhan"] = 0.7,
            ["BlobElite"] = 0.7,
            ["Wolf"] = 1.5,
            ["BlobTar"] = 1.4,
            ["Charred_Twitcher"] = 1.2,
            ["Greydwarf_Shaman_Frozen"] = 0.7,
            ["Charred_Archer"] = 2.0,
            ["Charred_Mage"] = 1.7,
            ["Mistile"] = 0.0,
            ["DvergerMage"] = 0.8,
            ["DvergerMageFire"] = 1.4,
            ["DvergerMageIce"] = 0.8,
            ["DvergerMageSupport"] = 1.15,
            ["JotunWitch"] = 1.25,
            ["TrollFrost"] = 1.5,
        };

        [HarmonyPrefix]
        private static void Prefix(Character __instance) {
            if (!__instance || __instance.IsPlayer() || __instance.IsTamed() || (int)__instance.m_faction <= 0) return;

            Player localPlayer = Player.m_localPlayer;
            if (localPlayer == null)
                return;

            string creatureName = Utils.GetPrefabName(__instance.gameObject);
            Vector3 deathPos = __instance.transform.position;

            int creatureMaxDamage = Whatever.CreatureToMaxDamage.TryGetValue(creatureName, out var maxD) ? maxD : 0;
            int creatureBiomeLevel = Whatever.CreatureToBiomeLevel.TryGetValue(creatureName, out var bLvl) ? bLvl : 8;

            var healthPower = 0.6;
            var damagePower = 1.3;
            var bossAdjustmentFactor = __instance.IsBoss() ? 3.0 : 1.0;
            var creatureAdjustmentFactor = creatureAdjustments.TryGetValue(creatureName, out var adj) ? adj : 1.0;
            // var passiveCreatureAdjustmentFactor = creatureMaxDamage == 0 ? 0.3 : 1.0;
            var biomeMult = 2.0;
            var expPower = 1.0;
            var starMult = Math.Min(Math.Max(1, Math.Pow(2, __instance.GetLevel() - 1)), 10);
            int exp = (int)Math.Floor(
                Math.Pow(
                    (Math.Pow(__instance.m_health, healthPower) + Math.Pow(1 + creatureMaxDamage, damagePower)) *
                    ((creatureBiomeLevel + 1) * biomeMult) *
                    creatureAdjustmentFactor *
                    bossAdjustmentFactor,
                    expPower
                ) * starMult
            );

            string[] biomeStrs = {"Meadows", "BlackForest", "Swamp", "Mountain", "Plains", "Mistlands", "AshLands", "DeepNorth"};
            var b = creatureBiomeLevel < 0 || creatureBiomeLevel >= biomeStrs.Length ? "Unknown" : biomeStrs[creatureBiomeLevel];

            Whatever.logger.LogInfo($"~~~ Creature killed! Name: {creatureName}, Biome: {b}, HP: {__instance.m_health}, MaxDam: {creatureMaxDamage}, Exp: {exp}");
            ZRoutedRpc.instance?.InvokeRoutedRPC(
                ZRoutedRpc.Everybody,
                "OnCreatureDeathXP",
                exp,
                deathPos
            );
        }
    }

    [HarmonyPatch]
    internal static class Player_OnDeath_Patch {
        private static IEnumerable<MethodInfo> TargetMethods() {
            yield return AccessTools.DeclaredMethod(typeof(Player), "OnDeath");
        }

        [HarmonyPostfix]
        private static void Postfix(Player __instance) {
            if (__instance == null || __instance != Player.m_localPlayer)
                return;

            string currentXP = "0";
            if (__instance.m_customData.TryGetValue(Whatever.PlayerXPKey, out string raw)) {
                currentXP = raw;
            }
            Whatever.logger.LogInfo($"Player Death! Dropping Exp: {currentXP}");
            __instance.m_customData[Whatever.PlayerGraveXPKey] = currentXP;
            __instance.m_customData[Whatever.PlayerXPKey] = "0";
        }
    }

    [HarmonyPatch]
    internal static class TombStone_Interact_Patch {
        private static IEnumerable<MethodInfo> TargetMethods() {
            yield return AccessTools.DeclaredMethod(typeof(TombStone), "Interact");
        }

        [HarmonyPostfix]
        private static void Postfix(TombStone __instance, Humanoid character, bool hold) {
            if (hold || __instance == null)
                return;

            var player = Player.m_localPlayer;
            var nview = __instance != null ? __instance.GetComponent<ZNetView>() : null;
            if (player == null || character != player || nview == null || !nview.IsOwner())
                return;

            int currentXP = 0;
            if (player.m_customData.TryGetValue(Whatever.PlayerXPKey, out string rawCurXp)) {
                int.TryParse(rawCurXp, out currentXP);
            }

            int droppedXP = 0;
            if (player.m_customData.TryGetValue(Whatever.PlayerGraveXPKey, out string raw)) {
                int.TryParse(raw, out droppedXP);
            }

            int newXp = currentXP + droppedXP;
            Whatever.logger.LogInfo($"Tombstone interact! Picking up lost EXP: {droppedXP}. New total EXP: {newXp}");
            player.m_customData[Whatever.PlayerGraveXPKey] = "0";
            player.m_customData[Whatever.PlayerXPKey] = newXp.ToString();
        }
    }

    [HarmonyPatch]
    internal static class SpawnSystem_Awake_Patch {
        private static IEnumerable<MethodInfo> TargetMethods() {
            var method = AccessTools.DeclaredMethod(typeof(SpawnSystem), "Awake")
                    ?? AccessTools.Method(typeof(SpawnSystem), "Awake");
            if (method != null)
                yield return method;
        }

        public enum BiomeLevels {
            Meadows     = 0,
            BlackForest = 1,
            Swamp       = 2,
            Mountain    = 3,
            Plains      = 4,
            Mistlands   = 5,
            AshLands    = 6,
            DeepNorth   = 7,
            Unknown     = 8,
        }

        private static readonly Heightmap.Biome[] BiomeLevelsBitmasks = {
            Heightmap.Biome.Meadows,
            Heightmap.Biome.BlackForest,
            Heightmap.Biome.Swamp,
            Heightmap.Biome.Mountain,
            Heightmap.Biome.Plains,
            Heightmap.Biome.Mistlands,
            Heightmap.Biome.AshLands,
            Heightmap.Biome.DeepNorth
        };

        private static int GetHighestBiomeLevel(Heightmap.Biome biomeMask) {
            var highestLevel = 0;
            var matchedBiome = false;

            for (int i = 0; i < BiomeLevelsBitmasks.Length; i++) {
                var candidate = BiomeLevelsBitmasks[i];
                if ((biomeMask & candidate) == candidate) {
                    highestLevel = i;
                    matchedBiome = true;
                }
            }

            if (!matchedBiome) {
                return (int)BiomeLevels.Unknown;
            }

            return highestLevel;
        }

        private static bool _creatureToBiomeLevelBuilt;

        [HarmonyPostfix]
        private static void Postfix(SpawnSystem __instance) {
            if (__instance == null) return;
            var spawnSystem = __instance;

            if (_creatureToBiomeLevelBuilt || spawnSystem?.m_spawnLists == null) return;

            Whatever.logger.LogInfo($"=============== building CreatureToBiomeLevel ==================");
            Whatever.CreatureToBiomeLevel.Clear();

            foreach (var list in spawnSystem.m_spawnLists) {
                if (list?.m_spawners == null) {
                    Whatever.logger.LogInfo($"skipped!! list?.m_spawners == null");
                    continue;
                }

                foreach (var spawner in list.m_spawners) {
                    if (spawner?.m_prefab == null) {
                        Whatever.logger.LogInfo($"skipped!! spawner?.m_prefab == null");
                        continue;
                    }

                    int biomeLevel = GetHighestBiomeLevel(spawner.m_biome);

                    string key = Utils.GetPrefabName(spawner.m_prefab);
                    int currentLevel = Whatever.CreatureToBiomeLevel.TryGetValue(key, out var lastBiomeLevel) ? lastBiomeLevel : -1;
                    if (biomeLevel > currentLevel) {
                        Whatever.CreatureToBiomeLevel[key] = biomeLevel;
                    }
                }
            }

            // Manually added creatures:
            Whatever.CreatureToBiomeLevel["Eikthyr"] = (int)BiomeLevels.Meadows; // Eikthyr
            Whatever.CreatureToBiomeLevel["Skeleton"] = (int)BiomeLevels.BlackForest;
            Whatever.CreatureToBiomeLevel["Skeleton_Poison"] = (int)BiomeLevels.BlackForest;
            Whatever.CreatureToBiomeLevel["Ghost"] = (int)BiomeLevels.BlackForest;
            Whatever.CreatureToBiomeLevel["Skeleton_Hildir"] = (int)BiomeLevels.BlackForest;
            Whatever.CreatureToBiomeLevel["gd_king"] = (int)BiomeLevels.BlackForest; // The Elder
            Whatever.CreatureToBiomeLevel["Bonemass"] = (int)BiomeLevels.Swamp;
            Whatever.CreatureToBiomeLevel["Serpent"] = (int)BiomeLevels.Swamp;
            Whatever.CreatureToBiomeLevel["Draugr"] = (int)BiomeLevels.Swamp;
            Whatever.CreatureToBiomeLevel["Surtling"] = (int)BiomeLevels.Swamp;
            Whatever.CreatureToBiomeLevel["BogWitchKvastur"] = (int)BiomeLevels.Swamp;
            Whatever.CreatureToBiomeLevel["Bat"] = (int)BiomeLevels.Mountain;
            Whatever.CreatureToBiomeLevel["Bat_Swamp"] = (int)BiomeLevels.Mountain;
            Whatever.CreatureToBiomeLevel["Ulv"] = (int)BiomeLevels.Mountain;
            Whatever.CreatureToBiomeLevel["Fenring_Cultist"] = (int)BiomeLevels.Mountain;
            Whatever.CreatureToBiomeLevel["Fenring_Cultist_Hildir"] = (int)BiomeLevels.Mountain;
            Whatever.CreatureToBiomeLevel["Dragon"] = (int)BiomeLevels.Mountain; // Moder
            Whatever.CreatureToBiomeLevel["GoblinShaman"] = (int)BiomeLevels.Plains;
            Whatever.CreatureToBiomeLevel["BlobTar"] = (int)BiomeLevels.Plains;
            Whatever.CreatureToBiomeLevel["GoblinBruteBros"] = (int)BiomeLevels.Plains;
            Whatever.CreatureToBiomeLevel["GoblinShaman_Hildir"] = (int)BiomeLevels.Plains;
            Whatever.CreatureToBiomeLevel["GoblinKing"] = (int)BiomeLevels.Plains; // Yagluth
            Whatever.CreatureToBiomeLevel["DvergerMage"] = (int)BiomeLevels.Mistlands;
            Whatever.CreatureToBiomeLevel["DvergerMageFire"] = (int)BiomeLevels.Mistlands;
            Whatever.CreatureToBiomeLevel["DvergerMageIce"] = (int)BiomeLevels.Mistlands;
            Whatever.CreatureToBiomeLevel["DvergerMageSupport"] = (int)BiomeLevels.Mistlands;
            Whatever.CreatureToBiomeLevel["SeekerQueen"] = (int)BiomeLevels.Mistlands; // The Queen
            Whatever.CreatureToBiomeLevel["Charred_Mage"] = (int)BiomeLevels.AshLands;
            Whatever.CreatureToBiomeLevel["Morgen"] = (int)BiomeLevels.AshLands;
            Whatever.CreatureToBiomeLevel["Charred_Melee_Dyrnwyn"] = (int)BiomeLevels.AshLands;
            Whatever.CreatureToBiomeLevel["Fader"] = (int)BiomeLevels.AshLands; // Fader
            Whatever.CreatureToBiomeLevel["ElakingMole"] = (int)BiomeLevels.DeepNorth;
            Whatever.CreatureToBiomeLevel["FallenWarrior"] = (int)BiomeLevels.DeepNorth;
            Whatever.CreatureToBiomeLevel["TrollFrost"] = (int)BiomeLevels.DeepNorth;
            Whatever.CreatureToBiomeLevel["JotunWarriorDualWield"] = (int)BiomeLevels.DeepNorth;
            Whatever.CreatureToBiomeLevel["BlobMork"] = (int)BiomeLevels.DeepNorth;
            Whatever.CreatureToBiomeLevel["BlobMorkMini"] = (int)BiomeLevels.DeepNorth;
            Whatever.CreatureToBiomeLevel["FrozenKing"] = (int)BiomeLevels.DeepNorth; // Kall Fimbulbringer phase 1
            Whatever.CreatureToBiomeLevel["Aspect_Eikthyr"] = (int)BiomeLevels.DeepNorth;
            Whatever.CreatureToBiomeLevel["Aspect_Elder"] = (int)BiomeLevels.DeepNorth;
            Whatever.CreatureToBiomeLevel["Aspect_Bonemass"] = (int)BiomeLevels.DeepNorth;
            Whatever.CreatureToBiomeLevel["Aspect_Moder"] = (int)BiomeLevels.DeepNorth;
            Whatever.CreatureToBiomeLevel["Aspect_Yagluth"] = (int)BiomeLevels.DeepNorth;
            Whatever.CreatureToBiomeLevel["Aspect_SeekerQueen"] = (int)BiomeLevels.DeepNorth;
            Whatever.CreatureToBiomeLevel["Aspect_Fader"] = (int)BiomeLevels.DeepNorth;
            Whatever.CreatureToBiomeLevel["FrozenKing_p2"] = (int)BiomeLevels.DeepNorth; // Kall Fimbulbringer phase 2
            Whatever.CreatureToBiomeLevel["FrozenKing_p3"] = (int)BiomeLevels.DeepNorth; // Kall Fimbulbringer phase 3

            _creatureToBiomeLevelBuilt = true;

            Whatever.logger.LogInfo($"=============== Biome Levels ==================");
            string[] biomeStrs = {"Meadows", "BlackForest", "Swamp", "Mountain", "Plains", "Mistlands", "AshLands", "DeepNorth"};
            foreach (var name in Whatever.CreatureToBiomeLevel.Keys) {
                var level = Whatever.CreatureToBiomeLevel[name];
                var b = level < 0 || level >= biomeStrs.Length ? "Unknown" : biomeStrs[level];
                Whatever.logger.LogInfo($"{name}: {b}");
            }
        }
    }
}
