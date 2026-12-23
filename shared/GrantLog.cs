using System;
using System.IO;
using System.Linq;

namespace SoopDonation
{
    // 지급 기록 파일(시각·개수·효과만). 개인정보처리방침대로 3일 지난 줄은 파일에서 삭제.
    public static class GrantLog
    {
        public static string[] Prune(string path, DateTime now)
        {
            if (!File.Exists(path)) return Array.Empty<string>();
            var all = File.ReadAllLines(path);
            var keep = all.Where(l => DateTime.TryParse(l.Split('\t')[0], out var t) && t >= now.AddDays(-3)).ToArray();
            if (keep.Length == 0) File.Delete(path);
            else if (keep.Length < all.Length)
            {
                File.WriteAllLines(path + ".tmp", keep);
                File.Move(path + ".tmp", path, true);
            }
            return keep;
        }
    }
}
