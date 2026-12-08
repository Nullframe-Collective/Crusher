using UnityEngine;
using Object = UnityEngine.Object;

namespace Crusher;

internal enum FxMode : byte
{
    Billboard,
    Ground,
    Streak,
    Beam
}

internal static class CrFx
{
    private const int Capacity = 320;

    private sealed class Particle
    {
        public GameObject Body;
        public MeshRenderer Renderer;
        public bool Live;
        public FxMode Mode;
        public Vector3 Position;
        public Vector3 End;
        public Vector3 Velocity;
        public float Gravity;
        public float Drag;
        public float Size;
        public float EndSize;
        public float Age;
        public float Life;
        public float Spin;
        public float Angle;
        public Color Color;
        public Vector4 Frame;
        public Transform Follow;
        public Vector3 Offset;
        public int Layer;
    }

    private static readonly List<Particle> Pool = new();
    private static readonly Dictionary<string, Material> Materials = new(StringComparer.Ordinal);
    private static MaterialPropertyBlock _block;
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int FrameId = Shader.PropertyToID("_MainTex_ST");
    private static GameObject _root;
    private static Mesh _quad;
    private static int _next;

    internal static int Active => Pool.Count(p => p.Live);

    internal static void Emit(string texture, Vector3 position, Vector3 velocity, float size, float endSize, float life, Color color,
        float gravity = 0f, FxMode mode = FxMode.Billboard, bool additive = true, float drag = 0f, int frame = -1, Transform follow = null, Vector3 end = default, int layer = 0)
    {
        Material material = Shared(texture, additive);
        if (!material)
        {
            return;
        }

        Particle particle = Take();
        if (particle == null)
        {
            return;
        }

        particle.Renderer.sharedMaterial = material;
        particle.Mode = mode;
        particle.Position = position;
        particle.End = end;
        particle.Velocity = velocity;
        particle.Gravity = gravity;
        particle.Drag = drag;
        particle.Size = size;
        particle.EndSize = endSize;
        particle.Age = 0f;
        particle.Life = Mathf.Max(0.02f, life);
        particle.Angle = UnityEngine.Random.Range(0f, 360f);
        particle.Spin = mode == FxMode.Billboard ? UnityEngine.Random.Range(-90f, 90f) : 0f;
        particle.Color = color;
        particle.Frame = frame >= 0 ? new Vector4(1f, 0.25f, 0f, frame * 0.25f) : new Vector4(1f, 1f, 0f, 0f);
        particle.Follow = follow;
        Transform parent = follow ? follow : _root.transform;
        if (particle.Body.transform.parent != parent)
        {
            particle.Body.transform.SetParent(parent, false);
        }

        particle.Offset = follow ? follow.InverseTransformPoint(position) : Vector3.zero;
        if (follow)
        {
            particle.Velocity = follow.InverseTransformVector(velocity);
        }

        particle.Live = true;
        if (particle.Layer != layer)
        {
            particle.Layer = layer;
            particle.Body.layer = layer;
        }

        particle.Body.SetActive(true);
    }

    internal static void Burst(string texture, Vector3 position, int count, float speed, float size, float life, Color color, float gravity = 0f, bool additive = true, float spread = 0.2f)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 direction = UnityEngine.Random.onUnitSphere;
            Emit(texture, position + direction * spread, direction * speed * UnityEngine.Random.Range(0.4f, 1f),
                size * UnityEngine.Random.Range(0.6f, 1.2f), size * 0.2f, life * UnityEngine.Random.Range(0.6f, 1.2f), color, gravity, FxMode.Billboard, additive, 1.5f);
        }
    }

    internal static void Sparks(Vector3 position, int count, float speed, Color color, float life = 0.45f, int layer = 0, float size = 0.35f)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 direction = (UnityEngine.Random.onUnitSphere + Vector3.up * 0.4f).normalized;
            Emit("spark", position, direction * speed * UnityEngine.Random.Range(0.5f, 1f), size, size * 0.3f,
                life * UnityEngine.Random.Range(0.6f, 1.2f), color, 9f, FxMode.Streak, true, 1f, -1, null, default, layer);
        }
    }

    internal static void Ring(Vector3 position, float radius, Color color, float life)
    {
        Emit("ring", position + Vector3.up * 0.08f, Vector3.zero, radius * 0.3f, radius * 2f, life, color, 0f, FxMode.Ground);
    }

    internal static void Bolt(Vector3 from, Vector3 to, Color color, float life = 0.09f, float width = 0.18f, int layer = 0)
    {
        Emit("bolt", from, Vector3.zero, width, width, life, color, 0f, FxMode.Beam, true, 0f, UnityEngine.Random.Range(0, 4), null, to, layer);
    }

    internal static void Update()
    {
        Camera camera = GameAccess.ViewCamera();
        if (!camera || Pool.Count == 0)
        {
            return;
        }

        _block ??= new MaterialPropertyBlock();
        Vector3 eye = camera.transform.position;
        Quaternion view = camera.transform.rotation;
        float dt = Time.deltaTime;
        foreach (Particle particle in Pool)
        {
            if (!particle.Live)
            {
                continue;
            }

            particle.Age += dt;
            if (particle.Age >= particle.Life || !particle.Body)
            {
                particle.Live = false;
                if (particle.Body)
                {
                    particle.Body.SetActive(false);
                    if (_root && particle.Body.transform.parent != _root.transform)
                    {
                        particle.Body.transform.SetParent(_root.transform, false);
                    }
                }

                continue;
            }

            float t = particle.Age / particle.Life;
            particle.Velocity += Vector3.down * particle.Gravity * dt;
            particle.Velocity *= Mathf.Max(0f, 1f - particle.Drag * dt);
            particle.Position += particle.Velocity * dt;
            particle.Angle += particle.Spin * dt;
            if (particle.Follow)
            {
                particle.Offset += particle.Velocity * dt;
            }

            Vector3 position = particle.Follow ? particle.Follow.TransformPoint(particle.Offset) : particle.Position;
            float size = Mathf.Lerp(particle.Size, particle.EndSize, t);
            Transform body = particle.Body.transform;
            switch (particle.Mode)
            {
                case FxMode.Ground:
                    body.SetPositionAndRotation(position, Quaternion.Euler(90f, particle.Angle, 0f));
                    body.localScale = Local(body, new Vector3(size, size, 1f));
                    break;
                case FxMode.Streak:
                {
                    Vector3 along = particle.Velocity.sqrMagnitude > 0.01f ? particle.Velocity.normalized : Vector3.up;
                    Vector3 facing = (eye - position).normalized;
                    body.SetPositionAndRotation(position, Quaternion.LookRotation(-facing, along));
                    float length = Mathf.Clamp(particle.Velocity.magnitude * 0.05f, 0.1f, 0.8f);
                    body.localScale = Local(body, new Vector3(size * 0.25f, length, 1f));
                    break;
                }
                case FxMode.Beam:
                {
                    Vector3 delta = particle.End - particle.Position;
                    Vector3 middle = particle.Position + delta * 0.5f;
                    Vector3 facing = (eye - middle).normalized;
                    Vector3 side = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector3.right;
                    Vector3 up = Vector3.Cross(facing, side);
                    up = up.sqrMagnitude > 0.0001f ? up.normalized : Vector3.up;
                    body.SetPositionAndRotation(middle, Quaternion.LookRotation(Vector3.Cross(side, up), up));
                    body.localScale = Local(body, new Vector3(delta.magnitude, size * 1.6f, 1f));
                    break;
                }
                default:
                    body.SetPositionAndRotation(position, view * Quaternion.Euler(0f, 0f, particle.Angle));
                    body.localScale = Local(body, new Vector3(size, size, 1f));
                    break;
            }

            float fade = t < 0.12f ? t / 0.12f : 1f - Mathf.InverseLerp(0.45f, 1f, t);
            Color color = particle.Color;
            color.a *= Mathf.Clamp01(fade);
            _block.Clear();
            _block.SetColor(ColorId, color);
            _block.SetVector(FrameId, particle.Frame);
            particle.Renderer.SetPropertyBlock(_block);
        }
    }

    internal static void Release()
    {
        foreach (Particle particle in Pool)
        {
            if (particle.Body)
            {
                Object.Destroy(particle.Body);
            }
        }

        if (_root)
        {
            Object.Destroy(_root);
        }

        _root = null;
        Pool.Clear();
        foreach (Material material in Materials.Values)
        {
            if (material)
            {
                Object.Destroy(material);
            }
        }

        Materials.Clear();
    }

    private static Particle Take()
    {
        if (!_root)
        {
            Pool.Clear();
            _root = new GameObject("CrusherFx");
            Object.DontDestroyOnLoad(_root);
        }

        if (Pool.Count < Capacity)
        {
            var particle = new Particle();
            Build(particle);
            Pool.Add(particle);
            return particle;
        }

        for (int i = 0; i < Pool.Count; i++)
        {
            Particle candidate = Pool[(_next + i) % Pool.Count];
            if (!candidate.Live || !candidate.Body)
            {
                _next = (_next + i + 1) % Pool.Count;
                if (!candidate.Body)
                {
                    Build(candidate);
                }

                return candidate;
            }
        }

        Particle oldest = Pool[_next];
        _next = (_next + 1) % Pool.Count;
        if (!oldest.Body)
        {
            Build(oldest);
        }

        return oldest;
    }

    private static void Build(Particle particle)
    {
        particle.Live = false;
        particle.Layer = 0;
        particle.Body = new GameObject("CrFx");
        particle.Body.transform.SetParent(_root.transform, false);
        particle.Body.AddComponent<MeshFilter>().sharedMesh = Quad();
        particle.Renderer = particle.Body.AddComponent<MeshRenderer>();
        particle.Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        particle.Renderer.receiveShadows = false;
    }

    private static Vector3 Local(Transform body, Vector3 size)
    {
        Transform parent = body.parent;
        if (!parent || parent == _root.transform)
        {
            return size;
        }

        Vector3 lossy = parent.lossyScale;
        return new Vector3(size.x / Safe(lossy.x), size.y / Safe(lossy.y), size.z / Safe(lossy.z));
    }

    private static float Safe(float value) => Mathf.Abs(value) < 0.0001f ? (value < 0f ? -0.0001f : 0.0001f) : value;

    private static Material Shared(string texture, bool additive)
    {
        string key = texture + (additive ? "+" : "~");
        if (Materials.TryGetValue(key, out Material material) && material)
        {
            return material;
        }

        Material template = CrAssets.Material(additive ? "additive" : "alpha");
        Texture2D image = CrAssets.Fx(texture);
        if (!template || !image)
        {
            return null;
        }

        material = new Material(template) { hideFlags = HideFlags.HideAndDontSave };
        material.mainTexture = image;
        Materials[key] = material;
        return material;
    }

    private static Mesh Quad()
    {
        if (_quad)
        {
            return _quad;
        }

        _quad = new Mesh { name = "CrusherQuad", hideFlags = HideFlags.HideAndDontSave };
        _quad.vertices = new Vector3[] { new(-0.5f, -0.5f, 0f), new(0.5f, -0.5f, 0f), new(-0.5f, 0.5f, 0f), new(0.5f, 0.5f, 0f) };
        _quad.uv = new Vector2[] { new(0f, 0f), new(1f, 0f), new(0f, 1f), new(1f, 1f) };
        _quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        _quad.RecalculateBounds();
        _quad.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
        return _quad;
    }
}
