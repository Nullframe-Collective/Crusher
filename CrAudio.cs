using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace Crusher;

internal static class CrAudio
{
    private static GameObject _root;
    private static AudioSource _flat;
    private static AudioMixerGroup _sfx;
    private static AudioMixerGroup _music;
    private static float _sfxRetry;

    internal static void Play2D(string id, float volume = 1f, float pitch = 1f)
    {
        AudioClip clip = CrAssets.Sound(id);
        if (!clip)
        {
            return;
        }

        Root();
        Route(_flat);
        _flat.pitch = pitch;
        _flat.PlayOneShot(clip, volume);
    }

    internal static void Play3D(string id, Vector3 position, float volume = 1f, float range = 40f, float pitch = 1f, float near = 3f)
    {
        AudioClip clip = CrAssets.Sound(id);
        if (!clip)
        {
            return;
        }

        Root();
        var holder = new GameObject("CrSound " + id);
        holder.transform.SetParent(_root.transform, false);
        holder.transform.position = position;
        AudioSource source = holder.AddComponent<AudioSource>();
        Route(source);
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = near;
        source.maxDistance = range;
        source.volume = volume;
        source.pitch = pitch;
        source.clip = clip;
        source.Play();
        Object.Destroy(holder, clip.length / Mathf.Max(0.1f, pitch) + 0.2f);
    }

    internal static void Attach3D(string id, Transform parent, float volume, float range, float near = 8f)
    {
        AudioClip clip = CrAssets.Sound(id);
        if (!clip || !parent)
        {
            return;
        }

        var holder = new GameObject("CrSound " + id);
        holder.transform.SetParent(parent, false);
        AudioSource source = holder.AddComponent<AudioSource>();
        Route(source);
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = near;
        source.maxDistance = range;
        source.volume = volume;
        source.clip = clip;
        source.Play();
        Object.Destroy(holder, clip.length + 0.2f);
    }

    internal static AudioSource Loop(string id, Transform parent, float range, float volume)
    {
        AudioClip clip = CrAssets.Sound(id);
        if (!clip || !parent)
        {
            return null;
        }

        var holder = new GameObject("CrLoop " + id);
        holder.transform.SetParent(parent, false);
        AudioSource source = holder.AddComponent<AudioSource>();
        Route(source);
        source.clip = clip;
        source.loop = true;
        source.spatialBlend = range > 0f ? 1f : 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 2f;
        source.maxDistance = Mathf.Max(3f, range);
        source.volume = volume;
        source.Play();
        return source;
    }

    internal static void Release()
    {
        if (_root)
        {
            Object.Destroy(_root);
        }

        _root = null;
        _flat = null;
    }

    internal static void Route(AudioSource source, bool music = false)
    {
        Groups();
        AudioMixerGroup group = music ? _music : _sfx;
        if (source && group && source.outputAudioMixerGroup != group)
        {
            source.outputAudioMixerGroup = group;
        }
    }

    private static void Groups()
    {
        if (_sfx && _music || Time.unscaledTime < _sfxRetry)
        {
            return;
        }

        _sfxRetry = Time.unscaledTime + 2f;
        foreach (Object item in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<AudioMixerGroup>()))
        {
            AudioMixerGroup group = item ? item.TryCast<AudioMixerGroup>() : null;
            if (!group)
            {
                continue;
            }

            bool main = group.audioMixer && group.audioMixer.name == "MainMixer";
            if (group.name == "SFX" && (!_sfx || main))
            {
                _sfx = group;
            }
            else if (group.name == "Music" && (!_music || main))
            {
                _music = group;
            }
        }
    }

    private static void Root()
    {
        if (_root && _flat)
        {
            return;
        }

        _root = new GameObject("CrusherAudio");
        Object.DontDestroyOnLoad(_root);
        _flat = _root.AddComponent<AudioSource>();
        _flat.spatialBlend = 0f;
    }
}
