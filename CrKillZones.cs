using Il2Cpp;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Crusher;

internal static class CrKillZones
{
    private static readonly List<GameObject> Disabled = new();
    private static int _scene = -1;

    internal static void Update()
    {
        Scene active = SceneManager.GetActiveScene();
        if (active.handle == _scene)
        {
            return;
        }

        Release();
        _scene = active.handle;
        foreach (Object found in Object.FindObjectsOfType(Il2CppType.Of<KillZone>()))
        {
            KillZone zone = found.TryCast<KillZone>();
            if (zone && zone.gameObject.activeSelf)
            {
                zone.gameObject.SetActive(false);
                Disabled.Add(zone.gameObject);
            }
        }
    }

    internal static void Release()
    {
        foreach (GameObject zone in Disabled)
        {
            if (zone)
            {
                zone.SetActive(true);
            }
        }

        Disabled.Clear();
        _scene = -1;
    }
}
