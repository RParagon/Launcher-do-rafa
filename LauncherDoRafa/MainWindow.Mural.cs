using System.Net.Http.Json;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// MURAL no menu da esquerda: os recados de quem ajudou pela caixinha (os mesmos do mural da caixinha), com reações. Cada
/// launcher liga ou desliga cada emoji de um recado (o servidor guarda só um hash do código anônimo dele). Deixar um
/// recado é pelo botão discreto lá embaixo, que abre a caixinha: o recado vem depois do Pix (o servidor confere o
/// pagamento). Com o serviço configurado, o acesso fica disponível enquanto os recados carregam.
/// </summary>
public partial class MainWindow
{
    private static readonly string[] MuralDefaultReactions = ["❤️", "🔥", "😂", "👏", "🙏"];

    private sealed class MuralItem
    {
        public long Id;
        public string Nick = "", Msg = "";
        public double Ts;
        public Dictionary<string, int> Counts = new();
        public HashSet<string> Mine = new();
    }

    private List<MuralItem> _mural = new();
    private string[] _muralReactions = MuralDefaultReactions;
    private bool _muralDemo;
    private bool _muralLoaded, _muralLoadFailed;
    private Task? _muralLoadTask;

    private void InitMural()
    {
        MuralLeaveGoBtn.Click += (_, _) => OpenDonate();
        MuralStarBtn.Click += (_, _) => OpenUrl(RepoUrl);
        MuralCloseBtn.Click += (_, _) => MuralOverlay.IsVisible = false;
        MuralScroll.ScrollChanged += (_, _) => UpdateMuralFade();
        // depois de cada arranjo da lista (os recados chegaram, a janela mudou): a conta é só uma subtração
        MuralScroll.LayoutUpdated += (_, _) => { if (MuralOverlay.IsVisible) UpdateMuralFade(); };
        Opened += (_, _) => _ = RefreshMuralNavAsync();
        // recado novo chega com o launcher aberto: confere de 10 em 10 minutos (nada com a janela escondida ou no jogo)
        _muralTimer = new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMinutes(10), Avalonia.Threading.DispatcherPriority.Background, async (_, _) =>
        {
            if (!IsVisible || QuietMode.Active || _muralDemo) return;
            await LoadMuralItemsAsync();
            if (MuralOverlay.IsVisible) { MarkMuralSeen(); ShowMural(); }
            if (_mural.Count > 0) NavMuralBtn.IsVisible = true;
            UpdateMuralBadge();
        });
        _muralTimer.Start();
    }

    private Avalonia.Threading.DispatcherTimer? _muralTimer;
    private HashSet<long> _muralNew = new();

    /// <summary>Recados que a pessoa ainda não viu (mais novos que o último que apareceu para ela no MURAL).</summary>
    private int MuralUnseen => _mural.Count(m => m.Ts > _settings.MuralSeenTs + 0.001);

    /// <summary>A bolinha do MURAL no menu: o número de recados novos (menu aberto) ou só o ponto (menu recolhido).</summary>
    private void UpdateMuralBadge()
    {
        var n = MuralOverlay.IsVisible ? 0 : MuralUnseen;
        MuralBadge.IsVisible = MuralDotHost.IsVisible = n > 0;
        MuralBadgeText.Text = n > 99 ? "99+" : n.ToString(Tr.Culture);
        ToolTip.SetTip(NavMuralBtn, n > 0
            ? (n == 1 ? T("1 recado novo no mural") : F("{0} recados novos no mural", n))
            : T("Recados de quem ajudou o projeto: reaja com um clique"));
    }

    /// <summary>Abriu o MURAL: tudo o que está lá agora conta como visto.</summary>
    private void MarkMuralSeen()
    {
        if (_mural.Count == 0 || _muralDemo) return;
        var newest = _mural.Max(m => m.Ts);
        if (newest <= _settings.MuralSeenTs) return;
        _settings.MuralSeenTs = newest;
        _settings.Save();
    }

    /// <summary>Na abertura, busca os recados sem condicionar a navegação à resposta do servidor.</summary>
    private async Task RefreshMuralNavAsync()
    {
        if (PreviewMode) return;
        await LoadMuralItemsAsync();
        // Se a página foi aberta durante a consulta, OpenMural captura os novos antes de marcar como vistos.
        UpdateMuralBadge();
    }

    private Task LoadMuralItemsAsync()
    {
        // Abrir a página enquanto a consulta inicial está pendente reutiliza o mesmo pedido.
        if (_muralLoadTask is { IsCompleted: false }) return _muralLoadTask;
        return _muralLoadTask = FetchMuralItemsAsync();
    }

    private async Task FetchMuralItemsAsync()
    {
        if (_muralDemo || !Online.Enabled(_cfg)) return;
        _muralLoadFailed = false;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            var url = $"{_cfg.OnlineUrl.TrimEnd('/')}/doar/mural?uid={Uri.EscapeDataString(_settings.InstallId)}";
            using var doc = await GitHub.Http.GetFromJsonAsync<JsonDocument>(url, timeout.Token);
            if (doc is null) { _muralLoadFailed = true; return; }
            var root = doc.RootElement;
            if (root.TryGetProperty("reacoes", out var r) && r.ValueKind == JsonValueKind.Array)
            {
                var list = r.EnumerateArray().Select(e => e.GetString() ?? "").Where(e => e.Length > 0).ToArray();
                if (list.Length > 0) _muralReactions = list;
            }
            var items = new List<MuralItem>();
            foreach (var m in root.GetProperty("mensagens").EnumerateArray())
            {
                var it = new MuralItem
                {
                    Id = m.TryGetProperty("id", out var id) ? id.GetInt64() : 0,
                    Nick = m.GetProperty("nick").GetString() ?? "",
                    Msg = m.GetProperty("msg").GetString() ?? "",
                    Ts = m.GetProperty("ts").GetDouble(),
                };
                if (m.TryGetProperty("reacoes", out var c) && c.ValueKind == JsonValueKind.Object)
                    foreach (var p in c.EnumerateObject()) it.Counts[p.Name] = p.Value.GetInt32();
                if (m.TryGetProperty("minhas", out var mine) && mine.ValueKind == JsonValueKind.Array)
                    foreach (var e in mine.EnumerateArray()) it.Mine.Add(e.GetString() ?? "");
                items.Add(it);
            }
            // reação ainda a caminho do servidor: vale o que a pessoa clicou, não o que ele tinha antes
            foreach (var (key, on) in _reactionWants)
                if (items.FirstOrDefault(m => m.Id == key.Id) is { } pending) SetReaction(pending, key.Emoji, on);
            _mural = items;
            RenderLibNow();
            _muralLoaded = true;
        }
        catch { _muralLoadFailed = true; /* conserva os recados já carregados */ }
    }

    /// <summary>Quanto a caixinha já arrecadou (null = o servidor ainda não diz), quantos Pix e a meta em reais.</summary>
    private double? _muralRaised;
    private int _muralDonations, _muralGoal = 5000;

    private async Task LoadMuralRaisedAsync()
    {
        if (_muralDemo || !Online.Enabled(_cfg)) return;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var doc = await GitHub.Http.GetFromJsonAsync<JsonDocument>($"{_cfg.OnlineUrl.TrimEnd('/')}/doar/meta", timeout.Token);
            if (doc is null) return;
            var root = doc.RootElement;
            if (root.TryGetProperty("meta", out var g) && g.TryGetInt32(out var goal) && goal > 0) _muralGoal = goal;
            if (root.TryGetProperty("arrecadado", out var a) && a.TryGetDouble(out var raised)) _muralRaised = raised;
            if (root.TryGetProperty("doacoes", out var n) && n.TryGetInt32(out var count)) _muralDonations = count;
        }
        catch { /* sem o total agora: o quadro fica escondido */ }
    }

    /// <summary>O quadro do topo: "R$ 1.234 arrecadados de R$ 5.000", quantas doações e a barra até a meta.</summary>
    private void ShowMuralRaised()
    {
        if (_muralRaised is not { } raised || raised <= 0) { MuralRaisedBox.IsVisible = false; MuralRaisedCount.Text = ""; return; }
        var money = Tr.Culture.Name.StartsWith("pt") ? new System.Globalization.CultureInfo("pt-BR") : Tr.Culture;
        MuralRaisedText.Text = "R$ " + raised.ToString(raised >= 100 ? "N0" : "N2", money);
        MuralRaisedGoal.Text = F("de R$ {0}", _muralGoal.ToString("N0", money));
        MuralRaisedCount.Text = (_muralDonations == 1 ? T("1 doação") : F("{0} doações", _muralDonations.ToString("N0", Tr.Culture))) + ". ";
        MuralRaisedBar.Value = Math.Clamp(raised * 100 / _muralGoal, 2, 100);
        ToolTip.SetTip(MuralRaisedBox, T("O que já chegou para o projeto. Obrigado a todo mundo que ajudou! 💜"));
        MuralRaisedBox.IsVisible = true;
        ShowSprintMark(MuralMarkLayer, MuralMarkText, raised, _muralGoal);
        return;
    }

    /// <summary>A sombra de baixo: aparece enquanto tem recado para baixo e some ao chegar no fim.</summary>
    private void UpdateMuralFade()
    {
        var max = MuralScroll.Extent.Height - MuralScroll.Viewport.Height;
        MuralFadeBottom.Opacity = max > 1 ? Math.Clamp((max - MuralScroll.Offset.Y) / 40, 0, 1) : 0;
    }

    /// <summary>Os valores rápidos da caixinha no Mural (só no Pix, em reais): o escolhido já vai marcado na janela da doação.</summary>
    private void BuildMuralAmounts()
    {
        MuralAmounts.Children.Clear();
        MuralAmounts.IsVisible = Tr.Lang == "pt";
        if (!MuralAmounts.IsVisible) return;
        foreach (var v in DonateValues)
        {
            var b = new Button
            {
                Classes = { "libfilter" }, Content = Money(v), CornerRadius = new CornerRadius(8), Height = 28, Padding = new Thickness(0), FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(v == DonateValues[0] ? 0 : 6, 0, 0, 0),
            };
            b.Classes.Set("selected", v == _donateValue);
            b.Click += (_, _) => { _donateValue = v; BuildMuralAmounts(); };
            MuralAmounts.Children.Add(b);
        }
    }

    private void OpenMural()
    {
        MuralOverlay.IsVisible = true;
        MuralLeaveBtn.IsVisible = DonateOn;
        MuralDonateArt.Source ??= LoadArt("art/p45.jpg", 800); // a caixinha com uma arte do GTA VI por trás
        BuildMuralAmounts();
        MuralStarsText.Text = StarsCount.Text is { Length: > 0 } n ? F("{0} estrelas no GitHub", n) : T("O launcher no GitHub");
        // os que eram novos ganham o NOVO nesta abertura (depois contam como vistos)
        _muralNew = _mural.Where(m => m.Ts > _settings.MuralSeenTs + 0.001).Select(m => m.Id).ToHashSet();
        MarkMuralSeen();
        UpdateMuralBadge();
        var loading = _muralDemo ? Task.CompletedTask : LoadMuralItemsAsync();
        ShowMural();
        if (!_muralDemo) _ = LoadMuralRaisedAsync().ContinueWith(_ => Avalonia.Threading.Dispatcher.UIThread.Post(ShowMuralRaised));
        if (!_muralDemo) _ = loading.ContinueWith(_ => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _muralNew.UnionWith(_mural.Where(m => m.Ts > _settings.MuralSeenTs + 0.001).Select(m => m.Id));
            MarkMuralSeen(); UpdateMuralBadge(); ShowMural();
        }));
    }

    private void ShowMural()
    {
        ShowMuralRaised();
        Avalonia.Threading.Dispatcher.UIThread.Post(UpdateMuralFade, Avalonia.Threading.DispatcherPriority.Background);
        MuralList.Children.Clear();
        _reactionChips.Clear();
        MuralNote.Text = _mural.Count == 0 ? "" : F("{0} recados", _mural.Count);
        if (_mural.Count == 0)
        {
            MuralList.Children.Add(new TextBlock
            {
                Text = _muralLoadFailed ? T("Não deu para carregar o mural. Abra novamente para tentar de novo.")
                    : !_muralLoaded && !_muralDemo && Online.Enabled(_cfg) ? T("Carregando…")
                    : DonateOn ? T("Ainda vazio. Que tal ser o primeiro?") : T("Ainda não tem recado no mural."),
                FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#80FFFFFF")), TextWrapping = TextWrapping.Wrap,
            });
            return;
        }
        foreach (var it in _mural) MuralList.Children.Add(MuralCard(it));
    }

    private Control MuralCard(MuralItem it)
    {
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new TextBlock { Text = it.Nick, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#FFD166")) });
        head.Children.Add(new TextBlock { Text = Ago(it.Ts), FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#B8B2C6")), VerticalAlignment = VerticalAlignment.Center });
        if (_muralNew.Contains(it.Id))
            head.Children.Add(VersionPill(T("NOVO"), "#FF7AA2"));
        var reactions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var emoji in _muralReactions) reactions.Children.Add(ReactionChip(it, emoji));
        var box = new StackPanel { Spacing = 3 };
        box.Children.Add(head);
        box.Children.Add(new TextBlock { Text = it.Msg, FontSize = 13, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        box.Children.Add(reactions);
        return new Border
        {
            Background = new SolidColorBrush(Color.Parse("#0AFFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse("#1FFFFFFF")),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10), Child = box,
        };
    }

    /// <summary>Os botões de reação que estão na tela: reagir muda só o botão clicado (remontar o mural travava a tela).</summary>
    private readonly Dictionary<(long Id, string Emoji), Button> _reactionChips = new();
    /// <summary>As reações que ainda estão indo para o servidor: o que a pessoa quer (o último clique) em cada uma.</summary>
    private readonly Dictionary<(long Id, string Emoji), bool> _reactionWants = new();

    private Button ReactionChip(MuralItem it, string emoji)
    {
        var chip = new Button
        {
            Padding = new Thickness(9, 3), Margin = new Thickness(0, 0, 6, 4), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
        };
        var key = (it.Id, emoji);
        _reactionChips[key] = chip;
        PaintReaction(it, emoji);
        chip.Click += (_, _) => ToggleReaction(key);
        return chip;
    }

    private void PaintReaction(MuralItem it, string emoji)
    {
        if (!_reactionChips.TryGetValue((it.Id, emoji), out var chip)) return;
        var n = it.Counts.GetValueOrDefault(emoji);
        var mine = it.Mine.Contains(emoji);
        var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        label.Children.Add(new TextBlock { Text = emoji, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Segoe UI Emoji, Apple Color Emoji, Noto Color Emoji") });
        if (n > 0)
            label.Children.Add(new TextBlock
            {
                Text = n.ToString("N0", Tr.Culture), FontSize = 11, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.Parse(mine ? "#FFFFFF" : "#B3FFFFFF")),
            });
        chip.Content = label;
        chip.Background = new SolidColorBrush(Color.Parse(mine ? "#55FF2A6D" : "#14FFFFFF"));
        chip.BorderBrush = new SolidColorBrush(Color.Parse(mine ? "#FF7AA2" : "#26FFFFFF"));
        ToolTip.SetTip(chip, mine ? T("Tirar a sua reação") : T("Reagir"));
    }

    /// <summary>Liga ou desliga a reação num recado, com a conta junto (nada se já está assim).</summary>
    private static void SetReaction(MuralItem it, string emoji, bool on)
    {
        if (on ? !it.Mine.Add(emoji) : !it.Mine.Remove(emoji)) return;
        it.Counts[emoji] = Math.Max(0, it.Counts.GetValueOrDefault(emoji) + (on ? 1 : -1));
    }

    /// <summary>
    /// O clique: muda na tela na hora, sem esperar o servidor. O envio vai por trás, uma fila por reação: dá para clicar em
    /// várias seguidas, e cliques repetidos na mesma viram só o último.
    /// </summary>
    private void ToggleReaction((long Id, string Emoji) key)
    {
        if (_mural.FirstOrDefault(m => m.Id == key.Id) is not { } it) return;
        var before = it.Mine.Contains(key.Emoji);
        SetReaction(it, key.Emoji, !before);
        PaintReaction(it, key.Emoji);
        if (_muralDemo || !Online.Enabled(_cfg)) return;
        var sending = _reactionWants.ContainsKey(key);
        _reactionWants[key] = !before;
        if (!sending) _ = SendReactionAsync(key, before);
    }

    /// <summary>Leva a reação ao servidor até ele ficar como a pessoa deixou (lá, cada pedido inverte). Sem resposta, volta só ela.</summary>
    private async Task SendReactionAsync((long Id, string Emoji) key, bool server)
    {
        int? total = null;
        var failed = false;
        for (var tries = 0; _reactionWants[key] != server; tries++)
        {
            failed = tries >= 6;
            if (failed) break;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                using var resp = await GitHub.Http.PostAsync($"{_cfg.OnlineUrl.TrimEnd('/')}/doar/reagir",
                    Json(new { id = key.Id, uid = _settings.InstallId, emoji = key.Emoji }), timeout.Token);
                resp.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(timeout.Token));
                server = doc.RootElement.TryGetProperty("ligada", out var l) ? l.GetBoolean() : !server;
                total = doc.RootElement.TryGetProperty("total", out var t) ? t.GetInt32() : null;
            }
            catch { failed = true; break; }
        }
        _reactionWants.Remove(key);
        if (_mural.FirstOrDefault(m => m.Id == key.Id) is not { } it) return; // o recado saiu do mural enquanto isso
        SetReaction(it, key.Emoji, server);
        if (total is { } n) it.Counts[key.Emoji] = n;
        PaintReaction(it, key.Emoji);
        if (failed) MuralNote.Text = T("Não deu para reagir agora. Tente de novo daqui a pouco.");
    }

    /// <summary>Para as prévias: a bolinha de recados novos no menu (aberto ou recolhido), sem abrir o mural.</summary>
    internal void DemoMuralBadge(bool collapsed)
    {
        _muralDemo = true;
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        _mural = Enumerable.Range(0, 5).Select(i => new MuralItem { Id = i + 1, Nick = "A", Msg = "oi", Ts = now - i * 600 }).ToList();
        _settings.MuralSeenTs = now - 2500; // 4 novos
        NavMuralBtn.IsVisible = true;
        DemoLibrary(collapsed);
        UpdateMuralBadge();
    }

    /// <summary>Para as prévias: o mural com recados e reações de exemplo.</summary>
    internal void DemoMural(bool sprint = false)
    {
        _muralDemo = true;
        // muralmeta: o total perto da meta curta (a marca dos R$ 1.500 na barra)
        if (sprint) _sprint = new DonationSprint(1500, 1173.49, 175, DateTimeOffset.Now.AddHours(20), false);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        _mural =
        [
            new() { Id = 1, Nick = "Juvitando", Msg = "Bora tropa! Launcher brabo demais, valeu Rafa!", Ts = now - 600, Counts = new() { ["❤️"] = 24, ["🔥"] = 11 }, Mine = ["❤️"] },
            new() { Id = 2, Nick = "Anônimo", Msg = "Feliz Natal pra galera dos ports", Ts = now - 7200, Counts = new() { ["🙏"] = 6, ["👏"] = 3 } },
            new() { Id = 3, Nick = "Kaique", Msg = "Rodando liso no sixmoon com o controle, top demais", Ts = now - 90000, Counts = new() { ["🔥"] = 8, ["😂"] = 1 } },
            new() { Id = 4, Nick = "Bia", Msg = "Meu primeiro Pix pra um projeto de jogo, obrigado por tudo! Joguei a noite inteira com o Donnie", Ts = now - 120000, Counts = new() { ["❤️"] = 15 } },
            new() { Id = 5, Nick = "Leo", Msg = "Valeu Rafa, o mod menu ficou muito bom", Ts = now - 160000, Counts = new() { ["👏"] = 4 } },
        ];
        _muralRaised = sprint ? 1173.49 : 1847.5;
        _muralDonations = sprint ? 175 : 212;
        NavMuralBtn.IsVisible = true;
        _settings.MuralSeenTs = now - 3600; // o primeiro é novo
        OpenPage(MuralOverlay, OpenMural);
        MuralLeaveBtn.IsVisible = true;
    }
}
