using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace LauncherDoRafa;

/// <summary>Em CONFIGURAR: VOLANTE. O volante nativo do launcher em qualquer port com o Carregador do Rafa (Wheel, mods/volante).</summary>
public partial class MainWindow
{
    private WheelSetup? _wheelSetup;
    private List<Wheel.Device> _wheelDevices = [];
    private DispatcherTimer? _wheelTimer;
    private StackPanel? _wheelBox;
    private string? _wheelNote;

    private bool WheelHere => ModMenu.Supported(PortKey) && (OperatingSystem.IsWindows() || PreviewMode);

    /// <summary>O volante entra na próxima partida deste port?</summary>
    private bool WheelReady => _settings.WheelOn && _settings.WheelConfig.Length > 0 && WheelHere;

    private Control? BuildWheelRow()
    {
        StopWheelSetup();
        if (!WheelHere) return null;
        _wheelBox = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 10) };
        FillWheelBox();
        return _wheelBox;
    }

    private void StopWheelSetup()
    {
        _wheelTimer?.Stop();
        _wheelTimer = null;
        _wheelSetup = null;
    }

    private void FillWheelBox()
    {
        if (_wheelBox is not { } box) return;
        var dim = new SolidColorBrush(Color.Parse("#B3FFFFFF"));
        TextBlock Small(string text, IBrush? color = null) => new() { Text = text, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Foreground = color ?? dim, VerticalAlignment = VerticalAlignment.Center };
        Button Act(string text, Action click)
        {
            var b = new Button { Content = text, Padding = new Thickness(10, 6), FontSize = 10.5, Margin = new Thickness(0, 0, 8, 4), VerticalAlignment = VerticalAlignment.Center };
            b.Classes.Add("ghost");
            b.Click += (_, _) => click();
            return b;
        }
        box.Children.Clear();
        box.Children.Add(new TextBlock { Text = T("VOLANTE"), FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        var buttons = new WrapPanel();
        if (_wheelSetup is { } setup)
        {
            box.Children.Add(new TextBlock { Text = WheelStepText(setup), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White });
            if (_wheelNote is not null) box.Children.Add(Small(_wheelNote, Yellow));
            buttons.Children.Add(Act(setup.Current == WheelSetup.Step.Buttons ? T("PULAR") : T("CONTINUAR"), WheelNext));
            buttons.Children.Add(Act(T("CANCELAR"), () => { StopWheelSetup(); _wheelNote = null; FillWheelBox(); }));
            box.Children.Add(buttons);
            return;
        }
        var has = _settings.WheelConfig.Length > 0;
        box.Children.Add(Small(_wheelNote ?? (!has
            ? T("Jogue com volante e pedais neste e nos outros ports, sem instalar mod. Conecte o volante e clique em CONFIGURAR VOLANTE. Em teste.")
            : _settings.WheelOn ? T("Volante ligado: ele entra no jogo como um controle. Se você usa o mod GTA6 Wheel, deixe só um dos dois ligado.")
                                : T("Volante configurado, mas desligado.")), _wheelNote is null ? null : Yellow));
        if (has) buttons.Children.Add(Act(_settings.WheelOn ? T("DESLIGAR VOLANTE") : T("LIGAR VOLANTE"), () => { _settings.WheelOn = !_settings.WheelOn; _wheelNote = null; _settings.Save(); FillWheelBox(); }));
        buttons.Children.Add(Act(has ? T("CONFIGURAR DE NOVO") : T("CONFIGURAR VOLANTE"), StartWheelSetup));
        box.Children.Add(buttons);
        if (!has || !_settings.WheelOn) return;
        var line = new WrapPanel();
        void Combo(string label, (int Value, string Text)[] values, int now, Action<int> set)
        {
            var c = new ComboBox { ItemsSource = values.Select(v => v.Text).ToList(), FontSize = 11, Width = 150, Margin = new Thickness(6, 0, 14, 0),
                                   SelectedIndex = Math.Max(0, Array.FindIndex(values, v => v.Value == now)) };
            c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) { set(values[c.SelectedIndex].Value); _settings.Save(); } };
            line.Children.Add(Small(T(label)));
            line.Children.Add(c);
        }
        Combo("Sensibilidade", [(100, T("Normal")), (150, "1,5×"), (200, "2×"), (300, "3×")], _settings.WheelSens, v => _settings.WheelSens = v);
        Combo("Força do volante", [(0, T("Desligada")), (30, T("Fraca")), (60, T("Média")), (100, T("Forte"))], _settings.WheelForce, v => _settings.WheelForce = v);
        box.Children.Add(line);
    }

    private static string WheelStepText(WheelSetup s) => s.Current switch
    {
        WheelSetup.Step.Rest => T("Pise uma vez em cada pedal e solte. Deixe o volante reto e clique em CONTINUAR."),
        WheelSetup.Step.Left => T("Gire o volante todo para a ESQUERDA e clique em CONTINUAR."),
        WheelSetup.Step.Right => T("Agora gire todo para a DIREITA e clique em CONTINUAR."),
        WheelSetup.Step.Gas => T("Pise no ACELERADOR até o fundo, solte e clique em CONTINUAR."),
        WheelSetup.Step.Brake => T("Pise no FREIO até o fundo, solte e clique em CONTINUAR."),
        WheelSetup.Step.Buttons when WheelSetup.ButtonList[s.ButtonIndex].Bits == 0 =>
            T("Aperte o botão que liga e desliga a direção. Ele serve para andar a pé sem os pedais mirarem e atirarem."),
        WheelSetup.Step.Buttons => F("Aperte no volante o botão que vai ser o {0}.", WheelSetup.ButtonList[s.ButtonIndex].Label),
        _ => "",
    };

    private async void StartWheelSetup()
    {
        _wheelNote = null;
        var found = await Task.Run(Wheel.Devices);
        if (found.Count == 0)
        {
            _wheelNote = T("Não achei nenhum volante. Conecte, espere o Windows reconhecer (o programa da marca ajuda) e tente de novo.");
            FillWheelBox();
            return;
        }
        StopWheelSetup();
        _wheelDevices = found;
        _wheelSetup = new WheelSetup();
        _wheelTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Background, (_, _) => WheelTick());
        _wheelTimer.Start();
        FillWheelBox();
    }

    private void WheelTick()
    {
        if (_wheelSetup is not { } s) return;
        if (!SettingsOverlay.IsVisible) { StopWheelSetup(); FillWheelBox(); return; }
        var now = new Dictionary<string, Wheel.State>();
        foreach (var d in _wheelDevices)
            if (Wheel.Read(d.Index) is { } state) now[d.Id] = state;
        var before = (s.Current, s.ButtonIndex);
        s.Feed(now);
        if (before != (s.Current, s.ButtonIndex)) WheelAdvanced();
    }

    private void WheelNext()
    {
        if (_wheelSetup is not { } s) return;
        _wheelNote = s.Next() ? null : T("Não vi nada mexer. Tente de novo, até o fim do curso.");
        WheelAdvanced();
    }

    private void WheelAdvanced()
    {
        if (_wheelSetup is { Current: WheelSetup.Step.Done } done)
        {
            _settings.WheelConfig = done.Result();
            _settings.WheelOn = true;
            _settings.Save();
            _wheelNote = null;
            StopWheelSetup();
        }
        FillWheelBox();
    }

    /// <summary>O carregador e a DLL do volante no lugar antes de abrir. Sem eles, o jogo abre sem o volante, com o motivo na nota.</summary>
    private async Task<string?> PrepareWheelAsync()
    {
        if (!WheelReady || !HasFolder) return null;
        var game = _settings.GamePath;
        try
        {
            if (!Wheel.Installed(PortKey, game))
            {
                SetBusy(T("Baixando o suporte a volante..."), false);
                _settings.ModMenuTag = await ModMenu.InstallAsync(_cfg, PortKey, game, null, _cts.Token, ModMenuEngine);
                _settings.Save();
            }
            if (Wheel.Installed(PortKey, game)) return Wheel.EnvValue(_settings.WheelConfig, _settings.WheelSens, _settings.WheelForce);
            _launchNote = T("O suporte a volante ainda não foi publicado: o jogo abriu sem ele.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _launchNote = F("O volante não entrou nesta partida: {0}", T(ex.Message));
        }
        return null;
    }
}
