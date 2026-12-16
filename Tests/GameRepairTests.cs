using LauncherDoRafa;

/// <summary>O CORRIGIR dos arquivos do jogo: só troca pelo arquivo publicado no painel com a SHA-256 exata da versão 1.0.2.1.</summary>
static class GameRepairTests
{
    public static void Run(Action<bool, string> check)
    {
        var bvh = GameHashCheck.Files.First(f => f.Name == "XboxBvhBuilder.dll");
        var exe = GameHashCheck.Files.First(f => f.Name == "game_scarlett_master.exe");
        var saved = ServerExtras.Last;
        try
        {
            ServerExtras.Last = null;
            check(!GameRepair.CanRepair(["XboxBvhBuilder.dll"]), "repair: nothing to offer before the panel list arrives");
            var k0 = ErrorReports.Classify(@"Error: preparing C:\GTA6\GTA6\data\xboxbvhbuilder.dll" + "\n\nCaused by:\n    malformed image: Could not read file magic", null);
            check(k0?.Fix == FixAction.CheckGameFiles, "repair: without the file on the panel, the old button stays (check the files)");

            ServerExtras.Last =
            [
                new("XboxBvhBuilder.dll", bvh.Size, bvh.Sha256.ToLowerInvariant()),
                new("Bink2Scarlett.dll", 255488, new string('0', 64)), // outra versão: não serve para corrigir
                new(exe.Name, exe.Size, exe.Sha256.ToLowerInvariant()),
            ];
            var have = GameRepair.Available(ServerExtras.Last);
            check(have.ContainsKey("xboxbvhbuilder.dll"), "repair: a published file with the reference SHA-256 is offered (any case)");
            check(!have.ContainsKey("Bink2Scarlett.dll"), "repair: a published file with another SHA-256 is never used");
            check(!have.ContainsKey(exe.Name), "repair: the game .exe is never swapped (another version is the player's choice)");

            // o report #188: "preparing C:\GTA6\GTA6\data\xboxbvhbuilder.dll ... malformed image: Could not read file magic"
            var k = ErrorReports.Classify(@"Error: preparing C:\GTA6\GTA6\data\xboxbvhbuilder.dll" + "\n\nCaused by:\n    malformed image: Could not read file magic", null);
            check(k?.Fix == FixAction.RepairGameFiles && k.Advice.Contains("xboxbvhbuilder.dll"), "repair: the broken DLL error gets the CORRIGIR button");
            var k2 = ErrorReports.Classify("the title's own DLLs are missing", null);
            check(k2?.Fix == FixAction.RepairGameFiles, "repair: missing game DLLs get the CORRIGIR button");

            var dir = Path.Combine(Path.GetTempPath(), "ldr-repair-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllBytes(Path.Combine(dir, "XBOXBVHBUILDER.DLL"), [0, 0]);
                check(Path.GetFileName(GameRepair.Target(dir, "XboxBvhBuilder.dll")) == "XBOXBVHBUILDER.DLL", "repair: the existing file is overwritten, whatever its case");
                check(GameRepair.Target(dir, "libHttpClient.GDK.dll") == Path.Combine(dir, "libHttpClient.GDK.dll"), "repair: a missing file goes in the game folder");
            }
            finally { Directory.Delete(dir, true); }
        }
        finally { ServerExtras.Last = saved; }

        // a pasta Extras do launcher: só os da raiz com a SHA-256 de referência (o loader do truekeys, 2,6 MB, não serve)
        var cfgKnown = GameHashCheck.Files.First(f => f.Name == "MicrosoftGame.Config");
        var good = new byte[] { 1, 2, 3 };
        var fake = GameRepair.FromEmbedded([
            ("XboxBvhBuilder.dll", () => new MemoryStream([0, 0])),                 // outra soma: fica de fora
            ("sub/Bink2Scarlett.dll", () => new MemoryStream(good)),                // fora da raiz: fica de fora
            ("game_scarlett_master.exe", () => new MemoryStream(good)),             // o .exe nunca
        ]);
        check(fake.Count == 0, "repair: embedded files with another SHA-256, in a subfolder or the .exe are not used");
        var savedEmb = GameRepair.Embedded;
        try
        {
            GameRepair.Embedded = new(StringComparer.OrdinalIgnoreCase) { [cfgKnown.Name] = () => new MemoryStream(good) };
            ServerExtras.Last = null;
            check(GameRepair.CanRepair(["microsoftgame.config"]), "repair: a file inside the launcher (Extras) is offered without the panel");
            var k = ErrorReports.Classify("malformed image: Could not read file magic", null);
            check(k?.Fix == FixAction.RepairGameFiles, "repair: with files inside the launcher, the broken-file error gets CORRIGIR");
        }
        finally { GameRepair.Embedded = savedEmb; ServerExtras.Last = saved; }
    }
}
