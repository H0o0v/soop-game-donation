// Self-check: dotnet run            Live check: dotnet run -- <seconds> <stationId>...   (nicknames are not printed)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using CarrotDonation;

static void Check(bool ok, string what) { if (!ok) throw new Exception("FAIL " + what); Console.WriteLine("ok " + what); }
static string Pkt(string code, params string[] f) => $"\u001b\t{code}00000000\f" + string.Join("\f", f) + "\f";

Check(Soop.Parse(Pkt("0018", "bj", "uid", "닉", "33", "1")) is { Nick: "닉", Count: 33 }, "balloon");
Check(Soop.Parse(Pkt("0105", "x", "bj", "uid", "닉", "50")) is { Nick: "닉", Count: 50 }, "video balloon");
Check(Soop.Parse(Pkt("0087", "x", "bj", "uid", "닉", "", "", "", "", "", "77")) is { Nick: "닉", Count: 77 }, "ad balloon");
Check(Soop.Parse(Pkt("0005", "33", "uid", "33", "33", "33")) == null, "chat is not a donation");
Check(Soop.Parse(Pkt("0018", "bj", "uid", "닉", "abc")) == null && Soop.Parse(Pkt("0018", "bj")) == null && Soop.Parse("") == null, "malformed ignored");
Check(Soop.Parse(Pkt("0018", "bj", "uid", "<size=999>a", "5"))!.Nick == "size=999a", "markup stripped");
var known = new[] { "에어쇼", "당근 비", "당근 심기", "당근 수확", "돈 증가", "돈 감소", "거대 당근", "속도 버프", "네잎클로버", "혜성", "무지개", "폭탄 당근", "바구니 비우기", "섹터 당근 제거", "시간 배속", "슬롯머신" };
var warns = new List<string>();
Check(Table.Parse(Table.Default, known, warns.Add).Count == 15 && warns.Count == 0, "default table");
Check(Table.Parse("5 = 없는것\n6 = 에어쇼\r\n6 = 혜성\nx\n", known, warns.Add).Count == 1 && warns.Count == 3, "bad lines reported");

var crew = Station.Parse("me,abc:76561198000000001,abc:5,def:x, ,ghi");
Check(crew.Count == 4 && crew[1].Steam == 76561198000000001 && crew[2].Steam == 0, "crew parse, duplicates dropped");
Check(Station.Format(Station.Parse(Station.Format(crew))) == Station.Format(crew) && Station.Parse("").Count == 0, "crew round trip");

if (args.Length < 2) return;
var hits = 0;
var readers = args.Skip(1).Select(id => new Soop(id, d => { Interlocked.Increment(ref hits); Console.WriteLine($"donation x{d.Count} nickLen={d.Nick.Length}"); }, _ => { })).ToArray();
foreach (var r in readers) r.Start();
Thread.Sleep(int.Parse(args[0]) * 1000);
for (int i = 0; i < readers.Length; i++) { Console.WriteLine($"#{i} {readers[i].Status} packets={readers[i].Packets}"); readers[i].Stop(); }
Console.WriteLine($"donations={hits}");
