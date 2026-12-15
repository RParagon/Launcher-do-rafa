using LauncherDoRafa;

/// <summary>RANKING > JOGADORES: a resposta do servidor (jogadores.py), o apelido limpo e as horas escritas.</summary>
static class PlayersRankTests
{
    public static void Run(Action<bool, string> check)
    {
        var b = PlayersRank.Parse("""
            {"dias":30,"jogadores":1873,"top":[
              {"posicao":1,"apelido":"NightRider","horas":41.5,"port":"vodka","port_nome":"VODKA","eu":false},
              {"posicao":2,"apelido":"Rafa","horas":0.5,"port_nome":"larp","eu":true},
              {"apelido":7,"horas":"x"}],
             "eu":{"horas":0.5,"posicao_geral":12,"posicao":2,"port_nome":"larp","apelido":"Rafa","mostrar":true,"oculto":false}}
            """);
        check(b is { Days: 30, Players: 1873 } && b.Top.Count == 3 && b.Top[0] == new PlayerRankRow(1, "NightRider", 41.5, "VODKA", false)
            && b.Top[1].Me && b.Top[2] is { Place: 3, Name: "", Hours: 0 }, "o top do servidor, com a linha da pessoa marcada (e campo errado não quebra)");
        check(b!.Me is { Hours: 0.5, PlaceAll: 12, Place: 2, Name: "Rafa", Shown: true, Hidden: false }, "a linha da própria pessoa");
        check(PlayersRank.Parse("""{"dias":7,"top":[],"jogadores":0,"eu":null}""") is { Me: null, Top.Count: 0 }, "sem PC: sem a linha da pessoa");
        check(PlayersRank.Parse("não é json") is null, "resposta quebrada: null (a página mostra o erro)");

        check(PlayersRank.Clean("  Rafa  <o~ melhor>\t ") == "Rafa o melhor" && PlayersRank.Clean(null) == ""
            && PlayersRank.Clean(new string('x', 50)).Length == PlayersRank.MaxName, "o apelido limpo como o servidor guarda");
        // HISTÓRICO > o perfil no ranking
        var (t1, l1) = PlayersRank.Profile(b.Me, b.Players, loading: false, failed: false);
        check(t1 == "Rafa" && l1.Contains(PlayersRank.Hours(0.5), StringComparison.Ordinal) && l1.Contains("#12", StringComparison.Ordinal) && l1.Contains("larp", StringComparison.Ordinal)
              && !l1.Contains(Tr.T("Aparecer no ranking"), StringComparison.Ordinal), "o perfil: o apelido, as horas, a posição entre os PCs e o port mais jogado");
        var (t2, l2) = PlayersRank.Profile(b.Me! with { Shown = false, Name = "" }, b.Players, false, false);
        check(t2 == Tr.T("Sem apelido") && l2.Contains(Tr.T("Aparecer no ranking"), StringComparison.Ordinal), "quem não aparece: o perfil diz como entrar na lista");
        check(PlayersRank.Profile(null, 0, false, false).Line.StartsWith(Tr.T("Nenhuma partida nos últimos 7 dias"), StringComparison.Ordinal)
              && PlayersRank.Profile(null, 0, true, false).Line == Tr.T("Carregando…") && PlayersRank.Profile(null, 0, false, true).Title == Tr.T("Seu perfil"),
              "o perfil sem partida, carregando e sem internet");
        check(PlayersRank.Initial(" rafa") == "R" && PlayersRank.Initial(null) == "?", "a letra do círculo do perfil");
        check(PlayersRank.Hours(0.5) == Tr.F("{0} min", 30) && PlayersRank.Hours(12.25).StartsWith("12", StringComparison.Ordinal), "as horas escritas");
    }
}
