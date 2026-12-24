namespace LauncherDoRafa;

/// <summary>O Darner que roda o jogo como programa do Windows (v2026.12.23.01 em diante): quando usar, o preparo e o instalar. Veja Darner.</summary>
public partial class MainWindow
{
    /// <summary>Esta partida abre (ou abriu) do jeito nativo.</summary>
    private bool _darnerNative;
    /// <summary>A janela de preparo do Darner apareceu nesta partida.</summary>
    private bool _darnerPrepShown;
    /// <summary>A janela de preparo está na tela agora.</summary>
    private bool _darnerPrepNow;

    private const string DarnerPrepHelp = "Esta versão do Darner prepara tudo sozinha no JOGAR, numa janela dela: a primeira vez demora (uns 10 minutos ou mais) e as próximas abrem direto. Pode parar no meio: ela segue de onde parou.";

    /// <summary>
    /// O próximo JOGAR abre do jeito nativo? O mod menu, os mods da página MODS, o volante e o truekeys "sempre" ainda não
    /// entram nele: com um desses, vai pelo clássico.
    /// </summary>
    private bool DarnerNativeFor(bool withMods)
    {
        if (!IsDarner || !HasFolder || !Darner.HasNative(Installed?.Tag)) return false;
        return Darner.UseNative(Installed?.Tag, File.Exists(System.IO.Path.Combine(_settings.GamePath, Darner.GameExe)),
            withMods, Darner.HasMods(), WheelReady, _settings.TrueKeys == TrueKeys.Always && TrueKeysHere,
            Darner.PickedClassic(ParseExtraEnv(Darner.Key, ExtraEnvText(Darner.Key)).Ok.GetValueOrDefault("DARNER_ENGINE"),
                Darner.MenuValues().GetValueOrDefault("engine")));
    }

    /// <summary>A cada volta do vigia do jogo: a janela de preparo está aberta? Enquanto estiver, a partida não começou.</summary>
    private bool DarnerPreparing()
    {
        if (!_darnerNative || !IsDarner) return false;
        if (GameSplash.HasWindowOfClass(Darner.PrepareWindowClass))
        {
            _darnerPrepShown = _gameGap = true;
            _gameGoneSince = null;
            if (_launching || _darnerPrepNow) return true;
            _darnerPrepNow = true;
            SetGameRunning(T("O Darner está preparando o jogo na janela dele. A primeira vez demora (uns 10 minutos ou mais): deixe aberta, o jogo abre sozinho no fim."));
            return true;
        }
        if (_darnerPrepNow) { _darnerPrepNow = false; SetGameRunning(); }
        return false;
    }

    /// <summary>Instala o Darner; antes, para o preparo que segue por trás depois do jogo (ele prende o darner.exe).</summary>
    private async Task<string> InstallDarnerAsync(ReleaseInfo rel, string game, IProgress<(long done, long total)>? progress, CancellationToken ct)
    {
        if (!await Darner.StopBackgroundAsync(game, ct))
            throw new InvalidOperationException(T("O Darner ainda está terminando os shaders por trás. Espere uns minutos e tente de novo."));
        return await _darner.InstallAsync(rel, game, progress, ct);
    }
}
