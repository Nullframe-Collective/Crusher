namespace Crusher;

internal enum CrPhase : byte
{
    Waiting,
    Countdown,
    Playing,
    Ended
}

internal enum CrWinner : byte
{
    None,
    Players,
    Crusher,
    TeamA,
    TeamB
}

internal static class CrTeam
{
    internal const byte None = 0;
    internal const byte A = 1;
    internal const byte B = 2;
    internal const byte Crusher = 3;

    internal static string Name(byte team) => team switch
    {
        A => "TEAM A",
        B => "TEAM B",
        Crusher => "CRUSHER",
        _ => ""
    };

    internal static UnityEngine.Color Color(byte team) => team switch
    {
        A => new UnityEngine.Color(1f, 0.45f, 0.35f),
        B => new UnityEngine.Color(0.45f, 0.7f, 1f),
        Crusher => new UnityEngine.Color(0.6f, 0.9f, 1f),
        _ => UnityEngine.Color.white
    };
}

internal sealed class CrMessage
{
    public string Kind { get; set; } = "";
    public string Action { get; set; }
    public bool Live { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float A { get; set; }
    public float B { get; set; }
    public int Target { get; set; } = -1;
    public int Source { get; set; } = -1;
    public CrSnapshot State { get; set; }
    public List<int> Pieces { get; set; }

    internal UnityEngine.Vector3 Point => new(X, Y, Z);

    internal static CrMessage Demolish(UnityEngine.Vector3 point, float power, List<int> pieces, bool intent, int source = -1) =>
        new() { Kind = intent ? "intent" : "event", Action = "break", X = point.x, Y = point.y, Z = point.z, A = power, Pieces = pieces, Source = source };

    internal static CrMessage Intent(string action, int target = -1, float a = 0f, UnityEngine.Vector3 point = default, bool live = false) =>
        new() { Kind = "intent", Action = action, Target = target, A = a, X = point.x, Y = point.y, Z = point.z, Live = live };

    internal static CrMessage Event(string action, int source, UnityEngine.Vector3 point, float a = 0f, int target = -1) =>
        new() { Kind = "event", Action = action, Source = source, X = point.x, Y = point.y, Z = point.z, A = a, Target = target };

    internal static CrMessage Knock(UnityEngine.Vector3 velocity, float wallWindow) =>
        new() { Kind = "knock", X = velocity.x, Y = velocity.y, Z = velocity.z, A = wallWindow };

    internal static CrMessage Teleport(UnityEngine.Vector3 point, float yaw) =>
        new() { Kind = "teleport", X = point.x, Y = point.y, Z = point.z, A = yaw };

    internal static CrMessage Heal(float hp) => new() { Kind = "heal", A = hp };

    internal static CrMessage Snapshot(CrSnapshot state) => new() { Kind = "state", State = state };
}

internal sealed class CrSnapshot
{
    public int Round { get; set; }
    public byte Phase { get; set; }
    public float Timer { get; set; }
    public int MinPlayers { get; set; }
    public int Crusher { get; set; } = -1;
    public string CrusherName { get; set; } = "";
    public string Profile { get; set; } = "";
    public float Hp { get; set; }
    public float MaxHp { get; set; }
    public bool Wrath { get; set; }
    public float WrathIn { get; set; }
    public bool Dashing { get; set; }
    public bool Preparing { get; set; }
    public byte Winner { get; set; }
    public int Alive { get; set; }
    public int Total { get; set; }
    public bool Competition { get; set; }
    public float ScoreA { get; set; }
    public float ScoreB { get; set; }
    public float ScoreCrusher { get; set; }
    public int Music { get; set; }
    public int MusicSeq { get; set; }
    public float MusicTime { get; set; }
    public List<CrPlayerState> Players { get; set; } = new();
    /// <summary>Broken pieces as ranges ("3-9,12"); null when this snapshot carries no rubble update.</summary>
    public string Rubble { get; set; }
}

internal static class CrRubble
{
    internal static string Encode(IEnumerable<int> ids)
    {
        var text = new System.Text.StringBuilder();
        int start = -1;
        int last = -2;
        foreach (int id in ids.Where(id => id >= 0).Distinct().OrderBy(id => id))
        {
            if (id == last + 1)
            {
                last = id;
                continue;
            }

            Append(text, start, last);
            start = last = id;
        }

        Append(text, start, last);
        return text.ToString();
    }

    internal static HashSet<int> Decode(string text)
    {
        var ids = new HashSet<int>();
        if (string.IsNullOrEmpty(text))
        {
            return ids;
        }

        foreach (string part in text.Split(','))
        {
            int dash = part.IndexOf('-');
            if (dash < 0)
            {
                if (int.TryParse(part, out int single) && single >= 0)
                {
                    ids.Add(single);
                }

                continue;
            }

            if (int.TryParse(part.AsSpan(0, dash), out int from) && int.TryParse(part.AsSpan(dash + 1), out int to)
                && from >= 0 && to >= from && to - from < 1_000_000)
            {
                for (int id = from; id <= to; id++)
                {
                    ids.Add(id);
                }
            }
        }

        return ids;
    }

    private static void Append(System.Text.StringBuilder text, int start, int last)
    {
        if (start < 0)
        {
            return;
        }

        if (text.Length > 0)
        {
            text.Append(',');
        }

        text.Append(start);
        if (last > start)
        {
            text.Append('-').Append(last);
        }
    }
}

internal sealed class CrPlayerState
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool Alive { get; set; }
    public bool Participant { get; set; }
    public byte Crit { get; set; }
    public float CritLeft { get; set; }
    public float Damage { get; set; }
    public byte Team { get; set; }
}
