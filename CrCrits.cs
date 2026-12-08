using Il2Cpp;
using UnityEngine;
using Random = UnityEngine.Random;
using Object = UnityEngine.Object;

namespace Crusher;

internal sealed class CrCrits
{
    private static readonly string[] SkipNames = { "arm", "hand", "body", "muzzle" };

    private readonly Dictionary<int, CrGlow> _glows = new();
    private readonly Dictionary<int, (AudioSource Source, bool Local, int Level)> _loops = new();
    private readonly Dictionary<IntPtr, Transform> _thirdPerson = new();
    private float _nextBolt;
    private readonly Dictionary<(IntPtr Avatar, bool First), (List<Renderer> Renderers, float Until)> _renderers = new();
    private const float RendererRefresh = 0.5f;

    internal void Update(CrView view)
    {
        var active = new HashSet<int>();
        float now = Time.time;
        if (view.Phase == CrPhase.Playing)
        {
            foreach (CrPlayerState player in view.State.Players)
            {
                if (!player.Participant || !player.Alive || player.Crit == 0)
                {
                    continue;
                }

                PlayerNetworkController avatar = GameAccess.Avatar(player.Id);
                if (!avatar)
                {
                    continue;
                }

                bool local = avatar.IsOwner;
                List<Renderer> third = Cached(avatar, false, now);
                List<Renderer> first = local ? Cached(avatar, true, now) : new List<Renderer>();
                bool outside = !local || (!first.Any(renderer => renderer && renderer.isVisible) && third.Any(renderer => renderer && renderer.isVisible));
                List<Renderer> renderers = local ? first.Concat(third).ToList() : third;
                bool blue = player.Team == CrTeam.B;
                bool full = player.Crit >= 2;
                GlowStyle style = full ? (blue ? GlowStyle.BlueCrit : GlowStyle.RedCrit) : (blue ? GlowStyle.BlueMini : GlowStyle.RedMini);
                Glow(player.Id).Set(renderers, style);
                active.Add(player.Id);
                Loop(player.Id, avatar, local, player.Crit);
                if (full)
                {
                    Electric(avatar, outside ? third : first, !outside, blue ? GlowStyle.BlueCrit.Edge : GlowStyle.RedCrit.Edge, now);
                }
            }
        }

        foreach (int id in _glows.Keys.ToList())
        {
            if (!active.Contains(id))
            {
                _glows[id].Clear();
                _glows.Remove(id);
            }
        }

        foreach (int id in _loops.Keys.ToList())
        {
            if (!active.Contains(id))
            {
                StopLoop(id, view.Phase == CrPhase.Playing);
            }
        }
    }

    // Walking the weapon hierarchy for every critting player every frame was a steady cost during crits; the
    // renderer lists only change when weapons are switched, so they are refreshed twice a second.
    private List<Renderer> Cached(PlayerNetworkController avatar, bool first, float now)
    {
        var key = (avatar.Pointer, first);
        if (_renderers.TryGetValue(key, out var entry) && now < entry.Until && entry.Renderers.All(renderer => renderer))
        {
            return entry.Renderers;
        }

        if (_renderers.Count > 64)
        {
            _renderers.Clear();
        }

        List<Renderer> renderers = first ? FirstPerson(avatar) : ThirdPerson(avatar);
        _renderers[key] = (renderers, now + RendererRefresh);
        return renderers;
    }

    internal void Clear()
    {
        _renderers.Clear();
        foreach (CrGlow glow in _glows.Values)
        {
            glow.Clear();
        }

        _glows.Clear();
        foreach (int id in _loops.Keys.ToList())
        {
            StopLoop(id, false);
        }

        _thirdPerson.Clear();
    }

    private void Electric(PlayerNetworkController avatar, List<Renderer> renderers, bool firstPerson, Color color, float now)
    {
        Renderer source = renderers.FirstOrDefault(renderer => renderer && renderer.isVisible) ?? renderers.FirstOrDefault(renderer => renderer);
        if (!source)
        {
            return;
        }

        Bounds bounds = source.bounds;
        int layer = source.gameObject.layer;
        float scale = firstPerson ? 0.35f : 1f;
        if (now >= _nextBolt)
        {
            _nextBolt = now + Random.Range(0.04f, 0.1f);
            Vector3 a = Inside(bounds);
            Vector3 b = Inside(bounds);
            CrFx.Bolt(a, b, color, Random.Range(0.05f, 0.1f), 0.12f * scale, layer);
            if (Random.value < 0.35f)
            {
                CrFx.Sparks(Inside(bounds), 2, 3f * scale, color, 0.3f, layer, 0.25f * scale);
            }
        }
    }

    private static Vector3 Inside(Bounds bounds) =>
        bounds.center + Vector3.Scale(bounds.extents, new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), Random.Range(-1f, 1f)));

    private CrGlow Glow(int id)
    {
        if (!_glows.TryGetValue(id, out CrGlow glow))
        {
            glow = new CrGlow();
            _glows[id] = glow;
        }

        return glow;
    }

    private void Loop(int id, PlayerNetworkController avatar, bool local, int level)
    {
        if (_loops.TryGetValue(id, out var loop) && loop.Source && loop.Local == local)
        {
            if (loop.Level != level)
            {
                loop.Source.volume = Volume(local, level);
                _loops[id] = (loop.Source, local, level);
                if (level > loop.Level)
                {
                    CrAudio.Play3D("crit_on", avatar.transform.position, local ? 0.7f : 0.9f, 30f);
                }
            }

            return;
        }

        bool fresh = !_loops.ContainsKey(id);
        StopLoop(id, false);
        AudioSource source = CrAudio.Loop("crit_loop", avatar.transform, local ? 0f : 25f, Volume(local, level));
        if (source)
        {
            _loops[id] = (source, local, level);
            if (fresh)
            {
                CrAudio.Play3D("crit_on", avatar.transform.position, local ? 0.7f : 0.9f, 30f);
            }
        }
    }

    private static float Volume(bool local, int level) => (local ? 0.35f : 0.6f) * (level >= 2 ? 1f : 0.6f);

    private void StopLoop(int id, bool off)
    {
        if (_loops.TryGetValue(id, out var loop))
        {
            if (loop.Source)
            {
                Object.Destroy(loop.Source.gameObject);
            }

            _loops.Remove(id);
            if (off && GameAccess.Avatar(id) is { } avatar && GameAccess.Alive(avatar))
            {
                CrAudio.Play3D("crit_off", avatar.transform.position, loop.Local ? 0.7f : 0.9f, 30f);
            }
        }
    }

    internal static List<Renderer> FirstPerson(PlayerNetworkController avatar)
    {
        var list = new List<Renderer>();
        WeaponScript current = GameAccess.Current(avatar);
        if (!current)
        {
            return list;
        }

        foreach (Renderer renderer in current.GetComponentsInChildren<Renderer>())
        {
            string name = renderer.name.ToLowerInvariant();
            if (renderer.enabled && !SkipNames.Any(word => name.Contains(word)))
            {
                list.Add(renderer);
            }
        }

        return list;
    }

    internal List<Renderer> ThirdPerson(PlayerNetworkController avatar)
    {
        var list = new List<Renderer>();
        Transform holder = Holder(avatar);
        if (!holder)
        {
            return list;
        }

        for (int i = 0; i < holder.childCount; i++)
        {
            Transform child = holder.GetChild(i);
            if (!child.gameObject.activeSelf)
            {
                continue;
            }

            foreach (Renderer renderer in child.GetComponentsInChildren<Renderer>())
            {
                if (renderer.enabled && !renderer.name.ToLowerInvariant().Contains("muzzle"))
                {
                    list.Add(renderer);
                }
            }
        }

        return list;
    }

    private Transform Holder(PlayerNetworkController avatar)
    {
        if (_thirdPerson.TryGetValue(avatar.Pointer, out Transform holder) && holder)
        {
            return holder;
        }

        holder = Child(avatar.transform, "ThirdPersonWeapons");
        _thirdPerson[avatar.Pointer] = holder;
        return holder;
    }

    private static Transform Child(Transform root, string name)
    {
        foreach (Transform node in root.GetComponentsInChildren<Transform>(true))
        {
            if (node.name == name)
            {
                return node;
            }
        }

        return null;
    }
}
