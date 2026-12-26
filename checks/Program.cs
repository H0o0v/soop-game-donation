// 게임 없이 돌리는 확인: dotnet run --project checks
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using SoopDonation;

static void Check(bool ok, string what) { if (!ok) throw new Exception("FAIL " + what); Console.WriteLine("ok " + what); }

// 후원표
var known = new[] { "에어쇼", "당근 비", "당근 심기", "당근 수확", "돈 증가", "돈 감소", "거대 당근", "속도 버프", "네잎클로버", "혜성", "무지개", "폭탄 당근", "바구니 비우기", "섹터 당근 제거", "시간 배속", "슬롯머신" };
var warns = new List<string>();
Check(EffectTable.Parse(CarrotDonation.Table.Default, known, warns.Add).Count == 15 && warns.Count == 0, "default table");
Check(EffectTable.Parse("5 = 없는것\n6 = 에어쇼\r\n6 = 혜성\nx\n", known, warns.Add).Count == 1 && warns.Count == 3, "bad lines reported");
warns.Clear();
Check(EffectTable.Parse(QuadrillionDonation.Table.Default, QuadrillionDonation.Table.Names, warns.Add).Count == 5 && warns.Count == 0, "quadrillion default table");

// 지급 기록 3일 삭제
var f = Path.GetTempFileName(); var now = new DateTime(2026, 1, 10, 12, 0, 0);
File.WriteAllLines(f, new[] { "2026-01-07 11:59:59\t34", "2026-01-07 12:00:01\t33" });
Check(GrantLog.Prune(f, now).Length == 1 && File.ReadAllLines(f)[0].EndsWith("33"), "old record deleted, new kept");
Check(GrantLog.Prune(f, now.AddDays(4)).Length == 0 && !File.Exists(f), "empty record file deleted");

// 연동 페이지 접근 제한
const int Port = 18787; var root = $"http://localhost:{Port}";
Bridge.Start("t", "", "", "", Port, _ => { });
Check(!Bridge.Running, "no key: port stays closed");
Bridge.Start("t", "단어", "ID", "SECRET</script>", Port, _ => { });
Check(Bridge.Running, "bridge starts");
using var anon = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
HttpResponseMessage Get(HttpClient c, string p) => c.GetAsync(root + p).Result;
var tab = "";
HttpResponseMessage Post(HttpClient c, string p, string body, string origin)
{
    var m = new HttpRequestMessage(HttpMethod.Post, root + p) { Content = new StringContent(body) };
    if (origin != null) m.Headers.Add("Origin", origin);
    m.Headers.Add("X-Tab", tab);
    return c.SendAsync(m).Result;
}
foreach (var p in new[] { "/", "/?code=x", "/open", "/open?k=wrong" })
{
    var r = Get(anon, p);
    Check((int)r.StatusCode == 403 && !r.Content.ReadAsStringAsync().Result.Contains("SECRET"), "no cookie, no secret: " + p);
}
Check((int)Post(anon, "/balloon", "33", root).StatusCode == 403, "no cookie: donation refused");
using var user = new HttpClient();
var page = Get(user, "/open?k=" + Bridge.OpenUrl.Split("k=")[1]).Content.ReadAsStringAsync().Result;
Check(page.Contains("clientSecret:\"SECRET\\u003C/script") && !page.Contains("SECRET</script>"), "opened from the game: page served, key escaped");
string TabOf(string h) => h.Split("tab:")[1].Split(",")[0];
tab = TabOf(page);
Check((int)Post(user, "/balloon", "33", root).StatusCode == 409, "page without claim refused");
Check((int)Post(user, "/claim", "", "http://evil.example").StatusCode == 403 && (int)Post(anon, "/claim", "", root).StatusCode == 403 && Post(user, "/claim", "", root).IsSuccessStatusCode, "claim needs cookie and origin");
Check((int)Post(user, "/balloon", "33", "http://evil.example").StatusCode == 403 && (int)Post(user, "/balloon", "33", null).StatusCode == 403, "other origin refused");
Check((int)Post(user, "/balloon", "-5", root).StatusCode == 400 && (int)Post(user, "/balloon", "1234567890", root).StatusCode == 400 && Bridge.Balloons.IsEmpty, "bad counts refused");
Check(Post(user, "/balloon", "33", root).IsSuccessStatusCode && Bridge.Balloons.TryDequeue(out var n) && n == 33, "donation delivered");
Post(user, "/chat", "", root); Check(Bridge.TakeChats() == 1 && Bridge.TakeChats() == 0, "chat signal delivered once");
Check(!Bridge.Connected && Post(user, "/alive", "", root).IsSuccessStatusCode && Bridge.Connected, "connection status");
var old = tab; tab = TabOf(Get(user, "/").Content.ReadAsStringAsync().Result);
var next = tab; tab = old;
Check(next != old && Post(user, "/alive", "", root).IsSuccessStatusCode, "opening a second page does not stop the first");
tab = "999"; Check((int)Post(user, "/claim", "", root).StatusCode == 400, "unknown page cannot claim");
tab = next;
Check(Post(user, "/claim", "", root).IsSuccessStatusCode && Post(user, "/balloon", "34", root).IsSuccessStatusCode, "second page takes over");
tab = old;
Check((int)Post(user, "/balloon", "34", root).StatusCode == 409 && (int)Post(user, "/chat", "", root).StatusCode == 409
    && Bridge.Balloons.TryDequeue(out var once) && once == 34 && Bridge.Balloons.IsEmpty && Bridge.TakeChats() == 0, "first page stopped: one donation, one effect");
string OwnOf(string site)
{
    var m = new HttpRequestMessage(HttpMethod.Get, root + "/"); if (site != null) m.Headers.Add("Sec-Fetch-Site", site);
    return user.SendAsync(m).Result.Content.ReadAsStringAsync().Result.Split("own:")[1].Split(",")[0];
}
Check(OwnOf("none") == "true" && OwnOf("same-origin") == "true" && OwnOf("cross-site") == "false" && OwnOf("same-site") == "false" && OwnOf(null) == "false", "page opened by another site is marked");
Check((int)Get(user, "/x").StatusCode == 404, "unknown path 404");
Bridge.Start("t", "", "ID", "SECRET", Port, _ => { });
Check((int)Get(user, "/").StatusCode == 403, "restart invalidates old cookie");
using (var busy = new System.Net.HttpListener())
{
    busy.Prefixes.Add($"http://localhost:{Port + 1}/"); busy.Start();
    Bridge.Start("t", "", "ID", "SECRET", Port + 1, _ => { });
    Check(!Bridge.Running && Bridge.Error != null, "busy port reported, no crash");
}
Bridge.Stop();
