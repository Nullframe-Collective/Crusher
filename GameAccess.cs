using Il2Cpp;
using Il2CppFishNet.Managing;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Crusher;

internal static class GameAccess
{
    private static readonly HashSet<string> Excluded = new() { "Flashlight", "Camera", "Torch", "FlashlightClassic" };
    private static readonly HashSet<string> Banned = new() { "Katana", "Machete", "Fireaxe", "Fire Axe", "Chainsaw", "RPG", "Grenade Launcher", "Shorty", "VZ61", "MP5N", "XIX" };
    internal static readonly HashSet<string> Melee = new() { "Knife", "Katana", "Machete", "Fireaxe", "Fire Axe", "Chainsaw" };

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

    internal static float MaxHealth(PlayerDamage damage) => damage && damage.hp > 0f ? damage.hp : 100f;

    internal static bool Alive(PlayerNetworkController player) => player && Health(Damage(player)) > 0f;

    internal static void SetHealth(PlayerNetworkController player, float value)
    {
        PlayerDamage damage = Damage(player);
        if (damage && Health(damage) > 0f)
        {
            damage.MKIONEGFBAH = Mathf.Clamp(value, 1f, MaxHealth(damage));
        }
    }

    internal static void Hurt(PlayerNetworkController player, float amount, PlayerInfo attacker)
    {
        PlayerDamage damage = Damage(player);
        if (!damage || Health(damage) <= 0f || amount <= 0f)
        {
            return;
        }

        DamageHook.Bypass = true;
        try
        {
            damage.ACGICCAKIJN(amount, attacker);
        }
        finally
        {
            DamageHook.Bypass = false;
        }
    }

    internal const float KillAmount = 100000f;

    internal static void Kill(PlayerNetworkController player)
    {
        PlayerDamage damage = Damage(player);
        if (damage && Health(damage) > 0f)
        {
            Hurt(player, Mathf.Max(Health(damage), KillAmount), null);
        }
    }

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

    internal static PlayerNetworkController AnyAvatar(int clientId) =>
        Players().FirstOrDefault(player => player.OwnerId == clientId);

    internal static PlayerNetworkController LocalAvatar() =>
        Players().FirstOrDefault(player => player.IsOwner && Alive(player));

    internal static PlayerInfo Info(int clientId)
    {
        foreach (Object found in Object.FindObjectsOfType(Il2CppType.Of<PlayerInfo>()))
        {
            PlayerInfo info = found.TryCast<PlayerInfo>();
            if (info && info.OwnerId == clientId)
            {
                return info;
            }
        }

        return null;
    }

    internal static FPScontroller Controller(PlayerNetworkController avatar) => avatar ? avatar.GetComponent<FPScontroller>() : null;

    internal static bool Grounded(FPScontroller controller) => controller && (controller.IOJNJNMOECL || controller.CHHDNFNMOFK);

    internal static Vector3 Velocity(FPScontroller controller) =>
        controller && controller.JJCOFCDEKPA != null ? controller.JJCOFCDEKPA.velocity : Vector3.zero;

    internal static void SetVelocity(FPScontroller controller, Vector3 velocity)
    {
        if (!controller || controller.JJCOFCDEKPA == null)
        {
            return;
        }

        if (velocity.y > 0.01f)
        {
            controller.KKHJEMMGOJI = false;
            controller.IOJNJNMOECL = false;
            controller.CHHDNFNMOFK = false;
        }

        controller.JJCOFCDEKPA.velocity = velocity;
    }

    internal static void Teleport(PlayerNetworkController avatar, Vector3 position, Quaternion? rotation)
    {
        if (!avatar)
        {
            return;
        }

        FPScontroller controller = Controller(avatar);
        CharacterController body = controller ? controller.GDNFJHHELFD : null;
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

    internal static void ResetFall(FPScontroller controller)
    {
        if (controller)
        {
            controller.EBEKIBCCEDB = 0f;
        }
    }

    internal static WeaponManager Weapons(PlayerNetworkController avatar) => avatar ? avatar.GetComponentInChildren<WeaponManager>(true) : null;

    internal static WeaponScript Current(PlayerNetworkController avatar)
    {
        WeaponManager manager = Weapons(avatar);
        return manager ? manager.ODBECBKJFKJ : null;
    }

    internal static bool HoldingMelee(PlayerNetworkController avatar)
    {
        WeaponScript current = Current(avatar);
        return current && Melee.Contains(current.gameObject.name);
    }

    internal static void Only(PlayerNetworkController avatar, string name)
    {
        WeaponManager manager = Weapons(avatar);
        if (!manager || manager.DAFBIPEPFBC == null)
        {
            return;
        }

        WeaponScript chosen = null;
        foreach (WeaponScript weapon in manager.DAFBIPEPFBC)
        {
            if (weapon && weapon.gameObject.name == name)
            {
                chosen = weapon;
                break;
            }
        }

        if (!chosen)
        {
            return;
        }

        var owned = manager.CAFCHINFNNG;
        if (owned != null && (owned.Count != 1 || owned[0].Pointer != chosen.Pointer))
        {
            owned.Clear();
            owned.Add(chosen);
        }

        Equip(manager, chosen);
        manager.MLOKLJJMBAM = 0;
        Tidy(manager);
    }

    internal static (List<WeaponScript> Owned, WeaponScript Current) Loadout(PlayerNetworkController avatar)
    {
        var owned = new List<WeaponScript>();
        WeaponManager manager = Weapons(avatar);
        if (!manager || manager.CAFCHINFNNG == null)
        {
            return (owned, null);
        }

        foreach (WeaponScript weapon in manager.CAFCHINFNNG)
        {
            if (weapon)
            {
                owned.Add(weapon);
            }
        }

        return (owned, manager.ODBECBKJFKJ);
    }

    internal static void Reload(PlayerNetworkController avatar, List<WeaponScript> owned, WeaponScript current)
    {
        WeaponManager manager = Weapons(avatar);
        if (!manager || manager.CAFCHINFNNG == null || owned == null)
        {
            return;
        }

        List<WeaponScript> kept = owned.Where(weapon => weapon).ToList();
        if (kept.Count == 0)
        {
            return;
        }

        manager.CAFCHINFNNG.Clear();
        foreach (WeaponScript weapon in kept)
        {
            manager.CAFCHINFNNG.Add(weapon);
        }

        WeaponScript chosen = current && kept.Any(weapon => weapon.Pointer == current.Pointer) ? current : kept[0];
        Equip(manager, chosen);
        manager.MLOKLJJMBAM = kept.FindIndex(weapon => weapon.Pointer == chosen.Pointer);
        Tidy(manager);
    }

    private static void Tidy(WeaponManager manager)
    {
        WeaponScript current = manager.ODBECBKJFKJ;
        if (!current || manager.DAFBIPEPFBC == null)
        {
            return;
        }

        foreach (WeaponScript weapon in manager.DAFBIPEPFBC)
        {
            if (weapon && weapon.Pointer != current.Pointer && weapon.gameObject.activeSelf)
            {
                weapon.gameObject.SetActive(false);
            }
        }
    }

    private static void Unzoom(WeaponScript weapon)
    {
        float hip = weapon.PFIPOJPGIJI;
        Camera main = Camera.main;
        if (main && hip > 1f && hip < 179f && !Mathf.Approximately(main.fieldOfView, hip))
        {
            main.fieldOfView = hip;
        }
    }

    private static void Equip(WeaponManager manager, WeaponScript chosen)
    {
        WeaponScript current = manager.ODBECBKJFKJ;
        if (!current || current.Pointer != chosen.Pointer)
        {
            if (current)
            {
                Unzoom(current);
                current.gameObject.SetActive(false);
            }

            chosen.gameObject.SetActive(true);
            manager.ODBECBKJFKJ = chosen;
            chosen.AMBLLJFKGJJ = true;
        }
    }

    internal static void Arsenal(PlayerNetworkController avatar)
    {
        WeaponManager manager = Weapons(avatar);
        if (!manager || manager.DAFBIPEPFBC == null || manager.CAFCHINFNNG == null)
        {
            return;
        }

        if (!manager.OLPDNDGCKNC)
        {
            return;
        }

        WeaponScript held = Held(manager);
        var owned = manager.CAFCHINFNNG;
        var have = new HashSet<IntPtr>();
        for (int i = owned.Count - 1; i >= 0; i--)
        {
            WeaponScript weapon = owned[i];
            if (!weapon || Banned.Contains(weapon.gameObject.name))
            {
                owned.RemoveAt(i);
            }
            else
            {
                have.Add(weapon.Pointer);
            }
        }

        foreach (WeaponScript weapon in manager.DAFBIPEPFBC)
        {
            if (weapon && !Excluded.Contains(weapon.gameObject.name) && !Banned.Contains(weapon.gameObject.name) && have.Add(weapon.Pointer))
            {
                owned.Add(weapon);
            }
        }

        if (!held)
        {
            return;
        }

        manager.ODBECBKJFKJ = held;
        if (Banned.Contains(held.gameObject.name))
        {
            WeaponScript replacement = null;
            foreach (WeaponScript weapon in owned)
            {
                if (weapon && !Excluded.Contains(weapon.gameObject.name))
                {
                    replacement = weapon;
                    break;
                }
            }

            if (!replacement)
            {
                return;
            }

            Equip(manager, replacement);
            held = replacement;
        }

        int index = -1;
        for (int i = 0; i < owned.Count; i++)
        {
            if (owned[i] && owned[i].Pointer == held.Pointer)
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return;
        }

        manager.MLOKLJJMBAM = index;
        manager.ODBECBKJFKJ = held;
        Tidy(manager);
    }

    private static WeaponScript Held(WeaponManager manager)
    {
        WeaponScript current = manager.ODBECBKJFKJ;
        if (current && current.gameObject.activeSelf)
        {
            return current;
        }

        foreach (WeaponScript weapon in manager.DAFBIPEPFBC)
        {
            if (weapon && weapon.gameObject.activeSelf)
            {
                return weapon;
            }
        }

        return null;
    }

    internal static Camera ViewCamera()
    {
        GameObject found = GameObject.Find("__Room/TrueCamera");
        Camera camera = found ? found.GetComponent<Camera>() : null;
        return camera && camera.isActiveAndEnabled ? camera : Camera.main;
    }

    internal static Transform Look(PlayerNetworkController avatar) => avatar ? avatar.transform.Find("LookObject") : null;

    internal static Vector3 Aim(PlayerNetworkController avatar)
    {
        Camera camera = ViewCamera();
        if (camera)
        {
            return camera.transform.forward;
        }

        Transform look = Look(avatar);
        return look ? look.forward : avatar.transform.forward;
    }

    internal static Vector3 Eye(PlayerNetworkController avatar)
    {
        Camera camera = ViewCamera();
        if (camera)
        {
            return camera.transform.position;
        }

        Transform look = Look(avatar);
        return look ? look.position : avatar.transform.position + Vector3.up * 1.6f;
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

    internal static List<Vector3> SpawnPoints()
    {
        var points = new List<Vector3>();
        foreach (Object found in Object.FindObjectsOfType(Il2CppType.Of<RoomMultiplayerMenu>()))
        {
            var spots = found.TryCast<RoomMultiplayerMenu>()?.DCJMKAIKOHA;
            if (spots == null)
            {
                continue;
            }

            foreach (Transform spot in spots)
            {
                if (spot)
                {
                    points.Add(spot.position);
                }
            }
        }

        return points;
    }
}
