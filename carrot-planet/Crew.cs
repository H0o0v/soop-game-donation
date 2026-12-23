using System.Collections.Generic;
using System.Linq;

namespace CarrotDonation;

// A broadcast and the player its donations hit. Steam 0 = not chosen yet (or the host, for the first row).
public sealed class Station
{
    public string Id = "";
    public ulong Steam;
    public Soop Reader;

    // Saved as "stationId:steamId,stationId:steamId".
    public static string Format(IEnumerable<Station> crew) => string.Join(",", crew.Select(s => $"{s.Id}:{s.Steam}"));

    public static List<Station> Parse(string text)
    {
        var list = new List<Station>();
        foreach (var part in (text ?? "").Split(','))
        {
            var f = part.Split(':');
            var id = f[0].Trim();
            if (id == "" || list.Any(s => s.Id == id)) continue;
            ulong steam = 0;
            if (f.Length > 1) ulong.TryParse(f[1].Trim(), out steam);
            list.Add(new Station { Id = id, Steam = steam });
        }
        return list;
    }
}
