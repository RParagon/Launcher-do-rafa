using LauncherDoRafa;

/// <summary>A página RANKING (o community.json do PortWatch) e as contas da página HISTÓRICO.</summary>
static class RankingTests
{
    private const string Json = """
        {"updated":"2026-12-10T23:54:57.103Z","totals":{"testers":4494,"reports":8137},"builds":{
          "sem-nota":{"name":"Sem nota","repo":"a/b","status":"testing","testers":3,"reports":0},
          "darner":{"name":"Darner","repo":null,"status":"retired","gta":{"fps":19,"vramGb":14,"ramGb":26},"lab":{"score":76.2,"playable":true},"testers":807,"worksShare":0.87,"crashesPerHour":0.78,"byVendor":{"NVIDIA":{"reports":600,"fps":19}}},
          "cnf":{"name":"LarpCity","repo":"git.larpcity.xyz/larpcity/larp","status":"testing","gta":{"fps":29,"vramGb":10,"ramGb":12},"lab":{"score":90.4,"playable":true},"testers":1379,"worksShare":0.89,"crashesPerHour":0.69,"byVendor":{"NVIDIA":{"reports":539,"fps":28.1},"AMD":{"reports":88,"fps":30.3}}},
          "so-amd":{"name":"Só\nAMD\u0007","repo":"x/y","status":"testing","gta":{"fps":"muito","vramGb":8},"lab":{"score":70,"playable":true},"testers":10,"byVendor":{"AMD":{"reports":9,"fps":22}}},
          "menu":{"name":"Só menu","repo":"x/z","status":"testing","lab":{"score":30,"playable":false},"testers":5},
          "lixo":"não é um objeto"}}
        """;

    public static void Run(Action<bool, string> check)
    {
        // assinatura do .exe do launcher (ECDSA P-256, chave pública X+Y e assinatura r+s em base64)
        using (var ec = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256))
        {
            var q = ec.ExportParameters(false).Q;
            var pub = Convert.ToBase64String(q.X!.Concat(q.Y!).ToArray());
            var exe = System.Text.Encoding.UTF8.GetBytes("o .exe novo");
            var sig = Convert.ToBase64String(ec.SignData(exe, System.Security.Cryptography.HashAlgorithmName.SHA256));
            check(SelfUpdater.SignatureOk(pub, sig + "\n", new MemoryStream(exe)), "assinatura certa confere");
            var oldFile = Path.Combine(Path.GetTempPath(), "ldr-old-" + Guid.NewGuid().ToString("N") + ".exe.old");
            File.WriteAllText(oldFile, "x");
            check(SelfUpdater.TryDelete(oldFile) && !File.Exists(oldFile) && SelfUpdater.TryDelete(oldFile), "o .exe.old sai (e um que já saiu conta como apagado)");
            check(!SelfUpdater.SignatureOk(pub, sig, new MemoryStream(System.Text.Encoding.UTF8.GetBytes("o .exe trocado"))), "arquivo trocado não confere");
            using var other = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
            check(!SelfUpdater.SignatureOk(pub, Convert.ToBase64String(other.SignData(exe, System.Security.Cryptography.HashAlgorithmName.SHA256)), new MemoryStream(exe)), "assinatura de outra chave não confere");
            check(!SelfUpdater.SignatureOk(pub, "", new MemoryStream(exe)) && !SelfUpdater.SignatureOk("lixo", sig, new MemoryStream(exe)) && !SelfUpdater.SignatureOk(pub, "<html>404</html>", new MemoryStream(exe)),
                "sem assinatura, chave quebrada ou página de erro: não confere");
        }

        // Discord Rich Presence: o formato das mensagens do pipe
        var frame = DiscordPresence.Frame(1, "{\"á\":1}");
        check(frame.Length == 8 + 8 && frame[0] == 1 && frame[1] == 0 && frame[4] == 8 && frame[7] == 0 && frame[8] == (byte)'{', "mensagem do Discord: código, tamanho em bytes (UTF-8) e o JSON");
        check(DiscordPresence.Handshake("123") == "{\"v\":1,\"client_id\":\"123\"}", "o aperto de mão leva o id do aplicativo como texto");
        using (var act = System.Text.Json.JsonDocument.Parse(DiscordPresence.Activity(42, "larp v1.2", "L", DateTimeOffset.FromUnixTimeSeconds(1700000000), "n1")))
        {
            var a0 = act.RootElement.GetProperty("args");
            var ac = a0.GetProperty("activity");
            check(act.RootElement.GetProperty("cmd").GetString() == "SET_ACTIVITY" && a0.GetProperty("pid").GetInt32() == 42 && ac.GetProperty("details").GetString() == "larp v1.2"
                && ac.GetProperty("state").GetString() == "L " && ac.GetProperty("timestamps").GetProperty("start").GetInt64() == 1700000000, "a presença: port e versão, desde quando, textos com 2 letras ou mais");
        }

        // Discord: a imagem do port por link (o Discord baixa do repositório); port sem imagem: o logo
        var im = DiscordPresence.Assets(Larp.SherexKey, "Sherex AMD");
        check((string)im["large_image"] == DiscordPresence.ImageBase + "sherex.jpg" && (string)im["large_text"] == "Sherex AMD" && (string)im["small_image"] == DiscordPresence.LogoUrl,
            "port com imagem: o link da arte dele grande, o logo pequeno");
        var semImg = DiscordPresence.Assets("portnovo", "Port Novo");
        check((string)semImg["large_image"] == DiscordPresence.LogoUrl && !semImg.ContainsKey("small_image"), "port sem imagem: só o logo");
        check(DiscordPresence.LogoUrl.StartsWith("https://") && DiscordPresence.ImageOf(Larp.SherexKey)!.Length <= 256, "links https, dentro do limite do Discord");
        check(new Config().DiscordAppId == "1582816876604694528", "o launcher sai com o id do aplicativo do Discord (senão a opção nem aparece)");
        {
            // a lista do código e as imagens do repositório batem, e todo port do launcher tem a sua
            var dir = AppContext.BaseDirectory;
            while (dir is not null && !Directory.Exists(Path.Combine(dir, "docs", "discord-imagens"))) dir = Path.GetDirectoryName(dir);
            check(dir is not null, "achei docs/discord-imagens a partir de " + AppContext.BaseDirectory);
            if (dir is not null)
            {
                var imgs = Path.Combine(dir, "docs", "discord-imagens");
                var files = Directory.GetFiles(imgs, "*.jpg").Select(f => Path.GetFileNameWithoutExtension(f)).ToHashSet();
                check(files.SetEquals(DiscordPresence.WithImage) && File.Exists(Path.Combine(imgs, "logo.png")),
                    "DiscordPresence.WithImage = os .jpg de docs/discord-imagens, mais o logo.png");
                var faltam = MainWindow.PortArtOrder.Append("nvidia").Where(k => !DiscordPresence.WithImage.Contains(k)).ToList();
                check(faltam.Count == 0, "todo port tem imagem no Discord (gere com tools/discord-imagens.py): faltam " + string.Join(", ", faltam));
            }
        }
        using (var act2 = System.Text.Json.JsonDocument.Parse(DiscordPresence.Activity(1, "Sherex AMD v1", "Launcher do Rafa", DateTimeOffset.UnixEpoch, "n", im)))
            check(act2.RootElement.GetProperty("args").GetProperty("activity").GetProperty("assets").GetProperty("large_image").GetString() == DiscordPresence.ImageBase + "sherex.jpg", "a presença leva o link da imagem do port");
        using (var act3 = System.Text.Json.JsonDocument.Parse(DiscordPresence.Activity(1, "x v1", "Launcher do Rafa", DateTimeOffset.UnixEpoch, "n")))
            check(act3.RootElement.GetProperty("args").GetProperty("activity").GetProperty("assets").GetProperty("large_image").GetString() == DiscordPresence.LogoUrl, "sem imagens: o logo");

        // o comando exato da partida (COPIAR COMANDO, no terminal)
        var psi = new System.Diagnostics.ProcessStartInfo(@"C:\Users\rafa\Jogos\Meu GTA\larp\bin\larp.exe") { UseShellExecute = false, WorkingDirectory = @"D:\Jogos" };
        psi.ArgumentList.Add("play"); psi.ArgumentList.Add(@"C:\Users\rafa\Jogos\Meu GTA"); psi.ArgumentList.Add("--set"); psi.ArgumentList.Add("A=1");
        var env = psi.Environment.ToDictionary(p => p.Key, p => p.Value);
        psi.Environment["LARP_DLSS"] = "quality mode"; psi.Environment["PATH"] = psi.Environment.TryGetValue("PATH", out var path) ? path : null;
        var cmd = CommandLine.Describe(psi, env, @"C:\Users\rafa");
        check(cmd == "set \"LARP_DLSS=quality mode\"\ncd /d D:\\Jogos\n\"%USERPROFILE%\\Jogos\\Meu GTA\\larp\\bin\\larp.exe\" play \"%USERPROFILE%\\Jogos\\Meu GTA\" --set A=1",
            "o comando: só as variáveis que o launcher pôs, aspas onde precisa e sem o nome da pessoa: " + cmd);
        check(CommandLine.Quote("") == "\"\"" && CommandLine.Quote("a&b") == "\"a&b\"" && CommandLine.Quote("simples") == "simples", "aspas do cmd");

        // o autor trocou o arquivo sem mudar o número da versão
        ReleaseInfo Rel(string tag, long size, string? sha = null, bool mirror = false, string name = "port.zip") => new(tag, "", "", null, new ReleaseAsset(name, "u", size, sha), mirror);
        var rec = new InstallRecord { Tag = "v1", Size = 100, Asset = "port.zip", Sha = "AA" };
        check(!rec.SwappedBy(Rel("v1", 100, "aa")) && !rec.SwappedBy(Rel("v1", 100)) && !rec.SwappedBy(Rel("v1", 0)), "mesmo arquivo (ou sem como saber): sem aviso");
        check(rec.SwappedBy(Rel("v1", 100, "bb")) && rec.SwappedBy(Rel("v1", 120)), "outro SHA-256, ou outro tamanho quando não há SHA: arquivo trocado");
        check(!rec.SwappedBy(Rel("v1", 120, "aa")), "com o SHA igual, o tamanho não decide");
        check(!rec.SwappedBy(Rel("v2", 120, "bb")) && !rec.SwappedBy(Rel("v1", 120, "bb", mirror: true)) && !rec.SwappedBy(Rel("v1", 120, "bb", name: "outro.zip")),
            "versão nova, backup em vez da origem ou outro arquivo: não é troca");
        check(!new InstallRecord { Tag = "v1", Size = 100 }.SwappedBy(Rel("v1", 120, "bb")), "instalação de antes de guardar o nome: sem aviso");

        check(PortWatch.Parse("") is null && PortWatch.Parse("[]") is null && PortWatch.Parse("{\"builds\":{}}") is null && PortWatch.Parse("{\"builds\":7}") is null,
            "community.json quebrado, vazio ou de outro formato não vira ranking");
        var r = PortWatch.Parse(Json)!;
        check(r is not null && r.Builds.Count == 5, "os 5 ports válidos entram (a entrada que não é objeto fica de fora)");
        check(r!.Testers == 4494 && r.Reports == 8137 && r.Updated is { Year: 2026, Month: 12, Day: 10 }, "totais e a data dos dados");
        check(string.Join(",", r.Builds.Select(b => b.Id)) == "cnf,darner,so-amd,menu,sem-nota", "do melhor para o pior, os sem nota no fim");
        var cnf = r.Builds[0];
        check(cnf.Score == 90.4 && cnf.FpsFor("nvidia") == 28.1 && cnf.FpsFor("amd") == 30.3 && cnf.FpsFor(null) == 29, "o FPS é o da marca da placa; sem saber a marca, o geral");
        check(cnf.ReportsFor("amd") == 88 && cnf.ReportsFor(null) == 627 && !cnf.Retired && cnf.Playable, "relatos por marca");
        var amdOnly = r.Builds[2];
        check(amdOnly.Name == "SóAMD" && amdOnly.Fps is null && amdOnly.FpsFor("nvidia") is null && amdOnly.FpsFor("amd") == 22, "nome de fora limpo; número que veio como texto não conta");
        check(r.Builds[1].Retired && r.Builds[1].Repo == "", "port parado e sem repositório");

        check(PortWatch.WhyNot(cnf, "nvidia", 12, 32) == "" && PortWatch.WhyNot(cnf, null, null, null) == "", "serve; sem saber o PC, nada é cortado");
        check(PortWatch.WhyNot(cnf, "nvidia", 8, 32) == "vram" && PortWatch.WhyNot(cnf, "nvidia", 9.2, 32) == "", "memória de vídeo, com 1 GB de folga");
        check(PortWatch.WhyNot(r.Builds[1], "nvidia", 16, 16) == "ram", "RAM");
        check(PortWatch.WhyNot(amdOnly, "nvidia", 16, 32) == "marca" && PortWatch.WhyNot(amdOnly, "amd", 16, 32) == "", "sem relato na marca da placa");
        check(PortWatch.WhyNot(r.Builds[3], "nvidia", 16, 32) == "nao-joga", "o que ainda não é jogável não serve");
        check(PortWatch.WhyNot(r.Builds[4], "amd", 4, 8) == "nao-joga", "sem relato nenhum");

        check(PortWatch.LauncherPort("cnf", "nvidia") == Larp.Key && PortWatch.LauncherPort("cnf", "amd") == Larp.AmdKey && PortWatch.LauncherPort("cnf", null) == Larp.Key,
            "o LarpCity abre o larp da marca da placa");
        check(PortWatch.LauncherPort("larp-amd", "amd") == Larp.IceKey && PortWatch.LauncherPort("minixs", null) == MiniVi.Key && PortWatch.LauncherPort("gimmzy", null) is null,
            "os ports do launcher e os que ele não tem");
        // cada port do launcher que o PortWatch acompanha (ids do community.json): sem isso o RANKING manda o jogador
        // para o PortWatch ("VER NO PORTWATCH") em vez de abrir o port que ele já tem no launcher
        foreach (var (id, key) in new[]
        {
            ("project-kovak", Larp.KovakKey), ("palmline", Larp.PalmlineKey), ("larp-more-better", Larp.LarpMbKey), ("kelvaroq", Larp.KelvaroqKey), ("radeoncity", Larp.RadeonCityKey), ("vodka-rdna", Larp.VodkaRdnaKey), ("clancy-larp", Larp.ClancyKey),
            ("port-gellhorn", Larp.GellhornKey), ("victory-sandbar", SandBar.Key), ("victoryx", Revive.Key),
            ("larp-xmem", LarpXmem.Key), ("pengvin", PengVin.Key), ("vodka", Larp.VodkaKey), ("vodka-continued", Larp.VodkaContKey), ("recompdev-tequila", Larp.TequilaKey), ("razda4a-xen", "amd"),
        })
            check(PortWatch.LauncherPort(id, "nvidia") == key && (MainWindow.IsWindowsPort(key) || key is SandBar.Key or LarpXmem.Key or PengVin.Key),
                $"o {id} do PortWatch abre o {key} do launcher");
        var votes = PortVotes.Parse("""{"votos":{"yotikz":12,"kestrel":3},"meus":["yotikz"],"max":5}""");
        check(votes is { Max: 5 } && votes.Votes["yotikz"] == 12 && votes.Mine.Contains("yotikz") && !votes.Mine.Contains("kestrel"),
            "os votos do RANKING: quantos pediram e os deste PC");
        check(PortVotes.Parse("""{"erro":"x"}""") is null && PortVotes.Parse("<html>") is null, "servidor sem os votos: o botão não aparece");
        check(PortWatch.LauncherPort("whiplash", "amd") == Whiplash.AmdKey && PortWatch.LauncherPort("whiplash", "nvidia") == Whiplash.NvidiaKey,
            "o Whiplash abre o da placa");

        // ---- HISTÓRICO
        var t = new DateTime(2026, 12, 1);
        var sessions = new List<SessionLog>
        {
            new() { Port = "a", Version = "v1", When = t, Minutes = 30, Avg = 40, Low = 20, Result = "ok" },
            new() { Port = "a", Version = "v2", When = t.AddDays(1), Minutes = 90, Avg = 60, Low = 40, Result = "caiu" },
            new() { Port = "a", Version = "v2", When = t.AddDays(2), Minutes = 500, Avg = 999, Result = "nao_abriu" },
            new() { Port = "b", Version = "v9", When = t.AddDays(3), Minutes = 10, Result = "ok" },
            new() { Port = "c", Version = "", When = t.AddDays(4), Minutes = 0.2, Avg = 70, Low = double.NaN, Result = "ok" },
        };
        var by = SessionStats.By(sessions, s => s.Port);
        check(string.Join(",", by.Select(s => s.Key)) == "c,a,b", "os ports na ordem do FPS médio; sem FPS medido, no fim");
        var a = by[1];
        check(a.Count == 3 && a.Minutes == 120 && a.Crashed == 1 && a.NotOpened == 1 && Math.Abs(a.FailRate - 2 / 3.0) < 1e-9, "a partida que não abriu não soma tempo, só falha");
        check(a.Avg == 55 && a.Low == 35 && a.Last == t.AddDays(2), "média pesada pelo tempo: (40*30 + 60*90) / 120");
        check(by[2].Avg is null && by[2].Low is null && by[2].FailRate == 0, "sem FPS medido");
        check(by[0].Avg == 70 && by[0].Low is null, "partida de segundos ainda conta; mínimo inválido fica de fora");
        check(SessionStats.By([], s => s.Port).Count == 0, "sem partidas");
        var versions = SessionStats.By(sessions.Where(s => s.Port == "a"), s => s.Version);
        check(versions.Count == 2 && versions[0].Key == "v2" && versions[0].Avg == 60 && versions[1].Avg == 40, "por versão");
    }
}
