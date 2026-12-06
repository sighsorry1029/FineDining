using System.Reflection;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using ServerSync;

namespace FineDining;

[BepInPlugin(ModGUID, ModName, ModVersion)]
[BepInDependency(JotunnCompatibility.PluginGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(
    AzuExtendedPlayerInventoryCompatibility.PluginGuid,
    BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(
    InventorySlotsCompatibility.PluginGuid,
    BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(
    AzuCraftyBoxesCompatibility.PluginGuid,
    BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(
    CraftFromCompatibility.PluginGuid,
    BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(
    ValheimCuisineCompatibility.PluginGuid,
    BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("expand_world_data", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(PathOfValheimanCompatibility.PluginGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(EpicLootHealthCompatibility.PluginGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(SeasonalPreservation.SeasonalityGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(SeasonalPreservation.SeasonsGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInIncompatibility("sighsorry.BeingSpoiled")]
[BepInIncompatibility("blizz.GourmetsDiet")]
[BepInIncompatibility("sighsorry.InputHoverHints")]
public sealed class FineDiningPlugin : BaseUnityPlugin
{
    internal const string ModName = "FineDining";
    internal const string ModVersion = "1.1.17";
    internal const string Author = "sighsorry";
    internal const string ModGUID = Author + "." + ModName;
    internal const bool DefaultConfigurationLock = true;

    internal static ManualLogSource Log = null!;

    internal static string ConfigDirectoryPath => Path.Combine(Paths.ConfigPath, ModName);

    internal static bool IsRuntimeReferenceAuthority =>
        ConfigSync.IsSourceOfTruth &&
        ZNet.instance != null &&
        ZNet.instance.IsServer();

    internal static readonly ConfigSync ConfigSync = new(ModGUID)
    {
        DisplayName = ModName,
        CurrentVersion = ModVersion,
        MinimumRequiredVersion = ModVersion,
        ModRequired = true
    };

    private readonly Harmony _harmony = new(ModGUID);

    private void Awake()
    {
        Log = Logger;
        FineDiningLocalization.Initialize(this);
        // Binding writes the entire config for each entry when automatic saving is enabled.
        bool saveOnSet = Config.SaveOnConfigSet;
        Config.SaveOnConfigSet = false;
        try
        {
            ConfigSync.AddLockingConfigEntry(BindConfigurationLock(Config));
            PreservationConfig.Initialize(Config, ConfigSync);
            SeasonalPreservation.Initialize(Config, ConfigSync);
            WorldSpoilageClock.Initialize();
            FreshnessRuntime.Initialize(Config, ConfigSync);
            SpoilagePolicy.Initialize(Config, ConfigSync);
            ChefResourceMapPolicy.Initialize(ConfigSync);
            IceboxSubsystem.Initialize(this);
            GeneratedPrefabRegistry.Initialize();
            DietModule.Initialize(Config, ConfigSync);
            StationModule.Initialize(Config, ConfigSync);
        }
        finally
        {
            Config.SaveOnConfigSet = saveOnSet;
        }

        if (saveOnSet) Config.Save();
        JotunnCompatibility.Initialize();
        _harmony.PatchAll(Assembly.GetExecutingAssembly());
        AzuExtendedPlayerInventoryCompatibility.TryInstall(_harmony);
        InventorySlotsCompatibility.TryInstall();
        PathOfValheimanCompatibility.TryInstall(_harmony);
        PathOfValheimanStackCompatibility.TryInstall();
    }

    internal static ConfigEntry<bool> BindConfigurationLock(ConfigFile config) =>
        config.Bind(
            ConfigPresentation.General.Name,
            "Lock Server Configuration",
            DefaultConfigurationLock,
            ConfigPresentation.Synced(
                "Lock synchronized gameplay settings to the server. Server administrators remain exempt.",
                ConfigPresentation.General,
                500));

    private void Start()
    {
        SeasonalPreservation.Install(_harmony);
        // All plugins have registered their Awake patches before optional stack
        // replacements are inspected. The entry guard handles later registration.
        EpicLootStackCompatibility.Initialize();
    }

    private void Update()
    {
        WorldSpoilageClock.Tick();
        PreservationConfig.Tick();
        SpoilagePolicy.RefreshAuthority();
        ChefResourceMapPolicy.RefreshAuthority();
        ChefFoodTierCatalog.Tick();
        SpoilageReferenceGenerator.Tick();
        ChefTierReferenceGenerator.Tick();
        DecayRuntime.Tick();
        IceboxSubsystem.Tick();
        DietModule.Tick();
        PathOfValheimanTooltipCompatibility.Tick();
    }

    private void OnDestroy()
    {
        EpicLootHealthCompatibility.Shutdown();
        WorldSpoilageClock.Shutdown();
        SeasonalPreservation.Shutdown();
        try { EpicLootStackCompatibility.Shutdown(); }
        catch (System.Exception error)
        {
            Log.LogWarning("EpicLoot stack compatibility cleanup failed; remaining guarded stacking is disabled: " + error.Message);
        }
        PathOfValheimanStackCompatibility.Shutdown();
        JotunnCompatibility.Shutdown();
        StationModule.Shutdown();
        DietModule.Shutdown();
        ChefResourceMapPolicy.Shutdown();
        FreshnessRuntime.Shutdown();
        PreservationConfig.Shutdown();
        SpoilagePolicy.Shutdown();
        GeneratedPrefabRegistry.Shutdown();
        IceboxSubsystem.Shutdown();
        AzuExtendedPlayerInventoryCompatibility.Shutdown();
        FineDiningLocalization.Shutdown();
        _harmony.UnpatchSelf();
        PathOfValheimanCompatibility.Shutdown();
        DecayRuntime.Reset();
        FoodClassifier.Invalidate();
        SpoilageReferenceGenerator.Reset();
        ChefFoodTierCatalog.Reset();
        ChefTierReferenceGenerator.Reset();
    }
}
