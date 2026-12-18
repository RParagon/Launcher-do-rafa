using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// Em CONFIGURAR: GERAÇÃO DE QUADROS POR FORA. O OptiScaler nos ports em que funciona (instala e remove limpo) e as
/// dicas da placa (Smooth Motion, AFMF, Lossless Scaling).
/// </summary>
public partial class MainWindow
{
    private bool _optiBusy;
    private string? _optiNote;
    private bool? _lossless;

    private Control? BuildFrameGenRow()
    {
        var port = PortKey;
        var opti = IsLarpAny && OptiScaler.Supports(port);
        var tip = FrameGenTips.For(GpuName());
        _lossless ??= FrameGenTips.LosslessInstalled();
        if (!opti && tip is null && _lossless != true) return null;

        var dim = new SolidColorBrush(Color.Parse("#B3FFFFFF"));
        var box = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 10) };
        box.Children.Add(new TextBlock { Text = T("GERAÇÃO DE QUADROS POR FORA"), FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        if (opti)
        {
            var exeDir = LarpExe is { } exe ? Path.GetDirectoryName(exe) : null;
            var on = OptiScaler.Installed(port, exeDir);
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            line.Children.Add(new TextBlock
            {
                Text = _optiNote ?? (on ? F("OptiScaler {0} instalado. No jogo, aperte Insert para abrir o menu dele (FSR 4, XeSS, geração de quadros).", OptiScaler.ReadManifest(port)?.Tag ?? "")
                                        : T("OptiScaler: FSR 4, XeSS e a geração de quadros dele em qualquer placa. Baixa do site oficial e sai limpo no REMOVER.")),
                FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Foreground = dim, VerticalAlignment = VerticalAlignment.Center,
            });
            var b = new Button { Content = on ? T("REMOVER OPTISCALER") : T("INSTALAR OPTISCALER"), Padding = new Thickness(10, 6), FontSize = 10.5,
                                 IsEnabled = !_optiBusy && exeDir is not null && Directory.Exists(exeDir), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            b.Classes.Add("ghost");
            ToolTip.SetTip(b, on ? T("Apaga só o que o launcher pôs (o dxgi.dll e os arquivos do OptiScaler)") : T("Põe o OptiScaler na pasta do port (o OptiScaler.dll vira dxgi.dll)"));
            b.Click += async (_, _) => await ToggleOptiScalerAsync(port, exeDir!, on);
            Grid.SetColumn(b, 1);
            line.Children.Add(b);
            box.Children.Add(line);
        }
        if (tip is not null)
            box.Children.Add(new TextBlock { Text = T(tip), FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Foreground = dim });
        if (_lossless == true)
        {
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            line.Children.Add(new TextBlock { Text = T("Lossless Scaling: abra antes do jogo, deixe o jogo em janela sem bordas e aperte o atalho dele (Ctrl+Alt+S)."),
                                              FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Foreground = dim, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = T("ABRIR O LOSSLESS SCALING"), Padding = new Thickness(10, 6), FontSize = 10.5, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            b.Classes.Add("ghost");
            b.Click += (_, _) => { try { Process.Start(new ProcessStartInfo($"steam://run/{FrameGenTips.LosslessAppId}") { UseShellExecute = true }); } catch { /* sem Steam */ } };
            Grid.SetColumn(b, 1);
            line.Children.Add(b);
            box.Children.Add(line);
        }
        return box;
    }

    private async Task ToggleOptiScalerAsync(string port, string exeDir, bool remove)
    {
        if (_optiBusy) return;
        if (GameRunningCheap()) { SetStatus(T("Feche o jogo antes de mexer no OptiScaler."), Yellow); return; }
        _optiBusy = true;
        _optiNote = remove ? T("Removendo o OptiScaler...") : T("Baixando o OptiScaler...");
        BuildSettingsPanel();
        try
        {
            if (remove)
            {
                await Task.Run(() => OptiScaler.Remove(port, exeDir));
                SetStatus(T("OptiScaler removido. A pasta do port ficou como antes."), Green);
                return;
            }
            var ct = _cts.Token;
            string tag;
            ReleaseAsset? asset;
            try
            {
                using var doc = await GitHub.GetJsonAsync($"https://api.github.com/repos/{OptiScaler.Repo}/releases/latest", ct);
                tag = GitHub.Str(doc.RootElement, "tag_name");
                asset = GitHub.Assets(doc.RootElement).FirstOrDefault(a => OptiScaler.IsPackage(a.Name));
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                var page = await GitHub.LatestFromPagesAsync("optiscaler", "OptiScaler", "", ct);
                tag = page?.Tag ?? "";
                asset = page?.Assets.FirstOrDefault(a => OptiScaler.IsPackage(a.Name));
            }
            if (asset is null) { SetStatus(T("Não achei o pacote do OptiScaler na última versão dele. Tente mais tarde."), Yellow); return; }
            Directory.CreateDirectory(GitHub.PartialDir);
            var file = Path.Combine(GitHub.PartialDir, asset.Name);
            var progress = new Progress<(long done, long total)>(p =>
            {
                if (p.total > 0) StatusText.Text = F("Baixando o OptiScaler... {0}%", p.done * 100 / p.total);
            });
            await GitHub.DownloadAsync(asset, file, progress, ct);
            List<string> conflicts;
            try { conflicts = await Task.Run(() => OptiScaler.Install(port, file, tag, exeDir)); }
            finally { try { File.Delete(file); } catch { /* fica no parcial */ } }
            if (conflicts.Count > 0)
                SetStatus(F("O port já tem {0} na pasta: o OptiScaler não foi posto para não apagar nada.", string.Join(", ", conflicts.Take(3))), Yellow);
            else
                SetStatus(F("OptiScaler {0} instalado. No jogo, aperte Insert para abrir o menu dele.", tag), Green);
        }
        catch (OperationCanceledException) { /* fechando */ }
        catch (Exception e)
        {
            SetStatus(F("Não deu para mexer no OptiScaler: {0}", e.Message), Red);
        }
        finally
        {
            _optiBusy = false;
            _optiNote = null;
            BuildSettingsPanel();
        }
    }
}
