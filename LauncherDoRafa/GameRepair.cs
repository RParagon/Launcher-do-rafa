namespace LauncherDoRafa;

/// <summary>
/// O CORRIGIR dos arquivos do jogo: as DLLs da raiz do dump (XboxBvhBuilder.dll, libHttpClient.GDK.dll, Bink2Scarlett.dll,
/// amd_fidelityfx_loader_xbox.dll...) e o MicrosoftGame.Config chegam cortados, zerados pelo antivírus ou faltando, e
/// nenhum port abre assim ("malformed image: Could not read file magic", reports #127, #129, #131, #181, #186, #188).
///
/// O painel publica esses arquivos nos EXTRAS (ServerExtras): a pasta do jogo que não tem um deles já recebe sozinha. Um
/// que está lá, mas estragado, o launcher não troca sozinho (pode ser de propósito); com o erro na tela aparece o botão
/// CORRIGIR, que troca só os arquivos que não batem com a versão 1.0.2.1 (GameHashCheck), e só por um publicado cuja
/// SHA-256 é exatamente a da lista de referência: nada que não seja o arquivo certo do jogo entra na pasta.
/// </summary>
public static class GameRepair
{
    private const string Exe = "game_scarlett_master.exe";

    /// <summary>Os nomes que o painel tem na versão certa (nome → a entrada publicada).</summary>
    public static Dictionary<string, ServerExtras.Entry> Available(IReadOnlyList<ServerExtras.Entry>? published)
    {
        var map = new Dictionary<string, ServerExtras.Entry>(StringComparer.OrdinalIgnoreCase);
        if (published is null) return map;
        foreach (var k in GameHashCheck.Files.Where(k => k.Name != Exe))
            if (published.FirstOrDefault(e => e.Path.Equals(k.Name, StringComparison.OrdinalIgnoreCase)
                                              && e.Sha256.Equals(k.Sha256, StringComparison.OrdinalIgnoreCase)) is { } e)
                map[k.Name] = e;
        return map;
    }

    /// <summary>Dá para corrigir algum destes arquivos pelo painel (a lista que já chegou nesta abertura)?</summary>
    public static bool CanRepair(IEnumerable<string> names)
    {
        var have = Available(ServerExtras.Last);
        return names.Any(have.ContainsKey);
    }

    /// <summary>Dá para corrigir algum arquivo do jogo pelo painel (sem saber qual)?</summary>
    public static bool CanRepairAny() => Available(ServerExtras.Last).Count > 0;

    /// <summary>Onde o arquivo vai: o que já está na pasta (o nome pode vir com outra caixa) ou um novo.</summary>
    public static string Target(string gameDir, string name)
    {
        // com o truekeys no lugar, a DLL do jogo é a guardada ao lado (a do nome original é a do truekeys)
        if (name.Equals(TrueKeys.Loader, StringComparison.OrdinalIgnoreCase) && TrueKeys.InGame(gameDir))
            name = TrueKeys.Original;
        var existing = Directory.EnumerateFiles(gameDir).FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
        return existing ?? Path.Combine(gameDir, name);
    }

    public sealed record Outcome(List<string> Fixed, List<string> NotFixable, bool Offline);

    /// <summary>
    /// Confere a pasta do jogo e troca o que falta ou não bate pelo publicado no painel. NotFixable: o que está errado e o
    /// painel não tem (o .exe de outra versão, um arquivo que ainda não subiram).
    /// </summary>
    public static async Task<Outcome> RepairAsync(Config cfg, string gameDir, CancellationToken ct)
    {
        var published = ServerExtras.Last;
        var offline = false;
        try { published = await ServerExtras.FetchAsync(cfg, ct) ?? published; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { offline = true; }
        catch (HttpRequestException) { offline = true; }
        var have = Available(published);

        var check = GameHashCheck.Check(gameDir) ?? new GameHashCheck.Result([], []);
        // o .exe fica de fora: diferente é outra versão do jogo (decisão da pessoa), e sem ele nem é a pasta do jogo
        var wrong = check.Missing.Concat(check.Different).Where(n => !n.Equals(Exe, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var fixedList = new List<string>();
        var notFixable = new List<string>();
        foreach (var name in wrong)
        {
            if (!have.TryGetValue(name, out var entry)) { notFixable.Add(name); continue; }
            var target = Target(gameDir, name);
            await ServerExtras.DownloadAsync(cfg, entry, target, ct);
            fixedList.Add(name);
        }
        return new Outcome(fixedList, notFixable, offline && published is null);
    }
}
