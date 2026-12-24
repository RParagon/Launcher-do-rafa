using System;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// O redesign (beta), seguindo a maquete de docs/redesign-behance: o cartão de jogar (versões, status, mod menu e os
/// números), o acesso rápido com arte, as estrelas do título e o botão da casa na barra de ícones. As artes são do
/// projeto "Grand Theft Auto VI" de Luigi Brescacin no Behance, usadas com a permissão do autor.
/// </summary>
public partial class MainWindow
{
    private void InitRedesign()
    {
        InitModalBlur();
        InitPlayStates();
        InitSettingsSearch();
        InitFoldersNav();
        InitShare();
        void Click(Button target)
        {
            if (target.IsEnabled) target.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        }
        QaBtn1.Click += (_, _) => Click(SettingsHintBtn);
        QaBtn2.Click += (_, _) => Click(ControlsKeysBtn);
        QaBtn3.Click += (_, _) => Click(NavSavesBtn);
        // o 4º atalho é o mesmo botão da linha SHADERS dos detalhes (PRÉ-COMPILAR, VER, REFAZER ou COMO FUNCIONA)
        QaBtn4.Click += (_, _) => Click(PreloadOpenBtn);
        LibDonateBtn.Click += (_, _) => OpenDonate();
        LibMuralBtn.Click += (_, _) => OpenCommunity(MuralOverlay);
        void SyncQa4() => Avalonia.Threading.Dispatcher.UIThread.Post(UpdateQaShaders);
        PreloadStatus.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) SyncQa4(); };
        PreloadOpenBtn.PropertyChanged += (_, e) => { if (e.Property == ContentControl.ContentProperty || e.Property == IsEnabledProperty) SyncQa4(); };
        PreloadRow.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) SyncQa4(); };
        PlayCard.PropertyChanged += (_, e) => { if (e.Property == BoundsProperty) SizeQuickAccess(); };
        ContentGrid.PropertyChanged += (_, e) => { if (e.Property == BoundsProperty) SizeQuickAccess(); };
        OpenOptsBtn.Click += (_, _) => Click(SettingsHintBtn);
        SegStableBtn.Click += (_, _) => Click(VersionsBtn);
        SegNewBtn.Click += (_, _) => Click(VersionsBtn);
        NavPortBtn.Click += (_, _) =>
        {
            CloseAllPanels();
            ShowPortView();
            if (_videosMode) SetVideosMode(false);
            PortScroll.Offset = default;
            RefreshNav();
        };
        // a barra do JOGAR enche enquanto baixa ou atualiza (maquete: "BAIXANDO 62%")
        Progress.PropertyChanged += (_, e) =>
        {
            if (e.Property == ProgressBar.ValueProperty || e.Property == IsVisibleProperty || e.Property == ProgressBar.IsIndeterminateProperty) SyncPlayFill();
        };
        StatusText.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) SyncPlayFill(); };
        ControllerStatus.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) UpdateQuickAccess(); };
        CompatHint.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) UpdatePlayCard(); };
        VersionInstalled.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) UpdatePlayCard(); };
        foreach (var b in new[] { NavPortBtn, NavHomeBtn, NavSavesBtn, NavExtraModsBtn, NavFoldersBtn, NavRankingBtn, NavHistoryBtn, NavIaBtn, NavSettingsBtn, NavCoopBtn, NavReportsBtn, NavMuralBtn, NavServersBtn })
            if (b.Content is StackPanel { Children.Count: > 0 } sp && FirstPath(sp.Children[0]) is { } icon) { icon.Width = 18; icon.Height = 18; }
        static Avalonia.Controls.Shapes.Path? FirstPath(Control c) => c switch
        {
            Avalonia.Controls.Shapes.Path p => p,
            Panel pn => pn.Children.OfType<Avalonia.Controls.Shapes.Path>().FirstOrDefault(),
            _ => null,
        };
        SyncPlayFill();
    }

    /// <summary>As cinco estrelas do título: a parte das partidas que não caiu (sem dados, cinco apagadas).</summary>
    private void SetHeroStars(double rate, int sessions)
    {
        var n = sessions >= 20 ? (int)Math.Clamp(Math.Round(5 * (1 - rate)), 1, 5) : 0;
        HeroStars.Text = new string('★', n) + new string('☆', 5 - n);
        HeroStars.Opacity = n == 0 ? 0.5 : 1;
    }

    /// <summary>A arte de número i (p01..pNN), girando: cada tela e cada atalho com uma imagem diferente.</summary>
    private static Avalonia.Media.Imaging.Bitmap? ArtAt(int i) =>
        Asset("art/" + PortArtFiles[((i % PortArtFiles.Length) + PortArtFiles.Length) % PortArtFiles.Length] + ".jpg");

    private string? _qaArtFor;

    /// <summary>Os saves do port escolhido, da última vez que a tela de saves leu (o Acesso rápido mostra o mais novo).</summary>
    private List<SaveProgress> _lastSaves = [];
    private string? _lastSavesFor;

    /// <summary>O atalho dos shaders: o texto e o estado do botão da linha SHADERS; some quando a linha some (port sem pré-compilar).</summary>
    private void UpdateQaShaders()
    {
        QaBtn4.IsVisible = PreloadRow.IsVisible && PreloadOpenBtn.IsVisible && !IsRevive; // o ReVIve compila tudo sozinho na primeira partida
        QaBtn4.IsEnabled = PreloadOpenBtn.IsEnabled;
        QaSub4.Text = PreloadStatus.Text ?? "";
        var action = PreloadOpenBtn.Content as string ?? "";
        QaTitle4.Text = action.Length > 0 ? char.ToUpper(action[0]) + action[1..].ToLowerInvariant() : T("Pré-compilar");
        ToolTip.SetTip(QaBtn4, ToolTip.GetTip(PreloadOpenBtn));
        SizeQuickAccess();
    }

    /// <summary>Os atalhos cabem até o cartão do JOGAR: com os quatro, ficam um pouco mais estreitos na janela pequena.</summary>
    private void SizeQuickAccess()
    {
        var n = new[] { QaBtn1, QaBtn2, QaBtn3, QaBtn4 }.Count(b => b.IsVisible);
        if (n == 0 || ContentGrid.Bounds.Width <= 0) return;
        var room = ContentGrid.Bounds.Width - PlayCard.Bounds.Width - 6 - 6 - 18;
        var w = Math.Clamp(Math.Floor((room - 10 * (n - 1)) / n), 92, 150); // 92: os quatro cabem até com a barra lateral aberta na janela pequena (antes o quarto ia para baixo do JOGAR)
        foreach (var b in new[] { QaBtn1, QaBtn2, QaBtn3, QaBtn4 }) b.Width = w;
    }

    private void UpdateQuickAccess()
    {
        // três artes por port (as das telas, p37 em diante), trocando junto com o port
        var k = Math.Max(0, StableArtIndex(PortKey));
        if (_qaArtFor != PortKey)
        {
            _qaArtFor = PortKey;
            QaArt1.Source = ArtThumbAt(PortArtCount + (k * 3) % 43);
            QaArt2.Source = ArtThumbAt(PortArtCount + (k * 3 + 1) % 43);
            QaArt3.Source = ArtThumbAt(PortArtCount + (k * 3 + 2) % 43);
            QaArt4.Source = ArtThumbAt(PortArtCount + (k * 3 + 3) % 43);
        }
        string[] presets = [T("Qualidade"), T("Equilíbrio"), T("Desempenho")];
        QaSub1.Text = _settings.PresetApplied.TryGetValue(PortKey, out var pi) && pi is >= 0 and < 3 ? F("Preset {0}", presets[pi]) : IsRevive ? T("No launcher dele") : T("As opções do F1");
        // maquete: "TrueKeys ligado" quando ele está no jogo; senão o controle conectado
        QaSub2.Text = _settings.TrueKeys.Length > 0 && HasFolder && TrueKeys.Supported(PortKey, IsWhiplashV2For(PortKey)) && TrueKeys.InGame(_settings.GamePath)
            ? T("TrueKeys ligado")
            : ControllerStatus.Text is { Length: > 0 } c ? c : T("Mouse e teclado");
        // os saves do port (para o "70% da história"): lidos uma vez por port, fora da tela
        if (_lastSavesFor != PortKey)
        {
            _lastSavesFor = PortKey;
            var port = PortKey;
            if (PreviewMode) _lastSaves = [new("SARC0015", "Carros da companhia", 70, DateTime.Now.AddHours(-3))];
            else
            {
                var src = SaveSource;
                _ = Task.Run(() => SaveProgress.InFolder(src)).ContinueWith(t => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (port != PortKey || t.IsFaulted) return;
                    _lastSaves = t.Result;
                    UpdateQuickAccess();
                }));
            }
        }
        // maquete: BACKUP OK e o quanto da história o save mais novo tem
        var hasBackup = false;
        try { hasBackup = PreviewMode || SaveBackups.List(SaveDest).Count > 0; } catch { }
        QaTag3.Text = hasBackup ? T("BACKUP OK") : T("BACKUP");
        UpdateQaShaders();
        QaSub3.Text = _lastSaves.OrderByDescending(x => x.When).FirstOrDefault() is { Percent: > 0 } ls ? F("{0}% da história", ls.Percent) : T("Backup dos saves");
    }

    /// <summary>O cartão de jogar: a mais estável e a mais nova, e os números (FPS na sua placa, última vez, tempo).</summary>
    private void UpdatePlayCard()
    {
        UpdateQuickAccess();
        var best = !IsDonnieAny && !IsAlpha && _portHealth.TryGetValue(PortKey, out var hb) && hb.Best is { Length: > 0 } b ? b : null;
        var latest = _latest?.Tag ?? Installed?.Tag;
        var installed = Installed?.Tag ?? (VersionInstalled.Text is { Length: > 1 } vt && vt.StartsWith('v') ? vt.Split(' ')[0] : null);
        SegStableVer.Text = best ?? T("sem dados ainda");
        SegNewVer.Text = latest ?? "—";
        SegStableBtn.Classes.Set("selected", installed is not null && installed == best);
        SegNewBtn.Classes.Set("selected", installed is not null && installed != best && installed == latest);

        var mine = _settings.Sessions.Where(x => x.Port == PortKey).ToList();
        var fps = _myCompat is { } mc && mc.Port == PortKey && mc.Fps is { } f ? f
            : Regex.Match(CompatHint.Text ?? "", @"~(\d+) FPS") is { Success: true } m ? double.Parse(m.Groups[1].Value)
            : mine.LastOrDefault(x => x.Avg is not null)?.Avg;
        StatFps.Text = fps is { } v ? F("{0} FPS", Math.Round(v)) : "—";
        StatLast.Text = mine.Count == 0 ? "—"
            : mine[^1].When.Date == DateTime.Today ? T("hoje")
            : mine[^1].When.Date == DateTime.Today.AddDays(-1) ? T("ontem")
            : mine[^1].When.ToString("dd/MM", Tr.Culture);
        if (PreviewMode && mine.Count == 0) { StatLast.Text = T("ontem"); StatTime.Text = F("{0} h {1:00}", 9, 17); return; }
        var minutes = mine.Sum(x => x.Minutes);
        StatTime.Text = mine.Count == 0 ? "—" : minutes < 60 ? F("{0} min", Math.Round(minutes)) : F("{0} h {1:00}", (int)(minutes / 60), Math.Round(minutes % 60));
    }

    private bool _syncingPlay;
    private const string IcoDownload = "M12,15 L12,3 M7,10 L12,15 L17,10 M21,15 L21,19 A2,2 0 0 1 19,21 L5,21 A2,2 0 0 1 3,19 L3,15";
    private const string IcoLoader = "M12,2 L12,6 M12,18 L12,22 M4.93,4.93 L7.76,7.76 M16.24,16.24 L19.07,19.07 M2,12 L6,12 M18,12 L22,12 M4.93,19.07 L7.76,16.24 M16.24,7.76 L19.07,4.93";

    /// <summary>
    /// O botão e a linha de baixo, como na maquete. Baixando: a barra enche o próprio JOGAR ("BAIXANDO 62%") e embaixo
    /// ficam só os números. Abrindo: "ABRINDO O JOGO" no botão, no gradiente, e embaixo o passo e o "Ver log". Tudo certo
    /// e nada para fazer: a linha de status some (a versão já está no seletor de cima).
    /// </summary>
    private void SyncPlayFill()
    {
        if (_syncingPlay) return;
        _syncingPlay = true;
        try
        {
            var st = StatusText.Text ?? "";
            var filling = Progress.IsVisible && !Progress.IsIndeterminate && Progress.Value > 0 && Progress.Value < 100;
            var opening = !filling && Progress.IsVisible && !PrimaryBtn.IsEnabled && st.StartsWith(T("Abrindo o jogo...").TrimEnd('.'), StringComparison.OrdinalIgnoreCase);
            PlayBtnTrack.IsVisible = PlayBtnFill.IsVisible = filling;
            PlayBtnGlow.BoxShadow = filling ? default : BoxShadows.Parse("0 10 30 0 #55FF2A6D");
            PrimaryBtn.Classes.Set("filling", filling);
            PrimaryBtn.Classes.Set("busy", opening);
            Progress.Opacity = filling || opening ? 0 : 1; // a barra é o próprio JOGAR
            PlayBtnFill.Width = filling ? PlayBtnHost.Width * Progress.Value / 100 : 0;
            // sem a pasta (maquete): embaixo do botão só a dica curta, em rosa; o texto inteiro fica na dica do mouse
            var needFolder = !filling && !opening && PrimaryText.Text == T("ESCOLHER A PASTA");
            StatusRow.IsVisible = !(filling || opening || needFolder);
            PlaySubRow.IsVisible = filling || opening || needFolder;
            PlaySubText.Foreground = new SolidColorBrush(Color.Parse(needFolder ? "#FFD166" : "#A79FB7"));
            if (_playCardBusy != (filling || opening || needFolder)) { _playCardBusy = filling || opening || needFolder; UpdateModPlay(); }
            if (needFolder)
            {
                PlaySubText.Text = T("Aponte a pasta onde está o seu dump do jogo");
                ToolTip.SetTip(PlaySubText, st);
            }
            // texto longo no botão (ABRINDO O JOGO, ESCOLHER A PASTA, BAIXANDO 62%): a letra menor, como na maquete
            var len = (PrimaryText.Text ?? "").Length;
            PrimaryText.FontSize = len > 11 ? 22 : 28;
            PrimaryText.LetterSpacing = len > 11 ? 2 : 4;
            PlaySubLink.IsVisible = opening;
            if (filling)
            {
                var verb = st.StartsWith("Baixando", StringComparison.OrdinalIgnoreCase) ? T("BAIXANDO")
                    : st.StartsWith("Atualizando", StringComparison.OrdinalIgnoreCase) ? T("ATUALIZANDO")
                    : T("AGUARDE");
                PrimaryText.Text = F("{0} {1}%", verb, Math.Round(Progress.Value));
                PrimaryIcon.Data = Geometry.Parse(IcoDownload);
                PrimaryIcon.Fill = null; PrimaryIcon.Stroke = Brushes.White; PrimaryIcon.StrokeThickness = 2.4; PrimaryIcon.IsVisible = true;
                // "Baixando v2026.11.28.01 · 6.9 de 11.1 MB · 8.4 MB/s" → só os números (o botão já diz que está baixando)
                var parts = st.Split('·', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                PlaySubText.Text = parts.Length > 1 ? string.Join(" · ", parts[1..]) : st;
            }
            else if (opening)
            {
                PrimaryText.Text = T("ABRINDO O JOGO");
                PrimaryIcon.Data = Geometry.Parse(IcoLoader);
                PrimaryIcon.Fill = null; PrimaryIcon.Stroke = Brushes.White; PrimaryIcon.StrokeThickness = 2.4; PrimaryIcon.IsVisible = true;
                PlaySubText.Text = st.TrimEnd('.', '…');
            }
            else if (PrimaryIcon.Stroke is not null)
            {
                PrimaryIcon.Stroke = null; PrimaryIcon.Fill = Brushes.White; // o SetPrimary volta o ícone de sempre
            }
            // nada a dizer: some (maquete: o cartão só tem o seletor, o JOGAR, o mod menu e os números)
            var quiet = st == T("Tudo certo! Você já está na versão mais recente.") && !Progress.IsVisible
                        && !StatusActionBtn.IsVisible && !StatusAction2Btn.IsVisible && !CopyDiagBtn.IsVisible && !ShortReasonBox.IsVisible && !ConsoleJumpBtn.IsVisible;
            PlayStatusBox.IsVisible = !quiet;
        }
        finally { _syncingPlay = false; }
    }

    /// <summary>A busca do CONFIGURAR (maquete): esconde as opções da seção que não têm o texto procurado.</summary>
    private string _foldersTab = "geral";

    /// <summary>As seções das Configurações (maquete): cada linha tem na Tag as seções em que aparece; a busca procura em todas.</summary>
    private void InitFoldersNav()
    {
        var tabs = new (Button Btn, string Key)[]
        {
            (FoldersTabGeral, "geral"), (FoldersTabLook, "look"), (FoldersTabPriv, "priv"), (FoldersTabSpace, "space"), (FoldersTabShare, "share"), (FoldersTabShort, "short"), (FoldersTabIa, "ia"), (FoldersTabAbout, "about"),
        };
        foreach (var (b, k) in tabs) b.Click += (_, _) => { _foldersTab = k; FoldersSearch.Text = ""; ApplyFoldersNav(); };
        FoldersSearch.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) ApplyFoldersNav(); };
        DiscordPresenceCheck.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) ApplyFoldersNav(); };
        SpaceClearBtn.Click += async (_, _) => await ClearAllCachesAsync();
        ConfigGitHubBtn.Click += (_, _) => OpenUrl(RepoUrl);
        ConfigSiteBtn.Click += (_, _) => OpenUrl(SiteUrl);
        ConfigVersionText.Text = F("Versão {0}", $"{AppInfo.Version.Major}.{AppInfo.Version.Minor}.{AppInfo.Version.Build}");
        BuildAboutNews();
        ApplyFoldersNav();
    }

    /// <summary>O site do launcher (o mesmo dos links de baixar).</summary>
    private const string SiteUrl = "https://launcherdorafa.netlify.app";

    /// <summary>
    /// SOBRE: as novidades das três últimas versões (as do NOVIDADES.md que vai dentro do .exe), três itens de cada;
    /// o VER TODAS abre a janela das novidades com as seis últimas inteiras.
    /// </summary>
    private void BuildAboutNews()
    {
        AboutNews.Children.Clear();
        var all = Changelog.All();
        if (all.Count == 0) return;
        AboutNews.Children.Add(new TextBlock { Text = T("NOVIDADES DAS ÚLTIMAS VERSÕES"), FontSize = 11, FontWeight = FontWeight.ExtraBold, LetterSpacing = 1.3,
                                               Foreground = new SolidColorBrush(Color.Parse("#FF6A95")) });
        foreach (var sec in all.Take(3))
        {
            var box = new StackPanel { Spacing = 7 };
            box.Children.Add(new TextBlock { Text = sec.Title.ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeight.Bold, LetterSpacing = 1.1, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")) });
            foreach (var item in sec.Items.Take(3)) box.Children.Add(WhatsNewItem(item));
            if (sec.Items.Count > 3)
                box.Children.Add(new TextBlock { Text = F("e mais {0}", sec.Items.Count - 3), FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")) });
            AboutNews.Children.Add(box);
        }
        var more = new Button { Content = T("VER TODAS"), HorizontalAlignment = HorizontalAlignment.Left };
        more.Classes.Add("mk2"); more.Classes.Add("sm");
        more.Click += (_, _) => OpenWhatsNew(all.Take(6).ToList(), updated: false);
        AboutNews.Children.Add(more);
    }

    /// <summary>Mostra as linhas da seção escolhida (ou as que a busca acha), com as condições de cada uma.</summary>
    private void ApplyFoldersNav()
    {
        var q = (FoldersSearch.Text ?? "").Trim();
        var tabs = new (Button Btn, string Key)[]
        {
            (FoldersTabGeral, "geral"), (FoldersTabLook, "look"), (FoldersTabPriv, "priv"), (FoldersTabSpace, "space"), (FoldersTabShare, "share"), (FoldersTabShort, "short"), (FoldersTabIa, "ia"), (FoldersTabAbout, "about"),
        };
        foreach (var (b, k) in tabs) b.Classes.Set("selected", q.Length == 0 && k == _foldersTab);
        foreach (var row in FoldersRows.Children)
        {
            if (row.Tag is not string tag) continue;
            var show = q.Length == 0
                ? tag.Split(' ').Contains(_foldersTab)
                : Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(row).OfType<TextBlock>().Any(t => (t.Text ?? "").Contains(q, StringComparison.CurrentCultureIgnoreCase));
            if (row == ConfigShortcutsRow || row == ConfigShortcutStartRow) show &= Shortcuts.Supported || PreviewMode;
            if (row == ConfigPresenceRow) show &= DiscordPresenceCheck.IsVisible;
            if (row == ConfigNatalRow) show &= PreviewMode || Natal.Season(DateTime.Now); // some depois do Natal
            if (row == IaConfigRows) show &= FoldersTabIa.IsVisible; // o assistente ainda não lançado (IaLaunch)
            row.IsVisible = show;
        }
    }

    private void InitSettingsSearch()
    {
        void Filter()
        {
            var q = (SettingsSearch.Text ?? "").Trim();
            foreach (var row in SettingsList.Children)
            {
                var hit = q.Length == 0 || Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(row).OfType<TextBlock>()
                    .Any(t => (t.Text ?? "").Contains(q, StringComparison.CurrentCultureIgnoreCase));
                row.Classes.Set("searchhide", !hit);
            }
        }
        SettingsSearch.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Filter(); };
        SettingsList.Children.CollectionChanged += (_, _) => { if ((SettingsSearch.Text ?? "").Length > 0) Avalonia.Threading.Dispatcher.UIThread.Post(Filter); };
    }

    private void InitPlayStates()
    {
        foreach (var c in new Control[] { StatusActionBtn, StatusAction2Btn, CopyDiagBtn, ShortReasonBox, ConsoleJumpBtn, Progress })
            c.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) SyncPlayFill(); };
        // depois do SetPrimary inteiro (ele mexe no texto, no ícone e no IsEnabled, nessa ordem)
        PrimaryText.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) Avalonia.Threading.Dispatcher.UIThread.Post(SyncPlayFill); };
        PrimaryBtn.PropertyChanged += (_, e) => { if (e.Property == IsEnabledProperty) SyncPlayFill(); };
        PlaySubLink.Click += (_, _) => ConsoleJumpBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    private OnlineCounts? _lastOnline;

    /// <summary>
    /// O AGORA da biblioteca (maquete): quantos estão jogando, de quantos online, os quatro ports com mais gente
    /// (a arte pequena, o nome, a barra e o número) e a última mensagem do mural.
    /// </summary>
    private void RenderLibNow()
    {
        var c = _lastOnline;
        LibNowCount.Text = c is null ? "—" : c.Playing.ToString("N0", Tr.Culture);
        LibNowSub.Text = c is null ? T("sem conexão com o servidor") : F("jogando, de {0} online", c.Online.ToString("N0", Tr.Culture));
        LibNowList.Children.Clear();
        if (c is not null)
        {
            var top = c.Ports.Where(p => p.Value.Playing > 0 || p.Value.Online > 0)
                             .OrderByDescending(p => p.Value.Playing).ThenByDescending(p => p.Value.Online).Take(4).ToList();
            var max = Math.Max(1, top.Select(p => p.Value.Playing).DefaultIfEmpty(1).Max());
            foreach (var (port, v) in top)
            {
                var fill = new Border { Height = 3, CornerRadius = new CornerRadius(9), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Background = (IBrush)this.FindResource("PlayGradient")! };
                var track = new Border { Height = 3, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(Color.Parse("#17FFFFFF")), Child = fill, Margin = new Thickness(0, 4, 0, 0) };
                var share = (double)v.Playing / max;
                track.SizeChanged += (_, e) => fill.Width = e.NewSize.Width * share;
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
                row.Children.Add(new Border
                {
                    Width = 22, Height = 22, CornerRadius = new CornerRadius(6), ClipToBounds = true, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    Child = new Image { Source = PortThumbFor(port, 160) ?? Cover(), Stretch = Stretch.UniformToFill },
                });
                var mid = new StackPanel { Children = { new TextBlock { Text = InfoOf(port).Name, FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis }, track } };
                Grid.SetColumn(mid, 1);
                row.Children.Add(mid);
                var num = new TextBlock { Text = v.Playing.ToString("N0", Tr.Culture), FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Brushes.White, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
                Grid.SetColumn(num, 2);
                row.Children.Add(num);
                ToolTip.SetTip(row, F("{0}: {1} online, {2} jogando", InfoOf(port).Name, v.Online, v.Playing));
                LibNowList.Children.Add(row);
            }
        }
        // mais recados (antes só o último) e a caixinha com o quanto já chegou
        LibNowMuralList.Children.Clear();
        var recent = _mural.OrderByDescending(m => m.Ts).Take(4).ToList();
        if (recent.Count == 0)
            LibNowMuralList.Children.Add(new TextBlock { Text = T("Ainda vazio. Seja o primeiro a deixar um recado!"), FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#A79FB7")), TextWrapping = TextWrapping.Wrap });
        foreach (var m in recent)
        {
            var t = new TextBlock { FontSize = 11, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis };
            t.Inlines = new Avalonia.Controls.Documents.InlineCollection
            {
                new Avalonia.Controls.Documents.Run(m.Nick + " ") { FontWeight = FontWeight.Bold },
                new Avalonia.Controls.Documents.Run(m.Msg) { Foreground = new SolidColorBrush(Color.Parse("#D7D0E3")) },
            };
            LibNowMuralList.Children.Add(t);
        }
        ShowLibDonate();
        if (_muralRaised is null && !_muralDemo) _ = LoadMuralRaisedAsync().ContinueWith(_ => Avalonia.Threading.Dispatcher.UIThread.Post(ShowLibDonate));
    }

    /// <summary>A caixinha no painel da biblioteca: aparece na temporada (a mesma do coração lá em cima).</summary>
    private void ShowLibDonate()
    {
        LibDonateBox.IsVisible = DonateOn || PreviewMode;
        if (!LibDonateBox.IsVisible) return;
        var money = Tr.Culture.Name.StartsWith("pt") ? new System.Globalization.CultureInfo("pt-BR") : Tr.Culture;
        var raised = _muralRaised ?? 0;
        LibDonateRaised.Text = raised > 0 ? "R$ " + raised.ToString(raised >= 100 ? "N0" : "N2", money) : T("Ajude o projeto");
        LibDonateGoal.Text = raised > 0 ? F("de R$ {0}", _muralGoal.ToString("N0", money)) : "";
        LibDonateBar.IsVisible = raised > 0;
        LibDonateBar.Value = Math.Clamp(raised * 100 / Math.Max(1, _muralGoal), 2, 100);
        ShowSprintMark(LibMarkLayer, LibMarkText, raised, _muralGoal);
    }

    /// <summary>Uma linha de lista com a arte à esquerda (saves, mods): como os cartões da maquete.</summary>
    private static Control WithArt(Control inner, int artIndex, double w = 64, double h = 40)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        g.Children.Add(new Border
        {
            Width = w, Height = h, CornerRadius = new CornerRadius(8), ClipToBounds = true, Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Child = new Image { Source = ArtThumbAt(artIndex), Stretch = Stretch.UniformToFill },
        });
        Grid.SetColumn(inner, 1);
        g.Children.Add(inner);
        return g;
    }

    /// <summary>O cartão de mod com uma faixa de arte em cima (maquete: os mods como cartões de arte).</summary>
    private static Control WithBanner(Control card, int artIndex)
    {
        if (card is not Border { Child: Control old } b) return card;
        b.Child = null;
        b.Child = new StackPanel
        {
            Children =
            {
                new Border
                {
                    Height = 72, CornerRadius = new CornerRadius(10), ClipToBounds = true, Margin = new Thickness(0, 0, 0, 10),
                    Child = new Image { Source = ArtThumbAt(artIndex), Stretch = Stretch.UniformToFill },
                },
                old,
            },
        };
        return b;
    }

    /// <summary>
    /// Maquete: com uma janela no meio (novidades, PC pronto, doação, instalar, o jogo fechou…), o launcher por trás
    /// fica desfocado, não só escurecido.
    /// </summary>
    private void InitModalBlur()
    {
        Control[] modals = [CrashOverlay, WhatsNewOverlay, OutageOverlay, PcCheckOverlay, DonateOverlay, InstallOverlay, ShortcutsOverlay,
                            PickPortsOverlay, VersionsOverlay, ModVersionOverlay, PreloadOverlay];
        void Sync() => ShellGrid.Effect = modals.Any(m => m.IsVisible) ? new Avalonia.Media.BlurEffect { Radius = 16 } : null;
        foreach (var m in modals)
            m.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) Sync(); };
        Sync();
    }
}
