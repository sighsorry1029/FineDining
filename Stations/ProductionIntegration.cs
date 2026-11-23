using UnityEngine;

namespace FineDining;

public static class ProductionIntegration
{
    public static int HoverContractVersion => 1;
    public static bool SupportsFermenterHoverOwnership => true;

    // 0 = unsupported; 1 = deliberately hidden; 2 = handled, including empty/full.
    // Ownership is independent of whether a particular frame can create/render UI.
    public static int GetStationHoverOwnership(Component station, bool fuel)
    {
        if (station is not CookingStation && (station is not Smelter && station is not Fermenter || fuel))
        {
            return 0;
        }

        if (!StationModule.IsInitialized)
        {
            StationHintUi.Shutdown();
            StationInputResolver.Reset();
            return 1;
        }

        int rows = station is CookingStation
            ? StationModule.CookingStationRows.Value
            : station is Fermenter
                ? StationModule.FermenterRows.Value
            : ((Smelter)station).m_windmill != null
                ? StationModule.WindmillRows.Value
                : StationModule.SmelterRows.Value;
        if (StationModule.GetHintLimit(rows) <= 0)
        {
            StationHintUi.Hide();
            return 1;
        }

        return 2;
    }

    // A caller entering CookItem directly must not award insertion experience again
    // when FineDining's request path owns insertion and prepaid collection experience.
    public static bool HandlesCookingExperience => CookingStationAutoPopSystem.ManagedAddPatchesReady;
}
