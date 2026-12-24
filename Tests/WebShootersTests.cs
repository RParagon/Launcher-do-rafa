using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using LauncherDoRafa;

/// <summary>O WebShooters (Homem-Aranha): os arquivos do jogo mudam, os originais ficam guardados e voltam ao remover.</summary>
static class WebShootersTests
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        var (size, patcher) = (WebShooters.AnimSize, WebShooters.Patcher);
        try
        {
            var game = Path.Combine(root, "game");
            void Put(string rel, string text) { var p = Path.Combine(game, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, text); }
            string Read(string rel) => File.ReadAllText(Path.Combine(game, rel));
            bool Has(string rel) => File.Exists(Path.Combine(game, rel));
            const string anim = "9FPR-animacoes-originais", levels = "9FPR....modelo-original....fim";
            Put("anim.rpf", anim); Put("levels.rpf", levels); Put("game_scarlett_master.exe", "x");
            WebShooters.AnimSize = anim.Length;
            var ran = 0;
            WebShooters.Patcher = async (_, from, mods, output, _, _) =>
            {
                ran++;
                await File.WriteAllTextAsync(output, File.ReadAllText(from) + "+" + string.Join(",", Directory.GetFiles(mods, "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order(StringComparer.Ordinal)));
            };
            string Zip(string name, string old, string now)
            {
                var path = Path.Combine(root, name);
                using var z = ZipFile.Open(path, ZipArchiveMode.Create);
                void Add(string n, byte[] b) { using var s = z.CreateEntry("WebShooters-GTA6/" + n).Open(); s.Write(b); }
                Add("Patcher/openrage-cli.exe", [1]);
                Add("Dances/webs/anim/teia", [2]);
                Add("Webs/web_swing.luau", "s"u8.ToArray());
                Add("Webs/webswing/shoot.wav", "w"u8.ToArray());
                Add("VISE/vise_core.dll", [9]);
                using var ms = new MemoryStream();
                using var w = new BinaryWriter(ms);
                w.Write("LCP1"u8); w.Write(1u); w.Write((ushort)10); w.Write("levels.rpf"u8); w.Write(8UL); w.Write((uint)now.Length);
                w.Write(SHA256.HashData(Encoding.ASCII.GetBytes(old))); w.Write(SHA256.HashData(Encoding.ASCII.GetBytes(now))); w.Write(Encoding.ASCII.GetBytes(now));
                w.Flush();
                Add("Webs/web.patch", ms.ToArray());
                return path;
            }
            var good = Zip("web.zip", "modelo-original", "modelo-de-teias");

            await WebShooters.ApplyAsync(good, game, "sha1", default);
            check(Read("anim.rpf") == anim + "+teia" && Read("anim.rpf.orig") == anim && Read("levels.rpf") == "9FPR....modelo-de-teias....fim" && Has("web_shooters.undo"),
                "WebShooters: animations and webs go in, the originals are kept");
            check(WebShooters.Applied(game, "sha1") && !WebShooters.Applied(game, "sha2") && !Directory.Exists(Path.Combine(game, ".ldr-webshooters")) && !Has("anim.rpf.new"), "WebShooters: marked, with no leftovers");
            await WebShooters.ApplyAsync(good, game, "sha1", default);
            check(ran == 1, "WebShooters: the same version is not built twice");
            await WebShooters.ApplyAsync(good, game, "sha2", default);
            check(ran == 2 && Read("anim.rpf") == anim + "+teia" && Read("anim.rpf.orig") == anim, "WebShooters: an update starts from the original again");
            WebShooters.Restore(game);
            check(Read("anim.rpf") == anim && Read("levels.rpf") == levels && Directory.GetFileSystemEntries(game).Length == 3, "WebShooters: removing puts the game back byte by byte");
            WebShooters.Restore(game);
            check(Read("anim.rpf") == anim, "WebShooters: removing twice is harmless");

            // o levels.rpf de outra versão: nada fica mudado, nem o anim.rpf, que já tinha entrado
            await Throws(() => WebShooters.ApplyAsync(Zip("outro.zip", "modelo-diferente", "modelo-de-teias!"), game, "sha3", default), check, "WebShooters: another levels.rpf is refused");
            check(Read("anim.rpf") == anim && Read("levels.rpf") == levels && Directory.GetFileSystemEntries(game).Length == 3, "WebShooters: ...and the game files are back");
            // o programa do autor falhou, ou fez um arquivo cortado
            WebShooters.Patcher = (_, _, _, output, _, _) => File.WriteAllTextAsync(output, "9FPR");
            await Throws(() => WebShooters.ApplyAsync(good, game, "sha4", default), check, "WebShooters: a truncated anim.rpf never replaces the good one");
            WebShooters.Patcher = (_, _, _, _, _, _) => throw new IOException("x");
            await Throws(() => WebShooters.ApplyAsync(good, game, "sha4", default), check, "WebShooters: the patcher failing is an error");
            check(Read("anim.rpf") == anim && Directory.GetFileSystemEntries(game).Length == 3, "WebShooters: ...with the game untouched");
            // outro tamanho, ou o jogo aberto
            Put("anim.rpf", anim + "x");
            check(WebShooters.Refusal(game) is not null, "WebShooters: another anim.rpf is refused before downloading");
            Put("anim.rpf", anim);
            using (File.Open(Path.Combine(game, "levels.rpf"), FileMode.Open, FileAccess.Read, FileShare.Read))
                check(WebShooters.Refusal(game) is not null, "WebShooters: game files in use are refused");
            check(WebShooters.Refusal(game) is null, "WebShooters: free again");

            // a roda de danças do mesmo autor fica
            WebShooters.Patcher = async (_, from, mods, output, _, _) => await File.WriteAllTextAsync(output, File.ReadAllText(from) + "+" + Directory.GetFiles(mods, "*", SearchOption.AllDirectories).Length);
            Put("fortnite_mods/emotes/anim/danca", "d");
            await WebShooters.ApplyAsync(good, game, "sha5", default);
            check(Read("anim.rpf") == anim + "+2", "WebShooters: together with the emote wheel");
            WebShooters.Restore(game);
            check(Has("anim.rpf.orig") && Has("fortnite_mods/emotes/anim/danca") && Read("levels.rpf") == levels, "WebShooters: removing leaves the emote wheel working");
            Directory.Delete(Path.Combine(game, "fortnite_mods"), true); File.Delete(Path.Combine(game, "anim.rpf")); File.Move(Path.Combine(game, "anim.rpf.orig"), Path.Combine(game, "anim.rpf"));

            // na página MODS: em dois ports, o jogo só volta ao original no último
            Put(Larp.Of(Larp.Key).Folder + "/Larp/bin/larp.exe", "x");
            Put("donnie-alpha/bin/donnie-alpha.exe", "x");
            var mod = ExtraMods.All.Single(m => m.Id == WebShooters.ModId);
            var vise = ExtraMods.All.Single(m => m.Id == "vise");
            var a = ExtraMods.FoldersOf(Larp.Key, game)!;
            var b = ExtraMods.FoldersOf(Larp.AlphaKey, game)!;
            var viseZip = Path.Combine(root, "vise.zip");
            using (var z = ZipFile.Open(viseZip, ZipArchiveMode.Create))
                foreach (var n in new[] { "xinput1_4.dll", "vise_core.dll", "ViceHook.dll", "vise.ini", "plugins/vise-menu.asi", "plugins/locales/pt-BR.json" })
                    using (var w = new StreamWriter(z.CreateEntry("VISE/" + n).Open())) w.Write(n);
            await WebShooters.ApplyAsync(good, game, "sha6", default);
            foreach (var (port, f) in new[] { (Larp.Key, a), (Larp.AlphaKey, b) })
            {
                ExtraMods.Install(vise, port, f, viseZip, "v0.9.10");
                ExtraMods.Install(mod, port, f, good, "1.0.5");
            }
            check(File.Exists(Path.Combine(a.Bin, "scripts", "web_swing.luau")) && File.Exists(Path.Combine(a.Bin, "scripts", "webswing", "shoot.wav")) && File.ReadAllText(Path.Combine(a.Bin, "vise_core.dll")) == "vise_core.dll",
                "WebShooters: only the script and its folder go to the port, never the VISE inside the zip");
            check(File.ReadAllText(Path.Combine(a.Bin, "ViceHook.ini")).Contains("reload_key=145") && File.Exists(Path.Combine(a.Bin, "ViceHook.dll")) && File.Exists(Path.Combine(a.Bin, "plugins", "locales", "pt-BR.json")),
                "VISE: the ViceHook bridge, its .ini and the menu languages");
            ExtraMods.Remove(mod, a);
            check(Has("anim.rpf.orig") && WebShooters.Applied(game, "sha6"), "WebShooters: still on another port, the game files stay");
            ExtraMods.Remove(mod, b);
            check(!Has("anim.rpf.orig") && Read("anim.rpf") == anim && Read("levels.rpf") == levels, "WebShooters: removed from the last port, the game is back");
            // um plugin que chama o ViceHook.dll, com um VISE de antes
            File.Delete(Path.Combine(a.Bin, "ViceHook.dll"));
            var outfits = Path.Combine(root, "outfits.zip");
            using (var z = ZipFile.Open(outfits, ZipArchiveMode.Create)) using (var w = new StreamWriter(z.CreateEntry("M/plugins/saved_outfits.asi").Open())) w.Write("x");
            await Throws(() => { ExtraMods.Install(ExtraMods.All.Single(m => m.Id == "saved-outfits"), Larp.Key, a, outfits, "v1"); return Task.CompletedTask; }, check, "A plugin that needs ViceHook.dll asks for a newer VISE");
        }
        finally { (WebShooters.AnimSize, WebShooters.Patcher) = (size, patcher); }
    }

    private static async Task Throws(Func<Task> act, Action<bool, string> check, string message)
    {
        var threw = false;
        try { await act(); } catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException) { threw = true; }
        check(threw, message);
    }
}
