using System.IO.Compression;
using LauncherDoRafa;

/// <summary>JOGADORES (página dos saves): cada pessoa com o save dela, trocar sem misturar nem perder nada.</summary>
static class PlayersTests
{
    public static void Run(string root, Action<bool, string> check)
    {
        var src = Path.Combine(root, "data", "7952987A");
        var dest = Path.Combine(root, "backups");
        void Put(string rel, string text) { var f = Path.Combine(src, rel); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, text); }
        string? Get(string rel) => File.Exists(Path.Combine(src, rel)) ? File.ReadAllText(Path.Combine(src, rel)) : null;
        string[] Names() => SavePlayers.List(dest, "larp").Select(p => p.Name).ToArray();

        check(SavePlayers.Clean("  Rafa: o <melhor>?  ") == "Rafa o melhor" && SavePlayers.Clean("../..") == "" && SavePlayers.Clean("con") == "" && SavePlayers.Clean(null) == ""
            && SavePlayers.Clean(new string('a', 40)).Length == SavePlayers.MaxName, "o nome vira nome de arquivo seguro");

        Put("saves/SARC0001/save.bin", "rafa 70%");
        Put("saves/SettingsProfileSettings~1/cfg.bin", "brilho");
        Put("storage/x.bin", "storage");
        SavePlayers.Store("Rafa", src, dest, "larp");
        check(Names().SequenceEqual(["Rafa"]) && SaveBackups.List(dest).Count == 0 && !Directory.Exists(Path.Combine(SavePlayers.DirOf(dest, "larp"), ".novo")),
            "ESTE SAVE É DELE: um zip só do jogador, fora da lista de backups");
        check(SavePlayers.List(dest, "amd").Count == 0, "cada port com os jogadores dele");

        // jogador novo: começa do zero, as configurações do jogo ficam, o save do Rafa vai para o zip dele
        Put("saves/SARC0001/save.bin", "rafa 72%");
        SavePlayers.Switch("Irmão", "Rafa", src, dest, "larp");
        check(Get("saves/SARC0001/save.bin") is null && Get("saves/SettingsProfileSettings~1/cfg.bin") == "brilho" && Get("storage/x.bin") == "storage",
            "jogador novo começa sem save, com as configurações do jogo");
        check(Names().SequenceEqual(["Irmão", "Rafa"]) && SaveBackups.List(dest).Count == 0, "o novo já aparece na lista, e não sobra backup avulso");

        Put("saves/SARC0002/save.bin", "irmao 4%");
        SavePlayers.Switch("Rafa", "Irmão", src, dest, "larp");
        check(Get("saves/SARC0001/save.bin") == "rafa 72%" && Get("saves/SARC0002/save.bin") is null, "voltar para o Rafa: o save dele como estava ao sair, sem o do irmão");
        SavePlayers.Switch("Irmão", "Rafa", src, dest, "larp");
        check(Get("saves/SARC0002/save.bin") == "irmao 4%" && Get("saves/SARC0001/save.bin") is null, "e o do irmão também volta inteiro");

        // ninguém marcado: o save atual vira um backup comum antes da troca
        SavePlayers.Switch("Rafa", null, src, dest, "larp");
        var safety = SaveBackups.List(dest);
        check(safety.Count == 1 && safety[0].Name.StartsWith("antes de trocar de jogador") && Get("saves/SARC0001/save.bin") == "rafa 72%", "sem ninguém marcado, o save atual é guardado em BACKUPS");
        using (var z = ZipFile.OpenRead(safety[0].Path)) check(z.Entries.Any(e => e.FullName == "saves/SARC0002/save.bin"), "e o backup tem o save que estava");

        // jogador que entrou e não salvou nada: trocar para ele de novo continua sendo "do zero", sem apagar storage nem configurações
        SavePlayers.Switch("Visita", "Rafa", src, dest, "larp");
        SavePlayers.Switch("Rafa", "Visita", src, dest, "larp");
        SavePlayers.Switch("Visita", "Rafa", src, dest, "larp");
        check(Get("saves/SARC0001/save.bin") is null && Get("storage/x.bin") == "storage" && Get("saves/SettingsProfileSettings~1/cfg.bin") == "brilho", "zip vazio = do zero, sem apagar o resto");
        SavePlayers.Switch("Rafa", "Visita", src, dest, "larp");

        // tirar da lista não apaga o save
        var moved = SavePlayers.Remove("Irmão", dest, "larp");
        check(moved is not null && File.Exists(moved) && Path.GetFileName(moved).StartsWith("jogador Irmão ") && !Names().Contains("Irmão") && SavePlayers.Remove("Ninguém", dest, "larp") is null,
            "tirar da lista: o save vira um backup comum");
        check(Get("saves/SARC0001/save.bin") == "rafa 72%", "e o save de quem está jogando não é mexido");

        // pasta escolhida à mão (sem o formato do Victory): a pasta inteira é a do jogador
        var other = Path.Combine(root, "solto");
        Directory.CreateDirectory(other); File.WriteAllText(Path.Combine(other, "a.sav"), "A");
        SavePlayers.Store("A", other, dest, "darner");
        SavePlayers.Switch("B", "A", other, dest, "darner");
        check(Directory.GetFileSystemEntries(other).Length == 0, "pasta solta: o jogador novo começa com ela vazia");
        File.WriteAllText(Path.Combine(other, "b.sav"), "B");
        SavePlayers.Switch("A", "B", other, dest, "darner");
        check(File.ReadAllText(Path.Combine(other, "a.sav")) == "A" && !File.Exists(Path.Combine(other, "b.sav")), "pasta solta: troca inteira");

        var threw = false;
        try { SavePlayers.Store("///", src, dest, "larp"); } catch (InvalidOperationException) { threw = true; }
        check(threw, "nome que não serve é recusado");
    }
}
