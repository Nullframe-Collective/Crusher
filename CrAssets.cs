using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Crusher;

internal static class CrAssets
{
    private static readonly Dictionary<string, Object> Cache = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Missing = new(StringComparer.Ordinal);
    private static Il2CppAssetBundle _bundle;
    private static bool _checked;
    private static Il2CppAssetBundle _music;
    private static bool _musicChecked;

    internal static string File => Path.Combine(MelonEnvironment.UserDataDirectory, "NullFrame", "Content", "Props", "Crusher", "bundle");

    internal static string MusicFile => Path.Combine(MelonEnvironment.UserDataDirectory, "NullFrame", "Content", "Props", "Crusher", "Music", "bundle");

    internal static AudioClip Music(string key) => Get<AudioClip>("crusher.music." + key, true);

    internal static bool Ready => Package() != null;

    internal static void Load() => Package();

    internal static GameObject Prefab(string key) => Get<GameObject>("crusher." + key);

    internal static Material Material(string key) => Get<Material>("crusher." + key);

    internal static Texture2D Fx(string key) => Get<Texture2D>("crusher.fx." + key);

    internal static AudioClip Sound(string key) => Get<AudioClip>("crusher.sfx." + key);

    internal static GameObject Spawn(string key, Transform parent)
    {
        GameObject prefab = Prefab(key);
        if (!prefab)
        {
            return null;
        }

        GameObject item = Object.Instantiate(prefab, parent, false);
        item.name = key;
        return item;
    }

    private static T Get<T>(string name, bool music = false) where T : Object
    {
        if (Cache.TryGetValue(name, out Object cached) && cached)
        {
            return cached.TryCast<T>();
        }

        if (Missing.Contains(name))
        {
            return null;
        }

        T found = null;
        try
        {
            found = (music ? MusicPackage() : Package())?.Load<T>(name);
        }
        catch (Exception exception)
        {
            MelonLogger.Warning("Crusher asset " + name + ": " + exception.Message);
        }

        if (!found)
        {
            Missing.Add(name);
            return null;
        }

        found.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        Cache[name] = found;
        return found;
    }

    private static Il2CppAssetBundle Package()
    {
        if (!_checked)
        {
            _checked = true;
            try
            {
                if (System.IO.File.Exists(File))
                {
                    _bundle = Il2CppAssetBundleManager.LoadFromFile(File);
                }
                else
                {
                    MelonLogger.Warning("Crusher bundle is missing: " + File);
                }
            }
            catch (Exception exception)
            {
                MelonLogger.Warning("Crusher bundle failed: " + exception.Message);
            }
        }

        return _bundle;
    }

    private static Il2CppAssetBundle MusicPackage()
    {
        if (!_musicChecked)
        {
            _musicChecked = true;
            try
            {
                if (System.IO.File.Exists(MusicFile))
                {
                    _music = Il2CppAssetBundleManager.LoadFromFile(MusicFile);
                }
                else
                {
                    MelonLogger.Warning("Crusher music bundle is missing: " + MusicFile);
                }
            }
            catch (Exception exception)
            {
                MelonLogger.Warning("Crusher music bundle failed: " + exception.Message);
            }
        }

        return _music;
    }
}
