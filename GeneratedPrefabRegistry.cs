using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using HarmonyLib;

namespace FineDining;

// Owns the fixed native content and its registration in each live game database.
internal static class GeneratedPrefabRegistry
{
    internal const string RottenProducePukeStatusEffectName = "FineDining_PukeRottenProduce";
    internal const string RottenFoodPukeStatusEffectName = "FineDining_PukeRottenFood";

    internal const string IceboxNameToken = "$finedining_icebox";
    internal const string IceboxDescriptionToken = "$finedining_icebox_description";
    internal const string RottenProduceNameToken = "$finedining_rotten_produce";
    internal const string RottenProduceDescriptionToken = "$finedining_rotten_produce_description";
    internal const string RottenFoodNameToken = "$finedining_rotten_food";
    internal const string RottenFoodDescriptionToken = "$finedining_rotten_food_description";

    private const string PukeSourceItemPrefabName = "RottenMeat";
    private const string PukeSourceStatusEffectName = "Puke";
    private const string GeneratedPukeStatusEffectCategory = "FineDining_Puke";
    private const float RottenProducePukeDurationSeconds = 5f;
    private const float RottenFoodPukeDurationSeconds = 10f;

    private static readonly HashSet<string> ReportedProblems = new(StringComparer.Ordinal);
    private static AssetBundle? _content;

    private static GameObject? _iceboxPrefab;
    private static GameObject? _rottenProducePrefab;
    private static GameObject? _rottenFoodPrefab;
    private static SE_Puke? _rottenProducePukeStatusEffect;
    private static SE_Puke? _rottenFoodPukeStatusEffect;
    private static bool _initialized;
    private static bool _registering;
    private static GameObject? _prefabRoot;
    private static readonly HashSet<ObjectDB> Databases = new();
    private static readonly HashSet<ZNetScene> Scenes = new();
    private static readonly AccessTools.FieldRef<StatusEffect, int> EffectNameHash =
        AccessTools.FieldRefAccess<StatusEffect, int>("m_nameHash");

    internal static void Initialize()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
    }

    internal static void Shutdown()
    {
        _initialized = false;
        foreach (GameObject? prefab in new[] { _rottenProducePrefab, _rottenFoodPrefab, _iceboxPrefab })
        {
            if (prefab == null) continue;
            int hash = prefab.name.GetStableHashCode();
            foreach (ObjectDB db in Databases)
            {
                if (db == null) continue;
                db.m_items.RemoveAll(item => ReferenceEquals(item, prefab));
                if (ReferenceEquals(db.GetItemPrefab(hash), prefab)) db.ItemHashes().Remove(hash);
                ItemDrop? drop = prefab.GetComponent<ItemDrop>();
                if (drop != null && ReferenceEquals(db.GetItemPrefab(drop.m_itemData.m_shared), prefab))
                    db.ItemDataPrefabs().Remove(drop.m_itemData.m_shared);
                GetHammerTable(db)?.m_pieces.RemoveAll(item => ReferenceEquals(item, prefab));
            }
            foreach (ZNetScene scene in Scenes)
            {
                if (scene == null) continue;
                scene.m_prefabs.RemoveAll(item => ReferenceEquals(item, prefab));
                scene.m_nonNetViewPrefabs.RemoveAll(item => ReferenceEquals(item, prefab));
                if (ReferenceEquals(scene.GetPrefab(hash), prefab)) scene.NamedPrefabs().Remove(hash);
            }
        }
        foreach (SE_Puke? effect in new[] { _rottenProducePukeStatusEffect, _rottenFoodPukeStatusEffect })
        {
            if (effect == null) continue;
            foreach (ObjectDB db in Databases)
                if (db != null) db.m_StatusEffects.RemoveAll(item => ReferenceEquals(item, effect));
            UnityEngine.Object.Destroy(effect);
        }
        if (_prefabRoot != null) UnityEngine.Object.Destroy(_prefabRoot);
        _prefabRoot = _iceboxPrefab = _rottenProducePrefab = _rottenFoodPrefab = null;
        _rottenProducePukeStatusEffect = _rottenFoodPukeStatusEffect = null;
        UnloadContent();
        Databases.Clear();
        Scenes.Clear();
        ReportedProblems.Clear();
    }

    internal static void RegisterContent(ObjectDB? objectDb = null)
    {
        objectDb ??= ObjectDB.instance;
        if (!_initialized || _registering || objectDb == null) return;
        _registering = true;
        Databases.RemoveWhere(db => db == null);
        Scenes.RemoveWhere(scene => scene == null);
        Databases.Add(objectDb);
        if (ZNetScene.instance != null) Scenes.Add(ZNetScene.instance);
        try
        {
            _rottenProducePukeStatusEffect = AliveOrNull(_rottenProducePukeStatusEffect) ?? CreatePukeStatusEffect(
                objectDb, RottenProducePukeStatusEffectName,
                RottenProducePukeDurationSeconds);
            _rottenFoodPukeStatusEffect = AliveOrNull(_rottenFoodPukeStatusEffect) ?? CreatePukeStatusEffect(
                objectDb, RottenFoodPukeStatusEffectName,
                RottenFoodPukeDurationSeconds);

            if (_rottenProducePukeStatusEffect != null && _rottenProducePrefab == null)
                _rottenProducePrefab = CreateGeneratedItem(objectDb, SpoilageDefaults.RottenProducePrefabName, 50, .3f);
            if (_rottenFoodPukeStatusEffect != null && _rottenFoodPrefab == null)
                _rottenFoodPrefab = CreateGeneratedItem(objectDb, SpoilageDefaults.RottenFoodPrefabName, 20, .5f);
            if (_iceboxPrefab == null && ZNetScene.instance != null)
                _iceboxPrefab = CreateIcebox(ZNetScene.instance);

            RefreshConfiguredContent();
            RegisterItem(objectDb, _rottenProducePrefab, _rottenProducePukeStatusEffect);
            RegisterItem(objectDb, _rottenFoodPrefab, _rottenFoodPukeStatusEffect);
            if (_iceboxPrefab != null && ZNetScene.instance != null)
                RegisterScenePrefab(ZNetScene.instance, _iceboxPrefab);
            // A custom construction recipe may itself reference one of the registered items.
            RefreshIceboxConfiguredContent();
        }
        catch (Exception ex)
        {
            LogProblemOnce("native-content", $"Could not register FineDining native content: {ex}");
        }
        finally
        {
            _registering = false;
            if (_iceboxPrefab != null && _rottenProducePrefab != null && _rottenFoodPrefab != null)
                UnloadContent();
        }
    }

    internal static void RefreshConfiguredContent()
    {
        // ObjectDB can be rebuilt without recreating the persistent prototypes.
        ConfigureGeneratedItem(_rottenProducePrefab, RottenProduceNameToken, RottenProduceDescriptionToken,
            _rottenProducePukeStatusEffect);
        ConfigureGeneratedItem(_rottenFoodPrefab, RottenFoodNameToken, RottenFoodDescriptionToken,
            _rottenFoodPukeStatusEffect);
    }

    internal static void RefreshIceboxConfiguredContent()
    {
        try
        {
            if (_iceboxPrefab != null)
            {
                ConfigureIceboxPrefab(_iceboxPrefab);
                RefreshIceboxBuildContent();
            }
            IceboxSubsystem.ApplyStoredRecipesToLoadedIceboxes();
        }
        catch (Exception ex)
        {
            LogProblemOnce(
                "native-icebox-refresh",
                $"Could not refresh FineDining Icebox content: {ex}");
        }
    }

    internal static bool IsGeneratedReplacementPrefabName(string? prefabName)
    {
        return string.Equals(
                   prefabName,
                   SpoilageDefaults.RottenProducePrefabName,
                   StringComparison.OrdinalIgnoreCase) ||
               string.Equals(
                   prefabName,
                   SpoilageDefaults.RottenFoodPrefabName,
                   StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies that FineDining has installed the generated replacement into the
    /// live registries. Expired source items are retained when this returns
    /// false, preventing item loss after an incomplete content load.
    /// </summary>
    internal static bool EnsureGeneratedReplacementAvailable(string? prefabName)
    {
        string replacementName;
        GameObject? expected;
        if (string.Equals(
                prefabName,
                SpoilageDefaults.RottenProducePrefabName,
                StringComparison.OrdinalIgnoreCase))
        {
            replacementName = SpoilageDefaults.RottenProducePrefabName;
            expected = AliveOrNull(_rottenProducePrefab);
        }
        else if (string.Equals(
                     prefabName,
                     SpoilageDefaults.RottenFoodPrefabName,
                     StringComparison.OrdinalIgnoreCase))
        {
            replacementName = SpoilageDefaults.RottenFoodPrefabName;
            expected = AliveOrNull(_rottenFoodPrefab);
        }
        else
        {
            return false;
        }

        ObjectDB? objectDb = AliveOrNull(ObjectDB.instance);
        ZNetScene? scene = AliveOrNull(ZNetScene.instance);
        if ((object?)expected == null || (object?)objectDb == null || (object?)scene == null)
        {
            return false;
        }

        int hash = replacementName.GetStableHashCode();
        GameObject? objectDbPrefab = AliveOrNull(objectDb!.GetItemPrefab(replacementName));
        bool sceneReady = ReferenceEquals(scene!.GetPrefab(hash), expected);
        ItemDrop? itemDrop = expected!.GetComponent<ItemDrop>();
        StatusEffect? consumeEffect = itemDrop?.m_itemData?.m_shared?.m_consumeStatusEffect;
        bool statusEffectReady = (object?)consumeEffect != null &&
                                 ReferenceEquals(objectDb!.GetStatusEffect(consumeEffect!.NameHash()), consumeEffect);
        bool ready = ReferenceEquals(objectDbPrefab, expected) && sceneReady && statusEffectReady;
        if (!ready)
        {
            LogProblemOnce(
                "replacement-not-ready:" + replacementName,
                $"FineDining has not installed generated replacement '{replacementName}' into every live registry; expired source items will be retained.");
        }

        return ready;
    }

    internal static Sprite? GetIceboxIcon() => AliveOrNull(_iceboxPrefab)?.GetComponent<Piece>()?.m_icon;

    private static SE_Puke? CreatePukeStatusEffect(ObjectDB db, string statusEffectName, float durationSeconds)
    {
        SE_Puke? source = db.GetItemPrefab(PukeSourceItemPrefabName)?.GetComponent<ItemDrop>()
            ?.m_itemData?.m_shared?.m_consumeStatusEffect as SE_Puke;
        source = AliveOrNull(source) ?? db.GetStatusEffect(PukeSourceStatusEffectName.GetStableHashCode()) as SE_Puke;
        if (source == null) return null; // ObjectDB may still be empty during menu Awake.
        if (db.GetStatusEffect(statusEffectName.GetStableHashCode()) != null)
        {
            LogProblemOnce("effect-collision:" + statusEffectName, "Status effect name/hash occupied: " + statusEffectName);
            return null;
        }
        SE_Puke clone = UnityEngine.Object.Instantiate(source);
        clone.name = statusEffectName;
        EffectNameHash(clone) = statusEffectName.GetStableHashCode();
        clone.m_ttl = durationSeconds;
        clone.m_category = GeneratedPukeStatusEffectCategory;
        UnityEngine.Object.DontDestroyOnLoad(clone);
        return clone;
    }

    private static bool Headless => SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
                                    (ZNet.instance != null && ZNet.instance.IsDedicated());

    private static T Load<T>(string address) where T : UnityEngine.Object
    {
        if (_content == null)
        {
            using Stream stream = typeof(GeneratedPrefabRegistry).Assembly.GetManifestResourceStream("FineDining.Content")
                ?? throw new InvalidDataException("Missing FineDining content bundle.");
            using BinaryReader reader = new(stream);
            _content = AssetBundle.LoadFromMemory(reader.ReadBytes(checked((int)stream.Length)));
            if (_content == null) throw new InvalidDataException("Invalid FineDining content bundle.");
        }
        T asset = _content.LoadAsset<T>(address);
        if (asset == null) throw new InvalidDataException("Missing FineDining asset: " + address);
        return asset;
    }

    private static void UnloadContent()
    {
        // Prototypes and live instances keep references to their meshes, materials and sprites.
        if (_content != null) _content.Unload(false);
        _content = null;
    }

    private static GameObject InstantiateContent(string prefabName)
    {
        GameObject source = Load<GameObject>(prefabName.ToLowerInvariant() + (Headless ? "_server" : ""));
        if (source.name != prefabName) throw new InvalidDataException("Incorrect prefab identity for " + prefabName);
        // Awake must wait for the actual world instance, including components added below.
        GameObject prefab = UnityEngine.Object.Instantiate(source, EnsurePrefabRoot().transform);
        prefab.name = prefabName;
        return prefab;
    }

    private static GameObject? CreateGeneratedItem(ObjectDB db, string prefabName, int stack, float weight)
    {
        if (db.GetItemPrefab(prefabName) != null || ZNetScene.instance?.GetPrefab(prefabName) != null)
        {
            LogProblemOnce("item-collision:" + prefabName, "Prefab name/hash occupied: " + prefabName);
            return null;
        }

        GameObject? prefab = null;
        try
        {
            Sprite icon = Load<Sprite>(prefabName.ToLowerInvariant() + "_icon");
            icon.name = prefabName + "_Icon";
            prefab = InstantiateContent(prefabName);
            if (!prefab.GetComponent<Rigidbody>() || !prefab.GetComponentInChildren<BoxCollider>(true) ||
                prefab.GetComponent<ZNetView>() || prefab.GetComponent<ItemDrop>() || prefab.GetComponent<ZSyncTransform>())
                throw new InvalidDataException("Expected an unregistered physics root.");
            var view = prefab.AddComponent<ZNetView>();
            view.m_persistent = true;
            view.m_type = ZDO.ObjectType.Default;
            prefab.AddComponent<ZSyncTransform>();
            var drop = prefab.AddComponent<ItemDrop>();
            drop.m_itemData = new ItemDrop.ItemData
            {
                m_dropPrefab = prefab,
                m_worldLevel = 0,
                m_shared = new ItemDrop.ItemData.SharedData
                {
                    m_weight = weight,
                    m_maxStackSize = stack,
                    m_icons = new[] { icon },
                    m_variants = 1,
                    m_attackForce = 50f,
                    m_attack = new Attack(),
                    m_secondaryAttack = new Attack()
                }
            };
            return prefab;
        }
        catch (Exception ex)
        {
            if (prefab != null) UnityEngine.Object.Destroy(prefab);
            LogProblemOnce("item-shape:" + prefabName, $"Could not prepare {prefabName}: {ex}");
            return null;
        }
    }

    private static EffectList Effects(ZNetScene scene, params string[] names)
    {
        return new EffectList
        {
            m_effectPrefabs = names.Select(name => scene.GetPrefab(name)).Where(fx => fx != null)
                .Select(fx => new EffectList.EffectData { m_prefab = fx, m_childTransform = "" }).ToArray()
        };
    }

    private static GameObject? CreateIcebox(ZNetScene scene)
    {
        if (scene.GetPrefab(IceboxSubsystem.PrefabName) != null)
        {
            LogProblemOnce("piece-collision", "Icebox prefab name/hash is occupied.");
            return null;
        }

        GameObject? prefab = null;
        try
        {
            prefab = InstantiateContent(IceboxSubsystem.PrefabName);
            var piece = prefab.GetComponent<Piece>();
            var container = prefab.GetComponent<Container>();
            var wear = prefab.GetComponent<WearNTear>();
            if (!piece || !piece.m_icon || !container || !container.m_open || !container.m_closed ||
                !wear || !wear.m_snow || !prefab.GetComponent<ZNetView>() || !prefab.GetComponentInChildren<MeshCollider>(true))
                throw new InvalidDataException("Incomplete Icebox prefab.");
            piece.m_placeEffect = Effects(scene, "vfx_Place_chest", "sfx_build_hammer_wood");
            container.m_openEffects = Effects(scene, "sfx_chest_open");
            container.m_closeEffects = Effects(scene, "sfx_chest_close");
            wear.m_hitEffect = Effects(scene, "vfx_SawDust");
            wear.m_destroyedEffect = Effects(scene, "vfx_SawDust", "sfx_wood_destroyed");
            if (!Headless)
            {
                container.m_bkg = Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(s => s && s.name == "chest_blue_bkg");
                var mist = prefab.transform.Find("New/ColdMist")?.GetComponent<ParticleSystem>();
                if (mist)
                    container.m_open.AddComponent<IceboxMist>().Source = mist;
                else
                    LogProblemOnce("icebox-mist", "Icebox mist is missing. The container will work without it.");
            }
            return prefab;
        }
        catch (Exception ex)
        {
            if (prefab != null) UnityEngine.Object.Destroy(prefab);
            LogProblemOnce("icebox-shape", $"Could not prepare Icebox: {ex}");
            return null;
        }
    }

    private static GameObject EnsurePrefabRoot()
    {
        if (_prefabRoot != null) return _prefabRoot;
        _prefabRoot = new GameObject("FineDining Native Prefabs");
        _prefabRoot.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(_prefabRoot);
        return _prefabRoot;
    }

    private static bool CanRegisterScenePrefab(ZNetScene scene, GameObject prefab)
    {
        int hash = prefab.name.GetStableHashCode();
        GameObject? existing = scene.GetPrefab(hash);
        return (existing == null || ReferenceEquals(existing, prefab)) &&
            !scene.m_prefabs.Concat(scene.m_nonNetViewPrefabs).Any(p =>
                p != null && !ReferenceEquals(p, prefab) && p.name.GetStableHashCode() == hash);
    }

    private static bool RegisterScenePrefab(ZNetScene scene, GameObject prefab)
    {
        if (!CanRegisterScenePrefab(scene, prefab))
        {
            LogProblemOnce("scene-collision:" + prefab.name, "Network prefab name/hash occupied: " + prefab.name);
            return false;
        }
        var list = prefab.GetComponent<ZNetView>() != null ? scene.m_prefabs : scene.m_nonNetViewPrefabs;
        if (!list.Contains(prefab)) list.Add(prefab);
        scene.NamedPrefabs()[prefab.name.GetStableHashCode()] = prefab;
        return true;
    }

    private static void RegisterItem(ObjectDB db, GameObject? prefab, SE_Puke? effect)
    {
        if (prefab == null || effect == null) return;
        int hash = prefab.name.GetStableHashCode();
        GameObject? existing = db.GetItemPrefab(hash);
        StatusEffect? existingEffect = db.GetStatusEffect(effect.NameHash());
        if ((existing != null && !ReferenceEquals(existing, prefab)) ||
            (existingEffect != null && !ReferenceEquals(existingEffect, effect)) ||
            db.m_items.Any(p => p != null && !ReferenceEquals(p, prefab) && p.name.GetStableHashCode() == hash) ||
            (ZNetScene.instance != null && !CanRegisterScenePrefab(ZNetScene.instance, prefab)))
        {
            LogProblemOnce("registration-collision:" + prefab.name, "Native registration refused a conflicting name/hash: " + prefab.name);
            return;
        }
        if (!db.m_StatusEffects.Contains(effect)) db.m_StatusEffects.Add(effect);
        if (!db.m_items.Contains(prefab)) db.m_items.Add(prefab);
        db.ItemHashes()[hash] = prefab;
        db.ItemDataPrefabs()[prefab.GetComponent<ItemDrop>().m_itemData.m_shared] = prefab;
        if (ZNetScene.instance != null) RegisterScenePrefab(ZNetScene.instance, prefab);
    }

    private static PieceTable? GetHammerTable(ObjectDB? db)
    {
        // During teardown ObjectDB can still hold the managed wrapper of a destroyed Hammer.
        GameObject? hammer = AliveOrNull(AliveOrNull(db)?.GetItemPrefab("Hammer"));
        ItemDrop? drop = AliveOrNull(hammer?.GetComponent<ItemDrop>());
        return AliveOrNull(drop?.m_itemData?.m_shared?.m_buildPieces);
    }

    private static void ConfigureGeneratedItem(GameObject? prefab, string nameToken,
        string descriptionToken, SE_Puke? consumeStatusEffect)
    {
        if (prefab == null || consumeStatusEffect == null) return;
        var data = prefab.GetComponent<ItemDrop>().m_itemData;
        data.m_dropPrefab = prefab;
        data.m_stack = data.m_quality = 1;
        data.m_variant = 0;
        data.m_crafterID = 0L;
        data.m_crafterName = string.Empty;
        data.m_customData.Clear();
        data.m_equipped = false;
        var shared = data.m_shared;
        shared.m_name = nameToken;
        shared.m_description = descriptionToken;
        shared.m_itemType = ItemDrop.ItemData.ItemType.Consumable;
        shared.m_autoStack = true;
        shared.m_maxQuality = 1;
        shared.m_useDurability = false;
        shared.m_destroyBroken = shared.m_canBeReparied = false;
        shared.m_maxDurability = shared.m_durabilityPerLevel = shared.m_useDurabilityDrain = 0f;
        shared.m_consumeStatusEffect = consumeStatusEffect;
        shared.m_appendToolTip = null;
        shared.m_food = shared.m_foodStamina = shared.m_foodEitr = shared.m_foodBurnTime = shared.m_foodRegen = 0f;
    }

    private static void ConfigureIceboxPrefab(GameObject prefab)
    {
        var piece = prefab.GetComponent<Piece>();
        var container = prefab.GetComponent<Container>();
        piece.m_name = IceboxNameToken;
        piece.m_description = IceboxDescriptionToken;
        piece.m_category = Piece.PieceCategory.Misc;
        container.m_name = IceboxNameToken;
        container.m_width = IceboxSubsystem.StorageColumns;
        container.m_height = IceboxSubsystem.StorageRows;
    }

    private static void RefreshIceboxBuildContent()
    {
        GameObject? prefab = AliveOrNull(_iceboxPrefab);
        ObjectDB? objectDb = AliveOrNull(ObjectDB.instance);
        Piece? piece = prefab?.GetComponent<Piece>();
        if ((object?)prefab == null || (object?)objectDb == null || (object?)piece == null)
        {
            return;
        }

        // Missing construction dependencies must not prevent an existing ZDO from loading.
        piece!.m_craftingStation = ZNetScene.instance?.GetPrefab("piece_workbench")?.GetComponent<CraftingStation>();
        if (piece.m_craftingStation == null || !IceboxSubsystem.TryCreateRequirements(
                objectDb!,
                IceboxSubsystem.Recipe,
                out Piece.Requirement[] requirements))
        {
            piece!.m_enabled = false;
            RemoveIceboxFromCurrentPieceTable(prefab!);
            return;
        }

        piece!.m_resources = requirements;
        piece.m_enabled = true;
        try
        {
            PieceTable? table = GetHammerTable(objectDb);
            // Keep the build menu unavailable until the world can actually instantiate the piece.
            if (table == null || ZNetScene.instance == null ||
                !ReferenceEquals(ZNetScene.instance.GetPrefab(prefab!.name), prefab)) return;
            if (!table.m_pieces.Contains(prefab)) table.m_pieces.Add(prefab);
            RefreshLocalPieceTable(table);
        }
        catch (Exception ex)
        {
            LogDebugOnce("icebox-piece-table", $"Icebox build-table refresh is waiting for Hammer: {ex.Message}");
        }
    }

    private static void RemoveIceboxFromCurrentPieceTable(GameObject prefab)
    {
        PieceTable? pieceTable = GetHammerTable(ObjectDB.instance);
        if ((object?)pieceTable == null)
        {
            return;
        }

        pieceTable!.m_pieces.RemoveAll(existing => ReferenceEquals(existing, prefab));
        RefreshLocalPieceTable(pieceTable);
    }

    private static void RefreshLocalPieceTable(PieceTable? pieceTable)
    {
        if ((object?)pieceTable != null &&
            (object?)Player.m_localPlayer != null &&
            (object?)Player.m_localPlayer!.BuildPieces() != null &&
            ReferenceEquals(Player.m_localPlayer.BuildPieces(), pieceTable))
        {
            ((Humanoid)Player.m_localPlayer).SetPlaceMode(pieceTable);
        }
    }

    internal static GameObject? FindItemPrefab(ObjectDB? objectDb, string prefabName)
    {
        if ((object?)objectDb != null)
        {
            GameObject? registered = AliveOrNull(objectDb!.GetItemPrefab(prefabName));
            return (object?)registered != null &&
                   string.Equals(registered!.name, prefabName, StringComparison.Ordinal)
                ? registered
                : null;
        }

        GameObject? managed = AliveOrNull(ZNetScene.instance?.GetPrefab(prefabName));
        return managed != null && string.Equals(managed.name, prefabName, StringComparison.Ordinal) &&
               managed.GetComponent<ItemDrop>() != null ? managed : null;
    }

    private static T? AliveOrNull<T>(T? value) where T : UnityEngine.Object
    {
        return (object?)value != null && value != null ? value : null;
    }

    internal static void LogProblemOnce(string key, string message)
    {
        if (ReportedProblems.Add("warning:" + key))
        {
            FineDiningPlugin.Log.LogWarning(message);
        }
    }

    internal static void LogDebugOnce(string key, string message)
    {
        if (ReportedProblems.Add("debug:" + key))
        {
            FineDiningPlugin.Log.LogDebug(message);
        }
    }
}

[HarmonyPatch(typeof(ObjectDB), "Awake")]
internal static class NativeContentObjectDbAwakePatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ObjectDB __instance) => GeneratedPrefabRegistry.RegisterContent(__instance);
}

[HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.CopyOtherDB))]
internal static class NativeContentObjectDbCopyPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ObjectDB __instance) => GeneratedPrefabRegistry.RegisterContent(__instance);
}

[HarmonyPatch(typeof(ZNetScene), "Awake")]
internal static class NativeContentSceneAwakePatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix()
    {
        SpoilageContentLifecycle.Refresh();
    }
}
