using HarmonyLib;
using Il2Cpp;

namespace DeadByTubbies;

[HarmonyPatch(typeof(RagdollController), "IBDOAFPNPGJ")]
internal static class RespawnBlock
{
    private static bool Prefix(RagdollController __instance) =>
        !__instance || !__instance.HEPBEAEONFH || DeadByTubbiesMode.Current?.CanRespawn != false;
}

// Every way back into the round ends in RoomMultiplayerMenu's player spawn: the ragdoll respawn, the sandbox
// admin "Respawn" command and picking a team in the room menu. Blocking only the ragdoll path let a dead player
// come back another way, after which the mode killed them again every two seconds, over and over.
[HarmonyPatch(typeof(RoomMultiplayerMenu), nameof(RoomMultiplayerMenu.PGFALJHGEJN))]
internal static class SpawnBlock
{
    private static bool Prefix(string __0) => __0 == "Spectators" || DeadByTubbiesMode.Current?.CanRespawn != false;
}
