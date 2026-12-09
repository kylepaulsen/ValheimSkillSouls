using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SkillSouls {

    [HarmonyPatch]
    internal static class ExpSystemPatches {

        public static Dictionary<string, int> CreatureToBiomeLevel = new Dictionary<string, int>();
        public static Dictionary<string, int> CreatureToMaxDamage = new Dictionary<string, int>();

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

        public static BiomeLevels GetBiomeLevelAtPos(Vector3 pos) {
            Heightmap hm = Heightmap.FindHeightmap(pos);
            Heightmap.Biome biome = hm != null
                ? hm.GetBiome(pos)
                : (WorldGenerator.instance?.GetBiome(pos.x, pos.z) ?? Heightmap.Biome.None);

            // If standing on a border ("Meadows, BlackForest"), take the first entry
            string biomeName = biome.ToString().Split(',')[0].Trim();

            return Enum.TryParse(biomeName, ignoreCase: true, out BiomeLevels level)
                ? level
                : BiomeLevels.Unknown;
        }

        private static void BuildCreatureToMaxDamageTable(List<GameObject> prefabs) {
            CreatureToMaxDamage.Clear();
            // SkillSouls.logger.LogInfo($"=============== Creature Highest Damages ==================");
            foreach (var prefab in prefabs) {
                if (!prefab || prefab.GetComponent<Player>() || !prefab.TryGetComponent<Humanoid>(out var h))
                    continue;

                var prefabName = Utils.GetPrefabName(prefab);
                if (CreatureToMaxDamage.ContainsKey(prefabName) && CreatureToMaxDamage[prefabName] > 0) {
                    continue;
                }

                // SkillSouls.logger.LogInfo($"------- {prefabName}");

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

                        // SkillSouls.logger.LogInfo($"    {d.m_damage} {d.m_blunt} {d.m_slash} {d.m_pierce} {d.m_fire} {d.m_frost} {d.m_lightning} {d.m_poison}");

                        if (total > max) max = total;
                    }
                }

                // SkillSouls.logger.LogInfo($"  defaultItems:");
                CheckItems(h.m_defaultItems);
                // SkillSouls.logger.LogInfo($"  randomWeapon:");
                CheckItems(h.m_randomWeapon);
                // SkillSouls.logger.LogInfo($"  randomSets:");
                if (h.m_randomSets != null)
                    foreach (var set in h.m_randomSets)
                        CheckItems(set?.m_items);

                CreatureToMaxDamage[Utils.GetPrefabName(prefab)] = max;
                // SkillSouls.logger.LogInfo($"    Max: {max}");
            }

            // Manual adjustments
            CreatureToMaxDamage["DvergerMageSupport"] = 150;
            CreatureToMaxDamage["Seeker"] = 120;
        }

        // ZNetScene patches =================================

        [HarmonyPatch(typeof(ZNetScene), "Awake")]
        [HarmonyPostfix]
        private static void ZNetSceneAwakePostfix(ZNetScene __instance) {
            if (__instance == null || __instance.m_prefabs == null)
                return;

            try {
                BuildCreatureToMaxDamageTable(__instance.m_prefabs);
            } catch (Exception ex) {
                SkillSouls.logger.LogWarning($"Failed to build creature max damage table: {ex}");
            }
        }

        // Skills patches =================================

        [HarmonyPatch(typeof(Skills), "RaiseSkill")]
        [HarmonyPrefix]
        private static bool SkillsRaiseSkillPrefix() {
            // Returning false skips Skills.RaiseSkill so vanilla skill XP does not increase
            return false;
        }

        // Game patches =================================

        private static void RPC_OnCreatureDeathXP(long senderPeerId, int exp, Vector3 deathPos) {
            Player localPlayer = Player.m_localPlayer;
            if (localPlayer == null) return;

            if (Vector3.Distance(localPlayer.transform.position, deathPos) > 150f)
                return;

            int currentXP = 0;
            if (localPlayer.m_customData.TryGetValue(SkillSouls.PlayerXPKey, out string raw)) {
                int.TryParse(raw, out currentXP);
            }

            int newXP = Mathf.RoundToInt(exp * SkillSouls.GetSoulsGainMultiplier) + currentXP;
            // SkillSouls.logger.LogInfo($"Awarding XP: {exp}, NewXP: {newXP}");
            localPlayer.m_customData[SkillSouls.PlayerXPKey] = newXP.ToString();
        }

        [HarmonyPatch(typeof(Game), "Start")]
        [HarmonyPostfix]
        private static void GameStartPostfix() {
            if (ZRoutedRpc.instance == null) return;

            ZRoutedRpc.instance.Register<int, Vector3>("OnCreatureDeathXP", RPC_OnCreatureDeathXP);
        }

        // Character patches =================================

        [HarmonyPatch(typeof(Character), "OnDeath")]
        [HarmonyPrefix]
        private static void CharacterOnDeathPrefix(Character __instance) {
            if (!__instance || __instance.IsPlayer() || __instance.IsTamed() || (int)__instance.m_faction <= 0) return;

            Player localPlayer = Player.m_localPlayer;
            if (localPlayer == null)
                return;

            string creatureName = Utils.GetPrefabName(__instance.gameObject);
            Vector3 deathPos = __instance.transform.position;

            if (!CreatureToMaxDamage.TryGetValue(creatureName, out var creatureMaxDamage)) {
                SkillSouls.logger.LogWarning($"WARNING!!!!!!!! Creature {creatureName} does not have a max damage entry. Using 0.");
                creatureMaxDamage = 0;
            }
            if (!CreatureToBiomeLevel.TryGetValue(creatureName, out var creatureBiomeLevel)) {
                var biomeLevel = GetBiomeLevelAtPos(deathPos);
                biomeLevel = biomeLevel == BiomeLevels.Unknown ? BiomeLevels.Meadows : biomeLevel;
                creatureBiomeLevel = (int)biomeLevel;
                SkillSouls.logger.LogWarning($"WARNING!!!!!!!! Creature {creatureName} does not have biome level assigned to them. Using {creatureBiomeLevel}.");
            }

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

            // string[] biomeStrs = {"Meadows", "BlackForest", "Swamp", "Mountain", "Plains", "Mistlands", "AshLands", "DeepNorth"};
            // var b = creatureBiomeLevel < 0 || creatureBiomeLevel >= biomeStrs.Length ? "Unknown" : biomeStrs[creatureBiomeLevel];
            // SkillSouls.logger.LogInfo($"~~~ Creature killed! Name: {creatureName}, Biome: {b}, Biome Lv: {creatureBiomeLevel}, HP: {__instance.m_health}, MaxDam: {creatureMaxDamage}, Lv: {__instance.GetLevel()}, Exp: {exp}");

            ZRoutedRpc.instance?.InvokeRoutedRPC(
                ZRoutedRpc.Everybody,
                "OnCreatureDeathXP",
                exp,
                deathPos
            );
        }

        // Player patches =================================

        [HarmonyPatch(typeof(Player), "OnDeath")]
        [HarmonyPostfix]
        private static void PlayerOnDeathPostfix(Player __instance) {
            if (__instance == null || __instance != Player.m_localPlayer)
                return;

            string currentXP = "0";
            if (__instance.m_customData.TryGetValue(SkillSouls.PlayerXPKey, out string raw)) {
                currentXP = raw;
            }
            // SkillSouls.logger.LogInfo($"Player Death! Dropping Exp: {currentXP}");
            __instance.m_customData[SkillSouls.PlayerGraveXPKey] = currentXP;
            __instance.m_customData[SkillSouls.PlayerXPKey] = "0";
        }

        // TombStone patches =================================

        [HarmonyPatch(typeof(TombStone), "Interact")]
        [HarmonyPostfix]
        private static void TombStoneInteractPostfix(TombStone __instance, Humanoid character, bool hold) {
            if (hold || __instance == null)
                return;

            var player = Player.m_localPlayer;
            var nview = __instance != null ? __instance.GetComponent<ZNetView>() : null;
            if (player == null || character != player || nview == null || !nview.IsOwner())
                return;

            int currentXP = 0;
            if (player.m_customData.TryGetValue(SkillSouls.PlayerXPKey, out string rawCurXp)) {
                int.TryParse(rawCurXp, out currentXP);
            }

            int droppedXP = 0;
            if (player.m_customData.TryGetValue(SkillSouls.PlayerGraveXPKey, out string raw)) {
                int.TryParse(raw, out droppedXP);
            }

            int newXp = currentXP + droppedXP;
            // SkillSouls.logger.LogInfo($"Tombstone interact! Picking up lost EXP: {droppedXP}. New total EXP: {newXp}");
            player.m_customData[SkillSouls.PlayerGraveXPKey] = "0";
            player.m_customData[SkillSouls.PlayerXPKey] = newXp.ToString();
        }

        // SpawnSystem patches =================================

        private static bool _creatureToBiomeLevelBuilt;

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

        [HarmonyPatch(typeof(SpawnSystem), "Awake")]
        [HarmonyPostfix]
        private static void SpawnSystemAwakePostfix(SpawnSystem __instance) {
            if (__instance == null) return;
            var spawnSystem = __instance;

            if (_creatureToBiomeLevelBuilt || spawnSystem?.m_spawnLists == null) return;

            //  SkillSouls.logger.LogInfo($"=============== building CreatureToBiomeLevel ==================");
            CreatureToBiomeLevel.Clear();

            foreach (var list in spawnSystem.m_spawnLists) {
                if (list?.m_spawners == null) {
                    continue;
                }

                foreach (var spawner in list.m_spawners) {
                    if (spawner?.m_prefab == null) {
                        continue;
                    }

                    int biomeLevel = GetHighestBiomeLevel(spawner.m_biome);

                    string key = Utils.GetPrefabName(spawner.m_prefab);
                    int currentLevel = CreatureToBiomeLevel.TryGetValue(key, out var lastBiomeLevel) ? lastBiomeLevel : -1;
                    if (biomeLevel > currentLevel) {
                        CreatureToBiomeLevel[key] = biomeLevel;
                    }
                }
            }

            // Manually added creatures:
            CreatureToBiomeLevel["Skeleton_Meadows"] = (int)BiomeLevels.Meadows;
            CreatureToBiomeLevel["Skeleton_Meadows_noarcher"] = (int)BiomeLevels.Meadows;
            CreatureToBiomeLevel["Eikthyr"] = (int)BiomeLevels.Meadows; // Eikthyr
            CreatureToBiomeLevel["Skeleton"] = (int)BiomeLevels.BlackForest;
            CreatureToBiomeLevel["Skeleton_NoArcher"] = (int)BiomeLevels.BlackForest;
            CreatureToBiomeLevel["Skeleton_Poison"] = (int)BiomeLevels.BlackForest;
            CreatureToBiomeLevel["Ghost"] = (int)BiomeLevels.BlackForest;
            CreatureToBiomeLevel["Skeleton_Hildir"] = (int)BiomeLevels.BlackForest;
            CreatureToBiomeLevel["gd_king"] = (int)BiomeLevels.BlackForest; // The Elder
            CreatureToBiomeLevel["Skeleton_Swamps_noarcher"] = (int)BiomeLevels.Swamp;
            CreatureToBiomeLevel["Bonemass"] = (int)BiomeLevels.Swamp;
            CreatureToBiomeLevel["Serpent"] = (int)BiomeLevels.Swamp;
            CreatureToBiomeLevel["Draugr"] = (int)BiomeLevels.Swamp;
            CreatureToBiomeLevel["Draugr_Ranged"] = (int)BiomeLevels.Swamp;
            CreatureToBiomeLevel["Surtling"] = (int)BiomeLevels.Swamp;
            CreatureToBiomeLevel["BogWitchKvastur"] = (int)BiomeLevels.Swamp;
            CreatureToBiomeLevel["Skeleton_Mountains"] = (int)BiomeLevels.Mountain;
            CreatureToBiomeLevel["Skeleton_Mountains_noarcher"] = (int)BiomeLevels.Mountain;
            CreatureToBiomeLevel["Bat"] = (int)BiomeLevels.Mountain;
            CreatureToBiomeLevel["Bat_Swamp"] = (int)BiomeLevels.Mountain;
            CreatureToBiomeLevel["Ulv"] = (int)BiomeLevels.Mountain;
            CreatureToBiomeLevel["Fenring_Cultist"] = (int)BiomeLevels.Mountain;
            CreatureToBiomeLevel["Fenring_Cultist_Hildir"] = (int)BiomeLevels.Mountain;
            CreatureToBiomeLevel["Dragon"] = (int)BiomeLevels.Mountain; // Moder
            CreatureToBiomeLevel["GoblinShaman"] = (int)BiomeLevels.Plains;
            CreatureToBiomeLevel["BlobTar"] = (int)BiomeLevels.Plains;
            CreatureToBiomeLevel["GoblinBruteBros"] = (int)BiomeLevels.Plains;
            CreatureToBiomeLevel["GoblinShaman_Hildir"] = (int)BiomeLevels.Plains;
            CreatureToBiomeLevel["GoblinKing"] = (int)BiomeLevels.Plains; // Yagluth
            CreatureToBiomeLevel["DvergerMage"] = (int)BiomeLevels.Mistlands;
            CreatureToBiomeLevel["DvergerMageFire"] = (int)BiomeLevels.Mistlands;
            CreatureToBiomeLevel["DvergerMageIce"] = (int)BiomeLevels.Mistlands;
            CreatureToBiomeLevel["DvergerMageSupport"] = (int)BiomeLevels.Mistlands;
            CreatureToBiomeLevel["SeekerQueen"] = (int)BiomeLevels.Mistlands; // The Queen
            CreatureToBiomeLevel["Charred_Mage"] = (int)BiomeLevels.AshLands;
            CreatureToBiomeLevel["Morgen"] = (int)BiomeLevels.AshLands;
            CreatureToBiomeLevel["Charred_Melee_Dyrnwyn"] = (int)BiomeLevels.AshLands;
            CreatureToBiomeLevel["Fader"] = (int)BiomeLevels.AshLands; // Fader
            CreatureToBiomeLevel["ElakingMole"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["FallenWarrior"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["TrollFrost"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["JotunWarriorDualWield"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["BlobMork"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["BlobMorkMini"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["DvergerDeepNorth"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["GoblinDeepNorth"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["FrozenKing"] = (int)BiomeLevels.DeepNorth; // Kall Fimbulbringer phase 1
            CreatureToBiomeLevel["Aspect_Eikthyr"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["Aspect_Elder"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["Aspect_Bonemass"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["Aspect_Moder"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["Aspect_Yagluth"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["Aspect_SeekerQueen"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["Aspect_Fader"] = (int)BiomeLevels.DeepNorth;
            CreatureToBiomeLevel["FrozenKing_p2"] = (int)BiomeLevels.DeepNorth; // Kall Fimbulbringer phase 2
            CreatureToBiomeLevel["FrozenKing_p3"] = (int)BiomeLevels.DeepNorth; // Kall Fimbulbringer phase 3

            _creatureToBiomeLevelBuilt = true;

            // SkillSouls.logger.LogInfo($"=============== Biome Levels ==================");
            // string[] biomeStrs = {"Meadows", "BlackForest", "Swamp", "Mountain", "Plains", "Mistlands", "AshLands", "DeepNorth"};
            // foreach (var name in CreatureToBiomeLevel.Keys) {
            //     var level = CreatureToBiomeLevel[name];
            //     var b = level < 0 || level >= biomeStrs.Length ? "Unknown" : biomeStrs[level];
            //     SkillSouls.logger.LogInfo($"{name}: {b}");
            // }
        }
    }
}
