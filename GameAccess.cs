using Il2Cpp;
using Il2CppFishNet.Managing;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadByTubbies;

internal static class GameAccess
{
    internal static NetworkManager Network => NetBootstrap.KDJGMPKBLCC?.BAGELCPFEGH;

    internal static int LocalId
    {
        get
        {
            var connection = Network ? Network.ClientManager.Connection : null;
            return connection != null && connection.IsAuthenticated ? connection.ClientId : -1;
        }
    }

    internal static string Name(PlayerNetworkController player) => player ? player.HMKEFOECPFH ?? "" : "";

    internal static PlayerDamage Damage(PlayerNetworkController player) => player ? player.PLJLMLNEJPH : null;

    internal static float Health(PlayerDamage damage) => damage ? damage.MKIONEGFBAH : 0f;

    internal static bool Alive(PlayerNetworkController player) => player && Health(Damage(player)) > 0f;

    internal static void Kill(PlayerNetworkController player)
    {
        PlayerDamage damage = Damage(player);
        if (damage && Health(damage) > 0f)
        {
            damage.ACGICCAKIJN(Mathf.Max(Health(damage), 100000f), null);
        }
    }

    internal static CharacterController Controller(FPScontroller controller) => controller ? controller.GDNFJHHELFD : null;

    private static PlayerNetworkController[] _players = Array.Empty<PlayerNetworkController>();
    private static int _playersFrame = -1;

    // Avatar lookups run for every player in host loops, the HUD (OnGUI fires several times a frame) and audio;
    // each used to search the whole scene. The list is gathered once per frame and reused.
    internal static IEnumerable<PlayerNetworkController> Players()
    {
        if (_playersFrame != Time.frameCount)
        {
            _playersFrame = Time.frameCount;
            _players = Object.FindObjectsOfType(Il2CppType.Of<PlayerNetworkController>())
                .Select(found => found.TryCast<PlayerNetworkController>())
                .Where(found => found && found.gameObject.activeInHierarchy)
                .ToArray();
        }

        return _players.Where(found => found);
    }

    internal static PlayerNetworkController Avatar(int clientId) =>
        Players().FirstOrDefault(player => player.OwnerId == clientId && Alive(player));

    internal static PlayerNetworkController LocalAvatar() =>
        Players().FirstOrDefault(player => player.IsOwner && Alive(player));

    internal static void Teleport(PlayerNetworkController avatar, Vector3 position, Quaternion? rotation)
    {
        if (!avatar)
        {
            return;
        }

        FPScontroller controller = avatar.GetComponent<FPScontroller>();
        CharacterController body = Controller(controller);
        bool enabled = body && body.enabled;
        if (body)
        {
            body.enabled = false;
        }

        avatar.transform.position = position;
        if (rotation != null)
        {
            avatar.transform.rotation = rotation.Value;
        }

        avatar.NONANCLLAIH = avatar.transform.position;
        if (body)
        {
            body.enabled = enabled;
        }

        if (controller && controller.JJCOFCDEKPA != null)
        {
            controller.MNJPILLMGBL = Vector3.zero;
            controller.JJCOFCDEKPA.velocity = Vector3.zero;
        }
    }

    internal static void ResetFall(PlayerNetworkController avatar)
    {
        FPScontroller controller = avatar ? avatar.GetComponent<FPScontroller>() : null;
        if (controller)
        {
            controller.EBEKIBCCEDB = 0f;
        }
    }

    internal static void KnifeOnly(PlayerNetworkController avatar)
    {
        WeaponManager manager = avatar ? avatar.GetComponentInChildren<WeaponManager>(true) : null;
        if (!manager || manager.DAFBIPEPFBC == null)
        {
            return;
        }

        WeaponScript knife = null;
        foreach (WeaponScript weapon in manager.DAFBIPEPFBC)
        {
            if (weapon && weapon.gameObject.name == "Knife")
            {
                knife = weapon;
                break;
            }
        }

        if (!knife)
        {
            return;
        }

        var owned = manager.CAFCHINFNNG;
        if (owned != null && (owned.Count != 1 || owned[0].Pointer != knife.Pointer))
        {
            owned.Clear();
            owned.Add(knife);
        }

        WeaponScript current = manager.ODBECBKJFKJ;
        if (!current || current.Pointer != knife.Pointer)
        {
            if (current)
            {
                current.gameObject.SetActive(false);
            }

            knife.gameObject.SetActive(true);
            manager.ODBECBKJFKJ = knife;
        }

        manager.MLOKLJJMBAM = 0;
    }

    internal static Camera ViewCamera()
    {
        GameObject found = GameObject.Find("__Room/TrueCamera");
        Camera camera = found ? found.GetComponent<Camera>() : null;
        return camera && camera.isActiveAndEnabled ? camera : Camera.main;
    }

    internal static Font GameFont()
    {
        foreach (Object found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Font>()))
        {
            Font font = found.TryCast<Font>();
            if (font && font.name == "LD SLENDER")
            {
                return font;
            }
        }

        return null;
    }
}
