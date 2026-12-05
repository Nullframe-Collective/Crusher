using System.Reflection;
using HarmonyLib;
using Il2Cpp;

namespace Crusher;

[HarmonyPatch(typeof(PlayerDamage), nameof(PlayerDamage.IFMHHCIJGBP))]
internal static class DamageHook
{
    internal static bool Bypass;

    [HarmonyPriority(Priority.First)]
    private static void Prefix(PlayerDamage __instance, ref float __0, PlayerInfo __1)
    {
        if (Bypass || !__instance)
        {
            return;
        }

        CrHost host = CrusherMode.Current?.Host;
        if (host != null)
        {
            __0 = host.Filter(__instance, __1, __0);
            return;
        }

        if (CrusherMode.Current?.View is not { Phase: CrPhase.Playing or CrPhase.Ended } view || __0 >= GameAccess.KillAmount)
        {
            return;
        }

        int crusher = view.State.Crusher;
        int attacker = __1 ? __1.OwnerId : -1;
        if (__instance.OwnerId == crusher)
        {
            if (attacker != crusher)
            {
                __0 = 0f;
            }

            return;
        }

        if (crusher >= 0 && attacker == crusher)
        {
            string team = TeamDamage.Team(__instance.OwnerId);
            __0 = view.Phase == CrPhase.Playing && team is "Team A" or "Team B" ? GameAccess.MaxHealth(__instance) * CrHost.SwordShare : 0f;
        }
    }
}

[HarmonyPatch(typeof(PlayerNetworkController), nameof(PlayerNetworkController.Update))]
internal static class TeamDamage
{
    private static readonly Dictionary<int, string> Teams = new();
    private static string _local = "";
    private static float _next;

    private static void Postfix(PlayerNetworkController __instance)
    {
        if (!__instance || __instance.IsOwner || CrusherMode.Current?.View is not { } view || view.Phase is not (CrPhase.Playing or CrPhase.Ended))
        {
            return;
        }

        PlayerDamage damage = __instance.PLJLMLNEJPH;
        if (!damage)
        {
            return;
        }

        Refresh();
        string mine = Side(_local, view);
        string theirs = Side(Teams.TryGetValue(__instance.OwnerId, out string team) ? team : "", view);
        damage.LDHCGGAFNIK = view.Phase != CrPhase.Playing || view.IsCrusher || mine.Length == 0 || theirs.Length == 0 || theirs == mine;
    }

    internal static string Side(string team, CrView view) =>
        !view.State.Competition && team is "Team A" or "Team B" ? "Runners" : team ?? "";

    internal static string Team(int ownerId)
    {
        Refresh();
        return Teams.TryGetValue(ownerId, out string team) ? team : "";
    }

    private static void Refresh()
    {
        if (UnityEngine.Time.unscaledTime < _next)
        {
            return;
        }

        _next = UnityEngine.Time.unscaledTime + 0.25f;
        Teams.Clear();
        _local = "";
        foreach (UnityEngine.Object found in UnityEngine.Object.FindObjectsOfType(Il2CppInterop.Runtime.Il2CppType.Of<PlayerInfo>()))
        {
            PlayerInfo info = found.TryCast<PlayerInfo>();
            if (!info || info.DCFPFEGFDHG == null)
            {
                continue;
            }

            string value = info.DCFPFEGFDHG.Value ?? "";
            Teams[info.OwnerId] = value;
            if (info.IsOwner)
            {
                _local = value;
            }
        }
    }
}

[HarmonyPatch]
internal static class NameplateTeams
{
    private static MethodBase Target() => AccessTools.Method("NullServers.Players.NameVisibility:Evaluate");

    private static bool Prepare() => Target() != null;

    private static MethodBase TargetMethod() => Target();

    private static void Prefix(ref string __0, ref string __1, ref string __2)
    {
        if (CrusherMode.Current?.View is { Phase: CrPhase.Playing or CrPhase.Ended } view)
        {
            __0 = "TDM";
            __1 = TeamDamage.Side(__1, view);
            __2 = TeamDamage.Side(__2, view);
        }
    }
}

[HarmonyPatch(typeof(FPScontroller), nameof(FPScontroller.Update))]
internal static class MovementHook
{
    [HarmonyPriority(Priority.Low)]
    private static void Prefix(FPScontroller __instance)
    {
        if (CrusherMode.Current?.View is { } view)
        {
            GameAccess.ResetFall(__instance);
            view.Boss.Enforce(__instance);
        }
    }
}

[HarmonyPatch(typeof(FPScontroller), nameof(FPScontroller.FixedUpdate))]
internal static class FixedMovementHook
{
    [HarmonyPriority(Priority.Low)]
    private static void Prefix(FPScontroller __instance)
    {
        if (CrusherMode.Current?.View is { } view)
        {
            GameAccess.ResetFall(__instance);
            view.Boss.Enforce(__instance);
        }
    }
}
