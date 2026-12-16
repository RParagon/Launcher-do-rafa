using System.Text;

namespace LauncherDoRafa;

/// <summary>
/// DLSS 5 do VODKA no JOGAR (DlssNr.cs): grava a escolha de CONFIGURAR no settings.ini do jogo e, com o DLSS 5 ligado
/// (aqui ou no F10), baixa uma vez o modelo da placa e põe na pasta do port. Nunca impede o jogo de abrir: deu errado,
/// abre sem o DLSS 5 (o próprio VODKA diz no F10 o que falta).
/// </summary>
public partial class MainWindow
{
    /// <summary>O settings.ini do VODKA: o mais novo das pastas de título em data, ou o 7952987A (como o launcher dele).</summary>
    private static string VodkaSettingsIni(LarpPort lp)
    {
        try
        {
            if (Directory.Exists(lp.DataDir))
            {
                var found = Directory.GetDirectories(lp.DataDir)
                    .Select(d => Path.Combine(d, "settings.ini"))
                    .Where(File.Exists)
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                if (found is not null) return found;
            }
        }
        catch { /* sem ler a pasta: a do launcher deles */ }
        return Path.Combine(lp.DataDir, "7952987A", "settings.ini");
    }

    /// <summary>O settings.ini diz "neural_rendering = on" (ligado no F10)?</summary>
    private static bool NrOnInIni(string text) =>
        text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).LastOrDefault(l =>
            l.Length > 0 && l[0] is not (';' or '#' or '[') && l.Split('=', 2) is [var k, _] && k.Trim().Equals("neural_rendering", StringComparison.OrdinalIgnoreCase))
        is { } line && line.Split('=', 2)[1].Split(';', '#')[0].Trim().Equals("on", StringComparison.OrdinalIgnoreCase);

    private async Task ApplyDlssNrAsync(LarpPort lp, string exe, IReadOnlyDictionary<string, string> o)
    {
        var iniOn = false;
        try
        {
            var ini = VodkaSettingsIni(lp);
            var now = File.Exists(ini) ? await File.ReadAllTextAsync(ini) : "";
            var next = DlssNr.VodkaIni(now, o);
            if (next != now)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ini)!);
                await File.WriteAllTextAsync(ini, next, new UTF8Encoding(false));
            }
            iniOn = NrOnInIni(next);
        }
        catch { /* arquivo aberto ou sem permissão: vale o que está lá */ }

        var want = o.GetValueOrDefault("LP_NR", "") == "on" || o.GetValueOrDefault("LP_NR", "") == "" && iniOn;
        if (!want || !OperatingSystem.IsWindows()) return; // o DLSS 5 é só no Windows (o VODKA recusa no Wine)
        if (DlssNr.For(FrameGenCard.RtxSeries(GpuInfo.Current)) is not { } model) return;
        try
        {
            if (!DlssNr.Cached(model))
            {
                SetBusy(T("Baixando o modelo do DLSS 5 (só desta vez)..."), indeterminate: false);
                var progress = Throttle(new Progress<(long done, long total)>(p =>
                {
                    if (p.total <= 0) return;
                    Progress.IsIndeterminate = false;
                    Progress.Value = 100.0 * p.done / p.total;
                    StatusText.Text = F("Baixando o modelo do DLSS 5  ·  {0} de {1} MB", Mb(p.done), Mb(p.total));
                }));
                await DlssNr.DownloadAsync(model, progress, _cts.Token);
                SetBusy(T("Abrindo o jogo..."), true);
            }
            var bin = Path.GetDirectoryName(exe)!;
            if (await Task.Run(() => DlssNr.Install(bin, model)))
                SetBusy(T("Abrindo o jogo... (com o modelo do DLSS 5 na pasta do VODKA)"), true);
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested) { /* cancelou: como o DLSS mais novo, segue */ }
        catch (Exception ex)
        {
            SetBusy(F("Não deu para preparar o DLSS 5 ({0}). O jogo abre sem ele.", ex.Message), true);
        }
    }
}
