using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PerfLoop.App.Services;
using PerfLoop.Core.Tweaks;
using PerfLoop.Core;

namespace PerfLoop.App.Pages;

public partial class OptimizePage : UserControl
{
    private readonly Dictionary<string, ToggleButton> _switches = new();
    private readonly Dictionary<string, TextBlock> _notes = new();
    private bool _busy;
    private readonly Dictionary<Profile, TextBlock> _remaining = new();

    public OptimizePage()
    {
        InitializeComponent();
        AddProfile(Profile.Safe, Loc.T("خفيف وآمن"), Loc.T("لأي شخص"), Loc.T("يوقف أشياء في ويندوز تشتغل بالخلفية بدون فايدة لك. أخف خيار، وما تلاحظ أي تغيير في استخدامك."), "IcShield");
        AddProfile(Profile.Gaming, Loc.T("للألعاب"), Loc.T("الأنسب لأغلب اللاعبين"), Loc.T("كل اللي في «خفيف» + تثبيت حركة الماوس للتصويب + إيقاف التسجيل الخفي للألعاب."), "IcGame");
        AddProfile(Profile.Extreme, Loc.T("أقصى تخفيف"), Loc.T("للي يبي أقوى تخفيف"), Loc.T("كل اللي قبله + إيقاف خدمات ويندوز الثانوية وإرسال البيانات. أقوى تخفيف، ويغيّر بعض خدمات ويندوز (وكلها تتراجع)."), "IcBolt");
        BuildList();
    }

    private void AddProfile(Profile p, string name, string tag, string desc, string icon)
    {
        var card = new Border { Style = (Style)FindResource("CardBox"), Margin = new Thickness(p == Profile.Safe ? 0 : 7, 0, p == Profile.Extreme ? 0 : 7, 0) };
        if (p == Profile.Gaming) { card.BorderBrush = UiKit.Res("Accent"); card.Background = UiKit.Res("Card"); }
        var s = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(UiKit.Icon(icon, UiKit.Res(p == Profile.Gaming ? "Accent" : "Muted"), 24));
        head.Children.Add(new TextBlock { Text = name, Style = (Style)FindResource("H2"), Margin = new Thickness(12, 0, 0, 0) });
        s.Children.Add(head);
        s.Children.Add(new TextBlock { Text = tag, Style = (Style)FindResource("Small"), Margin = new Thickness(0, 6, 0, 0), Foreground = UiKit.Res(p == Profile.Gaming ? "Accent" : "Faint") });
        s.Children.Add(new TextBlock { Text = desc, Style = (Style)FindResource("Body"), Margin = new Thickness(0, 12, 0, 12), MinHeight = 92 });
        var rem = new TextBlock { Style = (Style)FindResource("Small"), Margin = new Thickness(0, 0, 0, 10), Text = " " }; _remaining[p] = rem; s.Children.Add(rem);
        var b = new Button { Content = Loc.F("اختر «{0}»", name), Style = (Style)FindResource(p == Profile.Gaming ? "PrimaryButton" : "GhostButton") };
        if (p == Profile.Gaming) { b.FontSize = 14; }
        b.Click += async (_, _) => await ApplyProfile(p, name);
        s.Children.Add(b); card.Child = s; Profiles.Children.Add(card);
    }

    private async Task ApplyProfile(Profile p, string name)
    {
        var plan = Actions.PlanFor(p);
        if (plan.Count == 0) { Svc.Ui.Toast(Loc.F("«{0}» مطبّق بالكامل", name)); return; }
        if (!await Svc.Ui.Confirm(Loc.F("تطبيق «{0}»", name), Loc.F("راح نغيّر {0} إعدادات. كلها تتراجع بضغطة.", plan.Count), plan.Select(x => x.Tweak.Name), Loc.T("طبّق"))) return;
        var r = await Actions.Apply(plan.Select(x => x.Tweak).ToList());
        await SyncStates();
        Svc.Ui.Toast(Actions.Describe(r), r.Errors.Count == 0);
    }

    private void BuildList()
    {
        static int GroupOf(Tweak t) => t.Tags.Any(g => g is "gaming" or "gpu" or "cpu" or "input") ? 0 : t.Tags.Contains("privacy") ? 2 : 1;
        var titles = new[] { (Loc.T("أسرّع ألعابك"), Loc.T("تعديلات تخص الألعاب مباشرة")), (Loc.T("أخفّف ويندوز"), Loc.T("يقلل اللي يشتغل بالخلفية ويحرر ذاكرة ومعالج وقرص")), (Loc.T("خصوصية"), Loc.T("يوقف إرسال المعلومات والمراقبة — فايدته للخصوصية أكثر من الأداء")) };
        int lastGroup = -1;
        foreach (var t in Svc.Catalog.OrderBy(GroupOf).ThenBy(t => t.Risk).ThenBy(t => t.MinProfile))
        {
            if (GroupOf(t) != lastGroup)
            {
                lastGroup = GroupOf(t);
                List.Children.Add(new TextBlock { Text = titles[lastGroup].Item1, Style = (Style)FindResource("H2"), Margin = new Thickness(0, lastGroup == 0 ? 0 : 22, 0, 2) });
                List.Children.Add(new TextBlock { Text = titles[lastGroup].Item2, Style = (Style)FindResource("Small"), Margin = new Thickness(0, 0, 0, 12) });
            }
            var row = new Border { Style = (Style)FindResource("CardBox"), Padding = new Thickness(22, 16, 22, 16), CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 0, 10) };
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(new TextBlock { Text = t.Name, Style = (Style)FindResource("H3") });
            // only flag what needs attention; "safe" is the default so it gets no badge
            void Badge(string text, string key) { var c = ((SolidColorBrush)UiKit.Res(key)).Color; title.Children.Add(new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 1, 9, 2), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Color.FromArgb(34, c.R, c.G, c.B)), Child = new TextBlock { Text = text, FontSize = 11.5, LineHeight = 18, Foreground = new SolidColorBrush(c) } }); }
            if (t.Risk != Risk.Low) Badge(Loc.T("يحتاج انتباه"), "Warn");
            if (t.Impact == Impact.Unproven) Badge(Loc.T("فايدته مو مؤكدة"), "Muted");
            tx.Children.Add(title);
            tx.Children.Add(new TextBlock { Text = t.Description, Style = (Style)FindResource("Body"), Margin = new Thickness(0, 3, 0, 0) });
            // the honest details (how much it really helps + where it comes from) are one click away instead of always on screen
            var (impTxt, _) = t.Impact switch { Impact.Situational => (Loc.T("فايدته تختلف حسب جهازك ولعبتك"), 0), Impact.Quality => (Loc.T("للراحة وليس للفريمات"), 0), Impact.Unproven => (Loc.T("ما في دليل قوي على فايدته"), 0), _ => (Loc.T("فرقه صغير على الفريمات"), 0) };
            var details = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
            if (t.How.Length > 0)
            {
                details.Children.Add(new TextBlock { Text = Loc.T("كيف يشتغل؟"), Style = (Style)FindResource("Small"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) });
                details.Children.Add(new TextBlock { Text = t.How, Style = (Style)FindResource("Small"), Margin = new Thickness(0, 0, 0, 8) });
            }
            // the exact values that change, read from the tweak itself so it can never drift from what is really applied
            var changes = t.Registry.Select(r => r.Path.Split('\\')[^1] + "\\" + r.Name + " = " + (r.Value == RegistryOp.RemoveEntry ? "(removed)" : r.Value))
                .Concat(t.Services.Select(s => "service " + s.Name + " -> " + s.Startup))
                .Concat(t.Commands.Select(c => c.Exe + " " + c.ApplyArgs))
                .Concat(t.PowerScheme is null ? Array.Empty<string>() : new[] { "power plan -> High performance" }).ToList();
            if (changes.Count > 0)
            {
                details.Children.Add(new TextBlock { Text = Loc.T("ما يتغيّر بالضبط:"), Style = (Style)FindResource("Small"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) });
                details.Children.Add(new TextBlock { Text = string.Join(Environment.NewLine, changes.Take(6)), Style = (Style)FindResource("Small"), FontFamily = new FontFamily("Consolas"), FontSize = 11.5, FlowDirection = FlowDirection.LeftToRight, TextWrapping = TextWrapping.Wrap, Foreground = UiKit.Res("Muted"), Margin = new Thickness(0, 0, 0, changes.Count > 6 ? 2 : 8) });
                if (changes.Count > 6) details.Children.Add(new TextBlock { Text = Loc.F("و {0} تغييرات أخرى", changes.Count - 6), Style = (Style)FindResource("Small"), Foreground = UiKit.Res("Muted"), Margin = new Thickness(0, 0, 0, 8) });
            }
            details.Children.Add(new TextBlock { Text = Loc.T("كم يفيد فعلاً؟ ") + impTxt + (t.Evidence.Length > 0 ? ". " + t.Evidence : ""), Style = (Style)FindResource("Small"), Foreground = UiKit.Res("Muted") });
            var more = new TextBlock { Text = Loc.T("كيف يشتغل وكم يفيد؟"), TextDecorations = TextDecorations.Underline, Style = (Style)FindResource("Small"), Foreground = UiKit.Res("Accent"), Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            more.MouseLeftButtonUp += (_, _) => { bool open = details.Visibility != Visibility.Visible; details.Visibility = open ? Visibility.Visible : Visibility.Collapsed; more.Text = open ? Loc.T("إخفاء التفاصيل") : Loc.T("كيف يشتغل وكم يفيد؟"); };
            tx.Children.Add(more); tx.Children.Add(details);
            var note = new TextBlock { Style = (Style)FindResource("Small"), Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
            tx.Children.Add(note); _notes[t.Id] = note;
            var sw = new ToggleButton { Style = (Style)FindResource("Switch"), Margin = new Thickness(20, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            sw.Click += async (_, _) => await Toggle(t, sw);
            _switches[t.Id] = sw;
            Grid.SetColumn(sw, 1); g.Children.Add(tx); g.Children.Add(sw); row.Child = g; List.Children.Add(row);
        }
    }

    private async Task Toggle(Tweak t, ToggleButton sw)
    {
        if (_busy) { sw.IsChecked = !sw.IsChecked; return; }
        _busy = true; bool want = sw.IsChecked == true; sw.IsEnabled = false;
        string? err = null;
        if (want) { var r = await Actions.Apply(new[] { t }); err = r.Errors.FirstOrDefault(); }
        else err = await Actions.Revert(t.Id);
        _busy = false; await SyncStates();
        Svc.Ui.Toast(err is null ? (want ? Loc.F("فُعِّل: {0}", t.Name) : Loc.F("أُلغي: {0}", t.Name)) : Loc.T("تعذّر: ") + err, err is null);
    }

    private async void OnLoaded(object s, RoutedEventArgs e) => await SyncStates();

    private async Task SyncStates()
    {
        var counts = await Task.Run(() => Enum.GetValues<Profile>().ToDictionary(p => p, p => Actions.PlanFor(p).Count));
        foreach (var (p, n) in counts) { _remaining[p].Text = n == 0 ? Loc.T("✓ مطبّق بالكامل") : Loc.F("متبقي {0} تحسينات", n); _remaining[p].Foreground = UiKit.Res(n == 0 ? "Good" : "Faint"); }
        var states = await Task.Run(() => Svc.Catalog.ToDictionary(t => t.Id, t =>
        {
            bool a = false; try { a = Svc.Engine.IsApplied(t); } catch { }
            bool mine = Svc.Engine.IsJournaled(t.Id);
            // we applied it earlier and Windows (an update, another tool) set it back: quietly put it back, since the user asked for it
            if (mine && !a) { try { a = Svc.Engine.Reassert(t); } catch { } }
            return (applied: a, mine: mine);
        }));
        foreach (var t in Svc.Catalog)
        {
            var (a, mine) = states[t.Id]; var sw = _switches[t.Id];
            sw.IsChecked = a; sw.IsEnabled = !(a && !mine);
            var n = _notes[t.Id];
            // the switch shows the REAL state of the system, never just what we remember doing
            n.Visibility = (a && !mine) || (mine && !a) ? Visibility.Visible : Visibility.Collapsed;
            n.Text = mine && !a ? Loc.T("ويندوز رجّع هذا الإعداد بعد ما طبّقناه. فعّله مرة ثانية ليتطبق من جديد.") : Loc.T("مفعّل أصلاً في جهازك (لم نغيّره نحن)");
        }
    }
}
