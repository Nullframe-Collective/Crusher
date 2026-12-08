using UnityEngine;
using Object = UnityEngine.Object;

namespace Crusher;

internal readonly struct GlowStyle
{
    internal readonly string Key;
    internal readonly Color Color;
    internal readonly Color Edge;
    internal readonly float Tint;
    internal readonly float Flow;
    internal readonly float Pulse;
    internal readonly float Bright;

    internal GlowStyle(string key, Color color, Color edge, float tint, float flow, float pulse, float bright)
    {
        Key = key;
        Color = color;
        Edge = edge;
        Tint = tint;
        Flow = flow;
        Pulse = pulse;
        Bright = bright;
    }

    internal static readonly GlowStyle RedCrit = new("red_crit", new Color(1f, 0.18f, 0.12f), new Color(1f, 0.55f, 0.35f), 0.75f, 0.35f, 6f, 1.6f);
    internal static readonly GlowStyle BlueCrit = new("blue_crit", new Color(0.15f, 0.35f, 1f), new Color(0.5f, 0.75f, 1f), 0.75f, 0.35f, 6f, 1.6f);
    internal static readonly GlowStyle RedMini = new("red_mini", new Color(1f, 0.85f, 0.45f), new Color(1f, 0.95f, 0.75f), 0.55f, 0.3f, 2f, 1.25f);
    internal static readonly GlowStyle BlueMini = new("blue_mini", new Color(0.45f, 0.95f, 0.95f), new Color(0.8f, 1f, 1f), 0.55f, 0.3f, 2f, 1.25f);
    internal static readonly GlowStyle Wrath = new("wrath", new Color(0.9f, 0.05f, 0.08f), new Color(1f, 0.35f, 0.25f), 0.6f, 0.45f, 5f, 1.7f);
}

internal sealed class CrGlow
{
    private static readonly Dictionary<string, Material> Shared = new(StringComparer.Ordinal);
    private static readonly string[] Skip = { "hand", "arm", "invisible", "skin", "body", "muzzle" };

    private readonly Dictionary<IntPtr, (Renderer Renderer, Material[] Original, string Style)> _active = new();
    private readonly HashSet<IntPtr> _plain = new();

    internal void Set(IReadOnlyCollection<Renderer> renderers, GlowStyle? style)
    {
        if (style == null && _active.Count == 0)
        {
            return;
        }

        var wanted = new HashSet<IntPtr>();
        if (style is { } chosen)
        {
            foreach (Renderer renderer in renderers)
            {
                if (!renderer)
                {
                    continue;
                }

                wanted.Add(renderer.Pointer);
                if (_active.TryGetValue(renderer.Pointer, out var entry) && entry.Style == chosen.Key
                    || _plain.Contains(renderer.Pointer))
                {
                    continue;
                }

                Material[] original = entry.Original ?? renderer.sharedMaterials.ToArray();
                var swapped = new Material[original.Length];
                bool any = false;
                for (int i = 0; i < original.Length; i++)
                {
                    Material source = original[i];
                    if (!source || Skip.Any(word => source.name.ToLowerInvariant().Contains(word)))
                    {
                        swapped[i] = source;
                        continue;
                    }

                    swapped[i] = Glow(source, chosen) ?? source;
                    any |= swapped[i] != source;
                }

                if (!any)
                {
                    if (_plain.Count > 256)
                    {
                        _plain.Clear();
                    }

                    _plain.Add(renderer.Pointer);
                    continue;
                }

                renderer.sharedMaterials = swapped;
                _active[renderer.Pointer] = (renderer, original, chosen.Key);
            }
        }

        foreach (IntPtr pointer in _active.Keys.ToList())
        {
            if (wanted.Contains(pointer))
            {
                continue;
            }

            var entry = _active[pointer];
            if (entry.Renderer)
            {
                entry.Renderer.sharedMaterials = entry.Original;
            }

            _active.Remove(pointer);
        }
    }

    internal void Clear() => Set(Array.Empty<Renderer>(), null);

    internal static void Release()
    {
        foreach (Material material in Shared.Values)
        {
            if (material)
            {
                Object.Destroy(material);
            }
        }

        Shared.Clear();
    }

    private static Material Glow(Material source, GlowStyle style)
    {
        string key = source.GetInstanceID() + "/" + style.Key;
        if (Shared.TryGetValue(key, out Material cached) && cached)
        {
            return cached;
        }

        Material template = CrAssets.Material("glow");
        if (!template)
        {
            return null;
        }

        var material = new Material(template) { hideFlags = HideFlags.HideAndDontSave, name = "CrGlow " + style.Key };
        Texture main = source.HasProperty("_MainTex") ? source.mainTexture : null;
        if (main)
        {
            material.SetTexture("_MainTex", main);
            material.SetTextureScale("_MainTex", source.mainTextureScale);
            material.SetTextureOffset("_MainTex", source.mainTextureOffset);
        }

        material.SetColor("_Color", style.Color);
        material.SetColor("_Edge", style.Edge);
        material.SetFloat("_Tint", style.Tint);
        material.SetFloat("_FlowAmount", style.Flow);
        material.SetFloat("_Pulse", style.Pulse);
        material.SetFloat("_Bright", style.Bright);
        Shared[key] = material;
        return material;
    }
}
