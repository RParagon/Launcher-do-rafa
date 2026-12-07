using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using LauncherDoRafa;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

static class DonnieLarpInstallTests
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    static T Field<T>(MainWindow w, string name) => (T)typeof(MainWindow).GetField(name, Flags)!.GetValue(w)!;
    static void Set(MainWindow w, string name, object? value) => typeof(MainWindow).GetField(name, Flags)!.SetValue(w, value);
    static object? Call(MainWindow w, string name, params object?[] args) => typeof(MainWindow).GetMethod(name, Flags)!.Invoke(w, args);
    static void Finish(Task task)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (!task.IsCompleted && DateTime.UtcNow < until) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
        Check(task.IsCompleted, "Installation did not finish in fixture timeout");
        task.GetAwaiter().GetResult(); Dispatcher.UIThread.RunJobs();
    }
    public static byte[] Package(string gpu, string version, string content, bool valid = true, string? compiler = null)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            void Add(string name, string text) { using var writer = new StreamWriter(zip.CreateEntry(name).Open()); writer.Write(text); }
            Add("bin/larp.exe", content);
            if (compiler is not null) Add("bin/d3dcompiler_47.dll", compiler);
            if (valid)
            {
                Add("bin/shader-replace/fixture.cso", "shader"); Add("bin/D3D12/D3D12Core.dll", "fixture");
                Add("source/larp/LICENSE", "GPL");
                Add("DONNIE-PROVENANCE.json", JsonSerializer.Serialize(new { brand = "Donnie", version, gpu,
                    executable_sha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content))).ToLowerInvariant() }));
            }
        }
        return memory.ToArray();
    }
    public static void Run(string root)
    {
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont().SetupWithoutStarting();
        MainWindow.PreviewMode = true; Settings.PreviewMode = true;
        using var server = new FixtureServer();
        foreach (var (state, key, gpu, standalone) in new[] { ("donnielarp", "donnie-larp", "nvidia", "larp"), ("donnielarpamd", "donnie-larp-amd", "amd", "larp-amd") })
        {
            var game = Path.Combine(root, "normal-install-" + gpu); Directory.CreateDirectory(game);
            var independent = Path.Combine(game, standalone, "bin"); Directory.CreateDirectory(independent);
            File.WriteAllText(Path.Combine(independent, "larp.exe"), "standalone");
            var w = new MainWindow(autoStart: false);
            try
            {
                w.DemoState(state); var settings = Field<Settings>(w, "_settings"); settings.GamePath = game;
                void Install(string version, string content, bool valid = true, bool mirror = false, string? compiler = null)
                {
                    var bytes = Package(gpu, version, content, valid, compiler); server.Body = bytes;
                    Set(w, "_latest", new ReleaseInfo(version, "Donnie", "", DateTimeOffset.Now,
                        new ReleaseAsset($"donnie-larp-{version}-windows-{gpu}.zip", server.Url, bytes.Length), FromMirror: mirror));
                    Finish((Task)Call(w, "InstallAsync")!);
                }
                Install("v1.2.0", "first", compiler: "first-stock");
                var installedExe = Path.Combine(game, key, "bin", "larp.exe");
                Check(File.Exists(installedExe), "Normal install dispatch must write selected Donnie base: " + key);
                Check(File.ReadAllText(Path.Combine(independent, "larp.exe")) == "standalone", "Normal install must never touch standalone larp");
                Check(settings.InstalledFor(game, key)?.Exe.Replace('\\','/') == key + "/bin/larp.exe", "Install record points to selected root");
                File.WriteAllText(Path.Combine(game, key, "controls.ini"), "my keys");
                File.WriteAllText(Path.Combine(game, key, "obsolete.dll"), "old dependency");
                var loader = Path.Combine(game, key, "bin", ModMenu.LoaderFile);
                var loaderBackup = loader + ".antes-do-mod-menu";
                File.Move(loader, loaderBackup);
                File.WriteAllText(loader, "Carregador do Rafa fixture");
                Install("v1.2.1", "second", mirror: true, compiler: "second-stock");
                Check(ModMenu.IsLoader(loader), "Update must preserve the recognized installed mod loader");
                Check(File.ReadAllText(loaderBackup) == "second-stock", "Update must retain the new package stock DLL for uninstall");
                Check(settings.InstalledFor(game, key)?.Previous == "v1.2.0", "Update remembers selected base rollback tag");
                Check(File.ReadAllText(Path.Combine(game, key, "controls.ini")) == "my keys", "Update preserves user controls");
                Check(!File.Exists(Path.Combine(game, key, "obsolete.dll")), "Update replaces package without stale dependencies");
                Install("v1.2.0", "first", compiler: "first-stock");
                Check(File.ReadAllText(installedExe) == "first", "Rollback uses same selected base");
                Check(ModMenu.IsLoader(loader) && File.ReadAllText(loaderBackup) == "first-stock", "Rollback must preserve loader with rollback package stock DLL");
                ModMenu.Uninstall(key, game);
                Check(File.ReadAllText(loader) == "first-stock" && !File.Exists(loaderBackup), "Uninstall restores selected package stock DLL");
                File.WriteAllText(loader, "unrecognized DLL"); File.WriteAllText(loaderBackup, "stale backup");
                Install("v1.2.0", "first", compiler: "first-stock");
                Check(File.ReadAllText(loader) == "first-stock" && !File.Exists(loaderBackup), "Unrecognized old DLLs and stale backups must not survive a package swap");
                File.Move(loader, loaderBackup); File.WriteAllText(loader, "Carregador do Rafa fixture");
                Install("v1.2.0", "first");
                Check(ModMenu.IsLoader(loader) && File.ReadAllText(loaderBackup) == "first-stock", "Package without stock DLL retains recognized loader and its original uninstall backup");
                ModMenu.Uninstall(key, game);
                File.Delete(loader); File.WriteAllText(loader, "Carregador do Rafa fixture");
                Install("v1.2.0", "first");
                Check(ModMenu.IsLoader(loader) && !File.Exists(loaderBackup), "Loader without a stock DLL or prior backup remains removable");
                ModMenu.Uninstall(key, game);
                Check(!File.Exists(loader), "Uninstall removes loader safely when no stock DLL exists");
                Install("v1.2.2", "invalid", valid: false);
                Check(File.ReadAllText(installedExe) == "first" && settings.InstalledFor(game,key)?.Tag == "v1.2.0", "Invalid package leaves previous install and record intact");
                var applied = typeof(MainWindow).GetProperty("LarpHeapApplied", Flags)!;
                applied.SetValue(w, 1024); settings.Gpu = "larp";
                Check((int)applied.GetValue(w)! == 1024, "Applied driver profile value must be shared with standalone larp");
                applied.SetValue(w, 2048); settings.Gpu = key;
                Check((int)applied.GetValue(w)! == 2048, "Another base changing the shared driver profile invalidates the old applied value");
                var health = Field<Dictionary<string, (double Rate, int Sessions, string? Best)>>(w, "_portHealth");
                health[Donnie.Key] = (0.01, 100, null); health[key] = (0.3, 100, null);
                Call(w, "ApplyVendorUi");
                var sidebar = w.FindControl<Button>("VendorDonnieBtn")!;
                Check((ToolTip.GetTip(sidebar)?.ToString() ?? "").Contains("30%"), "Shared Donnie sidebar must show selected base health");
                health.Remove(key); Call(w, "ShowPortPage");
                Check(!(ToolTip.GetTip(sidebar)?.ToString() ?? "").Contains("30%"), "A base without health must clear the old sidebar status");
                Set(w, "_installs", 1);
                w.FindControl<ProgressBar>("Progress")!.IsVisible = false;
                Finish((Task)Call(w, "SwitchVendorAsync", gpu == "amd" ? "larpamd" : "larp")!);
                Check(settings.Gpu == key, "Selection must stay fixed while installation waits for its save guard");
                Set(w, "_installs", 0);
                var prior = Field<ReleaseInfo>(w, "_latest");
                var incoming = prior with { Tag = "v9.0.0" };
                var apply = typeof(MainWindow).GetMethod("TryApplyQuietPortUpdate", Flags);
                Check(apply is not null, "Quiet update results require the captured selection identity");
                bool Apply(string requestedPort, string requestedGame, string? pin) => (bool)apply!.Invoke(w, [requestedPort, requestedGame, pin, incoming])!;
                Check(!Apply("other-base", game, null) && ReferenceEquals(prior, Field<ReleaseInfo>(w, "_latest")), "Late response from another base must be ignored");
                Check(!Apply(key, game + "-moved", null), "Late response from another game folder must be ignored");
                settings.PinnedVersion[key] = "v1.2.0";
                Check(!Apply(key, game, null), "Late response from a different pinned version must be ignored");
                settings.PinnedVersion.Remove(key);
                Check(Apply(key, game, null), "An unchanged selection accepts its quiet update");
                Set(w, "_gameWatch", new DispatcherTimer());
                var requests = server.Requests; Install("v1.2.3", "must not install");
                Check(server.Requests == requests && File.ReadAllText(installedExe) == "first", "Running game blocks normal install before download");
                Set(w, "_gameWatch", null);
            }
            finally { w.Close(); }
        }
        MainWindow.PreviewMode = false; Settings.PreviewMode = false;
        Console.WriteLine("PASS: normal Donnie install/update/rollback, standalone protection, validation and running guard");
    }
    sealed class FixtureServer : IDisposable
    {
        readonly TcpListener listener = new(IPAddress.Loopback, 0);
        readonly CancellationTokenSource stop = new();
        public byte[] Body = [];
        public int Requests;
        public string Url { get; }
        public FixtureServer()
        {
            listener.Start(); Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/package.zip";
            _ = Task.Run(async () =>
            {
                try { while (!stop.IsCancellationRequested)
                {
                    using var client = await listener.AcceptTcpClientAsync(stop.Token); using var stream = client.GetStream();
                    using var reader = new StreamReader(stream, leaveOpen: true); string? line;
                    do { line = await reader.ReadLineAsync(stop.Token); } while (!string.IsNullOrEmpty(line));
                    Interlocked.Increment(ref Requests); var bytes = Body;
                    var header = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(header, stop.Token); await stream.WriteAsync(bytes, stop.Token);
                }} catch (OperationCanceledException) { } catch (SocketException) when (stop.IsCancellationRequested) { }
            });
        }
        public void Dispose() { stop.Cancel(); listener.Stop(); stop.Dispose(); }
    }
}
