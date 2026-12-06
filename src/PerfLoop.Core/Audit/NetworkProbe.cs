using System.Net;
using System.Net.NetworkInformation;
using PerfLoop.Core.Diagnostics;
using PerfLoop.Core;

namespace PerfLoop.Core.Audit;

public sealed record PingStats(string Target, int Sent, int Lost, double AvgMs, double P95Ms, double JitterMs)
{
    public double LossPct => Sent == 0 ? 0 : 100.0 * Lost / Sent;
}
public sealed record NetworkReport(bool IsWifi, PingStats? Gateway, PingStats? Internet);

/// <summary>Measures what actually causes online-game lag: packet loss, jitter and Wi-Fi hops. Pure stats + rules are unit-tested.</summary>
public static class NetworkProbe
{
    public const string InternetTarget = "1.1.1.1";

    /// <summary>replies: round-trip ms per probe, null = lost. Jitter = mean absolute difference of consecutive replies.</summary>
    public static PingStats Summarize(string target, IReadOnlyList<double?> replies)
    {
        var ok = replies.Where(r => r.HasValue).Select(r => r!.Value).ToList();
        int lost = replies.Count - ok.Count;
        if (ok.Count == 0) return new PingStats(target, replies.Count, lost, 0, 0, 0);
        var sorted = ok.OrderBy(x => x).ToArray();
        double jit = ok.Count < 2 ? 0 : Enumerable.Range(1, ok.Count - 1).Average(i => Math.Abs(ok[i] - ok[i - 1]));
        return new PingStats(target, replies.Count, lost, ok.Average(), Bench.FrametimeStats.Quantile(sorted, 0.95), jit);
    }

    public static async Task<NetworkReport> RunAsync(int count = 20, CancellationToken ct = default)
    {
        var nic = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
            n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
            && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)));
        bool wifi = nic?.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
        var gw = nic?.GetIPProperties().GatewayAddresses.FirstOrDefault(g => g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.Address;
        var tg = gw is null ? Task.FromResult<PingStats?>(null) : PingMany(gw.ToString(), count, ct)!;
        var ti = PingMany(InternetTarget, count, ct);
        return new NetworkReport(wifi, await tg, await ti);
    }

    private static async Task<PingStats?> PingMany(string host, int count, CancellationToken ct)
    {
        var res = new List<double?>(); using var p = new Ping();
        for (int i = 0; i < count && !ct.IsCancellationRequested; i++)
        {
            try { var r = await p.SendPingAsync(host, 1000); res.Add(r.Status == IPStatus.Success ? r.RoundtripTime : null); }
            catch { res.Add(null); }
            await Task.Delay(120, ct).ConfigureAwait(false);
        }
        return res.Count == 0 ? null : Summarize(host, res);
    }

    public static IReadOnlyList<Finding> Evaluate(NetworkReport r)
    {
        var o = new List<Finding>(); var net = r.Internet; var gw = r.Gateway;
        if (net is null || net.Sent == net.Lost) { o.Add(new("net.none", Severity.Warning, Loc.T("ما قدرنا نوصل للإنترنت"), Loc.T("تأكد من الاتصال ثم أعد الفحص."), Array.Empty<string>())); return o; }
        if (net.LossPct >= 1 || (gw?.LossPct ?? 0) >= 1)
            o.Add(new("net.loss", Severity.Critical, Loc.F("الإنترنت يفقد جزء من بياناتك ({0:F0}%) — هذا سبب «الرجوع للخلف» في الألعاب", Math.Max(net.LossPct, gw?.LossPct ?? 0)),
                r.IsWifi ? Loc.T("أنت على الواي فاي: جرّب كيبل شبكة، أو قرّب من الراوتر واستخدم شبكة 5GHz.") : Loc.T("جرّب إعادة تشغيل الراوتر، فحص الكيبل، وتأكد ما في تحميلات شغّالة بالخلفية."), Array.Empty<string>()));
        if (r.IsWifi && (net.JitterMs > 8 || (gw?.AvgMs ?? 0) > 8 || (gw?.JitterMs ?? 0) > 6))
            o.Add(new("net.wifi", Severity.Warning, Loc.T("الواي فاي يسبب لك تأخير وعدم ثبات"),
                Loc.F("الوصول للراوتر ياخذ {0:F0}ms واتصالك يتأرجح {1:F0}ms. الواي فاي بطبيعته غير ثابت؛ كيبل الشبكة (Ethernet) هو أضمن حل للألعاب.", (gw?.AvgMs ?? 0), net.JitterMs), Array.Empty<string>()));
        else if (net.JitterMs > 15)
            o.Add(new("net.jitter", Severity.Warning, Loc.F("اتصالك غير ثابت (يتأرجح {0:F0}ms)", net.JitterMs), Loc.T("عدم الثبات يظهر كلاج متقطع. أوقف التحميلات والبث على الشبكة وقت اللعب."), Array.Empty<string>()));
        if (gw is { AvgMs: > 30 } && !r.IsWifi)
            o.Add(new("net.gw", Severity.Warning, Loc.F("الراوتر بطيء ({0:F0}ms)", gw.AvgMs), Loc.T("الراوتر قريب منك والمفروض أقل من 5ms. غالباً الشبكة مزدحمة أو الراوتر يحتاج إعادة تشغيل."), Array.Empty<string>()));
        if (net.AvgMs > 60 && o.Count == 0)
            o.Add(new("net.ping", Severity.Info, Loc.F("سرعة وصولك للإنترنت {0:F0}ms", net.AvgMs), Loc.T("هذا قياس لأقرب سيرفر عام (1.1.1.1) وليس لسيرفر لعبتك. لو مرتفع فالمشكلة غالباً من شركة الإنترنت أو ازدحام شبكتك، مو من جهازك."), Array.Empty<string>()));
        if (o.Count == 0)
            o.Add(new("net.ok", Severity.Info, Loc.F("شبكتك ممتازة للألعاب — {0:F0}ms وثابتة وبدون فقد بيانات", net.AvgMs), r.IsWifi ? Loc.T("أنت على الواي فاي وهو ثابت حالياً. الكيبل أضمن لكن ما في مشكلة ظاهرة.") : Loc.T("اتصال سلكي مستقر."), Array.Empty<string>()));
        return o;
    }
}
