using System.Text.Json.Nodes;
using LauncherDoRafa;

/// <summary>A ponte para o Xbox Save Sync, na página SAVES: a pasta que ele quer e o settings.json dele.</summary>
static class XboxSaveSyncTests
{
    public static void Run(Action<bool, string> check)
    {
        var data = Path.Combine(Path.GetTempPath(), "ldr-xbox", "data");
        var title = Path.Combine(data, "7952987A");
        check(XboxSaveSync.DataDirOf(title) == data && XboxSaveSync.DataDirOf(title + Path.DirectorySeparatorChar) == data
              && XboxSaveSync.DataDirOf(Path.Combine(data, "7952987a")) == data, "xbox sync: the folder above 7952987A, whatever the case or the trailing slash");
        check(XboxSaveSync.DataDirOf(data) is null && XboxSaveSync.DataDirOf(Path.Combine(title, "saves")) is null && XboxSaveSync.DataDirOf(null) is null && XboxSaveSync.DataDirOf(" ") is null,
            "xbox sync: any other folder is refused");

        var fresh = JsonNode.Parse(XboxSaveSync.MergeSettings(null, data, "bin/donnie-alpha.exe"))!.AsObject();
        check(fresh["DataDir"]!.GetValue<string>() == data && fresh["GameProcess"]!.GetValue<string>() == "donnie-alpha" && !fresh.ContainsKey("TestingMode"),
            "xbox sync: a new settings file has the folder and the port's program, and testing mode is left to the app (on by default)");

        var kept = JsonNode.Parse(XboxSaveSync.MergeSettings("""{"DataDir":"C:\\velha","TestingMode":false,"AutoUpdate":false,"GameProcess":"meu","WindowWidth":900}""", data, @"C:\Larp\bin\larp.exe"))!.AsObject();
        check(kept["DataDir"]!.GetValue<string>() == data && kept["TestingMode"]!.GetValue<bool>() == false && kept["AutoUpdate"]!.GetValue<bool>() == false
              && kept["WindowWidth"]!.GetValue<int>() == 900 && kept["GameProcess"]!.GetValue<string>() == "meu",
            "xbox sync: only the folder changes; the person's choices stay, and a runner the app already knows does not replace their program name");
        check(JsonNode.Parse(XboxSaveSync.MergeSettings("{estragado", data, null))!.AsObject().Count == 1
              && JsonNode.Parse(XboxSaveSync.MergeSettings("[1,2]", data, "vodka-launcher.exe"))!.AsObject().Count == 1,
            "xbox sync: an unreadable settings file starts over, and a launcher is never the game");
    }
}
