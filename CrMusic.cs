using UnityEngine;
using Object = UnityEngine.Object;

namespace Crusher;

internal sealed class CrMusic
{
    internal static float Volume = 0.4f;
    internal static float Drift = 1.5f;
    private const float FadeIn = 1.5f;
    private const float FadeOut = 2.5f;
    private GameObject _root;
    private AudioSource _source;
    private int _seq = -1;

    internal void Update(CrView view)
    {
        CrSnapshot state = view.State;
        bool live = view.Phase == CrPhase.Playing && state.Music > 0;
        if (live)
        {
            float position = state.MusicTime + view.Age;
            if (state.MusicSeq != _seq)
            {
                _seq = state.MusicSeq;
                Play(CrAssets.Music(state.Profile + "_" + state.Music), position);
            }
            else if (_source && _source.isPlaying && _source.clip && position < _source.clip.length - Drift &&
                Mathf.Abs(_source.time - position) > Drift)
            {
                _source.time = position;
            }
        }

        if (!_source)
        {
            return;
        }

        CrAudio.Route(_source, true);
        float target = live ? Volume : 0f;
        float speed = Mathf.Max(Volume, 0.01f) / (target > _source.volume ? FadeIn : FadeOut);
        _source.volume = Mathf.MoveTowards(_source.volume, target, Time.unscaledDeltaTime * speed);
        if (!live && _source.isPlaying && _source.volume <= 0.001f)
        {
            _source.Stop();
        }
    }

    internal void Release()
    {
        if (_root)
        {
            Object.Destroy(_root);
        }

        _root = null;
        _source = null;
        _seq = -1;
    }

    private void Play(AudioClip clip, float position)
    {
        if (!clip || position >= clip.length - 0.05f)
        {
            return;
        }

        if (!_root || !_source)
        {
            if (_root)
            {
                Object.Destroy(_root);
            }

            _root = new GameObject("CrusherMusic");
            Object.DontDestroyOnLoad(_root);
            _source = _root.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0f;
            _source.priority = 0;
            _source.volume = 0f;
        }

        CrAudio.Route(_source, true);
        _source.clip = clip;
        _source.time = Mathf.Max(0f, position);
        _source.Play();
    }
}
