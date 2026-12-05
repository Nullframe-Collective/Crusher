namespace Crusher;

internal static class CrProfiles
{
    internal const string KingFrost = "kingfrost";

    private static readonly Dictionary<string, string> Names = new()
    {
        [KingFrost] = "King Lich"
    };

    internal static string Pick(string setting, System.Random random)
    {
        foreach (var (id, name) in Names)
        {
            if (string.Equals(setting, name, StringComparison.OrdinalIgnoreCase))
            {
                return id;
            }
        }

        var ids = Names.Keys.ToList();
        return ids[random.Next(ids.Count)];
    }

    internal static string Title(string id) => id != null && Names.TryGetValue(id, out string name) ? name : "Crusher";

    internal static CrAbilities Create(string id, CrView view) => id switch
    {
        _ => new KingFrostAbilities(view)
    };

    internal static CrLook Look(string id) => id switch
    {
        _ => new KingFrostLook()
    };
}
