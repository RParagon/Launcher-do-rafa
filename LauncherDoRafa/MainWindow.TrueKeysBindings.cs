using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherDoRafa;

/// <summary>
/// A tela TECLAS E MOUSE no modo truekeys: as ações principais em português, clique e aperte a tecla nova. Grava no
/// truekeys.ini da pasta do jogo (o truekeys relê em um segundo, até com o jogo aberto) e guarda as trocas no launcher,
/// que as põe de volta a cada JOGAR (o arquivo só aparece no primeiro JOGAR, e o instalador pode recriá-lo). Pedido de
/// 10/12: antes o MUDAR TECLAS só abria o arquivo de 500 linhas no Bloco de Notas.
/// </summary>
public partial class MainWindow
{
    private bool _tkMode;
    private Dictionary<string, string> _tkKeys = new();

    /// <summary>O truekeys está ligado e funciona neste port: as teclas são as dele.</summary>
    private bool TrueKeysKeysHere => _settings.TrueKeys.Length > 0 && TrueKeysHere;

    private string? TrueKeysIniText()
    {
        if (PreviewMode || !HasFolder) return null;
        try { return File.Exists(TrueKeysKeys.FilePath(_settings.GamePath)) ? File.ReadAllText(TrueKeysKeys.FilePath(_settings.GamePath)) : null; }
        catch (IOException) { return null; }
    }

    private void OpenTrueKeysBindings()
    {
        _tkMode = true;
        _capture = null;
        var text = TrueKeysIniText();
        _tkKeys = TrueKeysKeys.Current(text, _settings.TrueKeysKeys);
        BindingsIntro.Text = T("Teclas do truekeys, o mouse e teclado padrão do launcher. Clique numa tecla e aperte a nova (ou clique com o mouse). Vale na hora, até com o jogo aberto. Com um controle conectado no JOGAR, o jogo usa o controle.");
        BindingsMnkOff.IsVisible = false;
        BindingsPortBtn.IsVisible = false;
        BindingsFileBtn.IsVisible = true;
        BindingsResetBtn.IsVisible = true;
        BindingsResetBtn.Content = T("PADRÃO DO TRUEKEYS");
        ToolTip.SetTip(BindingsResetBtn, T("Volta as teclas e a sensibilidade para as que vêm com o truekeys"));
        SensitivityRow.IsVisible = true;
        SensitivityHint.Text = T("Quanto a câmera gira por movimento do mouse. Padrão: 1,0.");
        var sens = TrueKeysKeys.CurrentSensitivity(text, _settings.TrueKeysKeys);
        _bindsLoading = true;
        SensitivitySlider.Minimum = 0.2;
        SensitivitySlider.Maximum = 3;
        SensitivitySlider.SmallChange = 0.05;
        SensitivitySlider.LargeChange = 0.25;
        SensitivitySlider.Value = sens;
        _bindsLoading = false;
        SensitivityText.Text = sens.ToString("0.00", CultureInfo.InvariantCulture);
        BindingsNote.Foreground = Yellow;
        BindingsNote.Text = text is null && !PreviewMode ? T("O arquivo do truekeys aparece no primeiro JOGAR: o que mudar aqui já entra nele.") : "";
        BuildTrueKeysList();
        BindingsOverlay.IsVisible = true;
    }

    /// <summary>A tela volta ao jeito do Victory (as faixas do slider e os botões que o modo truekeys mudou).</summary>
    private void LeaveTrueKeysMode()
    {
        if (!_tkMode) return;
        _tkMode = false;
        _bindsLoading = true;
        SensitivitySlider.Minimum = 0.02;
        SensitivitySlider.Maximum = 0.5;
        SensitivitySlider.SmallChange = 0.005;
        SensitivitySlider.LargeChange = 0.025;
        _bindsLoading = false;
        SensitivityHint.Text = T("Quanto a câmera gira por movimento do mouse. Padrão: 0,135.");
        BindingsFileBtn.IsVisible = false;
        ToolTip.SetTip(BindingsResetBtn, T("Volta as teclas e a sensibilidade para as que vêm com o Victory"));
    }

    private void BuildTrueKeysList()
    {
        BindingsList.Children.Clear();
        string? group = null;
        foreach (var a in TrueKeysKeys.Actions)
        {
            if (a.Group != group)
            {
                group = a.Group;
                BindingsList.Children.Add(new TextBlock
                {
                    Text = T(group).ToUpper(Tr.Culture), FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 2,
                    Foreground = new SolidColorBrush(Color.Parse("#FF7AA2")), Margin = new Thickness(0, 8, 0, 2)
                });
            }
            var waiting = _capture is { } c && c.Action == a.Id;
            var key = _tkKeys[a.Id];
            var chip = new Button
            {
                Content = waiting ? T("aperte uma tecla…") : TrueKeysKeys.Display(key),
                MinWidth = 64, FontSize = 12, Padding = new Thickness(12, 6), HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            chip.Classes.Add("ghost");
            if (waiting) { chip.Background = new SolidColorBrush(Color.Parse("#55FF2A6D")); chip.BorderBrush = Pink; }
            else if (!key.Equals(a.Default, StringComparison.OrdinalIgnoreCase)) chip.BorderBrush = new SolidColorBrush(Color.Parse("#99FFD166"));
            ToolTip.SetTip(chip, waiting ? T("Aperte uma tecla ou clique com o mouse")
                : F("Padrão: {0} · clique para trocar", TrueKeysKeys.Display(a.Default)));
            var id = a.Id;
            chip.Click += (_, _) =>
            {
                _capture = (id, 0);
                BindingsNote.Foreground = Yellow;
                BindingsNote.Text = T("Aperte a tecla (ou clique com o mouse) para esse botão.");
                BuildTrueKeysList();
            };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            row.Children.Add(new TextBlock { Text = T(a.Label), FontSize = 13, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(chip, 1);
            row.Children.Add(chip);
            BindingsList.Children.Add(row);
        }
    }

    /// <summary>A pé e armas valem juntos; veículo, à parte; o geral vale nos dois.</summary>
    private static bool SameMoment(TrueKeysAction a, TrueKeysAction b)
    {
        static bool Car(TrueKeysAction x) => x.Group == "Veículo";
        return a.Group == "Geral" || b.Group == "Geral" || Car(a) == Car(b);
    }

    private void SetTrueKeysCaptured(string key)
    {
        var id = _capture!.Value.Action;
        _capture = null;
        var action = TrueKeysKeys.Actions.First(a => a.Id == id);
        _tkKeys[id] = key;
        _settings.TrueKeysKeys[id] = key;
        var others = TrueKeysKeys.Actions.Where(a => a.Id != id && SameMoment(a, action)
            && _tkKeys[a.Id].Equals(key, StringComparison.OrdinalIgnoreCase)).Select(a => T(a.Label)).ToList();
        SaveTrueKeys(others.Count > 0 ? F("Salvo. Atenção: {0} também está em {1}.", TrueKeysKeys.Display(key), string.Join(", ", others)) : null);
        BuildTrueKeysList();
    }

    private void SaveTrueKeys(string? warning)
    {
        try
        {
            _settings.Save();
            var inGame = !PreviewMode && HasFolder && File.Exists(TrueKeysKeys.FilePath(_settings.GamePath));
            if (inGame) TrueKeysKeys.ApplyToGame(_settings.GamePath, _settings.TrueKeysKeys);
            BindingsNote.Foreground = warning is null ? Green : Yellow;
            BindingsNote.Text = warning ?? (inGame ? T("✓ Salvo. Já vale, até com o jogo aberto.") : T("✓ Salvo. Vale no próximo JOGAR."));
        }
        catch (Exception ex)
        {
            BindingsNote.Foreground = Red;
            BindingsNote.Text = F("Não deu para salvar: {0}", ex.Message);
        }
    }

    private void OnTrueKeysSensitivityChanged(double value)
    {
        SensitivityText.Text = value.ToString("0.00", CultureInfo.InvariantCulture);
        if (_bindsLoading || !BindingsOverlay.IsVisible) return;
        _settings.TrueKeysKeys[TrueKeysKeys.Sensitivity] = value.ToString("0.00", CultureInfo.InvariantCulture);
        SaveTrueKeys(null);
    }

    private void ResetTrueKeys()
    {
        try
        {
            // o arquivo volta ao padrão nas linhas que o launcher mexe; o resto (o que a pessoa editou à mão) fica
            var defaults = TrueKeysKeys.Actions.ToDictionary(a => a.Id, a => a.Default);
            defaults[TrueKeysKeys.Sensitivity] = TrueKeysKeys.DefaultSensitivity.ToString(CultureInfo.InvariantCulture);
            if (!PreviewMode && HasFolder) TrueKeysKeys.ApplyToGame(_settings.GamePath, defaults);
            _settings.TrueKeysKeys.Clear();
            _settings.Save();
            OpenTrueKeysBindings();
            BindingsNote.Foreground = Green;
            BindingsNote.Text = T("Teclas de volta ao padrão do truekeys.");
        }
        catch (Exception ex)
        {
            BindingsNote.Foreground = Red;
            BindingsNote.Text = F("Não deu para restaurar: {0}", ex.Message);
        }
    }
}
