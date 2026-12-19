using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// Depois da partida e em volta da instalação:
/// - SUA ÚLTIMA PARTIDA (no card NA SUA PLACA): quanto jogou, o FPS médio e o mínimo típico, como terminou e a
///   comparação com a versão de antes. Fica só no PC (settings), as últimas partidas de cada port.
/// - VOLTAR PARA A ANTERIOR: no ⋯ da biblioteca e, se o jogo caiu ou não abriu logo depois de trocar de versão, no aviso.
/// - Caiu por falta de memória ou com a placa parando de responder: oferece o preset Desempenho (um clique).
/// </summary>
public partial class MainWindow
{
    /// <summary>Quantas partidas o launcher guarda (de todos os ports juntos).</summary>
    private const int KeepSessions = 400;
    /// <summary>Até quantos dias depois de trocar de versão uma queda oferece voltar para a anterior.</summary>
    private static readonly TimeSpan RollbackWindow = TimeSpan.FromDays(3);

    /// <summary>A partir de quantos minutos jogados uma partida sem save nenhum vira aviso (abrir e fechar para testar não conta).</summary>
    private const double UnsavedMinutes = 10;

    private FixAction _statusFix2;

    /// <summary>O segundo botão do aviso (quando o erro já tem um, como AJUSTAR A MEMÓRIA VIRTUAL).</summary>
    private void ShowStatusAction2(FixAction fix, string label)
    {
        _statusFix2 = fix;
        StatusAction2Btn.Content = label;
        StatusAction2Btn.IsVisible = fix != FixAction.None && label.Length > 0;
    }

    // ------------------------------------------------------------------ voltar para a versão anterior

    /// <summary>A versão de antes da instalada neste port (vazio = não tem).</summary>
    private string PreviousOf(string port) =>
        HasFolder && _settings.InstalledFor(_settings.GamePath, port) is { Previous: { Length: > 0 } p } rec && p != rec.Tag ? p : "";

    /// <summary>
    /// Instala a versão anterior e fixa nela (senão o launcher trocaria pela mais nova de novo no próximo abrir). Para
    /// voltar a atualizar sozinho: o ⋯ ou VERSÕES.
    /// </summary>
    private async Task RollbackAsync(string port)
    {
        var prev = PreviousOf(port);
        if (prev.Length == 0) return;
        if (UpdateBusy) { WarnWhileBusy(T("Espere terminar o que está rodando para trocar.")); return; }
        if (SaveBackups.GameRunning()) { SetStatus(T("Feche o jogo antes de trocar de versão."), Yellow); return; }
        if (port == PortKey)
        {
            ShowPortView();
            await ChooseVersionAsync(prev);
            return;
        }
        _settings.PinnedVersion[port] = prev; // escolher o port já instala a fixada
        _settings.Save();
        ShowPortView();
        await SwitchVendorAsync(port);
    }

    // ------------------------------------------------------------------ depois de uma queda

    /// <summary>O preset mais leve do port escolhido (o terceiro: Desempenho, ou o Modo seguro do XEN). null = sem presets.</summary>
    private (string Name, string Detail, Dictionary<string, string> Values)? LightPreset => Presets.Length >= 3 ? Presets[2] : null;

    private bool LightPresetOn => LightPreset is { } p && SelectedSettings() is var sel && p.Values.All(v => sel.GetValueOrDefault(v.Key) == v.Value);

    /// <summary>
    /// O jogo caiu ou não abriu (com a janela aberta, no port escolhido): o segundo botão do aviso. Falta de memória ou
    /// placa que parou de responder: o preset mais leve, se ainda não está nele. Senão, se a versão foi trocada há
    /// pouco: VOLTAR PARA A ANTERIOR (o problema pode ser a versão nova).
    /// </summary>
    private void OfferAfterCrash(KnownProblem? known, string version, bool opened, string diagnostic)
    {
        if (Progress.IsVisible || _gameWatch is not null) return; // outra coisa na tela (instalando, jogo aberto de novo)
        _diagnostic = diagnostic;
        try { OfferAfterCrashButtons(known, version, opened); }
        finally { CopyDiagBtn.IsVisible = true; } // depois do SetStatus de lá (que esconde os botões)
        ShowCrashCard(known, opened, _lastPlayedMinutes);
    }

    private void OfferAfterCrashButtons(KnownProblem? known, string version, bool opened)
    {
        if (known is null) SetStatus(opened ? F("O jogo caiu ({0} {1}).", EngineName, version).Replace(" )", ")") : T("O jogo não abriu. Tente de novo."), Yellow);
        if (known?.Code is "sem_memoria" or "driver_caiu" && LightPreset is { } light && !LightPresetOn)
        {
            StatusText.Text += "\n" + F("Dica: o preset {0} pesa menos na memória e na placa.", T(light.Name));
            ShowStatusAction2(FixAction.PresetPerformance, F("USAR O PRESET {0}", T(light.Name).ToUpper(Tr.Culture)));
            return;
        }
        // a placa parou de responder e o preset leve já está (ou não tem): dar mais tempo para ela (TDR), com desfazer
        if (known?.Code is "driver_caiu" && OperatingSystem.IsWindows() && !Tdr.Raised(Tdr.Current().Delay))
        {
            StatusText.Text += "\n" + T("Dica: o Windows reinicia a placa se um quadro demora mais de 2 segundos. Dar 10 segundos costuma evitar essa queda (pede permissão de administrador e vale depois de reiniciar o PC).");
            ShowStatusAction2(FixAction.Tdr, T("DAR MAIS TEMPO PARA A PLACA"));
            return;
        }
        if (Installed is { } rec && rec.Tag == version && PreviousOf(PortKey) is { Length: > 0 } prev
            && rec.When is { } when && DateTime.Now - when < RollbackWindow)
        {
            StatusText.Text += "\n" + F("Você está na {0} desde {1}. Se piorou, dá para voltar para a {2} (o save fica).",
                version, when.ToString("g", Tr.Culture), prev);
            ShowStatusAction2(FixAction.Rollback, F("VOLTAR PARA A {0}", prev));
        }
    }

    /// <summary>
    /// Depois de uma partida boa: o AutoTune pede o preset vizinho? Ligado em CONFIGURAR, troca e avisa; desligado,
    /// sugere com o botão. true = disse alguma coisa (o status já está ocupado).
    /// </summary>
    private bool TryAutoTune()
    {
        if (Presets.Length < 2 || !IsVisible || _inBackground) return false;
        if (_settingsCombos.Count == 0) BuildSettingsPanel();
        var sel = SelectedSettings();
        int? current = null;
        for (var i = 0; i < Presets.Length; i++)
            if (Presets[i].Values.All(p => sel.GetValueOrDefault(p.Key) == p.Value)) { current = i; break; }
        var mine = _settings.Sessions.Where(s => s.Port == PortKey).ToList();
        if (AutoTune.Decide(current, Presets.Length, mine) is not { } d) return false;
        // a mesma sugestão (port, configurações e degrau) uma vez só: sem insistir a cada partida
        var seenKey = $"autotune|{PortKey}|{mine[^1].CfgKey}|{d.Index}|{d.Move}";
        if (!_settings.AutoTune || d.Move == AutoTune.Move.Cpu)
        {
            if (!_settings.AdviceDismissed.Add(seenKey)) return false;
            _settings.Save();
        }
        if (d.Move == AutoTune.Move.Cpu)
        {
            SetStatus(T("Ajuste automático: nas duas últimas partidas o FPS ficou baixo com a placa folgada. Quem segura é o processador; baixar o preset quase não muda nada. Feche o que estiver aberto e diminua a distância de visão e o trânsito, se o port tiver."), Yellow);
            return true;
        }
        var name = T(Presets[d.Index].Name);
        var why = d.Move == AutoTune.Move.Lighter ? T("o FPS ficou abaixo de 55 nas duas últimas partidas") : T("sobrou FPS nas duas últimas partidas");
        if (_settings.AutoTune)
        {
            ApplyPreset(Presets[d.Index].Values);
            SetStatus(F("Ajuste automático: {0}, então o preset agora é {1}. Vale no próximo JOGAR (desligue em CONFIGURAR).", why, name), Green);
        }
        else
        {
            SetStatus(F("Sugestão: {0}. O preset {1} deve ficar melhor.", why, name), Yellow);
            _autoTuneOffer = d.Index;
            ShowStatusAction(FixAction.AutoTunePreset, F("USAR O PRESET {0}", name.ToUpper(Tr.Culture)));
        }
        return true;
    }

    /// <summary>O preset que a sugestão do ajuste automático oferece (o botão do status).</summary>
    private int _autoTuneOffer = -1;

    private void ApplyLightPreset()
    {
        if (LightPreset is not { } light) return;
        if (_settingsCombos.Count == 0) BuildSettingsPanel();
        ApplyPreset(light.Values);
        SetStatus(F("✓ Preset {0} aplicado. Vale no próximo JOGAR (dá para mudar em CONFIGURAR).", T(light.Name)), Green);
    }

    // ------------------------------------------------------------------ fechou cedo: por quê?

    private (string Port, string Version, double Minutes)? _shortAsk;

    /// <summary>
    /// A partida fechou em menos de 3 minutos, sem erro no log: três botões no status (tela preta, travou, só testando).
    /// A resposta vai para o painel como "O jogo fechou logo depois de abrir: &lt;motivo&gt;" (não conta como erro).
    /// Tela preta já sugere o PRÉ-COMPILAR.
    /// </summary>
    private void AskShortReason(string port, string version, TimeSpan played)
    {
        if (Progress.IsVisible || _gameWatch is not null) return;
        _shortAsk = (port, version, played.TotalMinutes);
        SetStatus(T("Fechou rapidinho. O que aconteceu? (ajuda a melhorar o launcher)"), Yellow);
        ShortReasonBox.IsVisible = true;
    }

    private void AnswerShortReason(string reason, string label)
    {
        ShortReasonBox.IsVisible = false;
        if (_shortAsk is not { } a) return;
        _shortAsk = null;
        var report = new ErrorReport("O jogo fechou logo depois de abrir: " + reason, $"{a.Minutes:0.0} min", PortName(a.Port) + " " + a.Version,
                                     Signature: $"fechoucedo|{a.Port}|{reason}") { PortKey = a.Port, Version = a.Version, Minutes = a.Minutes };
        _ = Task.Run(() => ErrorReports.SendAsync(_settings, _cfg, report));
        if (reason == "tela preta" && PreloadRec is null && !PortPreparesOnPlay)
        {
            SetStatus(T("Valeu! Tela preta no começo costuma ser o jogo montando os shaders: o PRÉ-COMPILAR faz isso antes, com a barra."), Green);
            ShowStatusAction(FixAction.ShowPreload, T("PRÉ-COMPILAR"));
        }
        else SetStatus(F("Valeu! Anotado: {0}.", label), Green);
    }

    // ------------------------------------------------------------------ copiar diagnóstico

    private string _diagnostic = "";

    /// <summary>
    /// O resumo da queda, em texto para colar no Discord ou numa issue: o que aconteceu, a versão, o PC, as
    /// configurações do port e a linha do erro. Nada da pessoa (sem nome, sem pastas do usuário).
    /// </summary>
    private string BuildDiagnostic(string port, string version, string result, double minutes, double? avg, double? low,
                                   string? crash, KnownProblem? known, IReadOnlyDictionary<string, string> settings, string? log)
    {
        var ramBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        var b = new System.Text.StringBuilder();
        b.AppendLine($"**{PortName(port)} {version}** · Launcher do Rafa v{AppInfo.Version.ToString(3)}");
        b.AppendLine("Resultado: " + (result == "nao_abriu" ? "não abriu" : result == "caiu" ? $"caiu depois de {minutes:0} min" : $"fechou depois de {minutes:0} min")
                     + (avg is { } a ? $" · {a:0} FPS (mín. {low ?? a:0})" : ""));
        b.AppendLine($"Placa: {ErrorReports.MainGpu()}" + (GpuInfo.VideoMemory > 0 ? $" · {GpuInfo.VideoMemory / (double)(1UL << 30):0} GB" : ""));
        b.AppendLine($"PC: {ErrorReports.CpuName()} · {(ramBytes > 0 ? $"{ramBytes / (double)(1L << 30):0} GB de RAM" : "RAM ?")} · {Environment.OSVersion.VersionString}");
        if (settings.Count > 0) b.AppendLine("Configurações: " + string.Join(", ", settings.Select(p => $"{p.Key}={p.Value}")));
        if (known is not null) b.AppendLine("Problema conhecido: " + known.Code);
        if (crash is { Length: > 0 })
        {
            b.AppendLine("Erro:");
            b.AppendLine("```");
            b.AppendLine(crash.Length > 1500 ? crash[..1500] : crash);
            b.AppendLine("```");
        }
        if (log is not null) b.AppendLine("Log: " + System.IO.Path.GetFileName(log) + " (em PASTAS → logs do port)");
        // sem o nome da pessoa: as pastas do usuário viram %USERPROFILE%
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var text = b.ToString();
        return profile.Length > 3 ? text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase) : text;
    }

    private async Task CopyDiagnosticAsync()
    {
        if (_diagnostic.Length == 0) return;
        try
        {
            if (Clipboard is { } cb) await cb.SetTextAsync(_diagnostic);
            CopyDiagBtn.Content = T("✓ COPIADO");
            await Task.Delay(2500);
        }
        catch { CopyDiagBtn.Content = T("NÃO DEU PARA COPIAR"); await Task.Delay(2500); }
        CopyDiagBtn.Content = T("COPIAR DIAGNÓSTICO");
    }

    // ------------------------------------------------------------------ sua última partida

    /// <summary>Guarda a partida (só neste PC) e atualiza o card.</summary>
    private void RecordSession(SessionLog s)
    {
        _settings.Sessions.Add(s);
        if (_settings.Sessions.Count > KeepSessions) _settings.Sessions.RemoveRange(0, _settings.Sessions.Count - KeepSessions);
        _settings.Save();
        ShowLastSession();
        // o pedido de estrela só depois de uma partida de verdade que fechou normal (nunca na abertura)
        if (s.Result == "ok" && s.Minutes >= 10) _ = MaybeShowStarsNagAsync();
    }

    /// <summary>SUA ÚLTIMA PARTIDA do port escolhido, no card NA SUA PLACA. Sem partida nesse port: escondido.</summary>
    private void ShowLastSession()
    {
        var port = PortKey;
        var mine = _settings.Sessions.Where(x => x.Port == port).ToList();
        if (mine.Count == 0) { SetLastSessionVisible(false); return; }
        var last = mine[^1];
        var parts = new List<string> { When(last.When) };
        if (last.Result != "nao_abriu") parts.Add(Duration(last.Minutes));
        if ((last.Median ?? last.Avg) is { } avg)
        {
            var fps = last.Low is { } low ? F("{0} FPS (mín. {1})", Math.Round(avg), Math.Round(low)) : F("{0} FPS", Math.Round(avg));
            // a diferença para a partida anterior igual (mesma versão e mesmas configurações)
            if (SessionMeasure.VersusPrevious(mine, last) is { } vs) fps += " " + (vs == "=" ? T("(igual à anterior)") : F("({0} vs anterior)", vs));
            parts.Add(fps);
        }
        parts.Add(last.Result switch
        {
            "caiu" => T("o jogo caiu"),
            "nao_abriu" => T("não abriu"),
            _ => T("fechou normal"),
        });
        // jogou um bom tempo e o jogo não gravou save nenhum (fechou antes de um ponto de save, ou caiu): avisa
        var unsaved = last.Saved == false && last.Minutes >= UnsavedMinutes;
        if (unsaved) parts.Add(T("nada foi salvo"));
        LastSessionText.Text = F("Última partida: {0}", string.Join(", ", parts));
        LastSessionText.Foreground = last.Result == "ok" && !unsaved ? new SolidColorBrush(Color.Parse("#D9FFFFFF")) : Yellow;
        ToolTip.SetTip(LastSessionText, LastSessionText.Text + "\n\n" + F("Versão {0}. O FPS é medido com o jogo na frente e você jogando (sem menus e telas de carregamento); o mínimo é a média dos 10% piores momentos. Fica só no seu PC.",
            last.Version.Length > 0 ? last.Version : "?") + LastSessionDetails(last));

        // o que limitou o FPS nessa partida (FpsLimit), com a placa trabalhando quanto
        var limitTitle = FpsLimit.TitleOf(last.Limit);
        LastSessionLimit.IsVisible = limitTitle.Length > 0;
        LastSessionLimit.Text = F("O que limita seu FPS: {0}", limitTitle);
        ToolTip.SetTip(LastSessionLimit, last.GpuBusy is { } busy ? F("A placa de vídeo trabalhou {0}% do tempo na partida.", Math.Round(busy)) : null);
        // comparação com a versão de antes: a média das partidas medidas de cada uma (as 5 últimas)
        LastSessionCompare.IsVisible = false;
        if (last.Avg is null || last.Version.Length == 0) { SetLastSessionVisible(true); return; }
        var prevVersion = mine.LastOrDefault(x => x.Version != last.Version && x.Version.Length > 0 && x.Avg is not null)?.Version;
        if (prevVersion is not null)
        {
            double Mean(string v) => mine.Where(x => x.Version == v && x.Avg is not null).TakeLast(5).Average(x => x.Avg!.Value);
            var diff = Mean(last.Version) - Mean(prevVersion);
            var crashesNow = Crashes(mine, last.Version);
            var crashesBefore = Crashes(mine, prevVersion);
            LastSessionCompare.Text = Math.Abs(diff) < 2
                ? F("Igual à {0} no FPS", prevVersion)
                : diff > 0 ? F("▲ {0} FPS a mais que na {1}", Math.Round(diff), prevVersion)
                           : F("▼ {0} FPS a menos que na {1}", Math.Round(-diff), prevVersion);
            // cai mais: só com 3 partidas ou mais de cada versão (com uma só, uma queda vira "100%")
            var crashesMore = crashesNow.Sessions >= 3 && crashesBefore.Sessions >= 3 && crashesNow.Rate > crashesBefore.Rate + 0.2;
            if (crashesMore) LastSessionCompare.Text += "  ·  " + F("cai mais que a {0}", prevVersion);
            LastSessionCompare.Foreground = diff <= -2 || crashesMore ? Yellow : new SolidColorBrush(Color.Parse("#993DDC97"));
            ToolTip.SetTip(LastSessionCompare, LastSessionCompare.Text + "\n" + T("A média das últimas partidas de cada versão, neste PC."));
            LastSessionCompare.IsVisible = true;
        }
        SetLastSessionVisible(true);
    }

    /// <summary>As contas a mais da partida (mediana, 1% pior, o mínimo mantido, RAM e vídeo), para a dica do card.</summary>
    private static string LastSessionDetails(SessionLog s)
    {
        var lines = new List<string>();
        if (s.Saved == false && s.Minutes >= UnsavedMinutes) lines.Add(T("O jogo não gravou nenhum save nessa partida: o progresso dela não ficou. O jogo só salva sozinho em alguns pontos da história: para garantir, salve pelo jogo antes de fechar."));
        if (s.Median is { } m) lines.Add(F("Mediana: {0} FPS", Math.Round(m)));
        if (s.P1 is { } p) lines.Add(F("1% pior: {0} FPS", Math.Round(p)));
        if (s.Hold is { } h) lines.Add(F("O menor FPS que durou uns 8 segundos: {0}", Math.Round(h)));
        static string Gb(double x) => x.ToString("0.0", CultureInfo.InvariantCulture);
        if (s.RamGb is { } r) lines.Add(s.VramGb is { } v ? F("O jogo usou até {0} GB de RAM e {1} GB de memória de vídeo", Gb(r), Gb(v)) : F("O jogo usou até {0} GB de RAM", Gb(r)));
        if (s.GpuBusy is { } g) lines.Add(F("A placa de vídeo trabalhou {0}% do tempo na partida.", Math.Round(g)));
        if (s.CfgKey is not null) lines.Add(T("O \"vs anterior\" compara só com a partida anterior da mesma versão e com as mesmas configurações."));
        return lines.Count == 0 ? "" : "\n\n" + string.Join("\n", lines);
    }

    /// <summary>
    /// Com a última partida no card, sai o "Sempre na última versão." de baixo (na janela pequena não cabe tudo; a versão
    /// fixada já aparece na linha da versão, com o 📌).
    /// </summary>
    private void SetLastSessionVisible(bool on)
    {
        LastSessionBox.IsVisible = on;
        UpdateTagline();
    }

    /// <summary>
    /// A linha de baixo do card NA SUA PLACA: o recado do port (para que placa é, onde ficam as configurações). Some com
    /// a última partida no card e quando é só o genérico "Sempre na última versão.", que não diz nada de novo.
    /// </summary>
    private void UpdateTagline()
    {
        var text = HeroTagline.Text ?? "";
        HeroTagline.IsVisible = !LastSessionBox.IsVisible && text.Length > 0 && text != T("Sempre na última versão.");
        ToolTip.SetTip(HeroTagline, text);
    }

    private static (int Sessions, double Rate) Crashes(List<SessionLog> list, string version)
    {
        var of = list.Where(x => x.Version == version).TakeLast(10).ToList();
        return (of.Count, of.Count == 0 ? 0 : of.Count(x => x.Result != "ok") / (double)of.Count);
    }

    private static string When(DateTime t) =>
        t.Date == DateTime.Today ? F("hoje {0}", t.ToString("t", Tr.Culture))
        : t.Date == DateTime.Today.AddDays(-1) ? F("ontem {0}", t.ToString("t", Tr.Culture))
        : t.ToString("d", Tr.Culture);

    private static string Duration(double minutes) =>
        minutes < 1 ? T("menos de 1 min")
        : minutes < 60 ? F("{0} min", Math.Round(minutes))
        : F("{0} h {1} min", (int)(minutes / 60), Math.Round(minutes % 60));

    /// <summary>A prévia: as telas desta parte com dados de exemplo.</summary>
    private void DemoAfterGame(string state)
    {
        var v1 = _latest?.Tag + "-antes";
        var v2 = _latest?.Tag ?? "v2";
        var now = DateTime.Now;
        _settings.Sessions =
        [
            new() { Port = PortKey, Version = v1, When = now.AddDays(-3), Minutes = 64, Avg = 51, Low = 37, Result = "ok" },
            new() { Port = PortKey, Version = v1, When = now.AddDays(-2), Minutes = 40, Avg = 53, Low = 39, Result = "ok" },
            new() { Port = PortKey, Version = v2, When = now.AddDays(-1), Minutes = 30, Avg = 54, Low = 39, Median = 55, CfgKey = "a1b2c3d4e5f6", Result = "ok" },
            new() { Port = PortKey, Version = v2, When = now.AddHours(-2), Minutes = 87, Avg = 58, Low = 41, Result = state == "aftercrash" ? "caiu" : "ok",
                    Median = 59, P1 = 33, Hold = 44, CfgKey = "a1b2c3d4e5f6", RamGb = 9.4, VramGb = 6.1, GpuBusy = 58, Limit = "cpu" },
        ];
        _settings.SetInstalled(@"D:\Jogos\MeuBuild", new InstallRecord { Tag = v2, Previous = v1, When = now.AddHours(-20) }, PortKey);
        ShowLastSession();
        Progress.IsVisible = false;
        SetPrimary(T("JOGAR"), PlayIcon, null);
        switch (state)
        {
            case "aftercrash":
                var known = ErrorReports.Classify("memory allocation of 268435456 bytes failed")!;
                SetStatus("⚠ " + known.Advice, Yellow);
                ShowStatusAction(known.Fix, known.FixLabel);
                OfferAfterCrashDemo(known);
                break;
            case "rollback":
                SetStatus(F("O jogo caiu ({0} {1}).", EngineName, v2), Yellow);
                StatusText.Text += "\n" + F("Você está na {0} desde {1}. Se piorou, dá para voltar para a {2} (o save fica).", v2, now.AddHours(-20).ToString("g", Tr.Culture), v1);
                ShowStatusAction2(FixAction.Rollback, F("VOLTAR PARA A {0}", v1));
                break;
            case "saveguard":
                SetError(F("Não deu para fazer o backup do seu save antes de trocar para {0} (disco cheio ou pasta sem permissão?). Nada foi trocado: a sua versão continua a mesma.", v2), () => Task.CompletedTask);
                ShowStatusAction(FixAction.SkipSaveBackup, T("ATUALIZAR SEM BACKUP"));
                break;
            default:
                SetStatus(T("Tudo certo! Você já está na versão mais recente."), Green);
                break;
        }
    }

    private void OfferAfterCrashDemo(KnownProblem known)
    {
        _diagnostic = BuildDiagnostic(PortKey, _latest?.Tag ?? "", "caiu", 87, 58, 41, "memory allocation of 268435456 bytes failed", known, new Dictionary<string, string>(), null);
        CopyDiagBtn.IsVisible = true;
        if (LightPreset is { } light)
        {
            StatusText.Text += "\n" + F("Dica: o preset {0} pesa menos na memória e na placa.", T(light.Name));
            ShowStatusAction2(FixAction.PresetPerformance, F("USAR O PRESET {0}", T(light.Name).ToUpper(Tr.Culture)));
        }
        ShowCrashCard(known, true, 27);
    }

    // ------------------------------------------------------------------ o aviso central (maquete: O JOGO FECHOU)

    private double _lastPlayedMinutes;
    private Func<Task>? _crashFix;

    /// <summary>
    /// A janela do meio depois de uma queda: o que aconteceu, a causa provável (o aviso do problema conhecido) e o
    /// conserto num botão grande. Os mesmos botões continuam no cartão de jogar, para quem fechar a janela.
    /// </summary>
    private void ShowCrashCard(KnownProblem? known, bool opened, double minutes)
    {
        CrashTitle.Text = opened ? T("O JOGO FECHOU") : T("O JOGO NÃO ABRIU");
        CrashSub.Text = opened && minutes >= 1
            ? PortName(PortKey) + " · " + T("agora") + " · " + F("depois de {0} min jogando", Math.Round(minutes))
            : PortName(PortKey) + " · " + T("agora");
        if (known is { Advice.Length: > 0 } k)
        {
            (CrashCauseTitle.Text, CrashCauseText.Text) = ErrorReports.Headline(k.Advice);
            CrashCauseText.IsVisible = CrashCauseText.Text.Length > 0;
        }
        else
        {
            CrashCauseTitle.Text = T("O log não diz o motivo");
            CrashCauseText.Text = T("Copie o diagnóstico e mande no Discord, ou reporte: ajuda a achar a causa.");
            CrashCauseText.IsVisible = true;
        }
        // o botão grande: o conserto do problema conhecido; senão o preset mais leve ou a versão anterior; senão abrir de novo
        if (known is { Fix: not FixAction.None } kf)
        {
            CrashFixText.Text = Cap(kf.FixLabel);
            _crashFix = () => DoFixAsync(kf.Fix, kf.PortTarget);
        }
        else if (StatusAction2Btn.IsVisible)
        {
            CrashFixText.Text = Cap(StatusAction2Btn.Content as string ?? "");
            _crashFix = () => { StatusAction2Btn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); return Task.CompletedTask; };
        }
        else
        {
            CrashFixText.Text = T("Abrir de novo");
            _crashFix = () => _primaryAction?.Invoke() ?? Task.CompletedTask;
        }
        CrashAgainBtn.IsVisible = _crashFix is not null && CrashFixText.Text != T("Abrir de novo");
        // com mods ligados: abrir uma vez sem eles (os carregadores de mods dos ports desligam pela variável), para saber se era um mod
        var mods = PreviewMode ? ["VISE"] : CrashMods(PortKey);
        CrashNoModsBtn.IsVisible = mods.Count > 0 && (PreviewMode || _primaryAction is not null);
        CrashNoModsText.Text = F("Abrir uma vez sem os mods ({0})", string.Join(", ", mods));
        CrashOverlay.IsVisible = true;
    }

    /// <summary>O próximo JOGAR abre sem os mods (LARP_NO_MODS e as variáveis dos outros carregadores), uma vez só.</summary>
    private bool _noModsOnce;

    /// <summary>
    /// Os mods (da página MODS) ligados neste port, nos ports cujo carregador de mods desliga por uma variável (a família do
    /// larp, o Clancy e o ReVIctory; os outros do VIctory não têm como, e o ReVIve abre por outro caminho). Vazio = nenhum.
    /// </summary>
    private List<string> CrashMods(string port)
    {
        try { return HasFolder && ExtraMods.Supported(port) && (!ExtraMods.VictoryLike(port) || port == "revictory") ? ExtraMods.Active(port, _settings.GamePath).Select(m => m.Name).ToList() : []; }
        catch { return []; }
    }

    private void InitCrashCard()
    {
        CrashFixBtn.Click += async (_, _) => { CrashOverlay.IsVisible = false; if (_crashFix is { } f) await f(); };
        CrashAgainBtn.Click += async (_, _) => { CrashOverlay.IsVisible = false; if (_primaryAction is { } a) await a(); };
        CrashNoModsBtn.Click += async (_, _) =>
        {
            CrashOverlay.IsVisible = false;
            _noModsOnce = true;
            SetStatus(T("Abrindo sem os mods desta vez. Se não cair mais, era um mod: desligue ele na página MODS."), Yellow);
            if (_primaryAction is { } a) await a();
        };
        CrashCopyBtn.Click += async (_, _) => await CopyDiagnosticAsync();
        CrashReportBtn.Click += (_, _) => { CrashOverlay.IsVisible = false; OpenReports(); };
        // clicar fora fecha (o cartão de jogar continua com os mesmos botões)
        CrashOverlay.PointerPressed += (_, e) => { if (e.Source == CrashOverlay) CrashOverlay.IsVisible = false; };
    }

    private void InitAfterGame()
    {
        InitCrashCard();
        HeroTagline.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) UpdateTagline(); };
        StatusAction2Btn.Click += async (_, _) =>
        {
            var fix = _statusFix2;
            StatusAction2Btn.IsVisible = false;
            if (fix == FixAction.PresetPerformance) ApplyLightPreset();
            else if (fix == FixAction.Rollback) await RollbackAsync(PortKey);
        };
        CopyDiagBtn.Click += async (_, _) => await CopyDiagnosticAsync();
        ShortBlackBtn.Click += (_, _) => AnswerShortReason("tela preta", T("tela preta"));
        ShortFrozeBtn.Click += (_, _) => AnswerShortReason("travou ou lento", T("travou ou lento"));
        ShortTestBtn.Click += (_, _) => AnswerShortReason("só testando", T("só testando"));
    }
}
