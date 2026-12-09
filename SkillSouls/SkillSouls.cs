using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace SkillSouls {
    //This attribute is required, and lists metadata for your plugin.
    //The GUID should be a unique ID for this plugin, which is human readable (as it is used in places like the config). I like to use the java package notation, which is "com.[your name here].[your plugin name here]"
    //The name is the name of the plugin that's displayed on load, and the version number just specifies what version the plugin is.
    [BepInPlugin(pluginGUID, pluginName, pluginVersion)]

    //This is the main declaration of our plugin class. BepInEx searches for all classes inheriting from BaseUnityPlugin to initialize on startup.
    //BaseUnityPlugin itself inherits from MonoBehaviour, so you can use this as a reference for what you can declare and use in your plugin class: https://docs.unity3d.com/ScriptReference/MonoBehaviour.html
    public class SkillSouls : BaseUnityPlugin {
        const string pluginGUID = "com.kylepaulsen.valheim.SkillSouls";
        const string pluginName = "SkillSouls";
        const string pluginVersion = "1.0.0";
        public static ManualLogSource logger = BepInEx.Logging.Logger.CreateLogSource(pluginName);
        public static SpawnSystem activeSpawnSystem;
        public static string PlayerXPKey = "SkillSouls_PlayerXP";
        public static string PlayerGraveXPKey = "SkillSouls_PlayerGraveXP";
        // This remembers the last tombstone created, so the player can only recaim from that ts.
        public static string PlayerGraveIDKey = "SkillSouls_PlayerGraveID";

        private static Harmony harmony;

        internal static ConfigEntry<bool> RestingRequiredToLevelUp;
        internal static bool GetRestingRequiredToLevelUp => RestingRequiredToLevelUp != null ? RestingRequiredToLevelUp.Value : true;

        internal static ConfigEntry<float> SoulsGainMultiplier;
        internal static float GetSoulsGainMultiplier => SoulsGainMultiplier != null ? Math.Max(0f, (float) SoulsGainMultiplier.Value) : 1f;

        //The Awake() method is run at the very start when the game is initialized.
        public void Awake() {
            // Binds the configuration, the passed variable will always reflect the current value set
            Config.SaveOnConfigSet = false;   // Disable saving when binding each following config
            RestingRequiredToLevelUp = Config.Bind("General", "RestingRequiredToLevelUp", true, "Do you need to be resting near a fire to level up?");
            SoulsGainMultiplier = Config.Bind("General", "SoulsGainMultiplier", 1f, "Multiply the souls you gain by this amount. Values under 1.0 means more grinding to level up.");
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
