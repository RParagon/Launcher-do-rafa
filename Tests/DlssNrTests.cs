using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using LauncherDoRafa;

/// <summary>
/// O DLSS 5 do VODKA (DlssNr): o modelo de cada placa, a escolha gravada no settings.ini sem estragar o resto, o pacote
/// baixado (de um servidor local), conferido e apagado, e a cópia para a pasta do port.
/// </summary>
static class DlssNrTests
{
    static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    public static async Task Run(string root, Action<bool, string> check)
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);

        // o modelo pela placa: o assinado só na RTX 50, o openNR nas 20/30/40, nada fora delas
        check(DlssNr.For(50) == DlssNr.Signed && DlssNr.For(60) == DlssNr.Signed && DlssNr.For(40) == DlssNr.Compat
              && DlssNr.For(20) == DlssNr.Compat && DlssNr.For(16) is null && DlssNr.For(0) is null,
            "dlss5: signed model on RTX 50, openNR on RTX 20/30/40, none elsewhere");
        check(DlssNr.Signed.Folder == "dlss" && DlssNr.Compat.Folder == "dlss-nr-compat",
            "dlss5: the unsigned openNR never goes in the dlss folder (NGX would refuse every copy)");

        // o settings.ini: vazio = não mexe; numa seção [picture] que já existe, entra no fim dela (antes da próxima seção)
        var none = new Dictionary<string, string>();
        var on = new Dictionary<string, string> { ["LP_NR"] = "on", ["LP_NRSCALE"] = "75%" };
        const string Ini = "\uFEFF; header\r\n[picture]\r\nupscaler = dlss\r\n; nota\r\n\r\n[untested]\r\nfoo = 1\r\n";
        check(ReferenceEquals(DlssNr.VodkaIni(Ini, none), Ini), "dlss5: nothing chosen leaves settings.ini alone");
        var put = DlssNr.VodkaIni(Ini, on);
        check(put == "\uFEFF; header\r\n[picture]\r\nupscaler = dlss\r\nneural_rendering = on\r\nneural_rendering_scale = 75%\r\n; nota\r\n\r\n[untested]\r\nfoo = 1\r\n",
            "dlss5: the choice goes at the end of [picture], keeping the BOM, comments, CRLF and the other section");
        check(ReferenceEquals(DlssNr.VodkaIni(put, on), put), "dlss5: the same choice again changes nothing");
        var off = DlssNr.VodkaIni(put, new Dictionary<string, string> { ["LP_NR"] = "off" });
        check(off.Contains("neural_rendering = off\r\n") && !off.Contains("neural_rendering = on") && off.Contains("neural_rendering_scale = 75%"),
            "dlss5: turning it off rewrites the line where it is");
        check(DlssNr.VodkaIni("", on) == "[picture]\r\nneural_rendering = on\r\nneural_rendering_scale = 75%\r\n",
            "dlss5: no settings.ini yet: a [picture] section with the choice");
        check(DlssNr.VodkaIni("upscaler = dlss\n", new Dictionary<string, string> { ["LP_NR"] = "on" }) == "upscaler = dlss\n\n[picture]\nneural_rendering = on\n",
            "dlss5: a file without [picture] gets one, with its own line endings");
        check(ReferenceEquals(DlssNr.VodkaIni(Ini, new Dictionary<string, string> { ["LP_NR"] = "talvez", ["LP_NRSCALE"] = "33%" }), Ini),
            "dlss5: a value outside the list is never written");

        check(DlssNr.VodkaIni("", new Dictionary<string, string> { ["LP_NRSTYLE"] = "cinematic", ["LP_NRSTRENGTH"] = "60%", ["LP_NRPASSES"] = "2x" })
              == "[picture]\r\nneural_rendering_style = cinematic\r\nneural_rendering_strength = 60%\r\nneural_rendering_passes = 2x\r\n", "dlss5: VODKA 0.9.0's style, strength and passes");

        // o pacote de um servidor local: dois modelos, só o da placa sai; o pacote vai embora
        var signedDll = new byte[300_000]; new Random(5).NextBytes(signedDll);
        var compatDll = new byte[200_000]; new Random(6).NextBytes(compatDll);
        byte[] zipBytes;
        using (var ms = new MemoryStream())
        {
            using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                using (var s = z.CreateEntry("OptiScaler/streamline/nvngx_dlssnr.dll").Open()) s.Write(signedDll);
                using (var s = z.CreateEntry("nvngx_dlssnr.dll").Open()) s.Write(compatDll);
                using (var s = z.CreateEntry("leia.txt").Open()) s.Write("oi"u8);
            }
            zipBytes = ms.ToArray();
        }
        var port = TorrentRepairTests.FreePort();
        using var http = new HttpListener();
        http.Prefixes.Add($"http://127.0.0.1:{port}/");
        http.Start();
        var serving = Task.Run(async () =>
        {
            while (http.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await http.GetContextAsync(); } catch { return; }
                ctx.Response.ContentLength64 = zipBytes.Length;
                await ctx.Response.OutputStream.WriteAsync(zipBytes);
                ctx.Response.Close();
            }
        });
        var url = $"http://127.0.0.1:{port}/pacote.zip";
        var cache = Path.Combine(root, "cache");
        var signed = DlssNr.Signed with { Sha256 = Sha(signedDll) };
        var compat = DlssNr.Compat with { Sha256 = Sha(compatDll) };

        long lastDone = 0;
        await DlssNr.DownloadAsync(signed, new SyncProgress(p => lastDone = p.done), CancellationToken.None, cache, url, Sha(zipBytes), zipBytes.Length);
        check(DlssNr.Cached(signed, cache) && File.ReadAllBytes(DlssNr.CachedPath(signed, cache)).SequenceEqual(signedDll) && lastDone == zipBytes.Length,
            "dlss5: the archive is downloaded and checked, and only the card's model is kept");
        check(!DlssNr.Cached(compat, cache) && Directory.GetFiles(cache, "*", SearchOption.AllDirectories).All(f => !f.EndsWith(".download")),
            "dlss5: the other model and the archive are not kept");

        // pacote diferente do esperado: nada fica no cache
        var bad = Path.Combine(root, "cache-ruim");
        var threw = false;
        try { await DlssNr.DownloadAsync(compat, null, CancellationToken.None, bad, url, new string('0', 64), zipBytes.Length); }
        catch (InvalidDataException) { threw = true; }
        check(threw && !DlssNr.Cached(compat, bad) && Directory.GetFiles(bad, "*", SearchOption.AllDirectories).Length == 0,
            "dlss5: an archive with another SHA-256 is refused and deleted");
        threw = false;
        try { await DlssNr.DownloadAsync(compat with { Sha256 = new string('1', 64) }, null, CancellationToken.None, bad, url, Sha(zipBytes), zipBytes.Length); }
        catch (InvalidDataException) { threw = true; }
        check(threw && Directory.GetFiles(bad, "*", SearchOption.AllDirectories).Length == 0, "dlss5: a model with another SHA-256 is refused and deleted");
        threw = false;
        try { await DlssNr.DownloadAsync(compat, null, CancellationToken.None, bad, url, Sha(zipBytes), zipBytes.Length + 1); }
        catch (InvalidDataException) { threw = true; }
        check(threw && Directory.GetFiles(bad, "*", SearchOption.AllDirectories).Length == 0, "dlss5: an archive of another size is refused");
        // o .ok de outro arquivo (o modelo trocado depois de conferido): não vale como baixado
        File.AppendAllText(DlssNr.CachedPath(signed, cache), "x");
        check(!DlssNr.Cached(signed, cache), "dlss5: a cached model that changed size is downloaded again");
        await DlssNr.DownloadAsync(signed, null, CancellationToken.None, cache, url, Sha(zipBytes), zipBytes.Length);
        await DlssNr.DownloadAsync(compat, null, CancellationToken.None, cache, url, Sha(zipBytes), zipBytes.Length);
        http.Stop();
        await serving;

        // a pasta do port: o assinado em dlss, o openNR em dlss-nr-compat; de novo, não copia
        var bin = Path.Combine(root, "vodka");
        check(DlssNr.Install(bin, signed, cache) && File.ReadAllBytes(Path.Combine(bin, "dlss", "nvngx_dlssnr.dll")).SequenceEqual(signedDll),
            "dlss5: the signed model goes to dlss next to vodka.exe");
        check(!DlssNr.Install(bin, signed, cache), "dlss5: an already installed model is not copied again");
        check(DlssNr.Install(bin, compat, cache) && File.ReadAllBytes(Path.Combine(bin, "dlss-nr-compat", "nvngx_dlssnr.dll")).SequenceEqual(compatDll)
              && File.ReadAllBytes(Path.Combine(bin, "dlss", "nvngx_dlssnr.dll")).SequenceEqual(signedDll),
            "dlss5: openNR goes to dlss-nr-compat and never over the signed one");
        File.WriteAllBytes(Path.Combine(bin, "dlss", "nvngx_dlssnr.dll"), [1, 2, 3]);
        check(DlssNr.Install(bin, signed, cache) && File.ReadAllBytes(Path.Combine(bin, "dlss", "nvngx_dlssnr.dll")).SequenceEqual(signedDll),
            "dlss5: a broken copy in the port is replaced");
    }

    /// <summary>Progress sem o contexto da tela: chama na hora.</summary>
    sealed class SyncProgress(Action<(long done, long total)> on) : IProgress<(long done, long total)>
    {
        public void Report((long done, long total) v) => on(v);
    }
}
