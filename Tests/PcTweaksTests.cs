using LauncherDoRafa;

/// <summary>
/// O que o pente fino nos launchers do PortWatch trouxe para o "SEU PC ESTÁ PRONTO?" (PcTweaks): placa integrada x
/// dedicada, a velocidade da RAM pelo SMBIOS, programas que atrapalham e os itens de cada um.
/// </summary>
static class PcTweaksTests
{
    /// <summary>Um pente (SMBIOS tipo 17, 0x22 bytes formatados) com o tamanho, a velocidade e a configurada.</summary>
    private static byte[] Dimm(ushort sizeMb, ushort speed, ushort configured)
    {
        var s = new byte[0x22];
        s[0] = 17; s[1] = 0x22;
        BitConverter.GetBytes(sizeMb).CopyTo(s, 0x0C);
        BitConverter.GetBytes(speed).CopyTo(s, 0x15);
        BitConverter.GetBytes(configured).CopyTo(s, 0x20);
        return [.. s, (byte)'A', 0, 0]; // uma string e o fim
    }

    private static byte[] Raw(params byte[][] structures)
    {
        var table = structures.SelectMany(x => x).Concat(new byte[] { 127, 4, 0, 0, 0, 0 }).ToArray();
        var head = new byte[8];
        BitConverter.GetBytes((uint)table.Length).CopyTo(head, 4);
        return [.. head, .. table];
    }

    public static void Run(Action<bool, string> check)
    {
        // placas
        check(PcTweaks.IsIntegrated("Intel(R) UHD Graphics 620") && PcTweaks.IsIntegrated("Intel(R) Arc(TM) Graphics"), "Intel UHD and Arc iGPU are integrated");
        check(!PcTweaks.IsIntegrated("Intel(R) Arc(TM) A770 Graphics") && !PcTweaks.IsIntegrated("Intel(R) Arc(TM) B580 Graphics"), "Intel Arc A770/B580 are dedicated");
        check(PcTweaks.IsIntegrated("AMD Radeon(TM) Graphics") && PcTweaks.IsIntegrated("AMD Radeon 780M Graphics"), "Ryzen iGPU is integrated");
        check(!PcTweaks.IsIntegrated("NVIDIA GeForce RTX 4060 Laptop GPU") && !PcTweaks.IsIntegrated("AMD Radeon RX 7600"), "Dedicated cards");
        check(PcTweaks.IsHybrid(["Intel(R) UHD Graphics", "NVIDIA GeForce RTX 3050 Laptop GPU"]), "Laptop with iGPU + dGPU is hybrid");
        check(!PcTweaks.IsHybrid(["NVIDIA GeForce RTX 4070"]) && !PcTweaks.IsHybrid(["Intel(R) UHD Graphics"]), "Single card is not hybrid");

        // RAM: XMP desligado (3600 rodando a 2133), o pente mais lento manda, soquete vazio não conta
        var slow = PcTweaks.ParseRamSpeeds(Raw(Dimm(16384, 3600, 2133), Dimm(0, 0, 0), Dimm(16384, 3600, 2133)));
        check(slow == (3600, 2133) && PcTweaks.RamBelowRated(slow!.Value), "SMBIOS: XMP off is detected: " + slow);
        check(PcCheck.RamSpeedItem(slow!.Value) is { Code: "ram-xmp", Level: PcItem.Warn } x && x.Detail.Contains("3600") && x.Detail.Contains("XMP"), "XMP item names both speeds");
        var ok = PcTweaks.ParseRamSpeeds(Raw(Dimm(8192, 3200, 3200)));
        check(ok == (3200, 3200) && PcCheck.RamSpeedItem(ok!.Value) is null, "RAM at rated speed: no item");
        check(PcTweaks.ParseRamSpeeds(Raw()) is null && PcTweaks.ParseRamSpeeds([1, 2]) is null, "No DIMM / broken table: null");

        // programas que atrapalham
        var apps = PcTweaks.ConflictsIn(["explorer", "DS4Windows", "RTSS", "obs64", "wallpaper64", "chrome"]);
        check(apps.Select(a => a.Name).SequenceEqual(["DS4Windows", "RivaTuner (RTSS)", "OBS Studio", "Wallpaper Engine"]), "Known conflicts only: " + string.Join(",", apps.Select(a => a.Name)));
        check(PcCheck.ConflictsItem(apps) is { Code: "programas", Level: PcItem.Warn } c && c.Detail.Contains("DS4Windows") && c.Detail.Contains("overlay") && c.Detail.Contains("Wallpaper"),
            "Conflict item explains each group");
        check(PcCheck.ConflictsItem([]) is null, "No conflicts: no item");

        // energia
        check(PcCheck.PowerItem(PcTweaks.PowerSaverPlan, false) is { Fix: FixAction.PowerPlan }, "Power saver plan: offers Balanced");
        check(PcCheck.PowerItem(PcTweaks.BalancedPlan, true) is { Code: "energia", Fix: FixAction.None } b && b.Title.Contains("bateria"), "On battery: plug the charger");
        check(PcCheck.PowerItem(PcTweaks.BalancedPlan, false) is null && PcCheck.PowerItem(null, null) is null, "Balanced on AC: no item");

        check(PcCheck.GameBarItem().Fix == FixAction.GameDvr && PcCheck.SpinningDiskItem("D:\\").Detail.Contains("D:\\"), "Game Bar and HDD items");
        check(PcCheck.HybridItem(["Intel(R) UHD Graphics", "NVIDIA GeForce RTX 3050 Laptop GPU"]).Detail.Contains("RTX 3050"), "Hybrid item names the cards");
        check(!PcTweaks.EnsureHighPerformance("cmd.exe") && !PcTweaks.EnsureHighPerformance("run.bat"), "GPU preference only for a port .exe");
    }
}

/// <summary>O cartão da queda: o relatório do próprio jogo e os códigos de saída do Windows.</summary>
static class CrashExtrasTests
{
    public static void Run(string root, Action<bool, string> check)
    {
        var temp = Path.Combine(root, "home", "data", "7952987A", "temp");
        Directory.CreateDirectory(temp);
        var old = Path.Combine(temp, "game_scarlett_master-20261201-100000-1.crash.log");
        File.WriteAllText(old, "old");
        File.SetLastWriteTime(old, DateTime.Now.AddDays(-5));
        var fresh = Path.Combine(temp, "game_scarlett_master-20261218-235706-6516.crash.log");
        File.WriteAllText(fresh, "Crash report\r\n  Game Running Time: 00:13:36\r\n  Current Mission Name: 0x1A2B3C4D (FIN_HEIST)\r\nFrame: 41234\r\n");
        check(ErrorReports.GameCrashReport(Path.Combine(root, "home"), DateTime.Now.AddDays(-2)) == fresh, "Newest game crash.log since the cutoff");
        check(ErrorReports.GameCrashReport(Path.Combine(root, "nada"), DateTime.MinValue) is null, "No folder: null");
        check(ErrorReports.GameCrashSummary(File.ReadAllText(fresh)) == "tempo de jogo 00:13:36 · missão 0x1A2B3C4D (FIN_HEIST)", "Crash summary: " + ErrorReports.GameCrashSummary(File.ReadAllText(fresh)));
        check(ErrorReports.GameCrashSummary("Current Mission Name: 0x0\nGame Running Time:") == "", "No mission and no time: empty");

        check(ErrorReports.StoppedByPlayer("Error: the preparation was stopped; what was done is kept, and the next start goes on from there")
              && !ErrorReports.StoppedByPlayer(null) && !ErrorReports.StoppedByPlayer("unhandled exception"), "sixmoon 3: closing the preparation is not a crash");
        // o arquivo do VIctory AMD (jaxe): sem o "-amd-" no nome, ao lado do sixm-server.exe
        static ReleaseAsset A(string n) => new(n, "https://x/" + n, 1, null);
        var vamd = PortSource.Vamd(new Config());
        check(vamd.Pick([A("fastermp-jaxe-source.patch"), A("sixm-server.exe"), A("jaxe-v2026.12.22.4.zip"), A("victory-amd-v2026.12.22.4-source.zip")])?.Name == "jaxe-v2026.12.22.4.zip"
              && vamd.Named([A("jaxe-nvidia-v2026.12.03.1.zip"), A("jaxe-amd-v2026.12.03.1.zip")])?.Name == "jaxe-amd-v2026.12.03.1.zip"
              && vamd.Pick([A("victory-amd-v2026.11.30-source.zip"), A("VIctory-AMD-v2026.11.30.zip")])?.Name == "VIctory-AMD-v2026.11.30.zip"
              && vamd.Pick([A("sixm-server.exe"), A("jaxe-rx6000-engine.zip")]) is null, "VIctory AMD: the port's zip, never sixm-server.exe");
        check(vamd.IsVersion("v2026.12.22.4") && !vamd.IsVersion("rx6000-engine-3") && VictoryAmd.WrongProgram("victory-amd\\sixm-server.exe") && !VictoryAmd.WrongProgram("victory-amd\\bin\\jaxe.exe"),
            "VIctory AMD: engine parts are not versions; a wrong install counts as not installed");
        check(ErrorReports.Classify(ErrorReports.ExitCodeText(unchecked((int)0xC000012D)), null) is { Code: "sem_memoria", Fix: FixAction.VirtualMemory }, "0xC000012D: virtual memory");
        check(ErrorReports.Classify(ErrorReports.ExitCodeText(unchecked((int)0xC0000142)), null) is { Code: "dll_bloqueada", Fix: FixAction.Antivirus }, "0xC0000142: antivirus / VC++");
        check(ErrorReports.Classify(ErrorReports.ExitCodeText(unchecked((int)0xC0000022)), null) is { Code: "dll_bloqueada" }, "0xC0000022: access denied");
        check(ErrorReports.Classify(ErrorReports.ExitCodeText(unchecked((int)0xC0000135)), null) is { Code: "arquivo_faltando" }, "0xC0000135 unchanged");
    }
}

static class PreloadPauseTests
{
    public static void Run(Action<bool, string> check)
    {
        check(PreloadGuard.PauseDecision(0.6, false) == true, "Under 1 GB free: pause");
        check(PreloadGuard.PauseDecision(1.5, true) is null && PreloadGuard.PauseDecision(1.5, false) is null, "Between 1 and 2 GB: keep as is");
        check(PreloadGuard.PauseDecision(3.0, true) == false, "Over 2 GB: resume");
        check(PreloadGuard.PauseDecision(null, true) == false && PreloadGuard.PauseDecision(null, false) is null, "Unknown memory: never stay paused");
        check(PreloadGuard.SetPaused(true) == 0 || OperatingSystem.IsWindows(), "No job outside Windows: nothing paused");
    }
}

/// <summary>"--play &lt;port&gt;" (atalho do port, Steam) e o shortcuts.vdf da Steam lido e regravado sem perder nada.</summary>
static class PlayLinkTests
{
    public static void Run(string dir, Action<bool, string> check)
    {
        check(PlayLink.Parse(["--play", "Donnie"]) == "donnie", "play: --play <port>, em minúsculas");
        check(PlayLink.Parse(["--play=radeoncity"]) == "radeoncity", "play: --play=port");
        check(PlayLink.Parse(["--play", "..\\x"]) is null, "play: recusa caminho no lugar do port");
        check(PlayLink.Parse(["--play"]) is null && PlayLink.Parse([]) is null, "play: sem o port, nada");
        check(PlayLink.Parse(["--coop", "AB12", "--play", "vise"]) == "vise", "play: junto com outros argumentos");
        check(PlayLink.ShortcutName("Victory: AMD") == "Victory AMD · Launcher do Rafa.lnk" || !OperatingSystem.IsWindows(), "play: nome do atalho sem caractere proibido");
        check(PlayLink.SteamAppId("\"C:\\Jogos\\LauncherDoRafa.exe\"", "Donnie (Launcher do Rafa)") == 3513068610u, "play: appid da Steam = CRC32 com o bit de cima (igual ao zlib)");

        // um shortcuts.vdf com um jogo de outra pessoa, com tipos variados: lido e regravado igual
        var other = new PlayLink.Vdf.Node(PlayLink.Vdf.Map, "shortcuts", new List<PlayLink.Vdf.Node>
        {
            new(PlayLink.Vdf.Map, "0", new List<PlayLink.Vdf.Node>
            {
                new(PlayLink.Vdf.Int, "appid", -12345),
                new(PlayLink.Vdf.Text, "AppName", "Outro Jogo ção"),
                new(PlayLink.Vdf.Text, "exe", "\"D:\\outro.exe\""),
                new(PlayLink.Vdf.Float, "f", 1.5f),
                new(PlayLink.Vdf.UInt64, "u", 9_000_000_000UL),
                new(PlayLink.Vdf.Int64, "l", -9_000_000_000L),
                new(PlayLink.Vdf.Map, "tags", new List<PlayLink.Vdf.Node> { new(PlayLink.Vdf.Text, "0", "Favoritos") }),
            }),
        });
        var bytes = PlayLink.Vdf.Write(other);
        var back = PlayLink.Vdf.Read(bytes);
        check(back is not null && PlayLink.Vdf.Write(back).SequenceEqual(bytes), "vdf: lê e regrava byte a byte");
        check(bytes[^1] == PlayLink.Vdf.End && bytes[^2] == PlayLink.Vdf.End, "vdf: termina com dois 0x08");
        check(PlayLink.Vdf.Read([0x09, 0x41, 0, 0x08]) is null, "vdf: tipo desconhecido = não mexe");
        check(PlayLink.Vdf.Read([0x00, 0x73]) is null, "vdf: arquivo cortado = não mexe");

        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "shortcuts.vdf");
        File.WriteAllBytes(file, bytes);
        var exe = "C:\\Jogos\\LauncherDoRafa.exe";
        check(PlayLink.AddToSteam("donnie", "Donnie", exe, [file]) == 1, "steam: adiciona");
        var after = PlayLink.Vdf.Read(File.ReadAllBytes(file));
        var items = after?.Value as List<PlayLink.Vdf.Node>;
        check(items?.Count == 2 && items[0].Key == "0" && items[1].Key == "1", "steam: o jogo que já estava fica, o novo é o 1");
        var mine = items?[1].Value as List<PlayLink.Vdf.Node>;
        check(mine is not null && PlayLink.Vdf.Str(mine, "LaunchOptions") == "--play donnie" && PlayLink.Vdf.Str(mine, "Exe") == $"\"{exe}\"", "steam: exe entre aspas e o --play");
        check(mine?.FirstOrDefault(n => n.Key == "appid")?.Value is int id && unchecked((uint)id) == PlayLink.SteamAppId($"\"{exe}\"", "Donnie (Launcher do Rafa)"), "steam: appid gravado");
        check(File.Exists(file + ".antes-do-launcher-do-rafa") && File.ReadAllBytes(file + ".antes-do-launcher-do-rafa").SequenceEqual(bytes), "steam: cópia do arquivo de antes");
        check(PlayLink.AddToSteam("donnie", "Donnie", exe, [file]) == 0, "steam: não duplica");
        check(PlayLink.AddToSteam("vise", "VISE", exe, [file]) == 1 && File.ReadAllBytes(file + ".antes-do-launcher-do-rafa").SequenceEqual(bytes), "steam: outro port entra; a cópia continua a original");
        var fresh = Path.Combine(dir, "nova", "shortcuts.vdf");
        Directory.CreateDirectory(Path.GetDirectoryName(fresh)!);
        check(PlayLink.AddToSteam("donnie", "Donnie", exe, [fresh]) == 1 && PlayLink.Vdf.Read(File.ReadAllBytes(fresh)) is not null, "steam: conta sem shortcuts.vdf ganha um");
        var bad = Path.Combine(dir, "ruim.vdf");
        File.WriteAllBytes(bad, [0x09, 0x41, 0]);
        check(PlayLink.AddToSteam("donnie", "Donnie", exe, [bad]) == 0 && File.ReadAllBytes(bad).Length == 3, "steam: formato estranho fica intocado");
    }
}

/// <summary>As regras de queda do painel (CrashRules): o formato do servidor, a ordem antes das de dentro e o port.</summary>
static class CrashRulesTests
{
    public static void Run(Action<bool, string> check)
    {
        const string json = """
        {"versao": 3, "regras": [
          {"codigo": "falta_vcredist", "frases": ["vcruntime140.dll", "was not found"], "ports": ["vodka"], "conselho_pt": "Falta o Visual C++ da Microsoft: instale o pacote x64.", "conselho_en": "", "correcao": "Reinstall", "botao_pt": "", "botao_en": "", "port_alvo": ""},
          {"codigo": "troca", "frases": ["no d3d12 enhanced barriers"], "ports": [], "conselho_pt": "Conselho novo do painel para as RX 580.", "conselho_en": "New advice.", "correcao": "ChangePort", "botao_pt": "IR PARA O OLD WOLF", "botao_en": "", "port_alvo": "oldwolf"},
          {"codigo": "vazia", "frases": ["abc"], "ports": [], "conselho_pt": "Frase curta demais: não entra.", "correcao": ""},
          {"codigo": "perigosa", "frases": ["algum erro"], "ports": [], "conselho_pt": "Correção que o painel não pode pedir.", "correcao": "SkipSaveBackup"}
        ]}
        """;
        var rules = CrashRules.Parse(json);
        check(rules is { Count: 3 }, "regras: a de frase curta fica fora");
        check(rules?[2].Fix == FixAction.None, "regras: correção fora da lista vira sem botão");
        check(CrashRules.Parse("{\"x\":1}") is null && CrashRules.Parse("não é json") is null, "regras: formato estranho = fica a de antes");
        CrashRules.Set(rules!);
        var hit = CrashRules.Match("The code execution cannot proceed because VCRUNTIME140.dll was not found.", "vodka");
        check(hit is { Code: "painel_falta_vcredist", Fix: FixAction.Reinstall } && hit.FixLabel == CrashRules.DefaultLabel(FixAction.Reinstall), "regras: pega no port certo, com o botão padrão");
        check(CrashRules.Match("VCRUNTIME140.dll was not found", "larp") is null, "regras: outro port, não pega");
        check(CrashRules.Match("VCRUNTIME140.dll", "vodka") is null, "regras: precisa de todas as frases");
        CrashRules.PortOf = () => "sherex";
        var over = ErrorReports.Classify("error: the host device has no d3d12 enhanced barriers");
        check(over is { Code: "painel_troca", PortTarget: "oldwolf", FixLabel: "IR PARA O OLD WOLF" }, "regras: a do painel vale antes da de dentro");
        CrashRules.Set([]);
        CrashRules.PortOf = () => "";
        check(ErrorReports.Classify("error: the host device has no d3d12 enhanced barriers")?.Code == "placa_sem_barreiras", "regras: sem painel, a de dentro");
    }
}

/// <summary>O Windows Defender no port instalado (DefenderScan): o que o MpCmdRun responde e o que conferir.</summary>
static class DefenderScanTests
{
    public static void Run(Action<bool, string> check)
    {
        check(DefenderScan.Interpret(0, "Scan starting...\nScan finished.").Outcome == DefenderScan.Outcome.Clean, "defender: 0 = limpo");
        var t = DefenderScan.Interpret(2, "Scan starting...\nScan finished.\nScanning C:\\x found 1 threats.\n\nThreat                  : Trojan:Win32/Wacatac.B!ml\nResources               : 1 total\n");
        check(t.Outcome == DefenderScan.Outcome.Threat && t.Threat == "Trojan:Win32/Wacatac.B!ml", "defender: 2 = ameaça, com o nome");
        check(DefenderScan.Interpret(2, "").Outcome == DefenderScan.Outcome.Threat, "defender: ameaça sem nome");
        check(DefenderScan.Interpret(-2147024893, "CmdTool: Failed with hr = 0x80070003").Outcome == DefenderScan.Outcome.Unavailable, "defender: erro = não conferido");
        var game = Path.Combine(Path.GetTempPath(), "jogo-defender");
        check(DefenderScan.TargetOf(game, Path.Combine("vodka", "vodka.exe")) == Path.GetFullPath(Path.Combine(game, "vodka")), "defender: a pasta do port");
        check(DefenderScan.TargetOf(game, "victory.exe") == Path.GetFullPath(Path.Combine(game, "victory.exe")), "defender: solto na pasta do jogo, só o exe");
        check(DefenderScan.TargetOf(game, "") is null, "defender: sem exe, nada");
    }
}

/// <summary>Ctrl+K (MainWindow.QuickFind): busca sem acento, com todas as palavras, quem começa pelo nome primeiro.</summary>
static class QuickFindTests
{
    public static void Run(Action<bool, string> check)
    {
        check(MainWindow.FoldText("Configurações DO Port") == "configuracoes do port", "ctrl+k: sem acento e minúsculo");
        var items = new[] { ("VODKA RDNA", "port amd"), ("VODKA", "port nvidia"), ("Histórico de partidas", "tela fps"), ("Sherex AMD", "port vodka fork") };
        var r = MainWindow.QuickFilter(items, i => i.Item1, i => i.Item2, "vod");
        check(r.Count == 3 && r[0].Item1.StartsWith("VODKA") && r[2].Item1 == "Sherex AMD", "ctrl+k: os que começam pelo nome antes dos que só têm a palavra");
        check(MainWindow.QuickFilter(items, i => i.Item1, i => i.Item2, "vodka amd").Select(i => i.Item1).SequenceEqual(new[] { "VODKA RDNA", "Sherex AMD" }), "ctrl+k: todas as palavras");
        check(MainWindow.QuickFilter(items, i => i.Item1, i => i.Item2, "historico").Single().Item1 == "Histórico de partidas", "ctrl+k: acha sem o acento");
        check(MainWindow.QuickFilter(items, i => i.Item1, i => i.Item2, "  ").Count == 4, "ctrl+k: vazio mostra os primeiros");
        check(MainWindow.QuickFilter(items, i => i.Item1, i => i.Item2, "zzz").Count == 0, "ctrl+k: nada");
    }
}

static class SessionMeasureTests
{
    public static void Run(Action<bool, string> check)
    {
        var r = SessionMeasure.Compute([60, 62, 58, 30, 61, 59, 60]);
        check(r.Median == 60 && r.P1 == 30 && r.Used == 7, "partida: mediana e 1% pior");
        check(r.Hold == 44, "partida: o menor FPS mantido (duas leituras seguidas)");
        check(SessionMeasure.Compute([60, 61]).Median is null, "partida: poucas leituras não dão conta");
        check(SessionMeasure.Compute([60, 62, 64, 66]).Median == 63, "partida: mediana com número par de leituras");

        var a = new Dictionary<string, string> { ["FSR"] = "1", ["SOMBRA"] = "baixa", ["VAZIO"] = "" };
        var b = new Dictionary<string, string> { ["SOMBRA"] = "baixa", ["FSR"] = "1" };
        check(SessionMeasure.ConfigKey(a) == SessionMeasure.ConfigKey(b) && SessionMeasure.ConfigKey(a).Length == 12, "partida: chave das configurações não liga para a ordem nem para os vazios");
        check(SessionMeasure.ConfigKey(a) != SessionMeasure.ConfigKey(new Dictionary<string, string> { ["FSR"] = "0", ["SOMBRA"] = "baixa" }), "partida: configuração diferente, chave diferente");
        check(SessionMeasure.ConfigKey(null) == "", "partida: sem configurações, chave vazia");

        var t = new DateTime(2026, 12, 1);
        SessionLog S(int day, double? med, string ver = "1.0", string cfg = "abc", string port = "vodka") =>
            new() { Port = port, Version = ver, When = t.AddDays(day), Median = med, CfgKey = cfg };
        var list = new List<SessionLog> { S(0, 50), S(1, 55, cfg: "outra"), S(2, 70, ver: "2.0"), S(3, 40, port: "outro"), S(4, null), S(5, 58) };
        check(SessionMeasure.VersusPrevious(list, list[^1]) == "+8", "partida: compara com a anterior igual (mesma versão, configurações e port)");
        check(SessionMeasure.VersusPrevious(list, list[0]) is null, "partida: a primeira não tem com o que comparar");
        var down = new List<SessionLog> { S(0, 60), S(1, 54.6) };
        check(SessionMeasure.VersusPrevious(down, down[1]) == "-5", "partida: menos FPS");
        var same = new List<SessionLog> { S(0, 60), S(1, 60.3) };
        check(SessionMeasure.VersusPrevious(same, same[1]) == "=", "partida: igual");
    }
}

static class FpsLimitTests
{
    public static void Run(Action<bool, string> check)
    {
        FpsLimit.Input I(double? med = 45, double? p1 = 35, double? gpu = 97, double? vram = 5, double? vtot = 8, double? ram = 4, double? commit = 8, bool pre = true) =>
            new(med, p1, gpu, vram, vtot, ram, commit, pre);
        check(FpsLimit.Diagnose(I())?.Code == "gpu", "limite: placa no máximo");
        check(FpsLimit.Diagnose(I(gpu: 55))?.Code == "cpu", "limite: placa folgada = processador");
        check(FpsLimit.Diagnose(I(gpu: 75)) is null, "limite: no meio, não diz nada");
        check(FpsLimit.Diagnose(I(med: 90, p1: 70, gpu: 99)) is null, "limite: FPS bom, não reclama da placa");
        check(FpsLimit.Diagnose(I(vram: 7.8))?.Code == "vram", "limite: memória de vídeo cheia vem antes da placa");
        check(FpsLimit.Diagnose(I(commit: 0.6, vram: 7.9))?.Code == "ram", "limite: falta de memória vem primeiro");
        check(FpsLimit.Diagnose(I(med: 80, p1: 20, pre: false)) is { Code: "shaders", Fix: FixAction.ShowPreload }, "limite: engasgos sem pré-compilar");
        check(FpsLimit.Diagnose(I(med: 80, p1: 20, pre: true))?.Code == "stutter", "limite: engasgos com shaders prontos");
        check(FpsLimit.Diagnose(I(med: null)) is null, "limite: sem medida, nada");
        check(FpsLimit.Diagnose(I(gpu: null)) is null, "limite: sem o uso da placa, não chuta");
        check(FpsLimit.TitleOf("cpu").Length > 0 && FpsLimit.TitleOf("x") == "", "limite: nome curto");
    }
}

static class MoreAdvancedSaveTests
{
    public static void Run(Action<bool, string> check)
    {
        check(SaveProgress.MoreAdvanced(40, [30, 70, 45]) == 1, "save: o mais avançado entre os outros");
        check(SaveProgress.MoreAdvanced(68, [70, 50]) is null, "save: só 2 pontos a mais não conta");
        check(SaveProgress.MoreAdvanced(null, [null, 12]) == 1, "save: sem save aqui, qualquer um com história");
        check(SaveProgress.MoreAdvanced(10, [null, 0]) is null, "save: nenhum com história");
    }
}

static class OtherLaunchersTests
{
    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "outros-launchers-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "larp", "data", "7952987A", "saves"));
        Directory.CreateDirectory(Path.Combine(root, "profiles", "2", "data", "7952987A", "saves"));
        Directory.CreateDirectory(Path.Combine(root, "profiles", "3", "data", "7952987A")); // sem saves
        Directory.CreateDirectory(Path.Combine(root, "larp", "cache-larp", "shaders"));
        Directory.CreateDirectory(Path.Combine(root, "engines", "vodka", "cache", "shaders"));
        Directory.CreateDirectory(Path.Combine(root, "larp", "cache")); // sem shaders
        try
        {
            var saves = OtherLaunchers.SaveFolders("Pasttelito", root).Select(f => f.Label).OrderBy(x => x).ToList();
            check(saves.SequenceEqual(new[] { "Pasttelito", "Pasttelito (perfil 2)" }), "outros launchers: as pastas de save, com o perfil");
            var caches = OtherLaunchers.LarpCaches("Pasttelito", root);
            check(caches.Count == 2 && caches.Any(c => c.Path.EndsWith(Path.Combine("vodka", "cache"))) && caches.Any(c => c.Path.EndsWith("cache-larp")), "outros launchers: só as pastas de cache com shaders");
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }
}

static class GameGuardTests
{
    public static void Run(Action<bool, string> check)
    {
        var g = new GameGuard();
        var t = new DateTime(2026, 12, 18, 20, 0, 0);
        check(g.Feed(t, 0.4, 3, 1, false) == GameGuard.Alert.None, "guardião: uma leitura baixa só não avisa");
        check(g.Feed(t.AddSeconds(2), 0.4, 3, 1, false) == GameGuard.Alert.None, "guardião: a mesma leitura não conta duas vezes");
        check(g.Feed(t.AddSeconds(10), 0.4, 3, 2, false) == GameGuard.Alert.Memory, "guardião: duas leituras seguidas com pouca RAM avisam");
        check(g.Feed(t.AddSeconds(20), 0.4, 0.5, 3, false) == GameGuard.Alert.None, "guardião: não repete o aviso logo depois");
        check(g.Feed(t.AddMinutes(11), 0.4, 0.5, 4, false) == GameGuard.Alert.Memory, "guardião: repete depois de 10 minutos");
        var h = new GameGuard();
        check(h.Feed(t, 8, 8, 1, true) == GameGuard.Alert.None && h.Feed(t.AddSeconds(4), 8, 8, 1, true) == GameGuard.Alert.None, "guardião: travou há pouco, ainda não");
        check(h.Feed(t.AddSeconds(9), 8, 8, 1, true) == GameGuard.Alert.Hung, "guardião: sem responder por 8 s avisa");
        check(h.Feed(t.AddSeconds(11), 8, 8, 1, false) == GameGuard.Alert.None && h.Feed(t.AddSeconds(13), 8, 8, 1, true) == GameGuard.Alert.None, "guardião: voltou a responder, conta de novo");

        var on = Tdr.Commands(Tdr.Delay, Tdr.DdiDelay);
        check(on.Count == 2 && on[0].Contains("/v TdrDelay /t REG_DWORD /d 10 /f") && on[1].Contains("/v TdrDdiDelay /t REG_DWORD /d 20"), "tdr: os comandos para subir");
        var undo = Tdr.Commands(null, 5);
        check(undo[0].StartsWith("delete") && undo[0].Contains("/v TdrDelay") && undo[1].Contains("/d 5"), "tdr: desfazer volta exatamente o que estava");
        check(Tdr.Raised(10) && Tdr.Raised(60) && !Tdr.Raised(2) && !Tdr.Raised(null), "tdr: já está alto");
    }
}

static class AutoTuneTests
{
    public static void Run(Action<bool, string> check)
    {
        check(AutoTune.Want(45, 35, 97) == AutoTune.Move.Lighter, "ajuste: FPS baixo e placa cheia desce");
        check(AutoTune.Want(45, 35, 50) == AutoTune.Move.Cpu, "ajuste: FPS baixo e placa folgada é o processador");
        check(AutoTune.Want(45, 35, 72) == AutoTune.Move.None, "ajuste: no meio, não mexe");
        check(AutoTune.Want(95, 70, 60) == AutoTune.Move.Heavier, "ajuste: sobrando FPS sobe");
        check(AutoTune.Want(95, 30, 60) == AutoTune.Move.None, "ajuste: sobrando FPS mas com engasgo, não sobe");
        var t = new DateTime(2026, 12, 1);
        SessionLog S(int d, double med, double gpu, string cfg = "k", double min = 30) => new() { Port = "x", When = t.AddDays(d), Minutes = min, Median = med, P1 = med * 0.8, GpuBusy = gpu, CfgKey = cfg, Result = "ok" };
        check(AutoTune.Decide(1, 3, [S(0, 45, 95), S(1, 44, 96)]) == (2, AutoTune.Move.Lighter), "ajuste: duas partidas pedindo, desce um degrau");
        check(AutoTune.Decide(1, 3, [S(0, 45, 95)]) is null, "ajuste: uma partida só não basta");
        check(AutoTune.Decide(1, 3, [S(0, 45, 95, "a"), S(1, 44, 96, "b")]) is null, "ajuste: configurações diferentes não contam juntas");
        check(AutoTune.Decide(null, 3, [S(0, 45, 95), S(1, 44, 96)]) is null, "ajuste: personalizado não mexe");
        check(AutoTune.Decide(2, 3, [S(0, 45, 95), S(1, 44, 96)]) is null, "ajuste: já no mais leve");
        check(AutoTune.Decide(1, 3, [S(0, 95, 60), S(1, 99, 55)]) == (0, AutoTune.Move.Heavier), "ajuste: sobe um degrau");
        check(AutoTune.Decide(1, 3, [S(0, 45, 50), S(1, 44, 55)])?.Move == AutoTune.Move.Cpu, "ajuste: processador, só avisa");
        check(AutoTune.Decide(1, 3, [S(0, 45, 95), S(1, 44, 96, min: 4)]) is null, "ajuste: partida curta não conta");
    }
}

static class BenchmarkTests
{
    public static void Run(Action<bool, string> check)
    {
        check(Benchmark.Compute(Enumerable.Repeat(60.0, 10).ToList()) is null, "teste de fps: poucas leituras não valem");
        var fps = Enumerable.Range(0, 45).Select(i => i == 7 ? 30.0 : 60.0 + i % 3).ToList();
        var r = Benchmark.Compute(fps)!;
        check(r.Samples == 45 && r.Worst == 30 && r.Median == 61 && Math.Abs(r.Avg - fps.Average()) < 0.06, "teste de fps: média, mediana e pior");
        r.Port = "larp"; r.Version = "v1.3.1"; r.Preset = "Equilíbrio"; r.Gpu = "RTX 4070"; r.When = DateTime.Now;
        var text = Benchmark.DiscordText([r], p => p.ToUpperInvariant());
        check(text.Contains("```") && text.Contains("LARP v1.3.1 · Equilíbrio") && text.Contains("RTX 4070"), "teste de fps: o texto do Discord");
    }
}

static class FpsOverlayTests
{
    public static void Run(Action<bool, string> check)
    {
        check(FpsOverlay.Text(61.4, 6.12, 92) == $"61 FPS  ·  {6.1.ToString("0.0", Tr.Culture)} GB de vídeo  ·  placa 92%", "mostrador: tudo");
        check(FpsOverlay.Text(null, null, 50) == "placa 50%" && FpsOverlay.Text(null, null, null) == "", "mostrador: só o que tiver");
    }
}

static class OptiScalerTests
{
    // um pacote como o da release (OptiScaler.dll, .ini, a dll da AMD, licenses/, o setup e o leia-me), feito para o teste
    private const string Package7z = "N3q8ryccAATcBqWYMAEAAAAAAAAWAAAAAAAAAOPYLl0BABx4RExMREFUQVtVcHNjYWxlcnNdCmZmeGxpY2JhdADgAe0BB10AAIEzB64P0B3SfJ85EJxxRPOspJXJC+25KlfZUX8eZ8BaNf8S9aExZSjHjGmkXEGijVW50kPichn+fO1oT2Z/h3+EerNIqcyl81FC1pOjySwMxgaDldF3rfQNvt2/5KTHhofYZclYFhADJkzuhR8G1qqANnKYk1qZffXH+C2+xK0xoWHceeRmCMAP4Z7/zvt8o9zat75lOft8gtSVW/ixfWSVdnnta6YXKs8Er5KQufg6tu3kgbj+QyxYk4IRbTPCcPz5IEP2STTN+JHRfXvk0z+81J0KVQUefaNgUigVvDCM41yoGw8ZCpom7b6p/6aJNTM34YAYJbHV2umLltsN76G6eJP9AAAAFwYhAQmBDwAHCwEAASEhARgMge4AAA==";

    public static void Run(Action<bool, string> check)
    {
        check(OptiScaler.Supports(Larp.VodkaKey) && OptiScaler.Supports(Larp.ClancyKey) && !OptiScaler.Supports(Larp.WhiskeyKey), "optiscaler: só VODKA e Clancy");
        check(OptiScaler.IsPackage("Optiscaler_0.9.0-final.7z") && !OptiScaler.IsPackage("Source code.zip") && !OptiScaler.IsPackage("OptiScaler.dll"), "optiscaler: o asset");
        check(OptiScaler.Dest("OptiScaler.dll") == "dxgi.dll" && OptiScaler.Dest("setup_windows.bat") is null && OptiScaler.Dest("!! README_EXTRACT ALL FILES TO GAME FOLDER !!.txt") is null
              && OptiScaler.Dest("licenses/LICENSE.txt") == "OptiScaler-licenses/LICENSE.txt" && OptiScaler.Dest("../x.dll") is null && OptiScaler.Dest("D3D12_Optiscaler/D3D12Core.dll") == "D3D12_Optiscaler/D3D12Core.dll",
              "optiscaler: para onde vai cada arquivo");
        check(OptiScaler.Plan(["setup_windows.bat", "OptiScaler.ini"]) is null, "optiscaler: sem o OptiScaler.dll não é o pacote");

        var root = Path.Combine(Path.GetTempPath(), "opti-test-" + Guid.NewGuid().ToString("N"));
        var port = "teste-opti-" + Guid.NewGuid().ToString("N")[..8];
        var bin = Path.Combine(root, "bin");
        Directory.CreateDirectory(bin);
        var pkg = Path.Combine(root, "Optiscaler_test.7z");
        File.WriteAllBytes(pkg, Convert.FromBase64String(Package7z));
        try
        {
            File.WriteAllText(Path.Combine(bin, "clancy.exe"), "port");
            File.WriteAllText(Path.Combine(bin, "OptiScaler.ini"), "meu ini");
            check(OptiScaler.Install(port, pkg, "v-teste", bin).Count == 0, "optiscaler: instala");
            check(File.Exists(Path.Combine(bin, "dxgi.dll")) && File.Exists(Path.Combine(bin, "amd_fidelityfx_dx12.dll")) && File.Exists(Path.Combine(bin, "OptiScaler-licenses", "LICENSE.txt"))
                  && !File.Exists(Path.Combine(bin, "setup_windows.bat")) && !File.Exists(Path.Combine(bin, "OptiScaler.dll")), "optiscaler: os arquivos no lugar");
            check(File.ReadAllText(Path.Combine(bin, "OptiScaler.ini")) == "meu ini", "optiscaler: o .ini do jogador fica");
            check(OptiScaler.Installed(port, bin) && OptiScaler.ReadManifest(port)?.Tag == "v-teste", "optiscaler: manifesto");
            check(OptiScaler.Install(port, pkg, "v-teste2", bin).Count == 0, "optiscaler: reinstala por cima do que é dele");
            File.WriteAllText(Path.Combine(bin, "OptiScaler.log"), "log");
            OptiScaler.Remove(port, bin);
            check(Directory.GetFileSystemEntries(bin).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(["OptiScaler.ini", "clancy.exe"]) && !OptiScaler.Installed(port, bin)
                  && !File.Exists(OptiScaler.ManifestPath(port)), "optiscaler: remove só o que pôs");
            // um dxgi.dll que é do port: não instala nada
            File.WriteAllText(Path.Combine(bin, "dxgi.dll"), "do port");
            var conflicts = OptiScaler.Install(port, pkg, "v-teste", bin);
            check(conflicts.SequenceEqual(["dxgi.dll"]) && File.ReadAllText(Path.Combine(bin, "dxgi.dll")) == "do port" && !File.Exists(Path.Combine(bin, "amd_fidelityfx_dx12.dll"))
                  && !File.Exists(OptiScaler.ManifestPath(port)), "optiscaler: não sobrescreve o que é do port");
        }
        finally
        {
            try { File.Delete(OptiScaler.ManifestPath(port)); } catch { }
            try { Directory.Delete(root, true); } catch { }
        }

        check(FrameGenTips.For("NVIDIA GeForce RTX 4070")!.StartsWith("Smooth Motion") && FrameGenTips.For("NVIDIA GeForce RTX 3060") is null
              && FrameGenTips.For("AMD Radeon RX 6600")!.StartsWith("AFMF") && FrameGenTips.For("Intel Arc A770") is null, "geração de quadros: a dica da placa");
        var libs = FrameGenTips.SteamLibraries(@"C:\Steam", "\"libraryfolders\"\n{\n \"0\"\n {\n  \"path\"\t\t\"C:\\Steam\"\n }\n \"1\"\n {\n  \"path\"\t\t\"D:\\SteamLibrary\"\n }\n}");
        check(libs.SequenceEqual([@"C:\Steam", @"D:\SteamLibrary"]), "geração de quadros: as bibliotecas da Steam");
    }
}

static class FirstRunTests
{
    public static void Run(Action<bool, string> check)
    {
        // Rafa, 18/12: a primeira abertura caía no VIctory NVIDIA (port antigo)
        check(MainWindow.FirstRunPort("nvidia") == Donnie.Key && MainWindow.FirstRunPort("amd") == Donnie.AmdKey && MainWindow.FirstRunPort(null) == Donnie.Key,
              "primeira abertura: o Donnie da marca da placa");
        check(MainWindow.FirstRunTarget([], Larp.VodkaKey) == Larp.VodkaKey, "primeira abertura: sem escolher nada, vai para o recomendado");
        check(MainWindow.FirstRunTarget([Larp.ClancyKey, Larp.VodkaKey], Larp.VodkaKey) == Larp.VodkaKey, "primeira abertura: o recomendado, se marcado");
        check(MainWindow.FirstRunTarget([Larp.ClancyKey], Larp.VodkaKey) == Larp.ClancyKey, "primeira abertura: senão, o primeiro marcado");
        check(MainWindow.FirstRunTarget([], null) is null, "primeira abertura: sem dados nem escolha, fica no Donnie");
        var now = new DateTime(2026, 12, 18, 20, 0, 0);
        check(MainWindow.ReopenedSoon(now.AddMinutes(-2), now) && !MainWindow.ReopenedSoon(now.AddMinutes(-11), now)
              && !MainWindow.ReopenedSoon(default, now) && !MainWindow.ReopenedSoon(now.AddMinutes(5), now), "abertura: não repete ao reabrir logo");
        // v4.6.0: a primeira abertura em passos e o controle de PlayStation
        check(MainWindow.WizardPlan(true, true, true).SequenceEqual(["notice", "install", "shortcuts", "play", "ports", "ready"])
              && MainWindow.WizardPlan(false, false, false).SequenceEqual(["notice", "play", "ready"]), "primeira abertura: os passos");
        check(MainWindow.PsKey("A") == "✕" && MainWindow.PsKey("B") == "○" && MainWindow.PsKey("X") == "□" && MainWindow.PsKey("Y") == "△"
              && MainWindow.PsKey("LB RB") == "L1 R1" && MainWindow.PsKey("LT") == "L2" && MainWindow.PsKey("☰") == "☰", "controle: os símbolos do PlayStation");
        check(Gamepad.IsSonyPath(@"\\?\HID#VID_054C&PID_0CE6&MI_03#8&1a2b") && !Gamepad.IsSonyPath(@"\\?\HID#VID_045E&PID_0B13"), "controle: o da Sony pelo fabricante");
    }
}

static class ShelvesTests
{
    public static void Run(Action<bool, string> check)
    {
        // os sons de navegação: WAV curtinho, baixinho, que começa e termina no zero (sem estalo)
        foreach (var kind in new[] { NavSound.Kind.Move, NavSound.Kind.Select, NavSound.Kind.Back })
        {
            var wav = NavSound.Build(kind);
            var ok = wav.Length > 44 && System.Text.Encoding.ASCII.GetString(wav, 0, 4) == "RIFF" && System.Text.Encoding.ASCII.GetString(wav, 8, 4) == "WAVE";
            var n = (wav.Length - 44) / 2;
            var samples = Enumerable.Range(0, n).Select(i => BitConverter.ToInt16(wav, 44 + i * 2)).ToArray();
            var peak = samples.Max(s => Math.Abs((int)s)) / (double)short.MaxValue;
            check(ok && n / 22050.0 <= 0.15, $"som {kind}: WAV de até 150 ms");
            check(peak is > 0.02 and < 0.2, $"som {kind}: baixinho (pico {peak:0.00})");
            check(Math.Abs((int)samples[0]) < 500 && Math.Abs((int)samples[^1]) < 200, $"som {kind}: sem estalo no começo e no fim");
        }
        // as fileiras da biblioteca
        string[] order = ["a", "b", "c", "d", "e"];
        var used = new Dictionary<string, DateTime> { ["c"] = new(2026, 12, 18), ["b"] = new(2026, 12, 10) };
        var health = new Dictionary<string, (int, double)> { ["d"] = (100, 0.01), ["c"] = (60, 0.2), ["e"] = (5, 0) };
        var plan = MainWindow.ShelfPlan(order, _ => true, p => p == "e", p => p == "d", used, "a", "amd", "b",
            p => p is "a" ? "nvidia" : p is "b" ? "both" : "amd", p => health.TryGetValue(p, out var h) ? h : (0, 0),
            p => Array.IndexOf(order, p));
        var by = plan.ToDictionary(s => s.Title, s => s.Ports);
        check(by["Jogados recentemente"].SequenceEqual(["a", "c", "b", "d"]), "fileiras: o aberto agora, os jogados do mais recente e os instalados");
        check(by["Para a sua placa"].SequenceEqual(["b", "d", "c"]), "fileiras: da placa, o recomendado e os que menos caem (com dados)");
        check(by["Novos no launcher"][0] == "d" && !by["Novos no launcher"].Contains("e"), "fileiras: os novos primeiro, sem os arquivados");
        check(by["Todos os ports"].SequenceEqual(["a", "b", "c", "d"]) && by["Arquivados"].SequenceEqual(["e"]), "fileiras: todos e os arquivados à parte");
        var none = MainWindow.ShelfPlan(order, _ => false, _ => false, _ => false, used, "a", null, null, _ => "amd", _ => (0, 0), _ => 0);
        check(none.Count == 0, "fileiras: filtro sem nada, nenhuma fileira");
        var noGpu = MainWindow.ShelfPlan(order, _ => true, _ => false, _ => false, used, "a", null, null, _ => "amd", _ => (0, 0), _ => 0);
        check(noGpu.All(s => s.Title != "Para a sua placa"), "fileiras: sem saber a placa, sem a fileira da placa");
    }
}
