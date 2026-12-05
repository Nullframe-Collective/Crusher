using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Crusher;

internal static class CrIce
{
    private const float SheetLife = 7f;
    private const float SinkTime = 1.3f;

    private sealed class Crystal
    {
        public GameObject Body;
        public MeshRenderer Renderer;
        public Vector3 Root;
        public Quaternion Rotation;
        public Vector3 Scale;
        public Vector3 Velocity;
        public Vector3 Spin;
        public float Born;
        public float Delay;
        public float Life;
        public bool Chip;
    }

    private sealed class Sheet
    {
        public GameObject Body;
        public MeshRenderer Renderer;
        public float Born;
        public float Size;
    }

    private static readonly List<Crystal> Crystals = new();
    private static readonly List<Sheet> Sheets = new();
    private static GameObject _root;
    private static Mesh _crystal;
    private static Mesh _quad;
    private static Material _sheet;
    private static MaterialPropertyBlock _block;

    internal static void Shatter(Vector3 point, float radius, Transform ignore)
    {
        Material ice = CrAssets.Material("ice");
        if (!ice || !Root())
        {
            return;
        }

        (Vector3 ground, Vector3 normal) = Ground(point, ignore, point);
        float now = Time.time;
        SpawnSheet(ground, normal, radius * 1.5f, now);
        float spin = Random.Range(0f, 360f);
        int ring = 13;
        for (int i = 0; i < ring; i++)
        {
            float angle = (spin + i * 360f / ring + Random.Range(-10f, 10f)) * Mathf.Deg2Rad;
            Vector3 outward = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            float distance = radius * Random.Range(0.18f, 0.4f);
            float height = Random.Range(1.1f, 2.3f) * Mathf.Lerp(1.15f, 0.8f, distance / (radius * 0.4f));
            Spike(point + outward * distance, outward, Random.Range(22f, 42f), height, Random.Range(0.22f, 0.38f), distance / 28f, ignore, ground.y, now);
            int extra = Random.Range(1, 3);
            for (int k = 0; k < extra; k++)
            {
                Vector3 side = Quaternion.Euler(0f, Random.Range(-25f, 25f), 0f) * outward;
                float near = distance + Random.Range(-0.6f, 0.9f);
                Spike(point + side * near + Random.insideUnitSphere.Flat() * 0.35f, side, Random.Range(28f, 55f), height * Random.Range(0.35f, 0.65f), Random.Range(0.12f, 0.22f), near / 28f + 0.03f, ignore, ground.y, now);
            }
        }

        for (int i = 0; i < 9; i++)
        {
            Vector3 outward = Random.insideUnitSphere.Flat().normalized;
            float distance = radius * Random.Range(0.42f, 0.6f);
            Spike(point + outward * distance, outward, Random.Range(35f, 60f), Random.Range(0.35f, 0.75f), Random.Range(0.1f, 0.18f), distance / 28f, ignore, ground.y, now);
        }

        for (int i = 0; i < 22; i++)
        {
            Vector3 direction = (Random.insideUnitSphere.Flat().normalized + Vector3.up * Random.Range(0.8f, 1.8f)).normalized;
            Crystal chip = Make(ground + Vector3.up * 0.3f + Random.insideUnitSphere * 0.6f, Random.rotation, Vector3.one * Random.Range(0.06f, 0.16f), Random.Range(0.9f, 1.5f), 0f, now);
            if (chip == null)
            {
                break;
            }

            chip.Chip = true;
            chip.Velocity = direction * Random.Range(5f, 11f);
            chip.Spin = Random.insideUnitSphere * 720f;
        }
    }

    internal static void Update()
    {
        if (Crystals.Count == 0 && Sheets.Count == 0)
        {
            return;
        }

        _block ??= new MaterialPropertyBlock();
        float now = Time.time;
        float dt = Time.deltaTime;
        for (int i = Crystals.Count - 1; i >= 0; i--)
        {
            Crystal crystal = Crystals[i];
            float age = now - crystal.Born - crystal.Delay;
            if (!crystal.Body || age >= crystal.Life)
            {
                Kill(crystal.Body);
                Crystals.RemoveAt(i);
                continue;
            }

            Transform body = crystal.Body.transform;
            if (age < 0f)
            {
                crystal.Renderer.enabled = false;
                continue;
            }

            crystal.Renderer.enabled = true;
            float fade;
            if (crystal.Chip)
            {
                crystal.Velocity += Vector3.down * 20f * dt;
                crystal.Root += crystal.Velocity * dt;
                crystal.Rotation = Quaternion.Euler(crystal.Spin * dt) * crystal.Rotation;
                body.SetPositionAndRotation(crystal.Root, crystal.Rotation);
                body.localScale = crystal.Scale;
                fade = Mathf.Clamp01((crystal.Life - age) / 0.35f);
            }
            else
            {
                float grow = age < 0.16f ? Overshoot(age / 0.16f) : 1f;
                float sink = Mathf.Clamp01((age - (crystal.Life - SinkTime)) / SinkTime);
                sink = sink * sink;
                Vector3 axis = crystal.Rotation * Vector3.up;
                body.SetPositionAndRotation(crystal.Root - axis * (crystal.Scale.y * 0.95f * sink), crystal.Rotation);
                body.localScale = new Vector3(crystal.Scale.x * Mathf.Min(1f, grow * 1.4f), crystal.Scale.y * grow, crystal.Scale.z * Mathf.Min(1f, grow * 1.4f));
                fade = 1f - sink * 0.6f;
            }

            _block.Clear();
            _block.SetColor("_Rim", new Color(0.9f, 0.97f, 1f, fade));
            crystal.Renderer.SetPropertyBlock(_block);
        }

        for (int i = Sheets.Count - 1; i >= 0; i--)
        {
            Sheet sheet = Sheets[i];
            float age = now - sheet.Born;
            if (!sheet.Body || age >= SheetLife)
            {
                Kill(sheet.Body);
                Sheets.RemoveAt(i);
                continue;
            }

            float spread = age < 0.3f ? 1f - Mathf.Pow(1f - age / 0.3f, 3f) : 1f;
            float size = sheet.Size * Mathf.Lerp(0.35f, 1f, spread);
            sheet.Body.transform.localScale = new Vector3(size, size, 1f);
            float fade = Mathf.Clamp01((SheetLife - age) / 2.2f) * Mathf.Clamp01(age / 0.08f);
            _block.Clear();
            _block.SetColor("_Color", new Color(1f, 1f, 1f, 0.92f * fade));
            sheet.Renderer.SetPropertyBlock(_block);
        }
    }

    internal static void Release()
    {
        if (_root)
        {
            Object.Destroy(_root);
        }

        if (_sheet)
        {
            Object.Destroy(_sheet);
        }

        _root = null;
        _sheet = null;
        Crystals.Clear();
        Sheets.Clear();
    }

    private static void Spike(Vector3 spot, Vector3 outward, float tilt, float height, float width, float delay, Transform ignore, float fallback, float now)
    {
        (Vector3 ground, Vector3 normal) = Ground(spot, ignore, new Vector3(spot.x, fallback, spot.z));
        if (Mathf.Abs(ground.y - fallback) > 2.5f)
        {
            return;
        }

        Vector3 lean = Vector3.Slerp(normal, outward, tilt / 90f).normalized;
        Quaternion rotation = Quaternion.AngleAxis(Random.Range(0f, 360f), lean) * Quaternion.FromToRotation(Vector3.up, lean);
        Make(ground, rotation, new Vector3(width, height, width * Random.Range(0.8f, 1.15f)), Random.Range(4.6f, 6f), delay, now);
    }

    private static Crystal Make(Vector3 position, Quaternion rotation, Vector3 scale, float life, float delay, float now)
    {
        Material ice = CrAssets.Material("ice");
        if (!ice || !Root())
        {
            return null;
        }

        var body = new GameObject("CrIce");
        body.transform.SetParent(_root.transform, false);
        body.transform.SetPositionAndRotation(position, rotation);
        body.transform.localScale = Vector3.zero;
        body.AddComponent<MeshFilter>().sharedMesh = CrystalMesh();
        MeshRenderer renderer = body.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = ice;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.enabled = false;
        var crystal = new Crystal { Body = body, Renderer = renderer, Root = position, Rotation = rotation, Scale = scale, Born = now, Delay = delay, Life = life };
        Crystals.Add(crystal);
        return crystal;
    }

    private static void SpawnSheet(Vector3 ground, Vector3 normal, float size, float now)
    {
        Material material = SheetMaterial();
        if (!material)
        {
            return;
        }

        var body = new GameObject("CrIceSheet");
        body.transform.SetParent(_root.transform, false);
        body.transform.SetPositionAndRotation(ground + normal * 0.04f, Quaternion.FromToRotation(Vector3.forward, normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
        body.transform.localScale = Vector3.zero;
        body.AddComponent<MeshFilter>().sharedMesh = Quad();
        MeshRenderer renderer = body.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        Sheets.Add(new Sheet { Body = body, Renderer = renderer, Born = now, Size = size });
    }

    private static (Vector3 Point, Vector3 Normal) Ground(Vector3 spot, Transform ignore, Vector3 fallback)
    {
        var hits = Physics.RaycastAll(spot + Vector3.up * 1.6f, Vector3.down, 5f, -1, QueryTriggerInteraction.Ignore);
        if (hits != null)
        {
            foreach (RaycastHit hit in hits.OrderBy(found => found.distance))
            {
                Collider collider = hit.collider;
                if (!collider || (ignore && collider.transform.IsChildOf(ignore)) || collider.GetComponentInParent<PlayerNetworkController>())
                {
                    continue;
                }

                return (hit.point, hit.normal.y > 0.5f ? hit.normal : Vector3.up);
            }
        }

        return (fallback, Vector3.up);
    }

    private static float Overshoot(float t)
    {
        t = Mathf.Clamp01(t) - 1f;
        return 1f + t * t * (2.6f * t + 1.6f);
    }

    private static Vector3 Flat(this Vector3 vector) => new(vector.x, 0f, vector.z);

    private static void Kill(GameObject body)
    {
        if (body)
        {
            Object.Destroy(body);
        }
    }

    private static bool Root()
    {
        if (!_root)
        {
            Crystals.Clear();
            Sheets.Clear();
            _root = new GameObject("CrusherIce");
            Object.DontDestroyOnLoad(_root);
        }

        return _root;
    }

    private static Material SheetMaterial()
    {
        if (_sheet)
        {
            return _sheet;
        }

        Material template = CrAssets.Material("alpha");
        Texture2D texture = CrAssets.Fx("ice");
        if (!template || !texture)
        {
            return null;
        }

        _sheet = new Material(template) { hideFlags = HideFlags.HideAndDontSave, mainTexture = texture, renderQueue = 2990 };
        return _sheet;
    }

    private static Mesh CrystalMesh()
    {
        if (_crystal)
        {
            return _crystal;
        }

        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        Vector3 center = new(0f, 0.3f, 0f);
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 middle = (a + b + c) / 3f;
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), middle - center) < 0f)
            {
                (b, c) = (c, b);
            }

            int start = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
        }

        Vector3 Ring(float y, float radius, int index)
        {
            float angle = index * Mathf.PI / 3f;
            return new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
        }

        Vector3 apex = new(0.07f, 1f, 0.04f);
        Vector3 bottom = new(0f, -0.35f, 0f);
        for (int i = 0; i < 6; i++)
        {
            int j = (i + 1) % 6;
            Vector3 a0 = Ring(-0.35f, 1f, i);
            Vector3 a1 = Ring(-0.35f, 1f, j);
            Vector3 b0 = Ring(0.66f, 0.84f, i);
            Vector3 b1 = Ring(0.66f, 0.84f, j);
            Face(a0, a1, b1);
            Face(a0, b1, b0);
            Face(b0, b1, apex);
            Face(a0, a1, bottom);
        }

        _crystal = new Mesh { name = "CrIceCrystal", hideFlags = HideFlags.HideAndDontSave };
        _crystal.vertices = vertices.ToArray();
        _crystal.triangles = triangles.ToArray();
        _crystal.RecalculateNormals();
        _crystal.RecalculateBounds();
        return _crystal;
    }

    private static Mesh Quad()
    {
        if (_quad)
        {
            return _quad;
        }

        _quad = new Mesh { name = "CrIceQuad", hideFlags = HideFlags.HideAndDontSave };
        _quad.vertices = new Vector3[] { new(-0.5f, -0.5f, 0f), new(0.5f, -0.5f, 0f), new(-0.5f, 0.5f, 0f), new(0.5f, 0.5f, 0f) };
        _quad.uv = new Vector2[] { new(0f, 0f), new(1f, 0f), new(0f, 1f), new(1f, 1f) };
        _quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        _quad.RecalculateBounds();
        return _quad;
    }
}
