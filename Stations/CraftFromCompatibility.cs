using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;

namespace FineDining;

internal static class CraftFromCompatibility
{
    internal const string PluginGuid = "sighsorry.CraftFrom";
    private static Func<Component, ItemDrop[]?>? _getInputs;
    private static Func<Component, int>? _countFuel;
    private static Func<Component, bool, bool, object>? _getHoverPreview;
    private static Func<bool>? _isFillAllRequested;
    private static PropertyInfo[]? _hoverProperties;
    private static bool _hoverFailed;
    private static object? _cachedHoverData;
    private static StationHoverPreview? _cachedHoverPreview;

    internal static void Initialize()
    {
        Shutdown();
        if (!Chainloader.PluginInfos.TryGetValue(PluginGuid, out var plugin) || plugin.Instance == null)
        {
            return;
        }

        try
        {
            Bind(plugin.Instance.GetType().Assembly.GetType("CraftFrom.API", false));
        }
        catch (Exception error)
        {
            Disable(error);
        }
    }

    private static void Bind(Type? api)
    {
        Shutdown();
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
        PropertyInfo? version = api?.GetProperty("ContractVersion", flags);
        MethodInfo? inputs = api?.GetMethod("GetStationInputs", flags, null, new[] { typeof(Component) }, null);
        if (version?.PropertyType != typeof(int) || version.GetIndexParameters().Length != 0 ||
            version.GetGetMethod() == null || (int)version.GetValue(null)! != 1 ||
            inputs == null || inputs.IsGenericMethod || inputs.ReturnType != typeof(ItemDrop[]))
        {
            throw new NotSupportedException("The station-input API contract is unavailable.");
        }

        // ContractVersion describes this API's result semantics, independently of the mod version.
        _getInputs = (Func<Component, ItemDrop[]?>)inputs.CreateDelegate(typeof(Func<Component, ItemDrop[]>));
        MethodInfo? fuel = api!.GetMethod("CountStationFuel", flags, null, new[] { typeof(Component) }, null);
        if (fuel != null && !fuel.IsGenericMethod && fuel.ReturnType == typeof(int))
        {
            _countFuel = (Func<Component, int>)fuel.CreateDelegate(typeof(Func<Component, int>));
        }

        // The optional hover contract evolves separately. A missing/incompatible
        // preview must not disable the original station-input integration.
        try
        {
            BindHover(api);
        }
        catch (Exception error)
        {
            ClearHover();
            FineDiningPlugin.Log.LogWarning(
                $"CraftFrom preview contract is unavailable; keeping existing station hints. {error.GetBaseException().Message}");
        }
    }

    private static void BindHover(Type api)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
        PropertyInfo? version = api.GetProperty("HoverContractVersion", flags);
        if (version == null)
        {
            return;
        }

        MethodInfo? preview = api.GetMethod("GetStationHoverPreview", flags, null,
            new[] { typeof(Component), typeof(bool), typeof(bool) }, null);
        MethodInfo? fillAll = api.GetMethod("IsStationFillAllRequested", flags, null, Type.EmptyTypes, null);
        if (version.PropertyType != typeof(int) || version.GetIndexParameters().Length != 0 ||
            version.GetGetMethod() == null || (int)version.GetValue(null)! != 1 ||
            preview == null || preview.IsGenericMethod || !preview.ReturnType.IsClass ||
            fillAll == null || fillAll.IsGenericMethod || fillAll.ReturnType != typeof(bool))
        {
            throw new NotSupportedException("The station-hover API signature is incompatible.");
        }

        string[] names = { "Status", "Items", "Available", "Planned", "Backpack", "NextIndex", "FillAll" };
        Type[] types = { typeof(string), typeof(IReadOnlyList<ItemDrop>), typeof(IReadOnlyList<int>),
            typeof(IReadOnlyList<int>), typeof(IReadOnlyList<int>), typeof(int), typeof(bool) };
        PropertyInfo[] properties = new PropertyInfo[names.Length];
        for (int index = 0; index < names.Length; index++)
        {
            PropertyInfo? property = preview.ReturnType.GetProperty(names[index], BindingFlags.Public | BindingFlags.Instance);
            if (property == null || property.PropertyType != types[index] ||
                property.GetIndexParameters().Length != 0 || property.GetGetMethod() == null)
            {
                throw new NotSupportedException($"The station-hover {names[index]} property is incompatible.");
            }

            properties[index] = property;
        }

        _getHoverPreview = (Func<Component, bool, bool, object>)preview.CreateDelegate(typeof(Func<Component, bool, bool, object>));
        _isFillAllRequested = (Func<bool>)fillAll.CreateDelegate(typeof(Func<bool>));
        _hoverProperties = properties;
    }

    internal static StationHoverPreview? GetStationHoverPreview(Component station, bool fuel)
    {
        if (_getHoverPreview == null || station is not (CookingStation or Smelter or Fermenter))
        {
            return null;
        }

        // Once a provider accepted this contract, unavailable data is authoritative.
        // In particular, a provider exception cannot resurrect backpack-only hints.
        if (_hoverFailed)
        {
            return StationHoverPreview.Unavailable;
        }

        try
        {
            bool fillAll = _isFillAllRequested!();
            object data = _getHoverPreview(station, fuel, fillAll)
                ?? throw new InvalidOperationException("The station-hover preview is null.");
            // Contract v1 publishes immutable snapshots. The provider's own cache
            // therefore also avoids repeated reflection reads in unchanged frames.
            if (ReferenceEquals(data, _cachedHoverData) && _cachedHoverPreview != null &&
                _cachedHoverPreview.FillAll == fillAll)
            {
                return _cachedHoverPreview;
            }

            PropertyInfo[] properties = _hoverProperties!;
            StationHoverPreview result = new(
                (string)properties[0].GetValue(data)!,
                (IReadOnlyList<ItemDrop>)properties[1].GetValue(data)!,
                (IReadOnlyList<int>)properties[2].GetValue(data)!,
                (IReadOnlyList<int>)properties[3].GetValue(data)!,
                (IReadOnlyList<int>)properties[4].GetValue(data)!,
                (int)properties[5].GetValue(data)!,
                (bool)properties[6].GetValue(data)!);
            result.Validate(fillAll);
            _cachedHoverData = data;
            _cachedHoverPreview = result;
            return result;
        }
        catch (Exception error)
        {
            _hoverFailed = true;
            _cachedHoverData = null;
            _cachedHoverPreview = null;
            FineDiningPlugin.Log.LogWarning(
                $"CraftFrom hover previews are unavailable. {error.GetBaseException().Message}");
            return StationHoverPreview.Unavailable;
        }
    }

    internal static ItemDrop[]? GetStationInputs(Component station)
    {
        if (_getInputs == null || station is not (CookingStation or Smelter))
        {
            return null;
        }

        try
        {
            // An empty array is authoritative. Null allows the existing hint provider to run.
            return _getInputs(station);
        }
        catch (Exception error)
        {
            Disable(error);
            return null;
        }
    }

    internal static int CountStationFuel(Component station)
    {
        if (_countFuel == null || station is not (CookingStation or Smelter))
        {
            return -1;
        }

        try
        {
            return _countFuel(station);
        }
        catch (Exception error)
        {
            Disable(error);
            return -1;
        }
    }

    internal static void Shutdown()
    {
        _getInputs = null;
        _countFuel = null;
        ClearHover();
    }

    private static void ClearHover()
    {
        _getHoverPreview = null;
        _isFillAllRequested = null;
        _hoverProperties = null;
        _hoverFailed = false;
        _cachedHoverData = null;
        _cachedHoverPreview = null;
    }

    private static void Disable(Exception error)
    {
        Shutdown();
        FineDiningPlugin.Log.LogWarning(
            $"CraftFrom station hints are unavailable. {error.GetBaseException().Message}");
    }
}

internal sealed class StationHoverPreview
{
    internal static readonly StationHoverPreview Unavailable = new("unavailable", Array.Empty<ItemDrop>(),
        Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), -1, false);

    internal StationHoverPreview(string status, IReadOnlyList<ItemDrop> items, IReadOnlyList<int> available,
        IReadOnlyList<int> planned, IReadOnlyList<int> backpack, int nextIndex, bool fillAll)
    {
        Status = status;
        Items = items;
        Available = available;
        Planned = planned;
        Backpack = backpack;
        NextIndex = nextIndex;
        FillAll = fillAll;
    }

    internal string Status { get; }
    internal IReadOnlyList<ItemDrop> Items { get; }
    internal IReadOnlyList<int> Available { get; }
    internal IReadOnlyList<int> Planned { get; }
    internal IReadOnlyList<int> Backpack { get; }
    internal int NextIndex { get; }
    internal bool FillAll { get; }

    internal void Validate(bool requestedFillAll)
    {
        if (Status is not ("ready" or "full" or "need-fire" or "need-roof" or "exposed" or "fermenting" or "collect" or "unavailable" or "unsupported" or "busy") ||
            Items == null || Available == null || Planned == null || Backpack == null ||
            Items.Count != Available.Count || Items.Count != Planned.Count || Items.Count != Backpack.Count ||
            NextIndex < -1 || NextIndex >= Items.Count || FillAll != requestedFillAll ||
            (Status != "ready" && NextIndex != -1) ||
            (Status is "unavailable" or "unsupported" && Items.Count != 0))
        {
            throw new InvalidOperationException("The station-hover preview has inconsistent data.");
        }

        for (int index = 0; index < Items.Count; index++)
        {
            if (Available[index] < 0 || Planned[index] < 0 || Planned[index] > Available[index] ||
                Backpack[index] < 0 || Backpack[index] > Available[index] ||
                (Status != "ready" && Planned[index] != 0))
            {
                throw new InvalidOperationException("The station-hover counts are inconsistent.");
            }
        }

        if (NextIndex >= 0 && Planned[NextIndex] == 0)
        {
            throw new InvalidOperationException("The next station input is not in the insertion plan.");
        }
    }
}
