using System.Text.Json;
using LauncherDoRafa;

static class DonnieLarpTests
{
    public static void Run(string root)
    {
        void Check(bool value, string message) { if (!value) throw new Exception(message); }
        foreach (var row in new[] { ("", "current", "amd", "donnieamd"), ("", "", "nvidia", "donnie"), ("nvidia", "larp", "amd", "donnie-larp"), ("amd", "larp", "nvidia", "donnie-larp-amd"), ("amd", "current", "nvidia", "donnieamd") })
            Check(DonnieLarp.Target(row.Item1, row.Item2, row.Item3) == row.Item4, "Base/GPU target matrix");
        var settings = new Settings { DonnieBase = "larp", DonnieFlavor = "amd" };
        settings.DonnieLarpOptions["LP_FPS"] = "40";
        settings.DonnieLarpAmdOptions["LP_FPS"] = "30";
        foreach (var port in new[] { DonnieLarp.NvidiaPort, DonnieLarp.AmdPort })
        {
            var info = port.PlayInfo(Path.Combine(root, "bin", "larp.exe"), root, port.Current(settings));
            Check(info.ArgumentList[0] == "run" && info.ArgumentList.Contains("--execute") && !info.ArgumentList.Contains("play"), "Donnie larp must use larp CLI");
            Check(info.Environment["LARP_DATA_DIR"] == Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), port.Key, "data"), "Data must belong to selected base/GPU");
            Check(info.Environment["LOCALAPPDATA"] == Path.Combine(port.Home, "localappdata"), "Runtime fallback app data must be isolated");
            Check(info.Environment["TEMP"] == Path.Combine(port.Home, "temp") && info.Environment["TMP"] == info.Environment["TEMP"], "Runtime temporary files must be isolated");
            Check(info.Environment["LARP_PIPELINE_CACHE_DIR"] == Path.Combine(port.Home, "cache", "pipelines"), "Pipeline cache must belong to selected base/GPU");
            Check(info.Environment["LARP_FRAME_RATE"] == (port.Nvidia ? "40" : "30"), "Selected base settings must reach runtime");
            Check(PortData.Variable(port.Key) is null, "Donnie larp must not inherit Victory home");
        }
        Check(settings.LarpOptions.Count == 0 && settings.LarpAmdOptions.Count == 0, "Independent larp options unchanged");
        var serialized = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(settings))!;
        Check(DonnieLarp.Target(serialized.DonnieFlavor, serialized.DonnieBase, "nvidia") == "donnie-larp-amd", "Base persists across reopen");
        serialized.DonnieBase = "current";
        Check(DonnieLarp.Target(serialized.DonnieFlavor, serialized.DonnieBase, "nvidia") == "donnieamd", "Returning to current keeps GPU");
        foreach (var key in new[] { "donnie", "donnieamd", "larp", "larpamd", "donnie-larp", "donnie-larp-amd" })
            settings.SetInstalled(root, new InstallRecord { Tag = key }, key);
        foreach (var key in new[] { "donnie", "donnieamd", "larp", "larpamd", "donnie-larp", "donnie-larp-amd" })
            Check(settings.InstalledFor(root, key)?.Tag == key, "Install records isolated: " + key);
        foreach (var amd in new[] { false, true })
        {
            var source = PortSource.DonnieLarp(new Config(), amd);
            Check(source.Owner == "RParagon" && source.Repo == "Donnie", "Packages come from Donnie");
            Check(source.UpstreamTagPrefix == (amd ? "donnielarp-amd-" : "donnielarp-nvidia-"), "Release streams isolated");
            Check(source.AssetFileFor("v1.2.0") == (amd ? "donnie-larp-v1.2.0-windows-amd.zip" : "donnie-larp-v1.2.0-windows-nvidia.zip"), "Release asset version must retain v prefix");
            Check(source.AssetFile == (amd ? "donnie-larp-v{version}-windows-amd.zip" : "donnie-larp-v{version}-windows-nvidia.zip"), "Correct package flavor");
        }
        Check(PortSource.Donnie(new Config()).FromUpstreamTag("donnie-larp-nvidia-v1.2.0") is null, "Current Donnie must reject larp releases");
        Check(!GitHub.MatchesReleasePrefix("donnie-larp-amd-v1.2.0", "donnie-"), "Current latest must exclude larp releases");
        Check(GitHub.MatchesReleasePrefix("donnie-v0.1.0", "donnie-"), "Current releases remain selectable");
        foreach (var amd in new[] { false, true })
        {
            var source = PortSource.DonnieLarp(new Config(), amd);
            Check(!source.UpstreamTagPrefix.StartsWith("donnie-", StringComparison.OrdinalIgnoreCase), "Already installed legacy clients must never see new streams");
            var updater = new Updater(new Config(), source);
            using var release = JsonDocument.Parse(JsonSerializer.Serialize(new { tag_name = source.UpstreamTag("v1.2.0"), assets = new[] {
                new { name = amd ? "donnie-larp-v1.2.1-windows-amd.zip" : "donnie-larp-v1.2.1-windows-nvidia.zip", browser_download_url = "http://127.0.0.1/fixture", size = 1 } } }));
            Check(!(bool)typeof(Updater).GetMethod("HasRequiredAsset", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(updater, [release.RootElement])!, "Version list must omit releases with wrong GPU/version assets");
            bool rejected = false;
            try { typeof(Updater).GetMethod("FromRelease", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(updater, [release.RootElement, source.UpstreamTagPrefix, false]); }
            catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is InvalidDataException) { rejected = true; }
            Check(rejected, "Release discovery must reject wrong version asset for each GPU");
        }
        var binaryDir = Path.Combine(root, "donnie-larp", "bin");
        Directory.CreateDirectory(binaryDir); File.WriteAllText(Path.Combine(binaryDir, "larp.exe"), "fixture");
        Check(SaveBackups.NotASaveFolder(binaryDir), "Donnie larp binaries must never be accepted as saves");
        Check(SaveBackups.NotASaveFolder(Path.GetDirectoryName(binaryDir)), "Donnie larp package with a nested binary must never be accepted as saves");
        var from = Path.Combine(root, "import-from"); var into = Path.Combine(root, "import-into");
        Directory.CreateDirectory(Path.Combine(from, "data", "00000000", "saves"));
        File.WriteAllText(Path.Combine(from, "data", "00000000", "saves", "slot.dat"), "old");
        DonnieLarp.ImportSaves(from, into, "00000000");
        var slot = Path.Combine(into, "data", "00000000", "saves", "slot.dat");
        Check(File.ReadAllText(slot) == "old", "Empty base imports progress");
        File.WriteAllText(slot, "new"); DonnieLarp.ImportSaves(from, into, "00000000");
        Check(File.ReadAllText(slot) == "new", "Existing base progress must never be overwritten");
        Console.WriteLine("PASS: Donnie larp selection, CLI, stores, records, packages and save protection");
    }
}
