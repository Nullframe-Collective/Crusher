using System.Text.RegularExpressions;
using Il2Cpp;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Crusher;

internal static class CrDestruction
{
    private const float MinSize = 0.3f;
    private const float MaxSize = 16f;
    private const float ChunkLife = 8f;
    private const int MaxChunks = 320;
    private const float ShardTarget = 20f;
    private const float Budget = 0.004f;
    private const float Shade = 0.62f;
    private const float SliceSize = 4f;
    private const int SliceRegion = 4;
    private const float SliceLimit = 400f;
    private const int SliceVertices = 150000;
    private const float FloorBand = 1.5f;

    private static readonly Color Dust = new(0.62f, 0.6f, 0.56f, 0.6f);
    private static readonly Regex CellName = new(@"^Cell \(\s*(-?[\d.]+),\s*(-?[\d.]+),\s*(-?[\d.]+)\)", RegexOptions.Compiled);
    private static readonly Regex Suffix =new(@"\s*\(\d+\)$", RegexOptions.Compiled);
    private static readonly Regex SkipGroup = new(@"^(Ground|Decals|Killzones|Colision|CollisionsV2|CollisionGround|Foliage|Wal+l?\d*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex SkipName = new(@"Ground|Decal|Kill|Barrier|Collision|Colision|Terrain|Grass|Tree|Spawn|CustardPos|Team[AB]$|ShopPoint|CompoundWall|CrusherDebris|CrusherSlice",RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly List<Piece> Pieces = new();
    private static readonly List<Bounds> Anchors = new();
    private static readonly Dictionary<long, List<int>> Grid = new();
    private static readonly HashSet<IntPtr> Solid = new();
    private static readonly HashSet<IntPtr> Roots = new();
    private static readonly Dictionary<int, float> Floors = new();
    private static readonly List<Chunk> Chunks = new();
    private static readonly List<(Piece Piece, Vector3 Impact, float Power)> Queue = new();
    private static Bounds _region;
    private static CharacterController[] _bodies;
    private static float _bodiesAt;
    private static string _scene;
    private static float _nextSound;
    private static float _holdAt;

    private static readonly List<Merge> Merges = new();
    private static readonly List<Slab> Slabs = new();
    private static readonly List<Object> Built = new();

    private sealed class Piece
    {
        internal MeshRenderer Renderer;
        internal Collider Collider;
        internal Mesh Mesh;
        internal Bounds Bounds;
        internal bool Broken;
        internal bool Large;
        internal Merge Merge;
        internal List<Renderer> Extra;
    }

    private sealed class Merge
    {
        internal readonly List<Renderer> Combined = new();
        internal readonly List<Renderer> Originals = new();
        internal readonly List<LODGroup> Lods = new();
        internal readonly List<Collider> Shells = new();
        internal readonly List<Collider> Inner = new();
        internal readonly List<Piece> Slices = new();
        internal PhysicsMaterial Surface;
        internal Action Build;
        internal Slab Slab;
        internal bool Hard;
        internal bool Open;
        internal Vector3 Center;
    }

    private sealed class Slab
    {
        internal Renderer Renderer;
        internal Collider Collider;
        internal readonly List<Merge> Merges = new();
        internal bool Cooked;
    }

    private struct Corner
    {
        internal float X, Y, Z, WX, WY, WZ, NX, NY, NZ, TX, TY, TZ, TW, U, V, S, T, R, G, B, A;
    }

    private sealed class Bucket
    {
        internal readonly List<Corner> Points = new();
        internal readonly SortedDictionary<int, List<int>> Groups = new();
        internal float MinX = float.MaxValue, MinY = float.MaxValue, MinZ = float.MaxValue, MaxX = float.MinValue, MaxY = float.MinValue, MaxZ = float.MinValue;

        internal void Add(List<Corner> polygon, int group)
        {
            if (!Groups.TryGetValue(group, out List<int> list))
            {
                Groups[group] = list = new List<int>();
            }

            int start = Points.Count;
            foreach (Corner point in polygon)
            {
                Points.Add(point);
                MinX = Math.Min(MinX, point.WX);
                MinY = Math.Min(MinY, point.WY);
                MinZ = Math.Min(MinZ, point.WZ);
                MaxX = Math.Max(MaxX, point.WX);
                MaxY = Math.Max(MaxY, point.WY);
                MaxZ = Math.Max(MaxZ, point.WZ);
            }

            for (int k = 1; k < polygon.Count - 1; k++)
            {
                list.Add(start);
                list.Add(start + k);
                list.Add(start + k + 1);
            }
        }
    }

    private sealed class Chunk
    {
        internal GameObject Body;
        internal Mesh Mesh;
        internal float Dies;
    }

    internal static bool IsBroken(int id) => Get(id)?.Broken == true;

    internal static IEnumerable<int> Broken() => Pieces.Select((piece, id) => (piece, id)).Where(entry => entry.piece.Broken).Select(entry => entry.id);

    internal static bool Valid(int id) => Get(id) != null;

    internal static Vector3 Center(int id) => Get(id) is { } piece ? piece.Bounds.center : Vector3.zero;

    internal static void Prepare() => Scan();

    internal static List<int> Near(Vector3 center, float radius, int max)
    {
        Scan();
        float limit = radius * radius;
        var found = new List<(int Id, float Distance)>();
        for (int id = 0; id < Pieces.Count; id++)
        {
            Piece piece = Pieces[id];
            if (piece.Broken || (!piece.Renderer && piece.Merge?.Build == null))
            {
                continue;
            }

            float distance = piece.Bounds.SqrDistance(center);
            if (distance <= limit)
            {
                found.Add((id, distance));
            }
        }

        return found.OrderBy(entry => entry.Distance).Select(entry => entry.Id).Take(max).ToList();
    }

    internal static void Break(int id, Vector3 impact, float power, bool effects)
    {
        Piece piece = Get(id);
        if (piece == null || piece.Broken)
        {
            return;
        }

        Uncombine(piece.Merge);
        piece.Broken = true;
        if (!piece.Renderer)
        {
            return;
        }

        Extras(piece, false);
        if (piece.Collider)
        {
            piece.Collider.enabled = false;
        }

        if (effects)
        {
            Queue.Add((piece, impact, power));
            return;
        }

        piece.Renderer.enabled = false;
    }

    private static void Uncombine(Merge cell)
    {
        if (cell == null || cell.Open)
        {
            return;
        }

        cell.Open = true;
        if (cell.Slab is { Cooked: false } slab)
        {
            Cook(slab);
        }

        if (cell.Build is { } build)
        {
            cell.Build = null;
            build();
        }

        foreach (Renderer renderer in cell.Combined)
        {
            if (renderer)
            {
                renderer.enabled = false;
            }
        }

        foreach (LODGroup group in cell.Lods)
        {
            if (group)
            {
                group.enabled = true;
            }
        }

        foreach (Renderer renderer in cell.Originals)
        {
            if (renderer)
            {
                renderer.enabled = true;
            }
        }

        foreach (Collider shell in cell.Shells)
        {
            if (shell)
            {
                shell.enabled = false;
            }
        }

        foreach (Collider inner in cell.Inner)
        {
            if (inner)
            {
                inner.enabled = true;
            }
        }

        foreach (Piece slice in cell.Slices)
        {
            if (!slice.Collider && cell.Hard && slice.Renderer)
            {
                MeshCollider collider = slice.Renderer.gameObject.AddComponent<MeshCollider>();
                collider.sharedMaterial = cell.Surface;
                collider.sharedMesh = slice.Mesh;
                slice.Collider = collider;
                Solid.Add(collider.Pointer);
            }

            if (slice.Collider)
            {
                slice.Collider.enabled = !slice.Broken;
            }
        }
    }

    private static void Cook(Slab slab)
    {
        slab.Cooked = true;
        foreach (Merge merge in slab.Merges)
        {
            foreach (Renderer renderer in merge.Combined)
            {
                if (!renderer || renderer.GetComponent<MeshFilter>() is not { } filter || !filter)
                {
                    continue;
                }

                MeshCollider shell = renderer.gameObject.AddComponent<MeshCollider>();
                shell.sharedMaterial = merge.Surface;
                shell.sharedMesh = filter.sharedMesh;
                shell.enabled = !merge.Open;
                merge.Shells.Add(shell);
                Solid.Add(shell.Pointer);
            }
        }

        if (slab.Collider)
        {
            slab.Collider.enabled = false;
        }
    }

    private static void Recombine(Merge cell)
    {
        if (!cell.Open)
        {
            return;
        }

        cell.Open = false;
        foreach (Renderer renderer in cell.Originals)
        {
            if (renderer)
            {
                renderer.enabled = false;
            }
        }

        foreach (LODGroup group in cell.Lods)
        {
            if (group)
            {
                group.enabled = false;
            }
        }

        foreach (Renderer renderer in cell.Combined)
        {
            if (renderer)
            {
                renderer.enabled = true;
            }
        }

        foreach (Collider inner in cell.Inner)
        {
            if (inner)
            {
                inner.enabled = false;
            }
        }

        foreach (Piece slice in cell.Slices)
        {
            if (slice.Collider)
            {
                slice.Collider.enabled = false;
            }
        }

        foreach (Collider shell in cell.Shells)
        {
            if (shell)
            {
                shell.enabled = true;
            }
        }
    }

    private static void Extras(Piece piece, bool visible)
    {
        if (piece.Extra == null)
        {
            return;
        }

        foreach (Renderer renderer in piece.Extra)
        {
            if (renderer && renderer.enabled != visible)
            {
                renderer.enabled = visible;
            }
        }
    }

    private static void Crumble(Piece piece, Vector3 impact, float power)
    {
        if (!piece.Broken || !piece.Renderer || !piece.Renderer.enabled)
        {
            return;
        }

        Bounds bounds = piece.Bounds;
        try
        {
            Shatter(piece, impact, power);
        }
        catch (Exception exception)
        {
            MelonLoader.MelonLogger.Warning("Crusher shatter " + piece.Renderer.name + ": " + exception.Message);
        }

        piece.Renderer.enabled = false;

        CrFx.Burst("smoke", bounds.center, 8, 2.5f, Mathf.Clamp(bounds.extents.magnitude * 0.7f, 1.2f, 4f), 1.8f, Dust, -0.4f, false, bounds.extents.magnitude * 0.4f);
        if (Time.time >= _nextSound)
        {
            _nextSound = Time.time + 0.08f;
            CrAudio.Play3D("charge_hit", bounds.center, 1f, 70f, Random.Range(0.5f, 0.65f));
            CrAudio.Play3D("stomp", bounds.center, 0.8f, 60f, Random.Range(0.6f, 0.75f));
        }
    }

    internal static void Sync(ICollection<int> broken, Func<int, bool> keep)
    {
        if (broken == null)
        {
            return;
        }

        if (broken.Count > 0)
        {
            Scan();
        }

        for (int id = 0; id < Pieces.Count; id++)
        {
            bool wanted = broken.Contains(id);
            if (Pieces[id].Broken && !wanted && !keep(id))
            {
                Restore(id);
            }
            else if (!Pieces[id].Broken && wanted)
            {
                Break(id, Vector3.zero, 0f, false);
            }
        }
    }

    internal static void Update()
    {
        if (Queue.Count > 0)
        {
            float start = Time.realtimeSinceStartup;
            int done = 0;
            while (done < Queue.Count && (done == 0 || Time.realtimeSinceStartup - start < Budget))
            {
                (Piece piece, Vector3 impact, float power) = Queue[done++];
                Crumble(piece, impact, power);
            }

            Queue.RemoveRange(0, done);
        }

        Hold();
        if (Chunks.Count == 0)
        {
            return;
        }

        float now = Time.time;
        for (int i = Chunks.Count - 1; i >= 0; i--)
        {
            Chunk chunk = Chunks[i];
            if (!chunk.Body || now >= chunk.Dies)
            {
                Kill(chunk);
                Chunks.RemoveAt(i);
                continue;
            }

            float left = chunk.Dies - now;
            if (left < 0.7f)
            {
                chunk.Body.transform.localScale = Vector3.one * Mathf.Max(0.01f, left / 0.7f);
            }
        }

        while (Chunks.Count > MaxChunks)
        {
            Kill(Chunks[0]);
            Chunks.RemoveAt(0);
        }
    }

    private static void Hold()
    {
        if (Pieces.Count == 0 || Time.unscaledTime < _holdAt)
        {
            return;
        }

        _holdAt = Time.unscaledTime + 0.2f;
        HashSet<Piece> pending = Queue.Count > 0 ? new HashSet<Piece>(Queue.Select(entry => entry.Piece)) : null;
        foreach (Piece piece in Pieces)
        {
            if (!piece.Broken || pending?.Contains(piece) == true)
            {
                continue;
            }

            if (piece.Renderer && piece.Renderer.enabled)
            {
                piece.Renderer.enabled = false;
            }

            Extras(piece, false);
            if (piece.Collider && piece.Collider.enabled)
            {
                piece.Collider.enabled = false;
            }
        }
    }

    internal static void Release()
    {
        for (int id = 0; id < Pieces.Count; id++)
        {
            Restore(id);
        }

        foreach (Merge merge in Merges)
        {
            Recombine(merge);
        }

        Unslice();
        foreach (Chunk chunk in Chunks)
        {
            Kill(chunk);
        }

        Chunks.Clear();
        Clear();
        _scene = null;
    }

    private static void Unslice()
    {
        foreach (Slab slab in Slabs)
        {
            if (slab.Renderer)
            {
                slab.Renderer.enabled = true;
            }

            if (slab.Collider)
            {
                slab.Collider.enabled = true;
            }
        }

        foreach (Object item in Built)
        {
            if (item)
            {
                Object.Destroy(item);
            }
        }

        Slabs.Clear();
        Built.Clear();
    }

    internal static List<int> Unsupported(IEnumerable<int> fallen, ICollection<int> broken)
    {
        Scan();
        var gone = new HashSet<int>(fallen);
        var result = new List<int>();
        var checkedIds = new HashSet<int>();
        foreach (int below in gone)
        {
            if (Get(below) is not { } basis)
            {
                continue;
            }

            foreach (int id in Around(basis.Bounds))
            {
                if (id < 0 || gone.Contains(id) || broken.Contains(id) || !checkedIds.Add(id))
                {
                    continue;
                }

                Bounds top = Pieces[id].Bounds;
                if (Pieces[id].Broken || top.min.y <= basis.Bounds.min.y + Mathf.Min(0.3f, basis.Bounds.size.y * 0.5f) || top.min.y > basis.Bounds.max.y + 0.3f || !Overlap(top, basis.Bounds))
                {
                    continue;
                }

                if (!Supported(id, top, gone, broken))
                {
                    result.Add(id);
                }
            }
        }

        return result;
    }

    private static bool Supported(int id, Bounds top, HashSet<int> gone, ICollection<int> broken)
    {
        foreach (int other in Around(top))
        {
            if (other == id || (other >= 0 && (gone.Contains(other) || broken.Contains(other) || Pieces[other].Broken)))
            {
                continue;
            }

            Bounds below = other >= 0 ? Pieces[other].Bounds : Anchors[-other - 1];
            if (below.min.y < top.min.y - Mathf.Min(0.1f, below.size.y * 0.5f) && below.max.y >= top.min.y - 0.3f && Overlap(top, below))
            {
                return true;
            }
        }

        if (!Floors.TryGetValue(id, out float floor))
        {
            floor = Floor(top);
            Floors[id] = floor;
        }

        return floor >= top.min.y - 0.4f;
    }

    private static float Floor(Bounds bounds)
    {
        Vector3 start = new(bounds.center.x, bounds.min.y + 0.05f, bounds.center.z);
        RaycastHit[] hits = Physics.RaycastAll(start, Vector3.down, 200f, -1, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;
        float lowest = float.PositiveInfinity;
        foreach (RaycastHit hit in hits)
        {
            if (!Static(hit.collider) || Solid.Contains(hit.collider.Pointer))
            {
                continue;
            }

            lowest = Mathf.Min(lowest, hit.point.y);
            if (hit.collider.GetComponent<Renderer>() && hit.point.y > best)
            {
                best = hit.point.y;
            }
        }

        return lowest < float.PositiveInfinity ? Mathf.Max(best, lowest) : best;
    }

    private static bool Overlap(Bounds a, Bounds b) =>
        a.min.x < b.max.x - 0.05f && b.min.x < a.max.x - 0.05f && a.min.z < b.max.z - 0.05f && b.min.z < a.max.z - 0.05f;

    private static IEnumerable<int> Around(Bounds bounds)
    {
        var seen = new HashSet<int>();
        int x0 = Mathf.FloorToInt(bounds.min.x / 8f);
        int x1 = Mathf.FloorToInt(bounds.max.x / 8f);
        int z0 = Mathf.FloorToInt(bounds.min.z / 8f);
        int z1 = Mathf.FloorToInt(bounds.max.z / 8f);
        for (int x = x0; x <= x1; x++)
        {
            for (int z = z0; z <= z1; z++)
            {
                if (Grid.TryGetValue(Cell(x, z), out List<int> list))
                {
                    foreach (int id in list)
                    {
                        if (seen.Add(id))
                        {
                            yield return id;
                        }
                    }
                }
            }
        }
    }

    private static long Cell(int x, int z) => ((long)x << 32) ^ (uint)z;

    private static void Index(Bounds bounds, int id)
    {
        int x0 = Mathf.FloorToInt(bounds.min.x / 8f);
        int x1 = Mathf.FloorToInt(bounds.max.x / 8f);
        int z0 = Mathf.FloorToInt(bounds.min.z / 8f);
        int z1 = Mathf.FloorToInt(bounds.max.z / 8f);
        for (int x = x0; x <= x1; x++)
        {
            for (int z = z0; z <= z1; z++)
            {
                long key = Cell(x, z);
                if (!Grid.TryGetValue(key, out List<int> list))
                {
                    Grid[key] = list = new List<int>();
                }

                list.Add(id);
            }
        }
    }

    private static bool Static(Collider collider) =>
        collider && !collider.attachedRigidbody && !collider.TryCast<CharacterController>() && Roots.Contains(collider.transform.root.gameObject.Pointer);

    private static bool Edge(Bounds bounds)
    {
        Vector3 side = bounds.size.x <= bounds.size.z ? Vector3.right : Vector3.forward;
        float reach = bounds.size.x <= bounds.size.z ? bounds.extents.x : bounds.extents.z;
        foreach (Vector3 direction in new[] { side, -side })
        {
            Vector3 origin = bounds.center + direction * (reach + 0.15f);
            Vector3 ray = (direction + Vector3.down * 0.35f).normalized;
            RaycastHit[] hits = Physics.RaycastAll(origin, ray, 200f, -1, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            Vector3 point = Vector3.zero;
            foreach (RaycastHit hit in hits)
            {
                if (Static(hit.collider) && hit.distance < nearest)
                {
                    nearest = hit.distance;
                    point = hit.point;
                }
            }

            if (nearest == float.MaxValue || point.x < _region.min.x - 1f || point.x > _region.max.x + 1f || point.z < _region.min.z - 1f || point.z > _region.max.z + 1f)
            {
                return true;
            }
        }

        return false;
    }

    private static void Clear()
    {
        Queue.Clear();
        Pieces.Clear();
        Anchors.Clear();
        Grid.Clear();
        Solid.Clear();
        Roots.Clear();
        Floors.Clear();
        Merges.Clear();
    }

    private static void Restore(int id)
    {
        Piece piece = Get(id);
        if (piece == null || !piece.Broken)
        {
            return;
        }

        piece.Broken = false;
        if (piece.Collider && (piece.Merge == null || piece.Merge.Open || piece.Merge.Shells.Count == 0))
        {
            piece.Collider.enabled = true;
        }

        if (piece.Merge is { Open: false })
        {
            return;
        }

        if (piece.Renderer)
        {
            piece.Renderer.enabled = true;
        }

        Extras(piece, true);
    }

    private static Piece Get(int id)
    {
        Scan();
        return id >= 0 && id < Pieces.Count ? Pieces[id] : null;
    }

    private static void Scan()
    {
        Scene scene = SceneManager.GetActiveScene();
        string key = scene.name + "#" + scene.handle;
        if (_scene == key)
        {
            return;
        }

        foreach (Chunk chunk in Chunks)
        {
            Kill(chunk);
        }

        Chunks.Clear();
        Unslice();
        Clear();
        _scene = key;
        var library = new Dictionary<string, List<Mesh>>(StringComparer.Ordinal);
        foreach (Mesh mesh in Resources.FindObjectsOfTypeAll<Mesh>())
        {
            if (mesh && mesh.isReadable)
            {
                if (!library.TryGetValue(mesh.name, out List<Mesh> list))
                {
                    library[mesh.name] = list = new List<Mesh>();
                }

                list.Add(mesh);
            }
        }

        var found = new List<(string Path, Piece Piece)>();
        GameObject[] roots = scene.GetRootGameObjects();
        bool ground = false;
        _region = new Bounds();
        Dictionary<IntPtr, Merge> hidden = Combined(roots);
        var levels = new Dictionary<IntPtr, (int Level, List<Renderer> Far)>();
        for (int r = 0; r < roots.Length; r++)
        {
            GameObject root = roots[r];
            if (!Owned(root))
            {
                continue;
            }

            Roots.Add(root.Pointer);
            if (root.name.StartsWith("MeshCombine", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer)
                {
                    continue;
                }

                if (Within(renderer.transform, "Ground"))
                {
                    if (!ground)
                    {
                        _region = renderer.bounds;
                        ground = true;
                    }
                    else
                    {
                        _region.Encapsulate(renderer.bounds);
                    }
                }

                if (Candidate(renderer, library, hidden, levels) is { } piece)
                {
                    found.Add((Key(renderer.transform, r), piece));
                }
            }
        }

        var terrains = new List<Terrain>();
        foreach (Object item in Object.FindObjectsOfType(Il2CppInterop.Runtime.Il2CppType.Of<Terrain>()))
        {
            Terrain terrain = item.TryCast<Terrain>();
            if (!terrain || !terrain.enabled || !terrain.terrainData || terrain.gameObject.scene.handle != scene.handle)
            {
                continue;
            }

            terrains.Add(terrain);
            Vector3 size = terrain.terrainData.size;
            var area = new Bounds(terrain.transform.position + size * 0.5f, size);
            if (ground)
            {
                _region.Encapsulate(area);
            }
            else
            {
                _region = area;
                ground = true;
            }
        }

        var sliced = new List<(string Path, Piece Piece)>();
        foreach ((string path, Piece source) in found.Where(entry => entry.Piece.Large).OrderBy(entry => entry.Path, StringComparer.Ordinal).ToList())
        {
            try
            {
                Slice(source, path, terrains, sliced);
            }
            catch (Exception exception)
            {
                MelonLoader.MelonLogger.Warning("Crusher slice " + source.Renderer.name + ": " + exception.Message);
            }
        }

        found.RemoveAll(entry => entry.Piece.Large);
        found.AddRange(sliced);
        if (!ground && found.Count > 0)
        {
            _region = found[0].Piece.Bounds;
            foreach ((string _, Piece piece) in found)
            {
                _region.Encapsulate(piece.Bounds);
            }
        }

        foreach ((string _, Piece piece) in found)
        {
            if (piece.Collider)
            {
                Solid.Add(piece.Collider.Pointer);
            }
        }

        foreach ((string _, Piece piece) in found.OrderBy(entry => entry.Path, StringComparer.Ordinal))
        {
            if ((piece.Merge is not { Hard: true } || Border(piece.Bounds)) && Edge(piece.Bounds))
            {
                Anchors.Add(piece.Bounds);
                Index(piece.Bounds, -Anchors.Count);
                continue;
            }

            Index(piece.Bounds, Pieces.Count);
            Pieces.Add(piece);
        }
    }

    private static void Slice(Piece source, string path, List<Terrain> terrains, List<(string Path, Piece Piece)> found)
    {
        Mesh mesh = source.Mesh;
        MeshRenderer origin = source.Renderer;
        MeshCollider shell = source.Collider.TryCast<MeshCollider>();
        Matrix4x4 matrix = origin.transform.localToWorldMatrix;
        float m00 = matrix.m00, m01 = matrix.m01, m02 = matrix.m02, m03 = matrix.m03;
        float m10 = matrix.m10, m11 = matrix.m11, m12 = matrix.m12, m13 = matrix.m13;
        float m20 = matrix.m20, m21 = matrix.m21, m22 = matrix.m22, m23 = matrix.m23;
        Vector3[] vertices = mesh.vertices;
        Vector3[] normals = mesh.normals;
        Vector4[] tangents = mesh.tangents;
        Vector2[] uvs = mesh.uv;
        Vector2[] lights = mesh.uv2;
        Color[] colors = mesh.colors;
        int count = vertices.Length;
        var channels = (Normals: normals.Length == count, Tangents: tangents.Length == count, Uv: uvs.Length == count, Uv2: lights.Length == count, Colors: colors.Length == count);
        var points = new Corner[count];
        for (int i = 0; i < count; i++)
        {
            Vector3 v = vertices[i];
            var point = new Corner { X = v.x, Y = v.y, Z = v.z, WX = m00 * v.x + m01 * v.y + m02 * v.z + m03, WY = m10 * v.x + m11 * v.y + m12 * v.z + m13, WZ = m20 * v.x + m21 * v.y + m22 * v.z + m23, R = 1f, G = 1f, B = 1f, A = 1f };
            if (channels.Normals)
            {
                point.NX = normals[i].x;
                point.NY = normals[i].y;
                point.NZ = normals[i].z;
            }

            if (channels.Tangents)
            {
                point.TX = tangents[i].x;
                point.TY = tangents[i].y;
                point.TZ = tangents[i].z;
                point.TW = tangents[i].w;
            }

            if (channels.Uv)
            {
                point.U = uvs[i].x;
                point.V = uvs[i].y;
            }

            if (channels.Uv2)
            {
                point.S = lights[i].x;
                point.T = lights[i].y;
            }

            if (channels.Colors)
            {
                point.R = colors[i].r;
                point.G = colors[i].g;
                point.B = colors[i].b;
                point.A = colors[i].a;
            }

            points[i] = point;
        }

        var grounds = new List<(Terrain Terrain, float MinX, float MinZ, float MaxX, float MaxZ, float Y)>();
        foreach (Terrain terrain in terrains)
        {
            Vector3 position = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            grounds.Add((terrain, position.x, position.z, position.x + size.x, position.z + size.z, position.y));
        }

        float bottom = source.Bounds.min.y;
        var chunks = new Dictionary<long, Bucket>();
        var floors = new Dictionary<long, Bucket>();
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            int[] triangles = mesh.GetTriangles(s);
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                Corner a = points[triangles[i]];
                Corner b = points[triangles[i + 1]];
                Corner c = points[triangles[i + 2]];
                float ex = b.WX - a.WX, ey = b.WY - a.WY, ez = b.WZ - a.WZ;
                float fx = c.WX - a.WX, fy = c.WY - a.WY, fz = c.WZ - a.WZ;
                float nx = ey * fz - ez * fy, ny = ez * fx - ex * fz, nz = ex * fy - ey * fx;
                float length = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (length < 1e-8f)
                {
                    continue;
                }

                float cx = (a.WX + b.WX + c.WX) / 3f, cy = (a.WY + b.WY + c.WY) / 3f, cz = (a.WZ + b.WZ + c.WZ) / 3f;
                if (ny > 0.7f * length && (cy < bottom + FloorBand || cy - Height(grounds, cx, cz) < FloorBand))
                {
                    long region = Pack(Div(Step(cx), SliceRegion), Div(Step(cy), SliceRegion), Div(Step(cz), SliceRegion));
                    if (!floors.TryGetValue(region, out Bucket flat))
                    {
                        floors[region] = flat = new Bucket();
                    }

                    flat.Add(new List<Corner> { a, b, c }, s);
                    continue;
                }

                foreach ((int kx, List<Corner> px) in Cut(new List<Corner> { a, b, c }, 0))
                {
                    foreach ((int ky, List<Corner> py) in Cut(px, 1))
                    {
                        foreach ((int kz, List<Corner> pz) in Cut(py, 2))
                        {
                            long key = Pack(kx, ky, kz);
                            if (!chunks.TryGetValue(key, out Bucket bucket))
                            {
                                chunks[key] = bucket = new Bucket();
                            }

                            bucket.Add(pz, s);
                        }
                    }
                }
            }
        }

        if (chunks.Count == 0)
        {
            return;
        }

        var regions = new SortedDictionary<long, List<long>>();
        foreach (long key in chunks.Keys)
        {
            (int x, int y, int z) = Unpack(key);
            long region = Pack(Div(x, SliceRegion), Div(y, SliceRegion), Div(z, SliceRegion));
            if (!regions.TryGetValue(region, out List<long> list))
            {
                regions[region] = list = new List<long>();
            }

            list.Add(key);
        }

        foreach (long region in floors.Keys)
        {
            if (!regions.ContainsKey(region))
            {
                regions[region] = new List<long>();
            }
        }

        Material[] materials = origin.sharedMaterials;
        var slab = new Slab { Renderer = origin, Collider = source.Collider };
        foreach ((long region, List<long> keys) in regions)
        {
            keys.Sort();
            floors.TryGetValue(region, out Bucket floor);
            var all = keys.Select(key => chunks[key]).ToList();
            if (floor != null)
            {
                all.Add(floor);
            }

            (int rx, int ry, int rz) = Unpack(region);
            float span = SliceSize * SliceRegion;
            var merge = new Merge { Hard = true, Slab = slab, Surface = shell.sharedMaterial, Center = new Vector3((rx + 0.5f) * span, (ry + 0.5f) * span, (rz + 0.5f) * span) };
            Merges.Add(merge);
            slab.Merges.Add(merge);
            (MeshRenderer whole, Mesh _) = Make(origin, all, materials, channels, true);
            merge.Combined.Add(whole);
            var parts = new List<(Piece Piece, Bucket Bucket)>();
            foreach (long key in keys)
            {
                Bucket bucket = chunks[key];
                var bounds = new Bounds();
                bounds.SetMinMax(new Vector3(bucket.MinX, bucket.MinY, bucket.MinZ), new Vector3(bucket.MaxX, bucket.MaxY, bucket.MaxZ));
                var piece = new Piece { Bounds = bounds, Merge = merge };
                merge.Slices.Add(piece);
                parts.Add((piece, bucket));
                found.Add((path + "/" + key.ToString("D20"), piece));
            }

            PhysicsMaterial surface = shell.sharedMaterial;
            merge.Build = () =>
            {
                if (!origin)
                {
                    return;
                }

                if (floor != null)
                {
                    (MeshRenderer flat, Mesh flatMesh) = Make(origin, new List<Bucket> { floor }, materials, channels, false);
                    merge.Originals.Add(flat);
                    MeshCollider inner = flat.gameObject.AddComponent<MeshCollider>();
                    inner.enabled = false;
                    inner.sharedMaterial = surface;
                    inner.sharedMesh = flatMesh;
                    merge.Inner.Add(inner);
                }

                foreach ((Piece piece, Bucket bucket) in parts)
                {
                    (MeshRenderer part, Mesh partMesh) = Make(origin, new List<Bucket> { bucket }, materials, channels, false);
                    merge.Originals.Add(part);
                    piece.Renderer = part;
                    piece.Mesh = partMesh;
                }
            };
        }

        origin.enabled = false;
        Solid.Add(source.Collider.Pointer);
        Slabs.Add(slab);
    }

    private static (MeshRenderer Renderer, Mesh Mesh) Make(MeshRenderer origin, List<Bucket> buckets, Material[] materials,
        (bool Normals, bool Tangents, bool Uv, bool Uv2, bool Colors) channels, bool visible)
    {
        int count = buckets.Sum(bucket => bucket.Points.Count);
        var positions = new Vector3[count];
        var normals = channels.Normals ? new Vector3[count] : null;
        var tangents = channels.Tangents ? new Vector4[count] : null;
        var uvs = channels.Uv ? new Vector2[count] : null;
        var lights = channels.Uv2 ? new Vector2[count] : null;
        var colors = channels.Colors ? new Color[count] : null;
        var groups = new SortedDictionary<int, List<int>>();
        int offset = 0;
        foreach (Bucket bucket in buckets)
        {
            for (int i = 0; i < bucket.Points.Count; i++)
            {
                Corner point = bucket.Points[i];
                int at = offset + i;
                Vector3 position = default;
                position.x = point.X;
                position.y = point.Y;
                position.z = point.Z;
                positions[at] = position;
                if (normals != null)
                {
                    Vector3 normal = default;
                    normal.x = point.NX;
                    normal.y = point.NY;
                    normal.z = point.NZ;
                    normals[at] = normal;
                }

                if (tangents != null)
                {
                    Vector4 tangent = default;
                    tangent.x = point.TX;
                    tangent.y = point.TY;
                    tangent.z = point.TZ;
                    tangent.w = point.TW;
                    tangents[at] = tangent;
                }

                if (uvs != null)
                {
                    Vector2 uv = default;
                    uv.x = point.U;
                    uv.y = point.V;
                    uvs[at] = uv;
                }

                if (lights != null)
                {
                    Vector2 light = default;
                    light.x = point.S;
                    light.y = point.T;
                    lights[at] = light;
                }

                if (colors != null)
                {
                    Color color = default;
                    color.r = point.R;
                    color.g = point.G;
                    color.b = point.B;
                    color.a = point.A;
                    colors[at] = color;
                }
            }

            foreach ((int group, List<int> indices) in bucket.Groups)
            {
                if (!groups.TryGetValue(group, out List<int> list))
                {
                    groups[group] = list = new List<int>();
                }

                foreach (int index in indices)
                {
                    list.Add(index + offset);
                }
            }

            offset += bucket.Points.Count;
        }

        var mesh = new Mesh { name = "CrusherSlice" };
        if (count > 65000)
        {
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        }

        mesh.vertices = positions;
        if (normals != null)
        {
            mesh.normals = normals;
        }

        if (tangents != null)
        {
            mesh.tangents = tangents;
        }

        if (uvs != null)
        {
            mesh.uv = uvs;
        }

        if (lights != null)
        {
            mesh.uv2 = lights;
        }

        if (colors != null)
        {
            mesh.colors = colors;
        }

        mesh.subMeshCount = groups.Count;
        int sub = 0;
        foreach (List<int> indices in groups.Values)
        {
            mesh.SetTriangles(indices.ToArray(), sub++);
        }

        mesh.RecalculateBounds();
        if (normals == null)
        {
            mesh.RecalculateNormals();
        }

        var body = new GameObject("CrusherSlice");
        body.layer = origin.gameObject.layer;
        body.transform.SetParent(origin.transform, false);
        body.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = body.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = groups.Keys.Select(group => materials.Length > 0 ? materials[Math.Min(group, materials.Length - 1)] : null).ToArray();
        renderer.shadowCastingMode = origin.shadowCastingMode;
        renderer.receiveShadows = origin.receiveShadows;
        renderer.lightProbeUsage = origin.lightProbeUsage;
        renderer.reflectionProbeUsage = origin.reflectionProbeUsage;
        renderer.lightmapIndex = origin.lightmapIndex;
        renderer.lightmapScaleOffset = origin.lightmapScaleOffset;
        renderer.realtimeLightmapIndex = origin.realtimeLightmapIndex;
        renderer.realtimeLightmapScaleOffset = origin.realtimeLightmapScaleOffset;
        renderer.enabled = visible;
        Built.Add(body);
        Built.Add(mesh);
        return (renderer, mesh);
    }

    private static IEnumerable<(int Index, List<Corner> Polygon)> Cut(List<Corner> polygon, int axis)
    {
        float min = float.MaxValue;
        float max = float.MinValue;
        foreach (Corner point in polygon)
        {
            float value = Along(point, axis);
            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }

        int first = Step(min);
        int last = Step(max);
        if (last > first && last * SliceSize >= max)
        {
            last--;
        }

        if (first == last)
        {
            yield return (first, polygon);
            yield break;
        }

        for (int k = first; k <= last; k++)
        {
            List<Corner> part = Clip(Clip(polygon, axis, k * SliceSize, true), axis, (k + 1) * SliceSize, false);
            if (part.Count >= 3)
            {
                yield return (k, part);
            }
        }
    }

    private static List<Corner> Clip(List<Corner> polygon, int axis, float bound, bool above)
    {
        var result = new List<Corner>(polygon.Count + 2);
        for (int i = 0; i < polygon.Count; i++)
        {
            Corner a = polygon[i];
            Corner b = polygon[(i + 1) % polygon.Count];
            float da = above ? Along(a, axis) - bound : bound - Along(a, axis);
            float db = above ? Along(b, axis) - bound : bound - Along(b, axis);
            if (da >= 0f)
            {
                result.Add(a);
            }

            if ((da >= 0f) != (db >= 0f))
            {
                result.Add(Blend(a, b, da / (da - db)));
            }
        }

        return result;
    }

    private static float Along(Corner point, int axis) => axis == 0 ? point.WX : axis == 1 ? point.WY : point.WZ;

    private static Corner Blend(Corner a, Corner b, float t) => new()
    {
        X = a.X + (b.X - a.X) * t, Y = a.Y + (b.Y - a.Y) * t, Z = a.Z + (b.Z - a.Z) * t,
        WX = a.WX + (b.WX - a.WX) * t, WY = a.WY + (b.WY - a.WY) * t, WZ = a.WZ + (b.WZ - a.WZ) * t,
        NX = a.NX + (b.NX - a.NX) * t, NY = a.NY + (b.NY - a.NY) * t, NZ = a.NZ + (b.NZ - a.NZ) * t,
        TX = a.TX + (b.TX - a.TX) * t, TY = a.TY + (b.TY - a.TY) * t, TZ = a.TZ + (b.TZ - a.TZ) * t, TW = a.TW,
        U = a.U + (b.U - a.U) * t, V = a.V + (b.V - a.V) * t, S = a.S + (b.S - a.S) * t, T = a.T + (b.T - a.T) * t,
        R = a.R + (b.R - a.R) * t, G = a.G + (b.G - a.G) * t, B = a.B + (b.B - a.B) * t, A = a.A + (b.A - a.A) * t
    };

    private static float Height(List<(Terrain Terrain, float MinX, float MinZ, float MaxX, float MaxZ, float Y)> grounds, float x, float z)
    {
        foreach (var ground in grounds)
        {
            if (x >= ground.MinX && x <= ground.MaxX && z >= ground.MinZ && z <= ground.MaxZ)
            {
                Vector3 probe = default;
                probe.x = x;
                probe.z = z;
                return ground.Terrain.SampleHeight(probe) + ground.Y;
            }
        }

        return float.NegativeInfinity;
    }

    private static int Step(float value) => (int)Math.Floor(value / SliceSize);

    private static int Div(int value, int size) => value >= 0 ? value / size : -((-value + size - 1) / size);

    private static long Pack(int x, int y, int z) => ((long)(x + 1048576) << 42) | ((long)(y + 1048576) << 21) | (long)(z + 1048576);

    private static (int X, int Y, int Z) Unpack(long key) => ((int)((key >> 42) & 0x1FFFFF) - 1048576, (int)((key >> 21) & 0x1FFFFF) - 1048576, (int)(key & 0x1FFFFF) - 1048576);

    private static bool Border(Bounds bounds)
    {
        float reach = SliceSize * 2f;
        return bounds.min.x < _region.min.x + reach || bounds.max.x > _region.max.x - reach || bounds.min.z < _region.min.z + reach || bounds.max.z > _region.max.z - reach;
    }

    private static bool Owned(GameObject root) =>
        root && root.name != "__Room" && !root.name.EndsWith("(Clone)") && !root.GetComponentInChildren<PlayerNetworkController>(true);

    private static Dictionary<IntPtr, Merge> Combined(GameObject[] roots)
    {
        var result = new Dictionary<IntPtr, Merge>();
        var cells = new Dictionary<string, Merge>(StringComparer.Ordinal);
        var owners = new Dictionary<IntPtr, List<Merge>>();
        foreach (GameObject root in roots)
        {
            if (!Owned(root) || !root.name.StartsWith("MeshCombine", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer || !renderer.enabled)
                {
                    continue;
                }

                Transform cell = null;
                for (Transform node = renderer.transform.parent; node; node = node.parent)
                {
                    if (node.name.StartsWith("Cell (", StringComparison.Ordinal))
                    {
                        cell = node;
                        break;
                    }
                }

                if (!cell)
                {
                    continue;
                }

                string key = root.name + "/" + cell.name;
                if (!cells.TryGetValue(key, out Merge merge))
                {
                    cells[key] = merge = new Merge { Center = Spot(cell) };
                    Merges.Add(merge);
                }

                merge.Combined.Add(renderer);
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (!material)
                    {
                        continue;
                    }

                    if (!owners.TryGetValue(material.Pointer, out List<Merge> list))
                    {
                        owners[material.Pointer] = list = new List<Merge>();
                    }

                    if (!list.Contains(merge))
                    {
                        list.Add(merge);
                    }
                }
            }
        }

        if (owners.Count == 0)
        {
            return result;
        }

        var groups = new HashSet<IntPtr>();
        foreach (MeshRenderer renderer in Sources(roots))
        {
            if (!renderer || renderer.enabled || !renderer.gameObject.activeInHierarchy || result.ContainsKey(renderer.Pointer))
            {
                continue;
            }

            Vector3 center = Box(renderer).center;
            Merge best = null;
            float closest = float.MaxValue;
            foreach (Material material in renderer.sharedMaterials)
            {
                if (!material || !owners.TryGetValue(material.Pointer, out List<Merge> list))
                {
                    continue;
                }

                foreach (Merge merge in list)
                {
                    float distance = (merge.Center - center).sqrMagnitude;
                    if (distance < closest)
                    {
                        best = merge;
                        closest = distance;
                    }
                }
            }

            if (best == null)
            {
                continue;
            }

            result[renderer.Pointer] = best;
            best.Originals.Add(renderer);
            for (Transform node = renderer.transform; node; node = node.parent)
            {
                LODGroup group = node.GetComponent<LODGroup>();
                if (group)
                {
                    if (!group.enabled && groups.Add(group.Pointer))
                    {
                        best.Lods.Add(group);
                    }

                    break;
                }
            }
        }

        return result;
    }

    private static List<MeshRenderer> Sources(GameObject[] roots)
    {
        var result = new List<MeshRenderer>();
        foreach (Il2CppMeshCombineStudio.MeshCombiner combiner in Object.FindObjectsOfType<Il2CppMeshCombineStudio.MeshCombiner>())
        {
            var plain = combiner.DKAJFOEKMKC;
            if (plain != null)
            {
                for (int i = 0; i < plain.Count; i++)
                {
                    if (plain[i]?.mr is { } renderer && renderer)
                    {
                        result.Add(renderer);
                    }
                }
            }

            var leveled = combiner.AJHCECPKKDP;
            if (leveled != null)
            {
                for (int i = 0; i < leveled.Count; i++)
                {
                    if (leveled[i]?.mr is { } renderer && renderer)
                    {
                        result.Add(renderer);
                    }
                }
            }
        }

        if (result.Count > 0)
        {
            return result;
        }

        foreach (GameObject root in roots)
        {
            if (Owned(root) && !root.name.StartsWith("MeshCombine", StringComparison.Ordinal))
            {
                result.AddRange(root.GetComponentsInChildren<MeshRenderer>(false));
            }
        }

        return result;
    }

    private static Vector3 Spot(Transform cell)
    {
        Match match = CellName.Match(cell.name);
        if (match.Success && float.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)
            && float.TryParse(match.Groups[2].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y)
            && float.TryParse(match.Groups[3].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
        {
            return new Vector3(x, y, z);
        }

        return cell.position;
    }

    private static (int Level, List<Renderer> Far) Lod(Renderer renderer, Dictionary<IntPtr, (int Level, List<Renderer> Far)> levels, Dictionary<IntPtr, Merge> hidden)
    {
        if (levels.TryGetValue(renderer.Pointer, out var known))
        {
            return known;
        }

        for (Transform node = renderer.transform; node; node = node.parent)
        {
            LODGroup group = node.GetComponent<LODGroup>();
            if (!group)
            {
                continue;
            }

            var entries = new List<(Renderer Renderer, int Level)>();
            var near = new HashSet<IntPtr>();
            var lods = group.GetLODs();
            for (int i = 0; i < lods.Length; i++)
            {
                LOD lod = lods[i];
                if (lod?.renderers == null)
                {
                    continue;
                }

                foreach (Renderer item in lod.renderers)
                {
                    if (!item)
                    {
                        continue;
                    }

                    entries.Add((item, i));
                    if (i == 0)
                    {
                        near.Add(item.Pointer);
                    }
                }
            }

            List<Renderer> far = entries.Where(entry => entry.Level > 0 && !near.Contains(entry.Renderer.Pointer) && (entry.Renderer.enabled || hidden.ContainsKey(entry.Renderer.Pointer)))
                .Select(entry => entry.Renderer).GroupBy(item => item.Pointer).Select(same => same.First()).ToList();
            far = far.Count > 0 ? far : null;
            foreach ((Renderer item, int level) in entries)
            {
                levels.TryAdd(item.Pointer, (level, far));
            }

            levels.TryAdd(renderer.Pointer, (0, null));
            return levels[renderer.Pointer];
        }

        return (0, null);
    }

    private static Bounds Box(Renderer renderer)
    {
        if (renderer.enabled)
        {
            return renderer.bounds;
        }

        MeshFilter filter = renderer.GetComponent<MeshFilter>();
        return filter && filter.sharedMesh ? World(filter.sharedMesh.bounds, renderer.transform) : renderer.bounds;
    }

    private static Bounds World(Bounds local, Transform transform)
    {
        Vector3 min = Vector3.positiveInfinity;
        Vector3 max = Vector3.negativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
            Vector3 world = transform.TransformPoint(corner);
            min = Vector3.Min(min, world);
            max = Vector3.Max(max, world);
        }

        var bounds = new Bounds();
        bounds.SetMinMax(min, max);
        return bounds;
    }

    private static Piece Candidate(MeshRenderer renderer, Dictionary<string, List<Mesh>> library, Dictionary<IntPtr, Merge> hidden, Dictionary<IntPtr, (int Level, List<Renderer> Far)> levels)
    {
        GameObject owner = renderer.gameObject;
        Merge merge = hidden.TryGetValue(renderer.Pointer, out Merge found) ? found : null;
        if ((!renderer.enabled && merge == null) || !owner.activeInHierarchy || SkipName.IsMatch(owner.name) || owner.GetComponentInParent<Rigidbody>())
        {
            return null;
        }

        (int level, List<Renderer> far) = Lod(renderer, levels, hidden);
        if (level > 0)
        {
            return null;
        }

        for (Transform node = owner.transform.parent; node; node = node.parent)
        {
            if (SkipGroup.IsMatch(node.name))
            {
                return null;
            }
        }

        Collider collider = owner.GetComponent<Collider>();
        if (collider && (collider.isTrigger || !collider.enabled))
        {
            return null;
        }

        Bounds bounds = Box(renderer);
        Vector3 size = bounds.size;
        float largest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
        bool large = largest > MaxSize;
        if (largest < MinSize || largest > SliceLimit || (large && (merge != null || !collider || !collider.TryCast<MeshCollider>())))
        {
            return null;
        }

        if (!collider && size.y < 0.25f && size.x > 2f && size.z > 2f)
        {
            return null;
        }

        Mesh mesh = null;
        MeshCollider meshCollider = collider ? collider.TryCast<MeshCollider>() : null;
        if (meshCollider && meshCollider.sharedMesh && meshCollider.sharedMesh.isReadable && Fits(meshCollider.sharedMesh, renderer.transform, size))
        {
            mesh = meshCollider.sharedMesh;
        }
        else if (owner.GetComponent<MeshFilter>() is { } filter && filter && filter.sharedMesh && filter.sharedMesh.isReadable && Fits(filter.sharedMesh, renderer.transform, size))
        {
            mesh = filter.sharedMesh;
        }
        else if (library.TryGetValue(Suffix.Replace(owner.name.Replace("(Clone)", ""), ""), out List<Mesh> options))
        {
            mesh = options.FirstOrDefault(option => Fits(option, renderer.transform, size));
        }

        if (!mesh || mesh.vertexCount < 3 || (large && mesh.vertexCount > SliceVertices))
        {
            return null;
        }

        return new Piece { Renderer = renderer, Collider = collider, Mesh = mesh, Bounds = bounds, Merge = merge, Extra = far, Large = large };
    }

    private static bool Within(Transform node, string name)
    {
        for (Transform parent = node.parent; parent; parent = parent.parent)
        {
            if (parent.name == name)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Fits(Mesh mesh, Transform transform, Vector3 size)
    {
        Vector3 delta = World(mesh.bounds, transform).size - size;
        float tolerance = 0.05f + size.magnitude * 0.03f;
        return Mathf.Abs(delta.x) <= tolerance && Mathf.Abs(delta.y) <= tolerance && Mathf.Abs(delta.z) <= tolerance;
    }

    private static string Key(Transform node, int root)
    {
        var parts = new List<string>();
        while (node.parent)
        {
            parts.Add(node.GetSiblingIndex().ToString("D4"));
            node = node.parent;
        }

        parts.Add(root.ToString("D3"));
        parts.Reverse();
        return string.Join("/", parts);
    }

    private static void Kill(Chunk chunk)
    {
        if (chunk.Body)
        {
            Object.Destroy(chunk.Body);
        }

        if (chunk.Mesh)
        {
            Object.Destroy(chunk.Mesh);
        }
    }

    private static void Shatter(Piece piece, Vector3 impact, float power)
    {
        Mesh mesh = piece.Mesh;
        Transform transform = piece.Renderer.transform;
        Vector3[] vertices = mesh.vertices;
        Vector2[] uvs = mesh.uv;
        if (uvs.Length != vertices.Length)
        {
            uvs = new Vector2[vertices.Length];
        }

        var groups = new List<int[]>();
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            groups.Add(mesh.GetTriangles(s));
        }

        int[] triangles = groups.SelectMany(group => group).ToArray();
        if (triangles.Length < 3)
        {
            return;
        }

        Vector3 scale = transform.lossyScale;
        Vector3 absolute = new(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        var axisArea = new float[3];
        float total = 0f;
        var best = new int[3];
        var bestArea = new float[3];
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = Vector3.Scale(vertices[triangles[i]], absolute);
            Vector3 cross = Vector3.Cross(Vector3.Scale(vertices[triangles[i + 1]], absolute) - a, Vector3.Scale(vertices[triangles[i + 2]], absolute) - a);
            float area = cross.magnitude * 0.5f;
            if (area <= 1e-6f)
            {
                continue;
            }

            int axis = Dominant(cross);
            axisArea[axis] += area;
            total += area;
            if (area > bestArea[axis])
            {
                bestArea[axis] = area;
                best[axis] = i;
            }
        }

        if (total <= 0f)
        {
            return;
        }

        int main = axisArea[0] >= axisArea[1] ? (axisArea[0] >= axisArea[2] ? 0 : 2) : (axisArea[1] >= axisArea[2] ? 1 : 2);
        if (Time.time >= _bodiesAt || _bodies == null)
        {
            _bodies = Object.FindObjectsOfType<CharacterController>();
            _bodiesAt = Time.time + 1f;
        }

        CharacterController[] bodies = _bodies;
        Material[] materials = piece.Renderer.sharedMaterials;
        if (axisArea[main] / total >= 0.5f && Shards(mesh, vertices, uvs, triangles, main, best[main], transform, scale, materials.FirstOrDefault(), bodies, impact, power))
        {
            return;
        }

        Fragments(vertices, uvs, mesh.normals, groups, transform, scale, total, materials, bodies, impact, power);
    }

    private static bool Shards(Mesh mesh, Vector3[] vertices, Vector2[] uvs, int[] triangles, int axis, int best, Transform transform, Vector3 scale,
        Material material, CharacterController[] bodies, Vector3 impact, float power)
    {
        int ua = axis == 0 ? 1 : 0;
        int va = axis == 2 ? 1 : 2;
        Vector2 Flat(Vector3 v) => new(v[ua], v[va]);
        Vector2 p0 = Flat(vertices[triangles[best]]);
        Vector2 e1 = Flat(vertices[triangles[best + 1]]) - p0;
        Vector2 e2 = Flat(vertices[triangles[best + 2]]) - p0;
        Vector2 t0 = uvs[triangles[best]];
        Vector2 t1 = uvs[triangles[best + 1]] - t0;
        Vector2 t2 = uvs[triangles[best + 2]] - t0;
        float det = e1.x * e2.y - e1.y * e2.x;
        if (Mathf.Abs(det) < 1e-10f)
        {
            return false;
        }

        Vector2 Uv(Vector2 d0)
        {
            Vector2 d = d0 - p0;
            float a = (d.x * e2.y - d.y * e2.x) / det;
            float b = (e1.x * d.y - e1.y * d.x) / det;
            return t0 + t1 * a + t2 * b;
        }

        Vector3 absolute = new(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        Bounds bounds = mesh.bounds;
        Vector3 min = bounds.min;
        Vector3 size = bounds.size;
        float wu = size[ua] * absolute[ua];
        float wv = size[va] * absolute[va];
        float cell = Mathf.Clamp(Mathf.Sqrt(wu * wv / ShardTarget), 0.4f, 2.2f);
        int nu = Mathf.Clamp(Mathf.RoundToInt(wu / cell), 1, 9);
        int nv = Mathf.Clamp(Mathf.RoundToInt(wv / cell), 1, 9);
        float du = size[ua] / nu;
        float dv = size[va] / nv;
        var grid = new Vector2[nu + 1, nv + 1];
        for (int i = 0; i <= nu; i++)
        {
            for (int j = 0; j <= nv; j++)
            {
                float ju = i > 0 && i < nu ? Random.Range(-0.33f, 0.33f) * du : 0f;
                float jv = j > 0 && j < nv ? Random.Range(-0.33f, 0.33f) * dv : 0f;
                grid[i, j] = new Vector2(min[ua] + i * du + ju, min[va] + j * dv + jv);
            }
        }

        float low = min[axis];
        float high = min[axis] + size[axis];
        float minimum = 0.03f / Mathf.Max(0.0001f, absolute[axis]);
        if (high - low < minimum)
        {
            float middle = (low + high) * 0.5f;
            low = middle - minimum * 0.5f;
            high = middle + minimum * 0.5f;
        }

        float[] facing = Facing(vertices, triangles, axis, ua, va);
        int made = 0;
        for (int i = 0; i < nu; i++)
        {
            for (int j = 0; j < nv; j++)
            {
                Vector2 a = grid[i, j];
                Vector2 b = grid[i + 1, j];
                Vector2 c = grid[i + 1, j + 1];
                Vector2 d = grid[i, j + 1];
                var polygons = new List<Vector2[]>();
                if (Random.value < 0.5f)
                {
                    polygons.Add(new[] { a, b, c, d });
                }
                else if (Random.value < 0.5f)
                {
                    polygons.Add(new[] { a, b, c });
                    polygons.Add(new[] { a, c, d });
                }
                else
                {
                    polygons.Add(new[] { a, b, d });
                    polygons.Add(new[] { b, c, d });
                }

                foreach (Vector2[] polygon in polygons)
                {
                    Vector2 centroid = Vector2.zero;
                    foreach (Vector2 point in polygon)
                    {
                        centroid += point;
                    }

                    centroid /= polygon.Length;
                    if (!Covered(facing, centroid.x, centroid.y))
                    {
                        continue;
                    }

                    for (int k = 0; k < polygon.Length; k++)
                    {
                        polygon[k] = centroid + (polygon[k] - centroid) * 0.95f;
                    }

                    Vector3 pivot = Point(axis, ua, va, centroid, (low + high) * 0.5f);
                    Mesh shard = Prism(polygon, low, high, pivot, axis, ua, va, scale, Uv);
                    Spawn(shard, transform, pivot, shard.bounds.size, new[] { material }, bodies, impact, power);
                    made++;
                }
            }
        }

        return made > 0;
    }

    private static Vector3 Point(int axis, int ua, int va, Vector2 flat, float depth)
    {
        Vector3 point = Vector3.zero;
        point[ua] = flat.x;
        point[va] = flat.y;
        point[axis] = depth;
        return point;
    }

    private static Mesh Prism(Vector2[] polygon, float low, float high, Vector3 pivot, int axis, int ua, int va, Vector3 scale, Func<Vector2, Vector2> uv)
    {
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var triangles = new List<int>();
        int count = polygon.Length;

        void Face(Vector3[] corners, Vector2[] coords)
        {
            int start = vertices.Count;
            Vector3 center = Vector3.zero;
            for (int k = 0; k < corners.Length; k++)
            {
                Vector3 local = Vector3.Scale(corners[k] - pivot, scale);
                vertices.Add(local);
                uvs.Add(coords[k]);
                center += local;
            }

            center /= corners.Length;
            Vector3 normal = Vector3.Cross(vertices[start + 1] - vertices[start], vertices[start + 2] - vertices[start]).normalized;
            bool flip = Vector3.Dot(normal, center) < 0f;
            if (flip)
            {
                normal = -normal;
            }

            for (int k = 0; k < corners.Length; k++)
            {
                normals.Add(normal);
            }

            for (int k = 1; k < corners.Length - 1; k++)
            {
                triangles.Add(start);
                triangles.Add(flip ? start + k + 1 : start + k);
                triangles.Add(flip ? start + k : start + k + 1);
            }
        }

        var top = new Vector3[count];
        var bottom = new Vector3[count];
        var flat = new Vector2[count];
        for (int k = 0; k < count; k++)
        {
            top[k] = Point(axis, ua, va, polygon[k], high);
            bottom[k] = Point(axis, ua, va, polygon[k], low);
            flat[k] = uv(polygon[k]);
        }

        Face(top, flat);
        Face(bottom, flat);
        for (int k = 0; k < count; k++)
        {
            int next = (k + 1) % count;
            Face(new[] { bottom[k], bottom[next], top[next], top[k] }, new[] { flat[k], flat[next], flat[next], flat[k] });
        }

        var mesh = new Mesh { name = "CrusherDebris" };
        mesh.vertices = vertices.ToArray();
        mesh.normals = normals.ToArray();
        mesh.uv = uvs.ToArray();
        mesh.triangles = triangles.ToArray();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void Fragments(Vector3[] vertices, Vector2[] uvs, Vector3[] normals, List<int[]> groups, Transform transform, Vector3 scale, float area,
        Material[] materials, CharacterController[] bodies, Vector3 impact, float power)
    {
        Vector3 absolute = new(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        Vector3 inverse = new(1f / (Mathf.Abs(scale.x) > 1e-6f ? scale.x : 1f), 1f / (Mathf.Abs(scale.y) > 1e-6f ? scale.y : 1f), 1f / (Mathf.Abs(scale.z) > 1e-6f ? scale.z : 1f));
        bool mirrored = scale.x * scale.y * scale.z < 0f;
        bool hasNormals = normals.Length == vertices.Length;
        var faces = new List<(int Group, int Index, Vector3 Center, float Area)>();
        float sum = 0f;
        for (int g = 0; g < groups.Count; g++)
        {
            int[] list = groups[g];
            for (int i = 0; i < list.Length; i += 3)
            {
                Vector3 a = Vector3.Scale(vertices[list[i]], absolute);
                Vector3 b = Vector3.Scale(vertices[list[i + 1]], absolute);
                Vector3 c = Vector3.Scale(vertices[list[i + 2]], absolute);
                float size = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                faces.Add((g, i, (a + b + c) / 3f, size));
                sum += size;
            }
        }

        int count = Mathf.Clamp(Mathf.RoundToInt(area / 0.8f), 3, 14);
        var seeds = new List<Vector3>();
        for (int s = 0; s < count; s++)
        {
            float pick = Random.value * sum;
            foreach (var face in faces)
            {
                pick -= face.Area;
                if (pick <= 0f)
                {
                    seeds.Add(face.Center);
                    break;
                }
            }
        }

        if (seeds.Count == 0)
        {
            return;
        }

        var clusters = new List<(int Group, int Index)>[seeds.Count];
        foreach (var face in faces)
        {
            int nearest = 0;
            float closest = float.MaxValue;
            for (int s = 0; s < seeds.Count; s++)
            {
                float distance = (face.Center - seeds[s]).sqrMagnitude;
                if (distance < closest)
                {
                    closest = distance;
                    nearest = s;
                }
            }

            (clusters[nearest] ??= new List<(int Group, int Index)>()).Add((face.Group, face.Index));
        }

        foreach (var cluster in clusters)
        {
            if (cluster == null || cluster.Count == 0)
            {
                continue;
            }

            Vector3 min = Vector3.positiveInfinity;
            Vector3 max = Vector3.negativeInfinity;
            foreach ((int group, int index) in cluster)
            {
                for (int k = 0; k < 3; k++)
                {
                    Vector3 v = vertices[groups[group][index + k]];
                    min = Vector3.Min(min, v);
                    max = Vector3.Max(max, v);
                }
            }

            Vector3 pivot = (min + max) * 0.5f;
            var map = new Dictionary<int, int>();
            var points = new List<Vector3>();
            var coords = new List<Vector2>();
            var directions = new List<Vector3>();
            var lists = new List<int>[groups.Count];
            foreach ((int group, int index) in cluster)
            {
                lists[group] ??= new List<int>();
                for (int k = 0; k < 3; k++)
                {
                    int source = groups[group][index + (mirrored ? 2 - k : k)];
                    if (!map.TryGetValue(source, out int target))
                    {
                        target = points.Count;
                        map[source] = target;
                        points.Add(Vector3.Scale(vertices[source] - pivot, scale));
                        coords.Add(uvs[source]);
                        directions.Add(hasNormals ? Vector3.Scale(normals[source], inverse).normalized : Vector3.up);
                    }

                    lists[group].Add(target);
                }
            }

            var used = new List<int>();
            for (int g = 0; g < groups.Count; g++)
            {
                if (lists[g] != null)
                {
                    used.Add(g);
                }
            }

            var mesh = new Mesh { name = "CrusherDebris" };
            mesh.vertices = points.ToArray();
            mesh.normals = directions.ToArray();
            mesh.uv = coords.ToArray();
            mesh.subMeshCount = used.Count;
            for (int u = 0; u < used.Count; u++)
            {
                mesh.SetTriangles(lists[used[u]].ToArray(), u);
            }

            mesh.RecalculateBounds();
            Material[] chosen = used.Select(g => materials.Length > 0 ? materials[Mathf.Min(g, materials.Length - 1)] : null).ToArray();
            Spawn(mesh, transform, pivot, mesh.bounds.size, chosen, bodies, impact, power);
        }
    }

    private static void Spawn(Mesh mesh, Transform source, Vector3 local, Vector3 extent, Material[] materials,
        CharacterController[] bodies, Vector3 impact, float power)
    {
        var body = new GameObject("CrusherDebris");
        Vector3 position = source.TransformPoint(local);
        body.transform.SetPositionAndRotation(position, source.rotation);
        body.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = body.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Material first = materials.FirstOrDefault(material => material);
        if (first && first.HasProperty("_Color"))
        {
            var block = new MaterialPropertyBlock();
            Color tint = first.color;
            block.SetColor("_Color", new Color(tint.r * Shade, tint.g * Shade, tint.b * Shade, tint.a));
            renderer.SetPropertyBlock(block);
        }

        extent = Vector3.Max(extent, Vector3.one * 0.05f);
        BoxCollider box = body.AddComponent<BoxCollider>();
        box.center = mesh.bounds.center;
        box.size = extent;
        foreach (CharacterController controller in bodies)
        {
            if (controller)
            {
                Physics.IgnoreCollision(box, controller, true);
            }
        }

        Rigidbody rigidbody = body.AddComponent<Rigidbody>();
        rigidbody.mass = Mathf.Clamp(extent.x * extent.y * extent.z * 30f, 1f, 60f);
        Vector3 away = position - impact;
        if (power <= 0f || away.sqrMagnitude < 0.0001f)
        {
            away = Random.onUnitSphere;
        }

        away.y = Mathf.Max(away.y, 0f);
        away = away.sqrMagnitude > 0.0001f ? away.normalized : Vector3.up;
        rigidbody.velocity = away * Mathf.Max(3f, power) * Random.Range(0.55f, 1.3f) + Vector3.up * Random.Range(2f, 6f);
        rigidbody.angularVelocity = Random.insideUnitSphere * 9f;
        float now = Time.time;
        Chunks.Add(new Chunk { Body = body, Mesh = mesh, Dies = now + ChunkLife * Random.Range(0.85f, 1.1f) });
    }

    private static float[] Facing(Vector3[] vertices, int[] triangles, int axis, int ua, int va)
    {
        var result = new List<float>();
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = vertices[triangles[i]];
            Vector3 b = vertices[triangles[i + 1]];
            Vector3 c = vertices[triangles[i + 2]];
            float ex = b.x - a.x, ey = b.y - a.y, ez = b.z - a.z;
            float fx = c.x - a.x, fy = c.y - a.y, fz = c.z - a.z;
            float nx = ey * fz - ez * fy, ny = ez * fx - ex * fz, nz = ex * fy - ey * fx;
            float length = nx * nx + ny * ny + nz * nz;
            float along = axis == 0 ? nx : axis == 1 ? ny : nz;
            if (length < 1e-12f || along * along < 0.81f * length)
            {
                continue;
            }

            result.Add(ua == 0 ? a.x : ua == 1 ? a.y : a.z);
            result.Add(va == 0 ? a.x : va == 1 ? a.y : a.z);
            result.Add(ua == 0 ? b.x : ua == 1 ? b.y : b.z);
            result.Add(va == 0 ? b.x : va == 1 ? b.y : b.z);
            result.Add(ua == 0 ? c.x : ua == 1 ? c.y : c.z);
            result.Add(va == 0 ? c.x : va == 1 ? c.y : c.z);
        }

        return result.ToArray();
    }

    private static bool Covered(float[] flat, float px, float py)
    {
        for (int i = 0; i < flat.Length; i += 6)
        {
            float ax = flat[i], ay = flat[i + 1], bx = flat[i + 2], by = flat[i + 3], cx = flat[i + 4], cy = flat[i + 5];
            float s1 = (bx - ax) * (py - ay) - (by - ay) * (px - ax);
            float s2 = (cx - bx) * (py - by) - (cy - by) * (px - bx);
            float s3 = (ax - cx) * (py - cy) - (ay - cy) * (px - cx);
            if ((s1 >= 0f && s2 >= 0f && s3 >= 0f) || (s1 <= 0f && s2 <= 0f && s3 <= 0f))
            {
                return true;
            }
        }

        return false;
    }

    private static int Dominant(Vector3 normal)
    {
        float x = Mathf.Abs(normal.x);
        float y = Mathf.Abs(normal.y);
        float z = Mathf.Abs(normal.z);
        return x > y ? (x > z ? 0 : 2) : (y > z ? 1 : 2);
    }
}
