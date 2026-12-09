using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// O Donnie é um port só para quem joga, com dois pacotes: o de sempre, para placas NVIDIA (Donnie.Key), e o Donnie AMD
/// (Donnie.AmdKey), para placas AMD. O botão do Donnie na lista abre o escolhido (DonnieFlavor), ou, sem escolha, o da
/// placa do PC; na página dele, a caixa PLACA DE VÍDEO ao lado do MOD MENU tem a troca NVIDIA / AMD.
/// O Donnie Alpha é igual: um botão DONNIE ALPHA na lista (Larp.AlphaKey ou Larp.AlphaAmdKey, pelo DonnieAlphaFlavor) e a
/// mesma troca na página dele.
/// </summary>
public partial class MainWindow
{
    private static readonly IBrush FlavorOn = new SolidColorBrush(Color.Parse("#FF2F93"));
    private static readonly IBrush FlavorOff = new SolidColorBrush(Color.Parse("#26FFFFFF"));

    /// <summary>O pacote do Donnie que o botão dele abre: o escolhido na troca, ou o da placa do PC (NVIDIA sem saber).</summary>
    private string DonnieTarget() => _settings.DonnieFlavor switch
    {
        "amd" => Donnie.AmdKey,
        "nvidia" => Donnie.Key,
        _ => SuggestedGpu() == "amd" ? Donnie.AmdKey : Donnie.Key,
    };

    /// <summary>O pacote do Donnie Alpha que o botão DONNIE ALPHA abre: o escolhido na troca, ou o da placa do PC.</summary>
    private string AlphaTarget() => _settings.DonnieAlphaFlavor switch
    {
        "amd" => Larp.AlphaAmdKey,
        "nvidia" => Larp.AlphaKey,
        _ => SuggestedGpu() == "amd" ? Larp.AlphaAmdKey : Larp.AlphaKey,
    };

    private void WireDonnieFlavor()
    {
        DonnieNvidiaBtn.Click += async (_, _) => await ChooseDonnieFlavorAsync("nvidia");
        DonnieAmdBtn.Click += async (_, _) => await ChooseDonnieFlavorAsync("amd");
    }

    /// <summary>A troca da página do Donnie (beta ou Alpha): guarda a escolha daquele e abre o pacote dele.</summary>
    private async Task ChooseDonnieFlavorAsync(string flavor)
    {
        if (Progress.IsVisible || _preloadRunning) { WarnWhileBusy(T("Espere terminar o que está rodando para trocar.")); return; }
        var alpha = IsAlpha;
        if ((alpha ? IsAlphaAmd : IsDonnieAmd) == (flavor == "amd")) return; // já é esse
        if (alpha) _settings.DonnieAlphaFlavor = flavor; else _settings.DonnieFlavor = flavor;
        _settings.Save();
        await SwitchVendorAsync(alpha ? (flavor == "amd" ? Larp.AlphaAmdKey : Larp.AlphaKey) : flavor == "amd" ? Donnie.AmdKey : Donnie.Key);
        ShowDonnieFlavor();
    }

    /// <summary>
    /// O CONFIGURAR do Donnie NVIDIA com as opções do F1 do donnie.exe instalado (DonnieMenu): pede a lista quando o
    /// .exe mudou e refaz o painel se ela mudou.
    /// </summary>
    private async Task RefreshDonnieMenuAsync()
    {
        if (!IsDonnie || PreviewMode) return;
        try
        {
            if (ResolveLaunchExe() is not { } exe) return;
            if (await DonnieMenu.RefreshAsync(exe, _cts.Token) && IsDonnie)
            {
                BuildSettingsPanel();
                LoadSettingsIntoCombos();
                UpdateSettingsVisibility();
            }
        }
        catch { /* fica a lista que já tinha */ }
    }

    /// <summary>A troca aparece só no Donnie, com o pacote aberto em rosa (a cor da marca).</summary>
    private void ShowDonnieFlavor()
    {
        if (IsDonnie) _ = RefreshDonnieMenuAsync();
        DonnieFlavorBar.IsVisible = IsDonnieAny || IsAlpha;
        if (!IsDonnieAny && !IsAlpha) return;
        DonnieFlavorLabel.Text = T("PLACA DE VÍDEO");
        // o que o launcher sabe da placa: a sugestão embaixo, e um aviso se a escolha não bate com ela
        var suggested = SuggestedGpu();
        var amdOn = IsDonnieAmd || IsAlphaAmd;
        var mine = amdOn ? "amd" : "nvidia";
        DonnieFlavorHint.Text = suggested is null ? T("a do seu PC") : suggested == mine ? T("✓ a do seu PC") : T("⚠ o seu PC é de outra marca");
        DonnieFlavorHint.Foreground = suggested is not null && suggested != mine ? Yellow : new SolidColorBrush(Color.Parse("#99FFFFFF"));
        DonnieNvidiaBtn.Background = amdOn ? FlavorOff : FlavorOn;
        DonnieAmdBtn.Background = amdOn ? FlavorOn : FlavorOff;
        if (IsAlpha)
        {
            Avalonia.Controls.ToolTip.SetTip(DonnieNvidiaBtn, T("O Donnie Alpha para placas NVIDIA RTX (DLSS, geração de quadros, menu F10)"));
            Avalonia.Controls.ToolTip.SetTip(DonnieAmdBtn, T("O Donnie Alpha para placas AMD Radeon (FSR, menu F10)"));
            return;
        }
        Avalonia.Controls.ToolTip.SetTip(DonnieNvidiaBtn, T("O Donnie para placas NVIDIA RTX (DLSS, geração de quadros, menu F1)"));
        Avalonia.Controls.ToolTip.SetTip(DonnieAmdBtn, T("O Donnie para placas AMD Radeon RX 6000 ou mais nova (FSR 4, ajuste pela placa)"));
    }
}
