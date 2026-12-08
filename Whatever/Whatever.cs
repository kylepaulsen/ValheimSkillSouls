using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace Whatever {
    //This attribute is required, and lists metadata for your plugin.
    //The GUID should be a unique ID for this plugin, which is human readable (as it is used in places like the config). I like to use the java package notation, which is "com.[your name here].[your plugin name here]"
    //The name is the name of the plugin that's displayed on load, and the version number just specifies what version the plugin is.
    [BepInPlugin(pluginGUID, pluginName, pluginVersion)]

    //This is the main declaration of our plugin class. BepInEx searches for all classes inheriting from BaseUnityPlugin to initialize on startup.
    //BaseUnityPlugin itself inherits from MonoBehaviour, so you can use this as a reference for what you can declare and use in your plugin class: https://docs.unity3d.com/ScriptReference/MonoBehaviour.html
    public class Whatever : BaseUnityPlugin {
        const string pluginGUID = "com.kylepaulsen.valheim.whatever";
        const string pluginName = "Whatever";
        const string pluginVersion = "1.0.0";
        public static ManualLogSource logger = BepInEx.Logging.Logger.CreateLogSource(pluginName);
        public static SpawnSystem activeSpawnSystem;
        public static Dictionary<string, int> CreatureToBiomeLevel = new Dictionary<string, int>();
        public static Dictionary<string, int> CreatureToMaxDamage = new Dictionary<string, int>();
        public static string PlayerXPKey = "SkillSouls_PlayerXP";
        public static string PlayerGraveXPKey = "SkillSouls_PlayerGraveXP";

        private static Harmony harmony;

        // internal static ConfigEntry<Int32> ValidSpawnRadiusNear;


        // internal static float SpawnRadiusNear => ValidSpawnRadiusNear != null ? Math.Max(0f, (float) ValidSpawnRadiusNear.Value) : 100f;

        //The Awake() method is run at the very start when the game is initialized.
        public void Awake() {
            // Binds the configuration, the passed variable will always reflect the current value set
            Config.SaveOnConfigSet = false;   // Disable saving when binding each following config
            // ValidSpawnRadiusNear = Config.Bind("General", "ValidSpawnRadiusNear", 100, "The minimum distance from the map center (start temple) a random spawn can be picked at, in meters. A random point is chosen from the ring between ValidSpawnRadiusNear and ValidSpawnRadiusFar, so this keeps spawns away from the start area. Must be smaller than ValidSpawnRadiusFar.");
            Config.Save();   // Save only once
            Config.SaveOnConfigSet = true;   // Re-enable saving on config changes

            // The game asks mods to flag themselves so a "modded" tag is shown in the menu (see Game.messageForModders).
            Game.isModded = true;

            harmony = new Harmony(pluginGUID);
            harmony.PatchAll(Assembly.GetExecutingAssembly());

            // logger.LogInfo($"{pluginName} v{pluginVersion} loaded. DeathRespawnBehavior={DeathRespawnBehavior.Value}, ValidSpawnRadiusNear={ValidSpawnRadiusNear.Value}, ValidSpawnRadiusFar={ValidSpawnRadiusFar.Value}, DisallowedBiomes={DisallowedBiomes.Value}, MinElevationAboveWater={MinElevationAboveWater.Value}");
            logger.LogInfo($"{pluginName} v{pluginVersion} loaded.");
        }

        public void OnDestroy() {
            Harmony.UnpatchID(pluginGUID);
        }
    }
}
