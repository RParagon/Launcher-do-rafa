using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// O Donnie tem duas bases (Atual e larp), com pacotes separados por placa: o de sempre, para placas NVIDIA (Donnie.Key), e o Donnie AMD
/// (Donnie.AmdKey), para placas AMD. O botão do Donnie na lista abre o escolhido (DonnieFlavor), ou, sem escolha, o da
/// placa do PC; na página dele, a caixa PLACA DE VÍDEO ao lado do MOD MENU tem a troca NVIDIA / AMD.
/// </summary>
public partial class MainWindow
{
    private static readonly IBrush FlavorOn = new SolidColorBrush(Color.Parse("#FF2F93"));
    private static readonly IBrush FlavorOff = new SolidColorBrush(Color.Parse("#26FFFFFF"));

    /// <summary>O pacote do Donnie que o botão dele abre: o escolhido na troca, ou o da placa do PC (NVIDIA sem saber).</summary>
    private string DonnieTarget() => DonnieLarp.Target(_settings.DonnieFlavor, _settings.DonnieBase, SuggestedGpu());

    private int LarpHeapApplied
    {
        get => DonnieLarp.Is(PortKey) ? _settings.DonnieLarpHeapApplied.GetValueOrDefault(PortKey) : _settings.LarpHeapApplied;
        set { if (DonnieLarp.Is(PortKey)) _settings.DonnieLarpHeapApplied[PortKey] = value; else _settings.LarpHeapApplied = value; }
    }
    private int LarpHeapDeclined
    {
        get => DonnieLarp.Is(PortKey) ? _settings.DonnieLarpHeapDeclined.GetValueOrDefault(PortKey) : _settings.LarpHeapDeclined;
        set { if (DonnieLarp.Is(PortKey)) _settings.DonnieLarpHeapDeclined[PortKey] = value; else _settings.LarpHeapDeclined = value; }
    }
    private bool LarpShadowOom
    {
        get => DonnieLarp.Is(PortKey) ? _settings.DonnieLarpShadowOom.GetValueOrDefault(PortKey) : _settings.LarpShadowOom;
        set { if (DonnieLarp.Is(PortKey)) _settings.DonnieLarpShadowOom[PortKey] = value; else _settings.LarpShadowOom = value; }
    }

    private bool DonnieChoiceBlocked => UpdateBusy || _launching || _gameWatch is not null || SaveBackups.GameRunning();

    private async Task ChooseDonnieBaseAsync(string basis)
    {
        if (basis is not ("current" or "larp")) return;
        if (DonnieChoiceBlocked) { WarnWhileBusy(T("Espere terminar o que está rodando para trocar.")); return; }
        _settings.DonnieFlavor = IsDonnieAmd || IsLarpAmd ? "amd" : "nvidia";
        _settings.DonnieBase = basis;
        _settings.Save();
        await SwitchVendorAsync(DonnieTarget());
        ShowDonnieFlavor();
    }

    private void WireDonnieFlavor()
    {
        DonnieCurrentBaseBtn.Click += async (_, _) => await ChooseDonnieBaseAsync("current");
        DonnieLarpBaseBtn.Click += async (_, _) => await ChooseDonnieBaseAsync("larp");
        DonnieNvidiaBtn.Click += async (_, _) => await ChooseDonnieFlavorAsync("nvidia");
        DonnieAmdBtn.Click += async (_, _) => await ChooseDonnieFlavorAsync("amd");
    }

    /// <summary>A troca da página do Donnie: guarda a escolha e abre aquele pacote.</summary>
    private async Task ChooseDonnieFlavorAsync(string flavor)
    {
        if (flavor is not ("amd" or "nvidia")) return;
        if (DonnieChoiceBlocked) { WarnWhileBusy(T("Espere terminar o que está rodando para trocar.")); return; }
        _settings.DonnieFlavor = flavor;
        _settings.Save();
        await SwitchVendorAsync(DonnieTarget());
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
        DonnieFlavorBar.IsVisible = IsDonnieAny;
        DonnieBaseBar.IsVisible = IsDonnieAny;
        if (!IsDonnieAny) return;
        var larp = DonnieLarp.Is(PortKey);
        DonnieBaseLabel.Text = T("BASE");
        DonnieCurrentBaseBtn.Content = T("Atual");
        DonnieCurrentBaseBtn.Background = larp ? FlavorOff : FlavorOn;
        DonnieLarpBaseBtn.Background = larp ? FlavorOn : FlavorOff;
        DonnieFlavorLabel.Text = T("PLACA DE VÍDEO");
        // o que o launcher sabe da placa: a sugestão embaixo, e um aviso se a escolha não bate com ela
        var suggested = SuggestedGpu();
        var mine = IsDonnieAmd || IsLarpAmd ? "amd" : "nvidia";
        DonnieFlavorHint.Text = suggested is null ? T("a do seu PC") : suggested == mine ? T("✓ a do seu PC") : T("⚠ o seu PC é de outra marca");
        DonnieFlavorHint.Foreground = suggested is not null && suggested != mine ? Yellow : new SolidColorBrush(Color.Parse("#99FFFFFF"));
        DonnieNvidiaBtn.Background = mine == "nvidia" ? FlavorOn : FlavorOff;
        DonnieAmdBtn.Background = mine == "amd" ? FlavorOn : FlavorOff;
        Avalonia.Controls.ToolTip.SetTip(DonnieBaseBar, T("Escolha a base do Donnie. Cada base guarda instalação, configurações e progresso separadamente."));
        Avalonia.Controls.ToolTip.SetTip(DonnieNvidiaBtn, larp ? T("Opções de abertura; gráficos no menu F10 do jogo") : T("O Donnie para placas NVIDIA RTX (DLSS, geração de quadros, menu F1)"));
        Avalonia.Controls.ToolTip.SetTip(DonnieAmdBtn, larp ? T("Opções de abertura; gráficos no menu F10 do jogo") : T("O Donnie para placas AMD Radeon RX 6000 ou mais nova (FSR 4, ajuste pela placa)"));
    }
}
