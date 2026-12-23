using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CarrotDonation;

// "count = event, event" per line; # starts a comment. Exact counts only.
public static class Table
{
    public const string Default = @"# 별풍선 개수 = 이벤트 (쉼표로 여러 개 가능). 정확히 이 개수일 때만 발동합니다.
# 고친 뒤 저장하고 게임에서 F9를 열고 Enter를 누르면 바로 적용됩니다.
# 쓸 수 있는 이벤트: 에어쇼(연출만), 당근 비, 당근 심기, 당근 수확, 돈 증가, 돈 감소, 거대 당근, 속도 버프,
#   네잎클로버, 혜성, 무지개, 폭탄 당근, 바구니 비우기, 섹터 당근 제거, 시간 배속, 슬롯머신
10 = 당근 수확
33 = 돈 증가
34 = 돈 감소
50 = 슬롯머신
51 = 속도 버프
77 = 네잎클로버
78 = 바구니 비우기
100 = 당근 비
101 = 폭탄 당근
150 = 거대 당근
200 = 에어쇼, 당근 비
300 = 혜성
333 = 무지개
500 = 시간 배속
1000 = 에어쇼, 당근 비, 혜성, 무지개
";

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

    public static Dictionary<int, string[]> Load(string path, ICollection<string> known, Action<string> warn)
    {
        if (!File.Exists(path)) File.WriteAllText(path, Default);
        return Parse(File.ReadAllText(path), known, warn);
    }
}
