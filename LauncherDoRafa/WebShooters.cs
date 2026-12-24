using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace LauncherDoRafa;

/// <summary>
/// O WebShooters do dreddsy (o Homem-Aranha; pedido do Rafa, 24/12/2026). Fora o script do VISE, que é um mod comum da página
/// MODS, ele troca partes de dois arquivos do jogo, como o install.ps1 do autor (lido na 1.0.5):
/// - anim.rpf: as animações entram no lugar de danças de figurantes. O programa do autor (Patcher\openrage-cli.exe) monta um
///   arquivo novo a partir do original; o original fica ao lado, como anim.rpf.orig (4,4 GB a mais no disco);
/// - levels.rpf: seis modelos pequenos que nunca aparecem no mapa viram as teias (web.patch: posição, o SHA-256 do que tem de
///   estar lá e o do que entra). Os bytes originais ficam em web_shooters.undo.
/// Os nomes e as pastas são os do autor (fortnite_mods, anim.rpf.orig, web_shooters.undo): o UNINSTALL.cmd dele e a roda de
/// danças do mesmo autor continuam funcionando junto.
///
/// Os arquivos são do jogo, não de um port: com o mod em dois ports, o jogo só volta ao original ao remover do último.
/// </summary>
public static class WebShooters
{
    public const string ModId = "web-shooters";

    /// <summary>O anim.rpf da 1.0.2.1 (o autor recusa outro tamanho). Nos testes, o tamanho do arquivo de mentira.</summary>
    public static long AnimSize { get; set; } = 4407626384;
    private const long FreeNeeded = 5L << 30;

    /// <summary>Roda o programa do autor: (o .exe, o anim.rpf de origem, a pasta dos arquivos novos, a saída, o .exe do jogo). Nos testes, um de mentira.</summary>
    public static Func<string, string, string, string, string, CancellationToken, Task> Patcher { get; set; } = RunPatcherAsync;

    private static string Anim(string game) => Path.Combine(game, "anim.rpf");
    private static string Orig(string game) => Anim(game) + ".orig";
    private static string Store(string game) => Path.Combine(game, "fortnite_mods");
    private static string Undo(string game) => Path.Combine(game, "web_shooters.undo");
    /// <summary>Qual zip está aplicado (o SHA-256): instalar em outro port não refaz os 4,4 GB.</summary>
    private static string Mark(string game) => Path.Combine(game, "web_shooters.ldr");

    /// <summary>Os arquivos do jogo já estão com este zip?</summary>
    public static bool Applied(string game, string sha)
    {
        try { return File.Exists(Mark(game)) && File.ReadAllText(Mark(game)).Trim() == sha && File.Exists(Anim(game)) && File.Exists(Orig(game)) && Directory.Exists(Path.Combine(Store(game), "webs")); }
        catch (IOException) { return false; }
    }

    /// <summary>Por que não dá para mexer nos arquivos do jogo agora (null = dá). Roda antes de baixar os 57 MB.</summary>
    public static string? Refusal(string game)
    {
        var from = File.Exists(Orig(game)) ? Orig(game) : Anim(game);
        if (!File.Exists(from) || GameExe(game) is null || !File.Exists(Path.Combine(game, "levels.rpf")))
            return Tr.T("Não achei o anim.rpf e o levels.rpf na pasta do jogo.");
        if (new FileInfo(from).Length != AnimSize)
            return Tr.T("O anim.rpf deste jogo é de outra versão, ou já foi mudado por outro mod: não mexi em nada.");
        try { if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(game))!).AvailableFreeSpace < FreeNeeded && AnimSize > 1 << 20) return Tr.T("Este mod precisa de 5 GB livres no disco do jogo."); }
        catch (Exception ex) when (ex is IOException or ArgumentException) { /* um disco de rede: sem como saber */ }
        return Busy(game) ? Tr.T("Os arquivos do jogo estão em uso. Feche o jogo e os outros launchers antes.") : null;
    }

    private static bool Busy(string game)
    {
        foreach (var name in new[] { "anim.rpf", "levels.rpf" })
        {
            var path = Path.Combine(game, name);
            if (!File.Exists(path)) continue;
            try { using var _ = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
        }
        return false;
    }

    private static string? GameExe(string game) => Directory.Exists(game) ? Directory.EnumerateFiles(game, "game_scarlett*.exe").FirstOrDefault() : null;

    /// <summary>Põe as animações e as teias nos arquivos do jogo. Se falhar, devolve o que havia.</summary>
    public static async Task ApplyAsync(string zipPath, string game, string sha, CancellationToken ct)
    {
        if (Applied(game, sha)) return;
        if (Refusal(game) is { } why) throw new IOException(why);
        var work = Path.Combine(game, ".ldr-webshooters");
        try
        {
            if (Directory.Exists(work)) Directory.Delete(work, true);
            await Task.Run(() => Extract(zipPath, work), ct);
            var webs = Path.Combine(Store(game), "webs");
            if (Directory.Exists(webs)) Directory.Delete(webs, true);
            CopyDir(Path.Combine(work, "Dances", "webs"), webs);
            await RebuildAsync(game, Path.Combine(work, "Patcher", "openrage-cli.exe"), work, ct);
            await Task.Run(() =>
            {
                if (File.Exists(Undo(game))) RestoreModels(game);
                PatchModels(game, Path.Combine(work, "Webs", "web.patch"));
            }, ct);
            File.WriteAllText(Mark(game), sha);
        }
        catch
        {
            // o anim.rpf já pode ter sido trocado e as teias não: volta tudo
            try { Restore(game); } catch { /* o erro de verdade é o de cima; o original continua em anim.rpf.orig */ }
            throw;
        }
        finally { try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { /* só temporários */ } }
    }

    /// <summary>Só o que é usado: o programa que monta o .rpf, as animações e as teias (o VISE que vem no zip fica de fora).</summary>
    private static void Extract(string zipPath, string work)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var root = Path.GetFullPath(work) + Path.DirectorySeparatorChar;
        foreach (var e in zip.Entries)
        {
            var name = e.FullName.Replace('\\', '/');
            var slash = name.IndexOf('/');
            if (slash < 0 || name.EndsWith('/')) continue;
            name = name[(slash + 1)..];
            if (!name.StartsWith("Patcher/", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("Dances/webs/", StringComparison.OrdinalIgnoreCase)
                && !name.Equals("Webs/web.patch", StringComparison.OrdinalIgnoreCase)) continue;
            var dest = Path.GetFullPath(Path.Combine(root, name));
            if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            e.ExtractToFile(dest);
        }
        foreach (var need in new[] { @"Patcher\openrage-cli.exe", @"Webs\web.patch" })
            if (!File.Exists(Path.Combine(work, need)))
                throw new InvalidDataException(Tr.F("O pacote do {0} mudou de formato (faltou {1}): não instalei nada.", "WebShooters", need));
        if (!Directory.Exists(Path.Combine(work, "Dances", "webs")))
            throw new InvalidDataException(Tr.F("O pacote do {0} mudou de formato (faltou {1}): não instalei nada.", "WebShooters", "Dances"));
    }

    /// <summary>O anim.rpf novo sai sempre do original mais as animações de todos os mods da fortnite_mods (o Rebuild do autor).</summary>
    private static async Task RebuildAsync(string game, string patcher, string work, CancellationToken ct)
    {
        var all = Path.Combine(work, "todos");
        foreach (var dir in Directory.EnumerateDirectories(Store(game)))
            if (Path.GetFileName(dir) != "_all") CopyDir(dir, all);
        var from = File.Exists(Orig(game)) ? Orig(game) : Anim(game);
        var made = Anim(game) + ".new";
        File.Delete(made);
        try
        {
            await Patcher(patcher, from, all, made, GameExe(game)!, ct);
            // um arquivo cortado, ou que não é um .rpf, nunca entra no lugar do bom
            if (!File.Exists(made) || new FileInfo(made).Length < AnimSize / 10 * 9 || TorrentRepair.RpfHeader(made) != TorrentRepair.RpfHeader(from))
                throw new IOException(Tr.T("Não deu para montar o anim.rpf com as animações: o do jogo não foi mudado."));
            if (File.Exists(Orig(game))) File.Delete(Anim(game));
            else File.Move(Anim(game), Orig(game));
            File.Move(made, Anim(game));
        }
        finally { try { File.Delete(made); } catch (IOException) { /* sobra um temporário */ } }
    }

    private static async Task RunPatcherAsync(string exe, string from, string mods, string output, string gameExe, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var a in new[] { "rpf9", "patch", from, "--from", mods, "--out", output, "--exe", gameExe, "--quiet" }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new IOException(Path.GetFileName(exe));
        var stdout = p.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderr = p.StandardError.ReadToEndAsync(CancellationToken.None);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(40)); // copia 4,4 GB: uns minutos num SSD, bem mais num HD
        try { await p.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); await p.WaitForExitAsync(CancellationToken.None); } catch (InvalidOperationException) { /* já saiu */ }
            throw;
        }
        var said = (await stderr + "\n" + await stdout).Trim();
        if (p.ExitCode != 0)
            throw new IOException(Tr.T("Não deu para montar o anim.rpf com as animações: o do jogo não foi mudado.") + " " + (said.Length > 300 ? said[..300] : said));
    }

    /// <summary>
    /// Devolve os arquivos do jogo. Com a roda de danças do mesmo autor instalada (fortnite_mods\emotes), o anim.rpf é das
    /// duas: fica como está, e só as teias saem. Pode repetir.
    /// </summary>
    public static void Restore(string game)
    {
        if (!Directory.Exists(game)) return;
        var webs = Path.Combine(Store(game), "webs");
        if (!Directory.Exists(webs) && !File.Exists(Undo(game)) && !File.Exists(Mark(game))) return; // nunca entrou
        if (Busy(game)) throw new IOException(Tr.T("Os arquivos do jogo estão em uso. Feche o jogo e os outros launchers antes."));
        if (File.Exists(Undo(game))) RestoreModels(game);
        if (Directory.Exists(webs)) Directory.Delete(webs, true);
        var others = Directory.Exists(Store(game)) && Directory.EnumerateDirectories(Store(game)).Any(d => Path.GetFileName(d) != "_all");
        if (!others && File.Exists(Orig(game)))
        {
            if (new FileInfo(Orig(game)).Length != AnimSize) throw new IOException(Tr.T("O anim.rpf.orig não tem o tamanho do original: não mexi. Use CORRIGIR OS ARQUIVOS."));
            File.Move(Orig(game), Anim(game), overwrite: true);
        }
        if (!others && Directory.Exists(Store(game)) && !Directory.EnumerateFileSystemEntries(Store(game)).Any()) Directory.Delete(Store(game));
        File.Delete(Mark(game));
    }

    // ------------------------------------------------------------------ as teias no levels.rpf (o web.ps1 do autor)

    private sealed record Spot(string File, long Offset, byte[] Old, byte[] New, byte[] Data);

    /// <summary>"LCP1", quantos, e para cada um: o arquivo, a posição, o tamanho, o SHA-256 do que tem lá, o do que entra e os bytes.</summary>
    private static List<Spot> ReadSpots(string path)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "LCP1") throw new InvalidDataException(Path.GetFileName(path));
        var list = new List<Spot>();
        for (var n = r.ReadUInt32(); n > 0; n--)
        {
            var file = Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16()));
            if (file != "levels.rpf") throw new InvalidDataException(file); // nunca escreve em outro arquivo
            var offset = checked((long)r.ReadUInt64());
            var length = checked((int)r.ReadUInt32());
            var spot = new Spot(file, offset, r.ReadBytes(32), r.ReadBytes(32), r.ReadBytes(length));
            if (spot.Data.Length != length || !SHA256.HashData(spot.Data).AsSpan().SequenceEqual(spot.New)) throw new InvalidDataException(Path.GetFileName(path));
            list.Add(spot);
        }
        return list;
    }

    private static byte[] ReadAt(FileStream s, Spot e)
    {
        if (s.Length < e.Offset + e.Data.Length) return [];
        s.Position = e.Offset;
        var b = new byte[e.Data.Length];
        s.ReadExactly(b);
        return b;
    }

    private static void WriteAll(FileStream s, List<Spot> spots)
    {
        foreach (var e in spots) { s.Position = e.Offset; s.Write(e.Data); }
        s.Flush(true);
        if (spots.Any(e => !SHA256.HashData(ReadAt(s, e)).AsSpan().SequenceEqual(e.New))) throw new IOException("levels.rpf");
    }

    private static void PatchModels(string game, string patch)
    {
        var spots = ReadSpots(patch);
        using var s = new FileStream(Path.Combine(game, "levels.rpf"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var now = spots.Select(e => ReadAt(s, e)).ToList();
        for (var i = 0; i < spots.Count; i++)
            if (!SHA256.HashData(now[i]).AsSpan().SequenceEqual(spots[i].Old))
                throw new IOException(Tr.T("O levels.rpf deste jogo é de outra versão, ou já foi mudado por outro mod: não mexi em nada."));
        // primeiro o que havia, no disco e conferido; só então escreve
        var temp = Undo(game) + ".tmp";
        using (var fs = File.Create(temp))
        using (var w = new BinaryWriter(fs))
        {
            w.Write("LCP1"u8);
            w.Write((uint)spots.Count);
            for (var i = 0; i < spots.Count; i++)
            {
                var name = Encoding.UTF8.GetBytes(spots[i].File);
                w.Write((ushort)name.Length); w.Write(name);
                w.Write((ulong)spots[i].Offset); w.Write((uint)now[i].Length);
                w.Write(spots[i].Old); w.Write(spots[i].Old); w.Write(now[i]);
            }
            w.Flush();
            fs.Flush(true);
        }
        ReadSpots(temp);
        File.Move(temp, Undo(game), overwrite: true);
        WriteAll(s, spots);
    }

    private static void RestoreModels(string game)
    {
        var spots = ReadSpots(Undo(game));
        using (var s = new FileStream(Path.Combine(game, "levels.rpf"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            if (spots.Any(e => s.Length < e.Offset + e.Data.Length)) throw new IOException("levels.rpf");
            WriteAll(s, spots);
        }
        File.Delete(Undo(game));
    }

    private static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var dest = Path.Combine(to, Path.GetRelativePath(from, f));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(f, dest, overwrite: true);
        }
    }
}
