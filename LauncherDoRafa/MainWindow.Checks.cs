using System.Diagnostics;
using System.Net.Http.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// "Seu PC está pronto?" (PcCheck) na tela: o botão ao lado de "Sua placa" (verde, amarelo ou vermelho), a janela com
/// cada item e o que fazer, e o aviso antes do JOGAR quando tem algo vermelho ("JOGAR MESMO ASSIM" não pergunta de novo
/// sobre aqueles avisos nesta placa e neste port). E os botões que resolvem: os mesmos dos erros conhecidos.
/// </summary>
public partial class MainWindow
{
    private List<PcItem> _pcItems = new();
    private int _pcCheckRun;
    private FixAction _statusFix, _preloadFix;
    /// <summary>O port do "TROCAR" do aviso no status (KnownProblem.PortTarget). null = o que ChangePortTarget escolhe.</summary>
    private string? _statusPortTarget;

    private void SetupChecks()
    {
        PcCheckBtn.Click += (_, _) => OpenPcCheck(beforePlay: false);
        PcCheckCloseBtn.Click += (_, _) => PcCheckOverlay.IsVisible = false;
        PcCheckXBtn.Click += (_, _) => PcCheckOverlay.IsVisible = false;
        PcCheckRecheckBtn.Click += async (_, _) => { _settings.MeshShaderChecks.Remove(GpuInfo.Current); await RunPcCheckAsync(); };
        PcCheckPlayBtn.Click += async (_, _) =>
        {
            foreach (var item in PcBlockers()) _settings.PcCheckIgnored.Add(PcIgnoreKey(item.Code));
            _settings.Save();
            PcCheckOverlay.IsVisible = false;
            await LaunchAsync();
        };
        StatusActionBtn.Click += async (_, _) => await DoFixAsync(_statusFix, _statusPortTarget);
        PreloadFixBtn.Click += async (_, _) => await DoFixAsync(_preloadFix);
    }

    private string PcIgnoreKey(string code) => $"{GpuInfo.Current}|{PortKey}|{code}";

    /// <summary>Os vermelhos que a pessoa ainda não mandou ignorar: param o JOGAR com o aviso.</summary>
    private List<PcItem> PcBlockers() =>
        _pcItems.Where(i => i.Level == PcItem.Bad && !_settings.PcCheckIgnored.Contains(PcIgnoreKey(i.Code))).ToList();

    /// <summary>A pasta onde o port escolhido grava (shaders, saves): é o disco que precisa de espaço.</summary>
    private string? PortDataDir() => IsAmd ? XenDir : IsCoolFox ? CoolFox.Home : IsFoxhound ? Foxhound.Home : IsVamdLike ? VamdDir : IsMandy ? Mandy.Home : IsJaxeNv ? JaxeNvidia.Home : IsScarlett ? Scarlett.Home : IsOldWolf ? OldWolf.Home : IsBelobug ? Belobug.Home : IsRevive ? Revive.Home : IsBogdy ? Bogdy.Home : IsLarpAny ? CurLarp.Home : IsSandBar ? SandBar.Home : IsMiniVi ? MiniVi.Home : IsTuring ? Turing.Home : IsReVictory ? ReVictory.Home : IsLeila ? Leila.Home : IsWhiplash ? Whiplash.Home(PortKey) : IsXmem ? Xmem.Root : IsLarpXmem ? LarpXmem.Home : IsPengVin ? PengVin.Home : IsSixmoon ? Sixmoon.Home : IsDonnie ? Donnie.Home : IsDarner ? Darner.Home : VictorySettings.Home;

    /// <summary>RAM e memória da placa de quem joga bem cada port (do servidor; uma vez por port nesta abertura).</summary>
    private readonly Dictionary<string, (double? RamLow, double? RamMid, double? VramLow, double? VramMid, int Pcs)?> _requirements = new();

    /// <summary>
    /// Compara o PC com o de quem joga bem o port (pelo launcher, nos últimos 30 dias): abaixo de 3 de cada 4 deles na
    /// RAM ou na placa, amarelo com o preset mais leve; parecido, verde. Sem servidor ou com poucos PCs: nada.
    /// </summary>
    private async Task<PcItem?> RequirementItemAsync(string port)
    {
        if (!Online.Enabled(_cfg)) return null;
        if (!_requirements.TryGetValue(port, out var req))
        {
            try
            {
                using var doc = await GitHub.Http.GetFromJsonAsync<System.Text.Json.JsonDocument>(
                    $"{_cfg.OnlineUrl.TrimEnd('/')}/requisitos?port={Uri.EscapeDataString(port)}", _cts.Token);
                static double? Stat(System.Text.Json.JsonElement e, string key, string which) =>
                    e.TryGetProperty(key, out var o) && o.ValueKind == System.Text.Json.JsonValueKind.Object
                    && o.TryGetProperty(which, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.Number ? v.GetDouble() : null;
                var root = doc!.RootElement;
                req = (Stat(root, "ram", "p25"), Stat(root, "ram", "median"), Stat(root, "vram", "p25"), Stat(root, "vram", "median"),
                       root.TryGetProperty("pcs", out var n) ? n.GetInt32() : 0);
            }
            catch { req = null; } // servidor antigo ou fora do ar: tenta na próxima abertura
            _requirements[port] = req;
        }
        if (req is not { Pcs: >= 5 } r || r.RamLow is null && r.VramLow is null) return null;
        var ramBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        double? ram = ramBytes > 0 ? Math.Round(ramBytes / (double)(1L << 30)) : null;
        double? vram = GpuInfo.VideoMemory > 0 ? Math.Round(GpuInfo.VideoMemory / (double)(1UL << 30)) : null;
        var lowRam = ram is { } a && r.RamLow is { } la && a < la;
        var lowVram = vram is { } b && r.VramLow is { } lb && b < lb;
        string Gb(double? v) => v is { } x ? x.ToString("0", Tr.Culture) : "?";
        var name = PortName(port);
        // numa RTX 20 de até 6 GB com até 24 GB de RAM: só uma frase lembrando que o Turing é feito para esse PC
        var turingHint = lowVram && port != Turing.Key && Turing.LowSpecPc && FrameGenCard.RtxSeries(GpuName()) == 20
            ? " " + Tr.T("O Turing (na lista de ports) é feito para PCs assim: RTX 20, placa de 6 GB e 16 GB de RAM.") : "";
        if (lowRam || lowVram)
            return new PcItem("req", PcItem.Warn, Tr.T("Abaixo de quem joga bem este port"),
                Tr.F("3 de cada 4 PCs que jogam bem o {0} têm {1} GB de RAM ou mais e {2} GB na placa ou mais. O seu: {3} GB de RAM e {4} GB na placa. Pode rodar, mas com mais quedas: o preset mais leve ajuda.",
                     name, Gb(r.RamLow), Gb(r.VramLow), Gb(ram), Gb(vram)) + turingHint,
                LightPreset is not null ? FixAction.PresetPerformance : FixAction.None,
                LightPreset is { } lp ? Tr.F("USAR O PRESET {0}", Tr.T(lp.Name).ToUpper(Tr.Culture)) : "");
        return new PcItem("req", PcItem.Ok, Tr.T("Parecido com quem joga bem este port"),
            Tr.F("Quem joga bem o {0} costuma ter {1} GB de RAM e {2} GB na placa ({3} PCs pelo launcher). O seu: {4} GB e {5} GB.",
                 name, Gb(r.RamMid), Gb(r.VramMid), r.Pcs, Gb(ram), Gb(vram)));
    }

    private async Task RunPcCheckAsync()
    {
        if (PreviewMode) return; // a prévia mostra os itens de exemplo (DemoPcItems)
        var run = ++_pcCheckRun;
        var full = GpuInfo.Current;
        var gpu = GpuName();
        bool? mesh = _settings.MeshShaderChecks.TryGetValue(full, out var cached) ? cached : null;
        if (mesh is null && full.Length > 0 && OperatingSystem.IsWindows())
        {
            mesh = await Task.Run(PcCheck.MeshShaders); // uns 100 ms, uma vez por placa e driver
            if (mesh is { } v) { _settings.MeshShaderChecks[full] = v; _settings.Save(); }
        }
        ErrorReports.GpuMeshChecked = mesh is null ? null : mesh.Value ? "1" : "0";
        var port = PortKey;
        var game = HasFolder ? _settings.GamePath : null;
        var data = PortDataDir();
        List<PcItem> items;
        var frameGen = FrameGenOn();
        try { items = await Task.Run(() => PcCheck.Run(port, game, data, gpu, mesh, frameGen)); }
        catch { return; }
        if (await RequirementItemAsync(port) is { } req) items.Add(req); // o seu PC x quem joga bem este port
        // o TDR que o launcher subiu depois de um "device removed": fica na lista com o DESFAZER
        if (_settings.TdrBefore is not null && Tdr.Raised(Tdr.Current().Delay))
            items.Add(new PcItem("tdr", PcItem.Ok, T("Tempo da placa (TDR): 10 segundos"),
                T("O launcher deu mais tempo para a placa depois de uma queda \"device removed\". Se preferir o padrão do Windows (2 segundos), desfaça."),
                FixAction.TdrUndo, T("DESFAZER")));
        if (run != _pcCheckRun) return; // trocou de port ou de pasta enquanto isso
        _pcItems = items;
        ShowPcCheckButton();
        if (PcCheckOverlay.IsVisible) FillPcCheck();
    }

    /// <summary>O Frame Generation está ligado nas opções do port escolhido (um FRAMEGEN/FRAME_GEN com valor de ligado)?</summary>
    private bool FrameGenOn()
    {
        try
        {
            return PortSettingsNow().Any(kv =>
                (kv.Key.Contains("FRAMEGEN", StringComparison.OrdinalIgnoreCase) || kv.Key.Contains("FRAME_GEN", StringComparison.OrdinalIgnoreCase))
                && kv.Value.Trim().ToLowerInvariant() is { Length: > 0 } v && v is not ("0" or "off" or "false" or "no" or "auto" or "none" or "desligado"));
        }
        catch { return false; }
    }

    private void ShowPcCheckButton()
    {
        var bad = _pcItems.Count(i => i.Level == PcItem.Bad);
        var warn = _pcItems.Count(i => i.Level == PcItem.Warn);
        PcCheckBtn.Content = bad > 0 ? (bad == 1 ? T("✕ 1 PROBLEMA") : F("✕ {0} PROBLEMAS", bad))
            : warn > 0 ? (warn == 1 ? T("⚠ 1 AVISO") : F("⚠ {0} AVISOS", warn))
            : T("✓ PC PRONTO");
        PcCheckBtn.Foreground = bad > 0 ? Red : warn > 0 ? Yellow : Green;
        PcCheckBtn.IsVisible = _pcItems.Count > 0;
    }

    private void OpenPcCheck(bool beforePlay)
    {
        PcCheckTitle.Text = (beforePlay ? T("Antes de jogar") : T("Seu PC está pronto?")).ToUpper(Tr.Culture);
        PcCheckSub.Text = beforePlay
            ? T("Achamos algo que costuma impedir o jogo de rodar. Dá para resolver aqui, ou jogar mesmo assim.")
            : F("O que mais derruba o jogo, conferido no seu PC para o {0}.", PortDisplayName);
        PcCheckPlayBtn.IsVisible = beforePlay;
        _pcOkOpen = false;
        FillPcCheck();
        PcCheckOverlay.IsVisible = true;
    }

    /// <summary>Os itens sem problema ficam recolhidos numa linha só ("5 itens conferidos"); Mostrar abre.</summary>
    private bool _pcOkOpen;

    private void FillPcCheck()
    {
        PcCheckList.Children.Clear();
        PcCheckCounts.Children.Clear();
        int bad = _pcItems.Count(i => i.Level == PcItem.Bad), warn = _pcItems.Count(i => i.Level == PcItem.Warn), ok = _pcItems.Count(i => i.Level == PcItem.Ok);
        // o resumo em cima: quantos problemas, avisos e itens certos, antes da lista
        // maquete: pílulas cheias, em minúsculas (.pill .r / .y / verde)
        if (bad > 0) PcCheckCounts.Children.Add(MkPill((bad == 1 ? T("1 PROBLEMA") : F("{0} PROBLEMAS", bad)).ToLower(Tr.Culture), "#2BFF2A6D", "#FF8AB0"));
        if (warn > 0) PcCheckCounts.Children.Add(MkPill((warn == 1 ? T("1 AVISO") : F("{0} AVISOS", warn)).ToLower(Tr.Culture), "#24FFD166", "#FFD166"));
        if (ok > 0) PcCheckCounts.Children.Add(MkPill(F("{0} OK", ok).ToLower(Tr.Culture), "#243DDC97", "#7CF0BE"));
        var first = true;
        foreach (var item in _pcItems.Where(i => i.Level > PcItem.Ok || _pcOkOpen).OrderByDescending(i => i.Level))
        {
            PcCheckList.Children.Add(PcRow(item, first));
            first = false;
        }
        if (ok > 0 && !_pcOkOpen)
        {
            var show = new Button { Classes = { "mklk" }, Content = T("Mostrar"), VerticalAlignment = VerticalAlignment.Center };
            show.Click += (_, _) => { _pcOkOpen = true; FillPcCheck(); };
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            line.Children.Add(new TextBlock
            {
                Text = ok == 1 ? T("1 item conferido, sem problema") : F("{0} itens conferidos, sem problema", ok),
                FontSize = 12, Foreground = Green, VerticalAlignment = VerticalAlignment.Center,
            });
            Grid.SetColumn(show, 1);
            line.Children.Add(show);
            PcCheckList.Children.Add(new Border { Padding = new Thickness(43, 10, 0, 4), Child = line });
        }
    }

    /// <summary>A pílula da maquete (.pill): texto em negrito 10, fundo da cor bem fraco.</summary>
    private static Border MkPill(string text, string bg, string fg) => new()
    {
        Background = new SolidColorBrush(Color.Parse(bg)), CornerRadius = new CornerRadius(999), Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(fg)) },
    };

    // os ícones da maquete para cada item (lucide)
    private const string IcoMemory = "M6,19 L6,17 M10,19 L10,17 M14,19 L14,17 M18,19 L18,17 M8,11 L8,9 M16,11 L16,9 M4,7 L20,7 A2,2 0 0 1 22,9 L22,10.27 A2,2 0 0 0 22,13.73 L22,17 L2,17 L2,13.73 A2,2 0 0 0 2,10.27 L2,9 A2,2 0 0 1 4,7 Z";
    private const string IcoFileX = "M15,2 L6,2 A2,2 0 0 0 4,4 L4,20 A2,2 0 0 0 6,22 L18,22 A2,2 0 0 0 20,20 L20,7 Z M14,2 L14,8 L20,8 M9.5,12.5 L14.5,17.5 M14.5,12.5 L9.5,17.5";
    private const string IcoDrive = "M22,12 L2,12 M5.45,5.11 L2,12 L2,18 A2,2 0 0 0 4,20 L20,20 A2,2 0 0 0 22,18 L22,12 L18.55,5.11 A2,2 0 0 0 16.76,4 L7.24,4 A2,2 0 0 0 5.45,5.11 Z M6,16 L6.01,16 M10,16 L10.01,16";
    private const string IcoGauge = "M12,14 L16,10 M3.34,19 A10,10 0 1 1 20.66,19";
    private const string IcoPcFolder = "M20,20 A2,2 0 0 0 22,18 L22,8 A2,2 0 0 0 20,6 L12.1,6 A2,2 0 0 1 10.39,5.1 L9.6,3.9 A2,2 0 0 0 7.93,3 L4,3 A2,2 0 0 0 2,5 L2,18 A2,2 0 0 0 4,20 Z";
    private const string IcoShield = "M20,13 C20,18 16.5,20.5 12.34,21.95 A1,1 0 0 1 11.67,21.94 C7.5,20.5 4,18 4,13 L4,6 A1,1 0 0 1 5,5 C7,5 9.5,3.8 11.24,2.28 A1.17,1.17 0 0 1 12.76,2.28 C14.51,3.81 17,5 19,5 A1,1 0 0 1 20,6 Z";
    private const string IcoCpu = "M6,4 L18,4 A2,2 0 0 1 20,6 L20,18 A2,2 0 0 1 18,20 L6,20 A2,2 0 0 1 4,18 L4,6 A2,2 0 0 1 6,4 Z M9,9 L15,9 L15,15 L9,15 Z M15,2 L15,4 M15,20 L15,22 M2,15 L4,15 M2,9 L4,9 M20,15 L22,15 M20,9 L22,9 M9,2 L9,4 M9,20 L9,22";

    /// <summary>Uma linha por item, como a .li da maquete: o ícone na cor do nível, o texto e o botão que resolve.</summary>
    private Control PcRow(PcItem item, bool first = false)
    {
        var color = item.Level switch { PcItem.Bad => "#FF6A95", PcItem.Warn => "#FFD166", _ => "#3DDC97" };
        var icon = item.Code switch
        {
            "memory" => IcoMemory, "marker" => IcoFileX, "disk" => IcoDrive, "folder" or "gamefiles" => IcoPcFolder,
            "smartapp" => IcoShield, "hags" or "mesh" => IcoCpu, _ => IcoGauge,
        };
        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = item.Title, FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        if (item.Detail.Length > 0)
            text.Children.Add(new TextBlock { Text = item.Detail, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")), TextWrapping = TextWrapping.Wrap });
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var sq = IconSquare(icon, color);
        sq.Margin = new Thickness(0, 0, 11, 0);
        row.Children.Add(sq);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        if (item.Fix != FixAction.None && (item.Level > PcItem.Ok || item.Fix == FixAction.TdrUndo)) // o desfazer do TDR fica mesmo no verde
        {
            var fix = item.Fix;
            // a primeira (o problema mais grave) em gradiente, as outras de vidro, como na maquete
            var btn = new Button { Content = Cap(item.FixLabel), Classes = { first && item.Level == PcItem.Bad ? "mk1" : "mk2" }, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            btn.Click += async (_, _) => await DoFixAsync(fix);
            Grid.SetColumn(btn, 2);
            row.Children.Add(btn);
        }
        return new Border
        {
            Padding = new Thickness(0, 10), Child = row,
            BorderBrush = new SolidColorBrush(Color.Parse("#10FFFFFF")), BorderThickness = new Thickness(0, 0, 0, 1),
        };
    }

    // ------------------------------------------------------------------ recomendado para a sua placa (do servidor)

    /// <summary>Uma versão caindo muito (a instalada) e uma bem melhor do mesmo port.</summary>
    private sealed record VersionAdvice(string Bad, double BadRate, string Best, double BestRate);

    /// <summary>A configuração que mais rende na placa da pessoa (pelo menos 2 PCs com FPS em jogo).</summary>
    private sealed record RecommendedConfig(string Port, string Label, double Fps, int Pcs, Dictionary<string, string> Settings);

    private VersionAdvice? _versionAdvice;

    /// <summary>
    /// A versão do port em que o mod menu está mais estável pelos dados do servidor (mod_best_version): quedas e "não
    /// abriu" de todas as partidas, entre as versões em que o mod menu liga. Rate = taxa de falha; Sessions = partidas.
    /// Mine* = a instalada (Sessions 0 = sem dados).
    /// </summary>
    private sealed record ModVersionAdvice(string Port, string Best, double BestRate, int BestSessions, double MineRate, int MineSessions);
    private ModVersionAdvice? _modVersion;
    private RecommendedConfig? _recommended;

    /// <summary>
    /// Pergunta ao servidor (/recomenda) como estão as versões do port escolhido e qual configuração rende mais na
    /// placa. Versão instalada com 30% ou mais de quedas (10 partidas ou mais) e outra com no máximo metade disso: avisa
    /// lá em cima, com o botão que troca (menos no Donnie, o nosso port). Sem servidor: nada.
    /// </summary>
    private async Task LoadRecommendAsync()
    {
        if (!Online.Enabled(_cfg)) return;
        var port = PortKey;
        try
        {
            var url = $"{_cfg.OnlineUrl.TrimEnd('/')}/recomenda?gpu={Uri.EscapeDataString(GpuName())}&port={port}";
            using var doc = await GitHub.Http.GetFromJsonAsync<System.Text.Json.JsonDocument>(url, _cts.Token);
            if (doc is null || port != PortKey) return;
            var root = doc.RootElement;
            var versions = root.GetProperty("versions").EnumerateArray()
                .Select(v => (Version: v.GetProperty("version").GetString() ?? "", Sessions: v.GetProperty("sessions").GetInt32(),
                              Rate: v.TryGetProperty("fail_rate", out var r) && r.ValueKind == System.Text.Json.JsonValueKind.Number ? r.GetDouble() : 0))
                .ToList();
            var best = root.TryGetProperty("best_version", out var b) ? b.GetString() : null;
            _modVersion = null;
            if (port is not (Donnie.Key or Donnie.AmdKey) // no Donnie, nenhum aviso puxa para versão antiga (ver abaixo)
                && root.TryGetProperty("mod_best_version", out var mb) && mb.GetString() is { Length: > 0 } modBest
                && versions.FirstOrDefault(v => v.Version == modBest) is { Sessions: > 0 } mbv)
            {
                var cur = versions.FirstOrDefault(v => v.Version == Installed?.Tag);
                _modVersion = new ModVersionAdvice(port, modBest, mbv.Rate, mbv.Sessions, cur.Rate, cur.Sessions);
            }
            _versionAdvice = null;
            // No Donnie (NVIDIA e AMD), o nosso port, nunca: a versão nova precisa de gente jogando para o painel dizer
            // como ela está, e o aviso mandava todo mundo para uma antiga. E a conta engana nele: até a 0.1.5 a queda
            // não ia para o log da partida, então as versões de antes "caem" menos só por não contarem (a v0.1.1 com
            // 6% contra 31% da v0.2.0, em 04/12/2026). VERSÕES continua aí para quem quiser voltar.
            if (port is not (Donnie.Key or Donnie.AmdKey)
                && Installed?.Tag is { Length: > 0 } mine && best is not null && best != mine
                && versions.FirstOrDefault(v => v.Version == mine) is { Sessions: >= 10 } bad && bad.Rate >= 0.30
                && versions.FirstOrDefault(v => v.Version == best) is { } good && good.Rate <= bad.Rate / 2
                && !_settings.AdviceDismissed.Contains($"{port}|{mine}"))
                _versionAdvice = new VersionAdvice(mine, bad.Rate, best, good.Rate);
            _recommended = null;
            if (root.TryGetProperty("config", out var c) && c.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                var values = c.GetProperty("settings").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "");
                if (values.Remove("COOLFOX_PROFILE_RESOLVED", out var profile)) values[CoolFoxSettings.ProfileVar] = profile; // "auto" vira o perfil
                _recommended = new RecommendedConfig(port, c.GetProperty("label").GetString() ?? "", c.GetProperty("fps").GetDouble(), c.GetProperty("pcs").GetInt32(), values);
            }
            ShowUpdateBanner();
            // o cartão "recomendado" entra (o painel foi montado antes de a resposta chegar); aberto, recarrega os valores
            BuildSettingsPanel();
            if (SettingsOverlay.IsVisible) OpenSettings();
        }
        catch { /* sem servidor ou sem dados: sem recomendação */ }
    }

    /// <summary>As opções com os nomes das listas do CONFIGURAR ("Series S · 540p · Performance · 2x"). null = não deu.</summary>
    private string? FriendlySettings(Dictionary<string, string> values)
    {
        var parts = new List<string>();
        foreach (var (key, value) in values)
        {
            if (!_settingsCombos.TryGetValue(key, out var combo) || combo.Tag is not VictoryOption opt) continue;
            var label = opt.Values.FirstOrDefault(v => v.Value == value).Label;
            if (!string.IsNullOrEmpty(label)) parts.Add(T(label));
        }
        return parts.Count > 0 ? string.Join("  ·  ", parts) : null;
    }

    /// <summary>O cartão "RECOMENDADO PARA A SUA PLACA" em cima dos presets, com APLICAR. null = sem recomendação.</summary>
    private Control? BuildRecommendedRow()
    {
        if (_recommended is not { } rec || rec.Port != PortKey || rec.Settings.Count == 0) return null;
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = T("RECOMENDADO PARA A SUA PLACA"), FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 2, Foreground = new SolidColorBrush(Color.Parse("#3DDC97")) });
        text.Children.Add(new TextBlock { Text = FriendlySettings(rec.Settings) ?? rec.Label.Replace(" · ", "  ·  "), FontSize = 12, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        text.Children.Add(new TextBlock
        {
            Text = F("Uns {0} FPS em jogo, de {1} PCs com a {2} pelo launcher.", Math.Round(rec.Fps), rec.Pcs, GpuName() is { Length: > 0 } g ? g : T("essa placa")),
            FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#99FFFFFF")), TextWrapping = TextWrapping.Wrap,
        });
        var apply = new Button { Content = T("APLICAR"), Classes = { "ghost" }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        apply.Click += (_, _) =>
        {
            ApplyPreset(rec.Settings);
            if (SettingsNote.Foreground == Green) SettingsNote.Text = T("✓ Recomendado aplicado, vale no JOGAR");
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        row.Children.Add(text);
        Grid.SetColumn(apply, 1);
        row.Children.Add(apply);
        return new Border
        {
            Background = new SolidColorBrush(Color.Parse("#143DDC97")), BorderBrush = new SolidColorBrush(Color.Parse("#553DDC97")), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 9), Margin = new Thickness(0, 0, 0, 10), Child = row,
        };
    }

    /// <summary>Itens de exemplo para a prévia (um de cada cor).</summary>
    private List<PcItem> DemoPcItems() =>
    [
        new("mesh", PcItem.Ok, T("Placa compatível"), F("A {0} tem mesh shaders.", "NVIDIA GeForce RTX 4070")),
        new("memory", PcItem.Bad, T("Memória virtual pequena"),
            F("{0} GB de RAM + {1} GB de memória virtual: pouco para o jogo, que cai por falta de memória. Deixe em \"Gerenciado pelo sistema\" (ou pelo menos {2} GB).", 16, 4, 24),
            FixAction.VirtualMemory, T("AJUSTAR A MEMÓRIA VIRTUAL")),
        new("marker", PcItem.Bad, T("Código-fonte de um port na pasta do jogo"),
            F("Tem um arquivo .victory-root em {0} (vem do código-fonte de um port extraído ali). Os ports se recusam a gravar shaders e saves nessa pasta. Apagar esse arquivo é seguro: ele é vazio.", @"D:\Jogos\MeuBuild"),
            FixAction.RemoveSourceMarker, T("APAGAR O ARQUIVO")),
        new("disk", PcItem.Warn, T("Espaço em disco apertado"), F("{0} GB livres em {1}. O cache de shaders cresce com o tempo: o ideal é ter 25 GB ou mais.", 18, @"D:\"), FixAction.ChangeFolder, T("ABRIR PASTAS")),
        new("req", PcItem.Warn, T("Abaixo de quem joga bem este port"),
            F("3 de cada 4 PCs que jogam bem o {0} têm {1} GB de RAM ou mais e {2} GB na placa ou mais. O seu: {3} GB de RAM e {4} GB na placa. Pode rodar, mas com mais quedas: o preset mais leve ajuda.", "Victory NVIDIA", 32, 8, 16, 12),
            FixAction.PresetPerformance, F("USAR O PRESET {0}", T("Desempenho").ToUpper(Tr.Culture))),
    ];

    /// <summary>Prévia "pccheckpasta": os avisos da pasta do jogo (a de um port, os .rpf em outra pasta, o OneDrive) e a RAM com a integrada reservando.</summary>
    private List<PcItem> DemoFolderPcItems() =>
    [
        new("folder", PcItem.Bad, T("A pasta escolhida não é a do jogo"),
            GameLocator.WrongFolderAdvice((@"E:\Games\GTA VI\Launcher do Rafa\sixmoon", @"E:\Games\GTA VI")), FixAction.ChangeFolder, T("ESCOLHER OUTRA PASTA")),
        new("folder", PcItem.Bad, T("Os arquivos .rpf do jogo não estão na pasta"),
            GameLocator.WhereAreArchivesAdvice(new("subpasta", @"D:\Jogos\GTA VI\GTA VI")), FixAction.ChangeFolder, T("ESCOLHER OUTRA PASTA")),
        PcCheck.OneDriveItem(true, 0),
        PcCheck.LowRam(7),
        new("mesh", PcItem.Ok, T("Placa compatível"), F("A {0} tem mesh shaders.", "NVIDIA GeForce RTX 3060")),
    ];

    // ------------------------------------------------------------------ os botões que resolvem

    private void ShowStatusAction(FixAction fix, string label)
    {
        _statusFix = fix;
        _statusPortTarget = null;
        StatusActionBtn.Content = label;
        StatusActionBtn.IsVisible = fix != FixAction.None && label.Length > 0;
    }

    /// <summary>O aviso do pré-compilar: se é um erro conhecido, o botão que resolve aparece embaixo dele.</summary>
    private void ShowPreloadFix(string? error)
    {
        var known = ErrorReports.Classify(error);
        _preloadFix = known?.Fix ?? FixAction.None;
        PreloadFixBtn.Content = known?.FixLabel ?? "";
        PreloadFixBtn.IsVisible = _preloadFix != FixAction.None;
        if (known is not null) PreloadErrorText.Text = (error ?? "") + "\n\n" + known.Advice;
    }

    private bool _repairingGame;
    private CancellationTokenSource? _repairCts;
    /// <summary>O conserto pelo torrent que espera o OK da pessoa (vai baixar mais de 2 GB).</summary>
    private TorrentRepair.Plan? _torrentPlanToConfirm;
    private bool _torrentAllToConfirm;

    /// <summary>
    /// O CORRIGIR dos arquivos do jogo. 1) As DLLs e o Config da raiz: troca o que falta ou está estragado pelo arquivo
    /// certo (de dentro do launcher ou do painel; GameRepair). 2) Os arquivos de dados (.rpf, .ttpf): pelo torrent do jogo,
    /// só os pedaços que não batem (TorrentRepair). <paramref name="scope"/>: Suspects (os que faltam, cortados ou sem o
    /// começo certo), AppData (também confere o appdata0.rpf: a queda em +0x2237178) ou All (confere todos, pedaço por
    /// pedaço: a queda em +0x1ce6e13 não diz qual). Diz o que trocou e o que não deu.
    /// </summary>
    private async Task RepairGameFilesAsync(TorrentScope scope = TorrentScope.Suspects, bool confirmed = false)
    {
        if (_repairingGame || !HasFolder) return;
        if (_gameWatch is not null || SaveBackups.GameRunning()) { SetStatus(T("Feche o jogo para corrigir os arquivos dele."), Yellow); return; }
        _repairingGame = true;
        PcCheckOverlay.IsVisible = false;
        SetBusy(T("Conferindo e corrigindo os arquivos do jogo…"), indeterminate: true);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
        _repairCts = cts;
        var fixedNames = new List<string>();
        var notFixable = new List<string>();
        var offline = false;
        try
        {
            var game = _settings.GamePath;
            if (!confirmed)
            {
                var r = await Task.Run(() => GameRepair.RepairAsync(_cfg, game, cts.Token));
                fixedNames.AddRange(r.Fixed);
                notFixable.AddRange(r.NotFixable);
                offline = r.Offline;
            }

            // os arquivos de dados, pelo torrent
            string? torrentNote = null;
            if (TorrentRepair.Available)
            {
                var refusal = await Task.Run(() => TorrentRepair.Refusal(game));
                var plan = confirmed && _torrentPlanToConfirm is { } p0 ? p0
                    : await Task.Run(() => TorrentRepair.PlanFor(game, scope == TorrentScope.All));
                if (plan is not null && scope == TorrentScope.Suspects)
                    plan = plan with { Files = plan.Files.Where(f => f.Why != TorrentRepair.Why.Check).ToList() };
                if (refusal is not null && plan is { Files.Count: > 0 }) torrentNote = refusal;
                else if (plan is { Files.Count: > 0 })
                {
                    if (!confirmed && plan.MissingBytes > (2L << 30))
                    {
                        // muito para baixar: pergunta antes
                        _torrentPlanToConfirm = plan;
                        _torrentAllToConfirm = scope == TorrentScope.All;
                        SetReady(T("Pronto para jogar!"));
                        SetStatus(F("Para corrigir os arquivos do jogo pelo torrent vai ser preciso baixar pelo menos {0} ({1}). Nada é apagado: só entra o que falta.",
                            TorrentRepair.Fmt(plan.MissingBytes), string.Join(", ", plan.Files.Take(4).Select(f => f.Rel)) + (plan.Files.Count > 4 ? "…" : "")), Yellow);
                        ShowStatusAction(FixAction.ConfirmTorrentRepair, F("BAIXAR {0}", TorrentRepair.Fmt(plan.MissingBytes)));
                        return;
                    }
                    _torrentPlanToConfirm = null;
                    SetBusy(T("Conferindo os arquivos do jogo pelo torrent…"), indeterminate: false);
                    ShowStatusAction(FixAction.StopRepair, T("PARAR"));
                    var progress = new Progress<TorrentRepair.Status>(st =>
                    {
                        if (!_repairingGame) return;
                        Progress.IsIndeterminate = false;
                        Progress.Value = st.Percent;
                        StatusText.Text = st.Checking
                            ? F("Conferindo os arquivos do jogo pelo torrent… {0}%", st.Percent.ToString("0"))
                            : st.DownRate == 0 && st.Peers == 0
                                ? T("Procurando quem compartilha o torrent do jogo…")
                                : F("Baixando só os pedaços que não batem… {0}% (faltam {1}, {2}/s)", st.Percent.ToString("0"), TorrentRepair.Fmt(st.Left), TorrentRepair.Fmt(st.DownRate));
                    });
                    await PauseShareForDownloadAsync(); // o compartilhar lê os mesmos arquivos: para e volta no fim
                    var tr = await Task.Run(() => TorrentRepair.RepairAsync(game, plan.Files.Select(f => f.Rel).ToList(), progress, cts.Token));
                    fixedNames.AddRange(tr.Fixed);
                    if (tr.Fixed.Count > 0) _shareRepairDownloaded = true;
                    notFixable.RemoveAll(n => tr.Fixed.Contains(n, StringComparer.OrdinalIgnoreCase) || tr.AlreadyOk.Contains(n, StringComparer.OrdinalIgnoreCase));
                }
                if (plan is { Larger.Count: > 0 })
                    torrentNote = F("Estes arquivos são maiores do que os da versão 1.0.2.1 e não foram mexidos: {0}. Eles devem ser de outra cópia do jogo.", string.Join(", ", plan.Larger.Take(4)));
            }

            SetReady(T("Pronto para jogar!"));
            if (fixedNames.Count > 0 && notFixable.Count == 0)
                SetStatus(F("✓ Corrigido: {0}. Agora é só jogar.", string.Join(", ", fixedNames.Take(6))) + (torrentNote is null ? "" : " " + torrentNote), Green);
            else if (fixedNames.Count > 0)
                SetStatus(F("✓ Corrigido: {0}. Estes ainda não batem e o launcher não tem como trocar: {1}. Copie esses da sua cópia do jogo.", string.Join(", ", fixedNames.Take(6)), string.Join(", ", notFixable)), Yellow);
            else if (torrentNote is not null)
                SetStatus(torrentNote, Yellow);
            else if (offline)
                SetStatus(T("Não deu para falar com o servidor do launcher para baixar os arquivos. Confira a internet e tente de novo."), Yellow);
            else if (notFixable.Count > 0)
                SetStatus(F("Estes arquivos não batem com a versão 1.0.2.1 e o launcher não tem como trocar: {0}. Copie esses da sua cópia original do jogo (ou copie a pasta inteira de novo).", string.Join(", ", notFixable)), Yellow);
            else if (scope == TorrentScope.All)
                SetStatus(T("✓ Todos os arquivos de dados do jogo conferem com o torrent da versão 1.0.2.1: nada para corrigir."), Green);
            else
            {
                SetStatus(T("✓ Os arquivos do jogo conferem com a versão 1.0.2.1: nada para corrigir."), Green);
                // a queda que aponta os .rpf sem dizer qual: dá para conferir todos
                if (TorrentRepair.Available && scope != TorrentScope.All) ShowStatusAction(FixAction.CheckGameTorrent, T("CONFERIR TODOS PELO TORRENT"));
            }
            _ = RunPcCheckAsync(); // o item dos arquivos do jogo volta verde
        }
        catch (OperationCanceledException) when (!_cts.IsCancellationRequested)
        {
            SetReady(T("Pronto para jogar!"));
            SetStatus(T("Conserto parado. Nada se perdeu: o que já foi corrigido fica, e da próxima vez ele confere e continua."), Yellow);
            ShowStatusAction(scope == TorrentScope.All ? FixAction.CheckGameTorrent : FixAction.RepairGameFiles, T("CONTINUAR"));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            SetReady(T("Pronto para jogar!"));
            SetStatus(F("Não deu para corrigir os arquivos do jogo: {0}. Se o antivírus estiver bloqueando, adicione a pasta do jogo nas exclusões e tente de novo.", ex.Message), Yellow);
            ShowStatusAction(scope == TorrentScope.All ? FixAction.CheckGameTorrent : FixAction.RepairGameFiles, T("TENTAR DE NOVO"));
        }
        finally
        {
            _repairingGame = false;
            _repairCts = null;
            AfterTorrentDownload(_shareRepairDownloaded);
            _shareRepairDownloaded = false;
        }
    }

    private enum TorrentScope { Suspects, AppData, All }

    private async Task DoFixAsync(FixAction fix, string? portTarget = null)
    {
        switch (fix)
        {
            case FixAction.CheckGameFiles: // arquivo do jogo estragado: abre o SEU PC ESTÁ PRONTO?, que confere cada um (SHA-256)
                OpenPcCheck(beforePlay: false);
                break;
            case FixAction.RepairGameFiles: // arquivo do jogo estragado ou faltando: baixa o certo (GameRepair e o torrent)
                await RepairGameFilesAsync();
                break;
            case FixAction.RepairAppData: // a queda em +0x2237178: confere também o appdata0.rpf pelo torrent
                await RepairGameFilesAsync(TorrentScope.AppData);
                break;
            case FixAction.CheckGameTorrent: // a queda em +0x1ce6e13: confere todos os arquivos de dados pelo torrent
                await RepairGameFilesAsync(TorrentScope.All);
                break;
            case FixAction.ConfirmTorrentRepair: // a pessoa aceitou baixar o que falta (mais de 2 GB)
                await RepairGameFilesAsync(_torrentAllToConfirm ? TorrentScope.All : TorrentScope.Suspects, confirmed: true);
                break;
            case FixAction.StopRepair:
                _repairCts?.Cancel();
                break;
            case FixAction.Retry: // sem conexão: confere de novo, sem fechar nada
                await CheckAndUpdateAsync(installNew: false);
                break;
            case FixAction.VirtualMemory:
                // Opções de desempenho do Windows: aba Avançado → Memória virtual → Alterar
                StartTool("SystemPropertiesPerformance.exe");
                SetStatus(IsTuring
                    // o README do Turing: fixa em 32 GB ou mais, no SSD mais rápido (num HD, 0,05 fps)
                    ? T("Na janela que abriu: aba Avançado → Memória virtual → Alterar → desmarque \"Gerenciar automaticamente\", escolha o SSD mais rápido, \"Tamanho personalizado\" com 32768 no inicial e no máximo → Definir. Depois reinicie o PC.")
                    : T("Na janela que abriu: aba Avançado → Memória virtual → Alterar → \"Gerenciar automaticamente\". Depois reinicie o PC."), Yellow);
                break;
            case FixAction.GameDvr:
                SetStatus(PcTweaks.StopBackgroundRecording()
                    ? T("Pronto: a gravação em segundo plano da Game Bar foi desligada.")
                    : T("Não deu para desligar daqui. Abra a Xbox Game Bar (Win+G) → Configurações → Capturas e desligue \"Gravar o que aconteceu\"."),
                    Green);
                await RunPcCheckAsync();
                break;
            case FixAction.PowerPlan:
                if (PcTweaks.UseBalancedPlan()) SetStatus(T("Pronto: o plano de energia agora é o Equilibrado."), Green);
                else { StartTool("powercfg.cpl"); SetStatus(T("Na janela que abriu, escolha o plano Equilibrado."), Yellow); }
                await RunPcCheckAsync();
                break;
            case FixAction.Tdr:
            {
                var (delay, ddi) = Tdr.Current();
                if (await Tdr.RunElevatedAsync(Tdr.Commands(Tdr.Delay, Tdr.DdiDelay)))
                {
                    _settings.TdrBefore = $"{delay?.ToString() ?? ""}|{ddi?.ToString() ?? ""}";
                    _settings.Save();
                    SetStatus(T("Pronto: a placa agora tem 10 segundos antes de o Windows reiniciar o driver. Reinicie o PC para valer. Para desfazer: SEU PC ESTÁ PRONTO?."), Green);
                    await RunPcCheckAsync();
                }
                else SetStatus(T("Não mudou nada (a permissão de administrador foi recusada)."), Yellow);
                break;
            }
            case FixAction.TdrUndo:
            {
                var parts = (_settings.TdrBefore ?? "|").Split('|');
                int? Back(string s) => int.TryParse(s, out var v) ? v : null;
                if (await Tdr.RunElevatedAsync(Tdr.Commands(Back(parts[0]), Back(parts.ElementAtOrDefault(1) ?? ""))))
                {
                    _settings.TdrBefore = null;
                    _settings.Save();
                    SetStatus(T("Pronto: o tempo da placa voltou ao que era. Reinicie o PC para valer."), Green);
                    await RunPcCheckAsync();
                }
                else SetStatus(T("Não mudou nada (a permissão de administrador foi recusada)."), Yellow);
                break;
            }
            case FixAction.AutoTunePreset:
                if (_autoTuneOffer >= 0 && _autoTuneOffer < Presets.Length)
                {
                    ApplyPreset(Presets[_autoTuneOffer].Values);
                    SetStatus(F("✓ Preset {0} aplicado. Vale no próximo JOGAR (dá para mudar em CONFIGURAR).", T(Presets[_autoTuneOffer].Name)), Green);
                }
                break;
            case FixAction.CloseGame:
                foreach (var id in GamePids().ToList())
                {
                    try { using var p = System.Diagnostics.Process.GetProcessById(id); p.CloseMainWindow(); } catch { /* já fechou */ }
                }
                SetStatus(T("Pedi para o jogo fechar. Se ele não fechar em alguns segundos, feche pelo Gerenciador de Tarefas."), Yellow);
                break;
            case FixAction.Hags:
                StartTool("ms-settings:display-advancedgraphics");
                SetStatus(T("Ligue \"Agendamento de GPU acelerado por hardware\" e reinicie o PC. Depois o Frame Generation liga."), Yellow);
                break;
            case FixAction.SmartAppControl:
                StartTool("windowsdefender://appbrowser");
                SetStatus(T("Em \"Controle de aplicativos e do navegador\" → \"Controle Inteligente de Aplicativos\". Atenção: desligado, o Windows só deixa ligar de novo reinstalando o Windows."), Yellow);
                break;
            case FixAction.Antivirus:
                StartTool("windowsdefender://threatsettings");
                SetStatus(T("Em \"Configurações de proteção contra vírus e ameaças\" → Exclusões → Adicionar: a pasta do jogo e a pasta Temp\\LauncherDoRafa."), Yellow);
                break;
            case FixAction.Driver:
                StartTool(GpuName().Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || GpuName().Contains("GeForce", StringComparison.OrdinalIgnoreCase)
                    ? "https://www.nvidia.com/Download/index.aspx" : "https://www.amd.com/en/support/download/drivers.html");
                break;
            case FixAction.Versions:
                PcCheckOverlay.IsVisible = false;
                await OpenVersionsAsync();
                break;
            case FixAction.RemoveSourceMarker:
                if (!HasFolder) break;
                var removed = await Task.Run(() => PcCheck.RemoveSourceMarkers(_settings.GamePath));
                SetStatus(removed > 0 ? T("Pronto: o arquivo .victory-root foi apagado. Pode pré-compilar e jogar.")
                                      : T("Não deu para apagar o .victory-root (sem permissão?). Apague à mão: ele fica na pasta do jogo, oculto."),
                          removed > 0 ? Green : Yellow);
                PreloadErrorBox.IsVisible = PreloadErrorBox.IsVisible && removed == 0;
                await RunPcCheckAsync();
                break;
            case FixAction.ChangeFolder:
                PcCheckOverlay.IsVisible = false;
                if (_pcItems.Any(i => i.Code == "folder" && i.Fix == FixAction.ChangeFolder) && !_pcItems.Any(i => i.Code == "disk" && i.Level > PcItem.Ok))
                    await PickFolderAsync();
                else OpenFolders();
                break;
            case FixAction.ShowPreload:
                OpenPreload();
                return;
            case FixAction.Rollback:
                await RollbackAsync(PortKey);
                return;
            case FixAction.SceneSize:
                PcCheckOverlay.IsVisible = false;
                FixSceneSize();
                return;
            case FixAction.PresetPerformance:
                PcCheckOverlay.IsVisible = false;
                ApplyLightPreset();
                return;
            case FixAction.SkipSaveBackup:
                _skipSaveGuard = true;
                await InstallAsync();
                return;
            case FixAction.Reinstall:
                await InstallAsync();
                return;
            case FixAction.ChangePort:
                PcCheckOverlay.IsVisible = false;
                // o port da marca da placa que menos cai: VIctory AMD nas AMD, Victory NVIDIA nas NVIDIA (painel de 02/12:
                // 98% e 92% sem cair; o XEN tinha muitos "não abriu" e o cool_fox cai em quase metade das partidas)
                // pela placa do PC, não pela marca do port: no Whiplash AMD numa placa AMD (sem RAM, Windows 10) o botão
                // "TROCAR PARA AMD" ia para o Victory NVIDIA, porque o port já era "de AMD"
                var changeTo = portTarget is { Length: > 0 } && portTarget != PortKey ? portTarget : ChangePortTarget();
                if (Larp.IsAlpha(changeTo)) { _settings.DonnieAlphaFlavor = changeTo == Larp.AlphaAmdKey ? "amd" : "nvidia"; _settings.Save(); } // o botão DONNIE ALPHA lembra a troca
                await SwitchVendorAsync(changeTo);
                break;
        }
        StatusActionBtn.IsVisible = false;
    }

    /// <summary>
    /// A queda de +0x2219650 (o perfil de console não aguenta o tamanho de imagem): no arquivo do menu F1 do port, a
    /// imagem do Series S de 1080 (DLAA) volta a 720, que é o que o docs/crash-addresses.md manda; sem essa linha, as
    /// configurações do port voltam ao padrão.
    /// </summary>
    private void FixSceneSize()
    {
        var file = IsSixmoon ? SixmoonSettings.FilePath : IsDonnie ? DonnieSettings.FilePath : IsDarnerNew ? null : IsDarner ? DarnerSettings.FilePath
            : IsLeila ? (File.Exists(System.IO.Path.Combine(Leila.VictoryHome, "leila-settings.txt")) ? System.IO.Path.Combine(Leila.VictoryHome, "leila-settings.txt") : System.IO.Path.Combine(Leila.VictoryHome, "victory-settings.txt")) : IsTuring ? Turing.SettingsFilePath : IsVictory ? VictorySettings.FilePath : null;
        var changed = false;
        try
        {
            if (file is not null && File.Exists(file))
            {
                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                    if (System.Text.RegularExpressions.Regex.IsMatch(lines[i], @"^[A-Z]+_MENU_S_RES=1080\s*$"))
                    {
                        lines[i] = lines[i][..lines[i].IndexOf('=')] + "=720";
                        changed = true;
                    }
                if (changed) File.WriteAllLines(file, lines);
            }
        }
        catch { /* sem acesso: vai para o padrão */ }
        var forced = false;
        if (!changed)
        {
            // nada escolhido aqui: a imagem que não cabe é a salva no F10 do jogo, e o padrão do launcher não mexe nela (report #281)
            var untouched = IsLarpAny && CurLarp.Current(_settings) is var now
                && !new[] { "LP_CONSOLE", "LP_RES", "LP_UPSCALER" }.Any(k => now.GetValueOrDefault(k, "").Length > 0);
            if (IsLeila && file is not null) try { File.Delete(file); } catch { /* fica o do launcher */ }
            ResetSettings();
            if (untouched && Larp.ForceSafeImage(CurLarp, CurLarp.Store(_settings), GpuInfo.Current)) { _settings.Save(); forced = true; }
            if (_bindsInSettings) CloseBindings();
            SettingsOverlay.IsVisible = false;
        }
        SetStatus(forced ? T("Pronto: o jogo vai abrir em 1920x1080 com o upscaler em Qualidade, que cabe no Series S. Pode jogar.") : changed ? T("Pronto: a imagem do Series S voltou para 720p. Pode jogar.") : F("Pronto: as configurações do {0} voltaram ao padrão. Pode jogar.", EngineName), Green);
    }

    /// <summary>
    /// Para onde o "TROCAR" de um aviso leva: o port que menos cai na marca da placa do PC (VIctory AMD nas AMD, Victory
    /// NVIDIA nas NVIDIA). Sem saber a placa, o da outra marca do port escolhido.
    /// </summary>
    private string ChangePortTarget() => PortKey != OldWolf.Key && _settings.MeshShaderChecks.TryGetValue(GpuInfo.Current, out var hasMesh) && !hasMesh
        ? OldWolf.Key // placa sem mesh shaders (RX 580, GTX 10): o único port feito para ela
        : SuggestedGpu() switch
    {
        // o Donnie e o larp trocam de pacote (NVIDIA <-> AMD), os outros vão para o port da marca que menos cai
        "amd" => PortKey == Donnie.Key ? Donnie.AmdKey : PortKey is Larp.VodkaKey or Larp.WhiskeyKey or Larp.VodkaContKey or Larp.TequilaKey ? Larp.SherexKey : PortKey == Larp.KovakKey ? Larp.VodkaRdnaKey : PortKey is Larp.Key or Larp.DilihKey or Larp.Sixmoon3Key ? Larp.AmdKey : PortKey == Larp.AlphaKey ? Larp.AlphaAmdKey : PortKey == "vamd" ? "amd" : "vamd",
        "nvidia" => PortKey == Donnie.AmdKey ? Donnie.Key : PortKey == Larp.AlphaAmdKey ? Larp.AlphaKey : PortKey is Larp.AmdKey or Larp.IceKey ? Larp.Key : PortKey is Larp.SherexKey or Larp.RadeonCityKey or Larp.VodkaRdnaKey ? Larp.VodkaKey : PortKey == Larp.GellhornKey ? Larp.Key : PortKey == "nvidia" ? Donnie.Key : "nvidia",
        _ => PortVendor == "amd" ? "nvidia" : "vamd",
    };

    private static void StartTool(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch { /* sem o programa (Windows diferente): o texto do status explica */ }
    }
}
