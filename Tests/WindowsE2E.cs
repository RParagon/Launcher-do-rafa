using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using LauncherDoRafa;

/// <summary>
/// Ponta a ponta no Windows (dotnet run --project Tests/WhiplashV2.Tests.csproj -- --windows-e2e), para o runner
/// windows-latest do Actions, que tem C: e D: e internet, mas não tem o jogo (nada do jogo é baixado nem imitado: só
/// arquivos vazios no lugar do .exe do port).
///   1. MOVER PARA OUTRO DISCO de verdade: junções do NTFS de um AppData\Local de mentira no C: para uma pasta no D:,
///      arquivo em uso, LIMPAR pela junção e VOLTAR.
///   2. MODS no Donnie Alpha: baixa do GitHub do autor e instala o VISE (na pasta do .exe) e o ViceCam (na "mods" ao lado
///      da "bin"), confere o ldr-mods.json e remove, devolvendo a pasta como estava.
///   3. Co-op na mesma tela no Donnie Alpha (o que o cartão da página MODS faz: motor coop4 + o mod menu publicado).
///   4. TRAZER o save de um port para outro (relato #127): o zip "do port" restaurado na pasta de dados de outro port, num
///      NTFS de verdade (sem diferença de maiúsculas), e o save fica no formato exato que o port lê.
///   5. Os PACOTES da página MODS como estão hoje no GitHub dos autores: cada mod da lista ainda tem o arquivo que a receita
///      procura, e os da leva mais nova (NewBatch) instalam e saem limpos num VODKA de mentira. São de terceiros e mudam sem
///      avisar: o que não bate sai como AVISO no log, sem reprovar o PR.
/// Fora do Windows, pula e diz isso (LDR_E2E_PORTABLE=1 roda só as partes 2, 3 e 4, as que não dependem de junção;
/// LDR_E2E_PARTS=23, por exemplo, escolhe as partes).
/// </summary>
static class WindowsE2E
{
    private static int _passed;

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception("FALHOU: " + what);
        _passed++;
        Console.WriteLine("  ok  " + what);
    }

    private static void Step(string title) => Console.WriteLine(Environment.NewLine + "== " + title);

    public static async Task<int> Run()
    {
        var portable = Environment.GetEnvironmentVariable("LDR_E2E_PORTABLE") == "1";
        if (!OperatingSystem.IsWindows() && !portable)
        {
            Console.WriteLine("SKIP: --windows-e2e só roda no Windows (junções do NTFS, C: e D:). Nada foi testado aqui.");
            return 0;
        }
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(9));
        var work = Path.Combine(Path.GetTempPath(), "ldr-e2e-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(work);
        try
        {
            // LDR_E2E_PARTS (ex.: "3") roda só algumas partes, para conferir à mão; o Actions roda todas
            var parts = Environment.GetEnvironmentVariable("LDR_E2E_PARTS") is { Length: > 0 } p ? p : "12345";
            if (parts.Contains('1'))
            {
                if (OperatingSystem.IsWindows()) CacheAcrossDrives();
                else Console.WriteLine("SKIP parte 1 (cache em outro disco): precisa do Windows.");
            }
            if (parts.Contains('2') || parts.Contains('3') || parts.Contains('5')) await GitHubReachable(cts.Token);
            if (parts.Contains('2')) await ModsOnDonnieAlpha(Path.Combine(work, "mods"), cts.Token);
            if (parts.Contains('3')) await CoopOnDonnieAlpha(Path.Combine(work, "coop"), cts.Token);
            if (parts.Contains('4')) BringSaveBetweenPorts(Path.Combine(work, "saves"));
            if (parts.Contains('5')) await ModPackages(Path.Combine(work, "pacotes"), cts.Token);
            if (parts != "12345") Console.WriteLine($"(só as partes {parts}: LDR_E2E_PARTS)");
            Console.WriteLine($"{Environment.NewLine}PASS (windows-e2e): {_passed} conferências");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"{Environment.NewLine}FAIL (windows-e2e) depois de {_passed} conferências: {e.Message}");
            Console.Error.WriteLine(e);
            return 1;
        }
        finally { TryDelete(work); }
    }

    // ------------------------------------------------------------------ ajudantes

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch (Exception e) { Console.WriteLine($"  (aviso) não apaguei {dir}: {e.Message}"); }
    }

    private static string Sha(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    /// <summary>Os arquivos de uma pasta (caminho relativo → SHA-256), seguindo a junção se a pasta for uma.</summary>
    private static Dictionary<string, string> Snapshot(string dir) =>
        !Directory.Exists(dir) ? new(StringComparer.OrdinalIgnoreCase)
            : Directory.EnumerateFiles(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
                .ToDictionary(f => Path.GetRelativePath(dir, f), Sha, StringComparer.OrdinalIgnoreCase);

    private static bool SameFiles(Dictionary<string, string> a, Dictionary<string, string> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && v == kv.Value);

    private static string Diff(Dictionary<string, string> want, Dictionary<string, string> got) =>
        string.Join(", ", want.Keys.Except(got.Keys, StringComparer.OrdinalIgnoreCase).Select(k => "faltou " + k)
            .Concat(got.Keys.Except(want.Keys, StringComparer.OrdinalIgnoreCase).Select(k => "sobrou " + k))
            .Concat(want.Keys.Where(k => got.TryGetValue(k, out var v) && v != want[k]).Select(k => "mudou " + k)));

    private static void WriteRandom(string file, int size, int seed)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var bytes = new byte[size];
        new Random(seed).NextBytes(bytes);
        File.WriteAllBytes(file, bytes);
    }

    private static bool SamePath(string? a, string? b) =>
        a is not null && b is not null
        && Path.GetFullPath(a).TrimEnd('\\', '/').Equals(Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Tenta de novo (a internet do runner às vezes oscila); na terceira falha, diz o que foi.</summary>
    private static async Task<T> Retry<T>(string what, Func<Task<T>> run, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return await run(); }
            catch (Exception e) when (attempt < 3 && !ct.IsCancellationRequested)
            {
                Console.WriteLine($"  (tentativa {attempt} de {what} falhou: {e.Message}; tentando de novo)");
                await Task.Delay(TimeSpan.FromSeconds(5 * attempt), ct);
            }
            catch (Exception e) { throw new Exception($"{what}: falhou 3 vezes (GitHub fora do ar ou a release mudou): {e.Message}", e); }
        }
    }

    private static async Task GitHubReachable(CancellationToken ct)
    {
        Step("GitHub alcançável");
        // o mesmo arquivo que o ModMenu.LatestAsync lê primeiro, pelo mesmo cliente do launcher
        var cfg = new Config();
        var url = $"https://github.com/{cfg.LauncherOwner}/{cfg.LauncherRepo}/releases/download/{ModMenu.FixedTag}/modmenu-atual.txt";
        var code = await Retry("abrir o GitHub", async () =>
        {
            using var resp = await GitHub.Http.GetAsync(url, ct);
            return (int)resp.StatusCode < 500 ? (int)resp.StatusCode : throw new HttpRequestException("HTTP " + (int)resp.StatusCode);
        }, ct);
        Check(code is >= 200 and < 400, $"o GitHub respondeu (HTTP {code} em {url}); sem isso as partes 2 e 3 não são testadas");
    }

    // ------------------------------------------------------------------ 1. o cache em outro disco

    [SupportedOSPlatform("windows")]
    private static bool IsJunction(string dir)
    {
        // fsutil mostra a tag do ponto de nova análise: 0xa0000003 = IO_REPARSE_TAG_MOUNT_POINT (junção; um link simbólico é 0xa000000c)
        var psi = new ProcessStartInfo("fsutil", ["reparsepoint", "query", dir]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        return output.Contains("0xa0000003", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>O disco do Windows e outro disco fixo NTFS (no runner: C: e D:, a pasta de trabalho do Actions).</summary>
    [SupportedOSPlatform("windows")]
    private static (string From, string To) Drives()
    {
        var system = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? @"C:\";
        var preferred = new[] { Environment.GetEnvironmentVariable("GITHUB_WORKSPACE"), Environment.GetEnvironmentVariable("RUNNER_TEMP") }
            .Where(p => p is { Length: > 0 }).Select(p => Path.GetPathRoot(p!)!);
        var others = DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed).Select(d => d.Name);
        var other = preferred.Concat(others).FirstOrDefault(r => !r.Equals(system, StringComparison.OrdinalIgnoreCase)
            && new DriveInfo(r) is { IsReady: true, DriveType: DriveType.Fixed } d && d.DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase));
        var all = string.Join(", ", DriveInfo.GetDrives().Select(d => d.IsReady ? $"{d.Name} {d.DriveType} {d.DriveFormat}" : $"{d.Name} {d.DriveType} (não pronto)"));
        Console.WriteLine($"  discos: {all}");
        return (system, other ?? throw new Exception($"não achei um segundo disco fixo NTFS além de {system} ({all})"));
    }

    [SupportedOSPlatform("windows")]
    private static string MakeBase(string root, string name)
    {
        var dir = Path.Combine(root, name);
        Directory.CreateDirectory(dir);
        return dir;
    }

    [SupportedOSPlatform("windows")]
    private static void CacheAcrossDrives()
    {
        Step("1. Cache de shaders para outro disco (junções de verdade)");
        var (fromRoot, toRoot) = Drives();
        var id = Guid.NewGuid().ToString("N")[..8];
        string srcBase;
        try { srcBase = MakeBase(fromRoot, "ldr-e2e-" + id); }
        catch (UnauthorizedAccessException)
        {
            // sem permissão na raiz do C:: a pasta temporária, se ela estiver no C:
            var tmp = Path.GetTempPath();
            if (!SamePath(Path.GetPathRoot(tmp), fromRoot)) throw;
            srcBase = MakeBase(tmp, "ldr-e2e-" + id);
        }
        var destBase = MakeBase(toRoot, "ldr-e2e-" + id);
        var local = Path.Combine(srcBase, "AppData", "Local");
        var low = Path.Combine(srcBase, "AppData", "LocalLow");
        Directory.CreateDirectory(local);
        Directory.CreateDirectory(low);
        var disk = new WindowsCacheDisk();
        try { CacheAcrossDrivesBody(local, low, Path.Combine(destBase, "Escolhida"), srcBase, disk); }
        finally
        {
            // as junções saem primeiro (sem entrar nelas); depois as duas pastas
            foreach (var c in SystemCaches.Candidates(local, low))
                try { if (SystemCaches.LinkTarget(c) is not null) Directory.Delete(c); } catch (Exception e) { Console.WriteLine($"  (aviso) junção {c}: {e.Message}"); }
            TryDelete(srcBase);
            TryDelete(destBase);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void CacheAcrossDrivesBody(string local, string low, string chosen, string srcBase, WindowsCacheDisk disk)
    {
        var d3d = Path.Combine(local, "D3DSCache");
        var dxc = Path.Combine(local, "AMD", "DxcCache");
        // uns MB, com subpastas fundas e um arquivo vazio
        (string Rel, int Size)[] d3dFiles = [(@"aaa111\cache.idx", 512 << 10), (@"aaa111\cache.val", 3 << 20), (@"bbb222\sub\deep\x.bin", 1536 << 10), ("top.bin", 300 << 10), (@"bbb222\empty.lock", 0)];
        (string Rel, int Size)[] dxcFiles = [("dxc_0.bin", 1 << 20), (@"nested\dxc_1.bin", 2 << 20), (@"nested\more\dxc_2.bin", 700 << 10)];
        var seed = 1;
        foreach (var (rel, n) in d3dFiles) WriteRandom(Path.Combine(d3d, rel), n, seed++);
        foreach (var (rel, n) in dxcFiles) WriteRandom(Path.Combine(dxc, rel), n, seed++);
        var d3dBefore = Snapshot(d3d);
        var dxcBefore = Snapshot(dxc);
        Check(d3dBefore.Count == d3dFiles.Length && dxcBefore.Count == dxcFiles.Length, "AppData\\Local de mentira montado no " + Path.GetPathRoot(local));

        var destRoot = SystemCacheMove.TargetFor(chosen);
        Check(SamePath(destRoot, chosen), "TargetFor: uma pasta que não é a raiz do disco fica como está");
        Check(SamePath(SystemCacheMove.TargetFor(Path.GetPathRoot(chosen)!), Path.Combine(Path.GetPathRoot(chosen)!, SystemCacheMove.RootFolder)),
            "TargetFor: a raiz do disco ganha a pasta \"" + SystemCacheMove.RootFolder + "\"");
        var size = SystemCacheMove.SizeOf(d3d) + SystemCacheMove.SizeOf(dxc);
        Check(size == d3dFiles.Sum(f => (long)f.Size) + dxcFiles.Sum(f => (long)f.Size), $"SizeOf: {size} bytes");

        // a validação de verdade (o WindowsCacheDisk lendo o DriveInfo)
        var to = disk.Disk(destRoot);
        Console.WriteLine($"  destino: {destRoot} ({to?.Type} {to?.Format}, {to?.Free / 1048576} MB livres)");
        var why = SystemCacheMove.WhyNot(destRoot, local, low, size, disk);
        Check(why is null, $"WhyNot aceita {Path.GetPathRoot(destRoot)} (outro disco, fixo, NTFS): {why ?? "aceito"}");
        var same = SystemCacheMove.WhyNot(Path.Combine(srcBase, "outra"), local, low, size, disk);
        Check(same is not null && same.Contains(Path.GetPathRoot(local)!.TrimEnd('\\')), $"WhyNot recusa o mesmo disco: {same}");
        var inside = SystemCacheMove.WhyNot(Path.Combine(local, "x"), local, low, size, disk);
        Check(inside is not null, $"WhyNot recusa dentro do AppData: {inside}");
        Check(SystemCacheMove.WhyNot(@"\\servidor\pasta", local, low, size, disk) is not null, "WhyNot recusa pasta da rede");
        Check(SystemCacheMove.WhyNotBack(local, size, disk) is null, "WhyNotBack: cabe de volta no disco do Windows");

        var plan = SystemCacheMove.Plan(local, low, destRoot, disk);
        var d3dSpot = plan.Single(s => SamePath(s.Source, d3d));
        var dxcSpot = plan.Single(s => SamePath(s.Source, dxc));
        Check(d3dSpot.Exists && d3dSpot.LinkedTo is null && SamePath(d3dSpot.Target, Path.Combine(destRoot, "D3DSCache")), "Plan: D3DSCache → <escolhida>\\D3DSCache");
        Check(dxcSpot.Exists && SamePath(dxcSpot.Target, Path.Combine(destRoot, "AMD", "DxcCache")), "Plan: AMD\\DxcCache → <escolhida>\\AMD\\DxcCache");
        Check(!plan.Any(s => s.Source.Contains(@"\NVIDIA") || s.Source.Contains(@"\Intel")), "Plan: sem pastas de fabricante que não existe (NVIDIA, Intel)");
        Check(SamePath(SystemCacheMove.RootOf(dxc, dxcSpot.Target, local, low), destRoot), "RootOf acha a pasta escolhida a partir da junção");

        // arquivo em uso (FileShare.None): a pasta fica inteira onde estava; as outras vão
        var lockedFile = Path.Combine(d3d, @"aaa111\cache.val");
        CacheMoveResult first;
        using (new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            first = SystemCacheMove.MoveOut(plan, disk);
        Check(first.InUse.Any(s => SamePath(s, d3d)) && !first.Done.Any(s => SamePath(s, d3d)), "MoveOut com arquivo em uso: D3DSCache volta como InUse");
        Check(first.Done.Any(s => SamePath(s, dxc)), "MoveOut com arquivo em uso: AMD\\DxcCache foi mesmo assim");
        Check(first.Failed.Count == 0, "MoveOut: nenhum erro: " + string.Join("; ", first.Failed.Select(f => $"{f.Dir}: {f.Error}")));
        Check(SystemCaches.LinkTarget(d3d) is null && Directory.Exists(d3d), "em uso: D3DSCache continua pasta normal");
        Check(SameFiles(d3dBefore, Snapshot(d3d)), "em uso: nada perdido nem mudado no D3DSCache " + Diff(d3dBefore, Snapshot(d3d)));
        Check(Snapshot(d3dSpot.Target).Count == 0, "em uso: a cópia pela metade no outro disco foi apagada");
        Check(!Directory.EnumerateFileSystemEntries(local).Any(e => e.Contains(".ldr-movendo")), "em uso: nenhuma pasta .ldr-movendo sobrando");

        // de novo, sem nada preso: agora o D3DSCache vai
        plan = SystemCacheMove.Plan(local, low, destRoot, disk);
        Check(plan.Single(s => SamePath(s.Source, dxc)).LinkedTo is not null, "Plan: o DxcCache já aparece como junção");
        var second = SystemCacheMove.MoveOut(plan, disk);
        Check(second.Done.Any(s => SamePath(s, d3d)) && second.InUse.Count == 0 && second.Failed.Count == 0,
            "MoveOut: D3DSCache foi " + string.Join("; ", second.Failed.Select(f => $"{f.Dir}: {f.Error}")));
        Check(second.Leftovers.Count == 0 && first.Leftovers.Count == 0, "MoveOut: nenhuma cópia antiga sobrando");
        Check(!Directory.EnumerateFileSystemEntries(local, "*", SearchOption.AllDirectories).Any(e => e.Contains(".ldr-movendo")), "MoveOut: nenhuma pasta .ldr-movendo sobrando");

        foreach (var spot in plan)
        {
            var name = Path.GetRelativePath(local, spot.Source);
            Check(SamePath(SystemCaches.LinkTarget(spot.Source), spot.Target), $"{name}: junção aponta para {spot.Target}");
            Check(IsJunction(spot.Source), $"{name}: é junção do NTFS (fsutil: 0xa0000003), não link simbólico");
            Check(new DirectoryInfo(spot.Source).Attributes.HasFlag(FileAttributes.ReparsePoint) && Directory.Exists(spot.Target), $"{name}: o outro lado existe");
            Check(SamePath(Path.GetPathRoot(spot.Target), Path.GetPathRoot(destRoot)), $"{name}: o outro lado fica no {Path.GetPathRoot(destRoot)}");
            Check(SystemCaches.Usable(spot.Source), $"{name}: SystemCaches.Usable");
        }
        Check(SystemCacheMove.Linked(local, low, disk).Count == plan.Count, "Linked lista todas as junções");

        // lendo pela junção, e fisicamente no outro disco
        Check(SameFiles(d3dBefore, Snapshot(d3d)), "D3DSCache: todos os arquivos legíveis pela junção, iguais " + Diff(d3dBefore, Snapshot(d3d)));
        Check(SameFiles(dxcBefore, Snapshot(dxc)), "DxcCache: todos os arquivos legíveis pela junção, iguais");
        Check(SameFiles(d3dBefore, Snapshot(d3dSpot.Target)), "D3DSCache: os arquivos estão de fato no outro disco");
        Check(SameFiles(dxcBefore, Snapshot(dxcSpot.Target)), "DxcCache: os arquivos estão de fato no outro disco");

        // escrevendo pela junção
        WriteRandom(Path.Combine(d3d, "escrito", "pela-juncao.bin"), 256 << 10, 99);
        Check(File.Exists(Path.Combine(d3dSpot.Target, "escrito", "pela-juncao.bin")), "escrever pela junção grava no outro disco");
        using (var fs = new FileStream(Path.Combine(dxc, "dxc_0.bin"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { fs.Seek(0, SeekOrigin.End); fs.WriteByte(7); }
        dxcBefore = Snapshot(dxc);
        Check(Sha(Path.Combine(dxcSpot.Target, "dxc_0.bin")) == dxcBefore["dxc_0.bin"], "alterar um arquivo pela junção altera o do outro disco");

        // LIMPAR pela junção: some o conteúdo, a junção fica
        var freed = PortData.ClearAsync(d3d).GetAwaiter().GetResult();
        Check(freed == d3dFiles.Sum(f => (long)f.Size) + (256 << 10), $"ClearAsync pela junção liberou {freed} bytes");
        Check(SamePath(SystemCaches.LinkTarget(d3d), d3dSpot.Target) && IsJunction(d3d), "ClearAsync: a junção continua lá");
        Check(Directory.Exists(d3dSpot.Target) && !Directory.EnumerateFileSystemEntries(d3dSpot.Target).Any(), "ClearAsync: o outro lado ficou vazio, e a pasta existe");
        Check(Directory.Exists(destRoot), "ClearAsync: a pasta escolhida nunca é apagada");

        // o driver volta a gravar depois da limpeza; VOLTAR traz isso e o DxcCache
        WriteRandom(Path.Combine(d3d, "depois", "novo.bin"), 1 << 20, 123);
        var d3dNow = Snapshot(d3d);
        var back = SystemCacheMove.MoveBack(SystemCaches.Candidates(local, low), disk, destRoot);
        Check(back.InUse.Count == 0 && back.Failed.Count == 0 && back.Leftovers.Count == 0,
            "MoveBack sem erro " + string.Join("; ", back.Failed.Select(f => $"{f.Dir}: {f.Error}").Concat(back.InUse).Concat(back.Leftovers)));
        Check(back.Done.Count == plan.Count, $"MoveBack: as {plan.Count} pastas voltaram");
        foreach (var spot in plan)
        {
            var name = Path.GetRelativePath(local, spot.Source);
            Check(SystemCaches.LinkTarget(spot.Source) is null && Directory.Exists(spot.Source) && !new DirectoryInfo(spot.Source).Attributes.HasFlag(FileAttributes.ReparsePoint),
                $"{name}: pasta normal de novo");
            Check(!Directory.Exists(spot.Target), $"{name}: a cópia do outro disco saiu");
        }
        Check(SameFiles(d3dNow, Snapshot(d3d)), "D3DSCache: os arquivos voltaram " + Diff(d3dNow, Snapshot(d3d)));
        Check(SameFiles(dxcBefore, Snapshot(dxc)), "DxcCache: os arquivos voltaram " + Diff(dxcBefore, Snapshot(dxc)));
        Check(Directory.Exists(destRoot) && !Directory.EnumerateFileSystemEntries(destRoot).Any(), "MoveBack: a escolhida ficou, vazia (sem AMD nem D3DSCache)");
        Check(!Directory.EnumerateFileSystemEntries(local, "*", SearchOption.AllDirectories).Any(e => e.Contains(".ldr-voltando")), "MoveBack: nenhuma pasta .ldr-voltando sobrando");
        Check(SystemCacheMove.Linked(local, low, disk).Count == 0, "MoveBack: nenhuma junção sobrando");
    }

    // ------------------------------------------------------------------ 2. mods no Donnie Alpha

    /// <summary>Uma pasta do jogo de mentira, com o Donnie Alpha no formato do pacote: donnie-alpha\bin\donnie-alpha.exe (vazio).</summary>
    private static string FakeAlpha(string game)
    {
        var bin = Path.Combine(game, Larp.AlphaPort.Folder, "bin");
        Directory.CreateDirectory(bin);
        File.WriteAllBytes(Path.Combine(bin, Larp.AlphaExeName), []);
        return bin;
    }

    private static async Task ModsOnDonnieAlpha(string game, CancellationToken ct)
    {
        Step("2. MODS no Donnie Alpha (baixando do GitHub do autor)");
        var port = Larp.AlphaKey;
        var bin = FakeAlpha(game);
        Check(ExtraMods.Supported(port), "o Donnie Alpha está na lista de ports com mods");
        var f = ExtraMods.FoldersOf(port, game) ?? throw new Exception("FoldersOf não achou o Donnie Alpha em " + game);
        var alphaRoot = Path.Combine(game, Larp.AlphaPort.Folder);
        Check(SamePath(f.Bin, bin) && SamePath(f.Mods, Path.Combine(alphaRoot, "mods")) && SamePath(f.Root, alphaRoot),
            "FoldersOf: Bin = donnie-alpha\\bin, Mods = donnie-alpha\\mods (ao lado da bin), Root = donnie-alpha");
        // um xinput1_4.dll que já estava ali (como o de outro programa): o VISE guarda e devolve ao sair
        File.WriteAllText(Path.Combine(bin, "xinput1_4.dll"), "o xinput1_4.dll que já estava aqui");
        var before = Snapshot(alphaRoot);

        var vise = ExtraMods.All.Single(m => m.Id == "vise");
        var vicecam = ExtraMods.All.Single(m => m.Id == "vicecam");
        foreach (var mod in new[] { vise, vicecam })
        {
            Check(mod.On(port), $"{mod.Name} liga no Donnie Alpha");
            var tag = await Retry("baixar e instalar " + mod.Name, () => ExtraMods.DownloadAndInstallAsync(mod, port, f, null, ct), ct);
            Console.WriteLine($"  {mod.Name} {tag} ({mod.Page})");
            var rec = ExtraMods.Installed(f);
            Check(rec.TryGetValue(mod.Id, out var r) && r.Version == tag && !r.Off && r.Files.Count > 0, $"{mod.Name}: anotado no {ExtraMods.RecordFile} com a versão {tag}");
            foreach (var file in r!.Files)
            {
                var path = Path.Combine(f.Of(file.Place), file.Path);
                Check(File.Exists(path) && Sha(path).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase), $"{mod.Name}: {file.Place}\\{file.Path} no lugar, com o SHA-256 anotado");
            }
            Check(ExtraMods.Complete(mod, port, f), $"{mod.Name}: Complete");
            Check(File.Exists(f.Record) && SamePath(Path.GetDirectoryName(f.Record), alphaRoot), $"{ExtraMods.RecordFile} ao lado da bin");
        }
        // onde cada receita manda
        Check(File.Exists(Path.Combine(bin, "vise_core.dll")) && File.Exists(Path.Combine(bin, "plugins", "vise-menu.asi")), "VISE: vise_core.dll e plugins\\vise-menu.asi ao lado do donnie-alpha.exe");
        Check(File.ReadAllText(Path.Combine(bin, "xinput1_4.dll")) != "o xinput1_4.dll que já estava aqui" && File.ReadAllText(Path.Combine(bin, "xinput1_4.dll.antes-do-mod")) == "o xinput1_4.dll que já estava aqui",
            "VISE: o xinput1_4.dll que já estava foi guardado (.antes-do-mod)");
        Check(ExtraMods.Installed(f)["vise"].Files.Any(x => x.Path == "xinput1_4.dll" && x.Replaced), "VISE: anotado que trocou o xinput1_4.dll");
        Check(File.Exists(Path.Combine(alphaRoot, "mods", "ViceCam.asi")) && !File.Exists(Path.Combine(bin, "ViceCam.asi")), "ViceCam: ViceCam.asi na pasta mods ao lado da bin");
        Check(ExtraMods.AnyOn(port, game) && ExtraMods.EnabledIds(f).OrderBy(x => x).SequenceEqual(["vicecam", "vise"]), "AnyOn/EnabledIds: os dois ligados");
        Check(ExtraMods.Active(port, game).Select(m => m.Id).OrderBy(x => x).SequenceEqual(["vicecam", "vise"]), "Active: os dois entram na conta de quedas");

        // desligar e ligar sem baixar de novo
        ExtraMods.SetEnabled("vicecam", f, false);
        Check(!File.Exists(Path.Combine(alphaRoot, "mods", "ViceCam.asi")) && ExtraMods.Installed(f)["vicecam"].Off, "ViceCam desligado: sai da pasta mods");
        ExtraMods.SetEnabled("vicecam", f, true);
        Check(File.Exists(Path.Combine(alphaRoot, "mods", "ViceCam.asi")) && ExtraMods.Complete(vicecam, port, f), "ViceCam ligado de novo");

        ExtraMods.Remove(vicecam, f);
        ExtraMods.Remove(vise, f);
        var after = Snapshot(alphaRoot);
        Check(SameFiles(before, after), "remover os dois devolve a pasta do Donnie Alpha como estava " + Diff(before, after));
        Check(File.ReadAllText(Path.Combine(bin, "xinput1_4.dll")) == "o xinput1_4.dll que já estava aqui", "o xinput1_4.dll de antes voltou");
        Check(!File.Exists(f.Record) && ExtraMods.Installed(f).Count == 0 && !ExtraMods.AnyOn(port, game), $"{ExtraMods.RecordFile} saiu junto");
    }

    // ------------------------------------------------------------------ 5. os pacotes dos mods

    private static async Task ModPackages(string game, CancellationToken ct)
    {
        Step("5. Os pacotes da página MODS (o que os autores publicam hoje)");
        var warnings = new List<string>();
        void Warn(string text) { warnings.Add(text); Console.WriteLine("  AVISO  " + text); }
        var port = Larp.VodkaKey;
        foreach (var mod in ExtraMods.All.Where(m => m.Id != Sixm.ModId && !m.IsGone(port)))
            try
            {
                if (await ExtraMods.LatestAsync(mod, port, ct) is { } latest) Console.WriteLine($"  {mod.Id}: {latest.Tag} · {latest.Asset.Name}");
                else
                {
                    var rel = await GitHub.LatestFromPagesAsync(mod.Owner, mod.Repo, mod.TagPrefix, ct);
                    Warn($"{mod.Id}: a release mais nova não tem o arquivo que a receita procura ({mod.For(port).Asset})"
                         + (rel is null ? $"; sem release \"{mod.TagPrefix}*\" em {mod.Owner}/{mod.Repo}" : $"; {rel.Value.Tag} tem: {string.Join(", ", rel.Value.Assets.Select(a => a.Name))}"));
                }
            }
            catch (Exception e) when (!ct.IsCancellationRequested) { Warn($"{mod.Id}: {e.Message}"); }

        // o instalador do sixmoon 8 (não é aberto aqui: é um programa de terceiros)
        if (await Sixmoon8.LatestSetupAsync(ct) is { } setup)
        {
            Console.WriteLine($"  sixmoon 8: {setup.Tag} · {setup.Asset.Name} · sha256 {(setup.Asset.Sha256 is { Length: 64 } ? "ok" : "FALTA")}");
            Directory.CreateDirectory(game);
            await GitHub.DownloadAsync(setup.Asset, Path.Combine(game, setup.Asset.Name), null, ct);
            Console.WriteLine($"      {new FileInfo(Path.Combine(game, setup.Asset.Name)).Length} bytes conferidos");
        }
        else Warn("sixmoon 8: sem o sixmoon-setup.exe na release mais nova");

        var home = Path.Combine(game, Larp.Of(port).Folder);
        Directory.CreateDirectory(home);
        File.WriteAllBytes(Path.Combine(home, Larp.Of(port).ExeFile), []);
        var f = ExtraMods.FoldersOf(port, game) ?? throw new Exception("FoldersOf não achou o VODKA em " + game);
        await Retry("instalar o VISE", () => ExtraMods.DownloadAndInstallAsync(ExtraMods.All.Single(m => m.Id == "vise"), port, f, null, ct), ct);
        var before = Snapshot(home);
        foreach (var id in ExtraMods.NewBatch.Concat(["local-achievements", "larpfpv", "bsvi"]))
        {
            var mod = ExtraMods.All.Single(m => m.Id == id);
            try
            {
                var clock = Stopwatch.StartNew();
                var tag = await ExtraMods.DownloadAndInstallAsync(mod, port, f, null, ct);
                var files = ExtraMods.Installed(f)[id].Files;
                Console.WriteLine($"  {mod.Name} {tag}: {files.Count} arquivos em {clock.Elapsed.TotalSeconds:0} s");
                foreach (var file in files.Take(12)) Console.WriteLine($"      {file.Place}\\{file.Path}");
                if (!ExtraMods.Complete(mod, port, f)) Warn($"{id}: instalou, mas faltam arquivos");
                ExtraMods.Remove(mod, f);
                var after = Snapshot(home);
                after.Remove(ExtraMods.RecordFile); // a lista do VISE, regravada
                var was = before.Where(b => b.Key != ExtraMods.RecordFile).ToDictionary(b => b.Key, b => b.Value, StringComparer.OrdinalIgnoreCase);
                if (!SameFiles(was, after)) Warn($"{id}: ao remover, a pasta não voltou como estava {Diff(was, after)}");
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                Warn($"{id}: {e.Message}");
                if (e is InvalidDataException) await ShowPackage(mod, port, game, ct);
            }
        }
        Console.WriteLine(warnings.Count == 0 ? "  todos os pacotes batem com as receitas" : $"  {warnings.Count} aviso(s) nos pacotes");
    }

    /// <summary>O que há no zip que não bateu: as pastas de cima e os primeiros arquivos, para acertar a receita lendo o log.</summary>
    private static async Task ShowPackage(ExtraMods.Mod mod, string port, string dir, CancellationToken ct)
    {
        if (await ExtraMods.LatestAsync(mod, port, ct) is not { } latest || !latest.Asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return;
        var file = Path.Combine(dir, "ver.zip");
        await GitHub.DownloadAsync(latest.Asset, file, null, ct);
        using (var zip = System.IO.Compression.ZipFile.OpenRead(file))
            foreach (var group in zip.Entries.GroupBy(x => string.Join('/', x.FullName.Replace('\\', '/').Split('/')[..^1].Take(4))).Take(60))
                Console.WriteLine($"      {group.Key}/ ({group.Count()}): {string.Join(", ", group.Take(6).Select(x => x.Name))}");
        File.Delete(file);
    }

    // ------------------------------------------------------------------ 4. trazer o save entre ports

    private static void BringSaveBetweenPorts(string root)
    {
        Step("4. TRAZER o save de um port para outro (VODKA → Sherex AMD, formato antigo e outra configuração)");
        SaveLayoutTests.BringBetweenPorts(root, Check);
    }

    // ------------------------------------------------------------------ 3. co-op na mesma tela no Donnie Alpha

    private static async Task CoopOnDonnieAlpha(string game, CancellationToken ct)
    {
        Step("3. Co-op na mesma tela no Donnie Alpha (cartão da página MODS: motor coop4 + o mod menu publicado)");
        var port = Larp.AlphaKey;
        var bin = FakeAlpha(game);
        // o cartão aparece neste port (MainWindow.CoopHereTile) e o JOGAR instala pelo EnsureModMenuAsync → ModMenu.InstallAsync(..., motor)
        Check(ModMenu.Supported(port) && port != Larp.Coop4Key, "o cartão do co-op aparece no Donnie Alpha");
        Check(SamePath(ModMenu.PortDir(port, game), bin), "PortDir: o carregador vai ao lado do donnie-alpha.exe");
        // um d3dcompiler_47.dll de verdade que já estava ali: o mod menu guarda e devolve
        var loader = Path.Combine(bin, ModMenu.LoaderFile);
        File.WriteAllText(loader, "o d3dcompiler_47.dll que já estava aqui");
        Check(!ModMenu.Installed(port, game, ModMenu.EngineCoop4), "antes: não instalado");

        var cfg = new Config();
        var tag = await Retry("baixar e instalar o mod menu (coop4)", () => ModMenu.InstallAsync(cfg, port, game, null, ct, ModMenu.EngineCoop4), ct);
        Console.WriteLine($"  mod menu {tag} (github.com/{cfg.LauncherOwner}/{cfg.LauncherRepo})");
        Check(tag.StartsWith(ModMenu.ReleasePrefix, StringComparison.Ordinal), $"InstallAsync devolveu a tag {tag}");
        Check(ModMenu.Installed(port, game, ModMenu.EngineCoop4), "ModMenu.Installed(donniealpha, jogo, coop4)");
        Check(ModMenu.IsLoader(loader), "o carregador d3dcompiler_47.dll está ao lado do donnie-alpha.exe");
        var original = Path.Combine(bin, "d3dcompiler_47.dll.antes-do-mod-menu");
        Check(File.Exists(original) && File.ReadAllText(original) == "o d3dcompiler_47.dll que já estava aqui", "o d3dcompiler_47.dll de antes foi guardado");
        var shvi = Path.Combine(ModMenu.CoopDir(game), "shvi");
        Check(SamePath(ModMenu.ShviDirOf(game, ModMenu.EngineCoop4), shvi), "ShviDirOf(coop4) = <jogo>\\shvi-coop\\shvi");
        foreach (var rel in new[] { "shvi_core.dll", Path.Combine("plugins", "story_probe.asi"), "coop.ini" })
            Check(File.Exists(Path.Combine(shvi, rel)) && new FileInfo(Path.Combine(shvi, rel)).Length > 0, $"shvi-coop\\shvi\\{rel}");
        Check(!File.Exists(Path.Combine(ModMenu.ShviDir(game), "mods.on")), "sem mods.on: quem liga é o launcher");

        // o JOGAR com a chavinha: as variáveis para o port
        string?[] saved = [Environment.GetEnvironmentVariable(ModMenu.EnvVar), Environment.GetEnvironmentVariable(ModMenu.EngineVar), Environment.GetEnvironmentVariable(ModMenu.CoopDirVar)];
        try
        {
            ModMenu.SetForNextLaunch(true, ModMenu.EngineCoop4, game);
            Check(Environment.GetEnvironmentVariable(ModMenu.EnvVar) == "1" && Environment.GetEnvironmentVariable(ModMenu.EngineVar) == ModMenu.EngineCoop4
                  && SamePath(Environment.GetEnvironmentVariable(ModMenu.CoopDirVar), ModMenu.CoopDir(game)), "JOGAR com o co-op: LAUNCHERDORAFA_MODS, motor coop4 e VICTORY_SCRIPTHOOK_DIR");
            ModMenu.SetForNextLaunch(false);
            Check(Environment.GetEnvironmentVariable(ModMenu.CoopDirVar) is null && Environment.GetEnvironmentVariable(ModMenu.EnvVar) is null, "JOGAR sem a chavinha: nenhuma variável");
        }
        finally
        {
            Environment.SetEnvironmentVariable(ModMenu.EnvVar, saved[0]);
            Environment.SetEnvironmentVariable(ModMenu.EngineVar, saved[1]);
            Environment.SetEnvironmentVariable(ModMenu.CoopDirVar, saved[2]);
        }

        // atualizar não volta o coop.ini da pessoa ao padrão
        var ini = Path.Combine(shvi, "coop.ini");
        File.AppendAllText(ini, Environment.NewLine + "; mexido pela pessoa" + Environment.NewLine);
        var mine = File.ReadAllText(ini);
        await Retry("reinstalar o mod menu (coop4)", () => ModMenu.InstallAsync(cfg, port, game, null, ct, ModMenu.EngineCoop4), ct);
        Check(File.ReadAllText(ini) == mine, "reinstalar mantém o coop.ini da pessoa");
        Check(File.ReadAllText(original) == "o d3dcompiler_47.dll que já estava aqui", "reinstalar não troca o d3dcompiler_47.dll guardado pelo carregador");

        ModMenu.Uninstall(port, game);
        Check(!ModMenu.Installed(port, game, ModMenu.EngineCoop4) && !ModMenu.IsLoader(loader), "Uninstall: o carregador saiu");
        Check(File.Exists(loader) && File.ReadAllText(loader) == "o d3dcompiler_47.dll que já estava aqui" && !File.Exists(original), "Uninstall: o d3dcompiler_47.dll de antes voltou");
        Check(File.Exists(Path.Combine(bin, Larp.AlphaExeName)), "Uninstall: o donnie-alpha.exe continua lá");
    }
}
