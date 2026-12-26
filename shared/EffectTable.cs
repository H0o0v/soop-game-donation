using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SoopDonation
{
    // "count = event, event" per line; # starts a comment. Exact counts only.
    public static class EffectTable
    {
        public static Dictionary<int, string[]> Parse(string text, ICollection<string> known, Action<string> warn)
        {
            var t = new Dictionary<int, string[]>();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Split('#')[0].Trim();
                if (line == "") continue;
                var kv = line.Split('=', 2);
                var names = kv.Length == 2 ? kv[1].Split(',').Select(x => x.Trim()).Where(x => x != "").ToArray() : Array.Empty<string>();
                var bad = names.Where(n => !known.Contains(n)).ToArray();
                if (!int.TryParse(kv[0].Trim(), out var n) || n <= 0 || names.Length == 0 || bad.Length > 0) warn($"후원표에서 무시한 줄: {line}");
                else if (!t.TryAdd(n, names)) warn($"후원표에 {n}개가 두 번 있어 뒤의 줄을 무시했어요");
            }
            return t;
        }

        public static Dictionary<int, string[]> Load(string path, string defaults, ICollection<string> known, Action<string> warn)
        {
            if (!File.Exists(path)) File.WriteAllText(path, defaults);
            return Parse(File.ReadAllText(path), known, warn);
        }
    }
}
