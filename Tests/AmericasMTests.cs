using LauncherDoRafa;

/// <summary>A aba AMERICASM do Multiplayer: a leitura da lista pública, o link de entrar e o programa registrado.</summary>
static class AmericasMTests
{
    const string Id = "cta:c489a4bb8439d697fb90a48f0c5f634e";

    public static void Run(Action<bool, string> check)
    {
        var list = AmericasM.Parse($$"""
            [
              {"server_id":"cta:5b93045dfc3199275f5e966fea8e69ac","name":"Quiet","players":0,"max_players":64,"server_version":null},
              {"server_id":"{{Id}}","name":" Busy\nRP ","description":"a\u0007b","tags":["rp",3,""],"players":6,"max_players":6,"server_version":"6.5.1","whitelisted":true},
              {"server_id":"cta:1234","name":"Short id","players":9},
              {"server_id":"cta:0b93045dfc3199275f5e966fea8e69ac","name":"  "},
              {"name":"No id"},
              7
            ]
            """);
        check(list.Count == 2 && list[0].Name == "Busy RP" && list[1].Name == "Quiet", "americasm: servers that cannot be joined are dropped, most players first");
        check(list[0] is { Full: true, Whitelist: true, Version: "6.5.1", Description: "a b", Tags: ["rp"] }, "americasm: fields of a server");
        check(list[1] is { Full: false, Whitelist: false, Version: "" }, "americasm: missing fields are empty");
        check(AmericasM.Parse("{}").Count == 0, "americasm: an odd answer is an empty list");

        check(AmericasM.JoinLink(Id) == "americasm://connect/" + Id, "americasm: join link");
        foreach (var bad in new[] { "", "cta:", "127.0.0.1:30120", Id.ToUpperInvariant(), Id + " --hub", Id + "\n" })
        {
            var refused = false;
            try { AmericasM.JoinLink(bad); } catch (ArgumentException) { refused = true; }
            check(refused, $"americasm: only a server id is ever opened ({bad.Trim()})");
        }

        check(AmericasM.ProgramOf("\"C:\\Games\\AmericasM.exe\" --connect-uri \"%1\"") == "C:\\Games\\AmericasM.exe", "americasm: program of the registered command");
        check(AmericasM.ProgramOf("AmericasM.exe %1") is null && AmericasM.ProgramOf(null) is null, "americasm: other commands are not read");
    }
}
