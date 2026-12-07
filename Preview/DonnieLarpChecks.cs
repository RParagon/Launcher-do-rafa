using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LauncherDoRafa;

internal static class DonnieLarpChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static T Property<T>(MainWindow window, string name) =>
        (T)(typeof(MainWindow).GetProperty(name, Private)?.GetValue(window)
            ?? throw new Exception("Missing property: " + name));

    private static void Check(bool value, string description)
    {
        if (!value) throw new Exception(description);
    }

    public static void Run()
    {
        foreach (var (state, port, amd) in new[]
        {
            ("donnielarp", "donnie-larp", false),
            ("donnielarpamd", "donnie-larp-amd", true),
        })
        {
            Console.WriteLine("Checking preview: " + state);
            var window = new MainWindow(autoStart: false);
            try
            {
                window.Show(); window.DemoState(state);
                Console.WriteLine("Selected preview: " + state);
                for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                Check(Property<string>(window, "PortKey") == port, "Preview must select " + port);
                Check(Property<bool>(window, "IsDonnieAny"), "New engine must retain Donnie identity");
                Check(Property<bool>(window, "IsLarpAny"), "New engine must use larp runtime");
                Check(!Property<bool>(window, "IsDonnie") && !Property<bool>(window, "IsDonnieAmd"), "Must not use legacy Donnie runtime");
                Check(Property<bool>(window, "IsLarpAmd") == amd, "GPU-specific larp runtime");
                Check(Property<string>(window, "EngineName") == (amd ? "Donnie AMD" : "Donnie"), "Brand name must match the existing Donnie variant");
                var subtitle = window.FindControl<TextBlock>("HeroSub");
                Check(subtitle?.IsVisible != true || !(subtitle.Text ?? "").Contains("larp", StringComparison.OrdinalIgnoreCase), "Base name must not replace the Donnie title");
                Check(window.FindControl<Border>("DonnieFlavorBar")?.IsVisible == true, "GPU selector must remain available");
                Check(window.FindControl<Border>("DonnieBaseBar")?.IsVisible == true, "Base selector must remain available");
                window.DemoState(state + "settings");
                Console.WriteLine("Selected settings: " + state);
                var combos = (Dictionary<string, ComboBox>)typeof(MainWindow).GetField("_settingsCombos", Private)!.GetValue(window)!;
                Check(combos.Count > 0 && combos.Keys.All(k => k.StartsWith("LP_")), "Settings must belong to larp exclusively");
                Check(window.FindControl<Border>("SettingsOverlay")?.IsVisible == true, "Settings preview must open");
            }
            finally { window.Close(); }
        }
        var selector = new MainWindow(autoStart: false);
        try
        {
            selector.Show(); selector.DemoState("donnie");
            Console.WriteLine("Checking live selector");
            void Click(string name)
            {
                Console.WriteLine("Click: " + name);
                var button = selector.FindControl<Button>(name) ?? throw new Exception("Missing button: " + name);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
            }
            Click("DonnieLarpBaseBtn");
            Check(Property<string>(selector, "PortKey") == "donnie-larp", "Base button must select NVIDIA larp");
            Click("DonnieAmdBtn");
            Check(Property<string>(selector, "PortKey") == "donnie-larp-amd", "GPU button must preserve larp selection");
            Click("DonnieCurrentBaseBtn");
            Check(Property<string>(selector, "PortKey") == Donnie.AmdKey, "Current must return to existing AMD base");
            Click("DonnieNvidiaBtn");
            Check(Property<string>(selector, "PortKey") == Donnie.Key, "Current base must preserve NVIDIA switch");
            var progress = selector.FindControl<ProgressBar>("Progress")!;
            progress.IsVisible = true;
            Click("DonnieLarpBaseBtn");
            Check(Property<string>(selector, "PortKey") == Donnie.Key, "Cannot switch base during a download");
            progress.IsVisible = false;
            Click("DonnieLarpBaseBtn");
            Check(Property<string>(selector, "PortKey") == "donnie-larp", "Base remains switchable after busy state");
        }
        finally { selector.Close(); }
        Console.WriteLine("PASS: Donnie larp NVIDIA/AMD identity, settings, live base/GPU switching and busy guard");
    }
}
