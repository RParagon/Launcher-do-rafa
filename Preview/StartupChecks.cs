using System.Reflection;
using System.Net;
using System.Net.Sockets;
using Avalonia.Controls;
using Avalonia.Threading;
using LauncherDoRafa;

internal static class StartupChecks
{
    public static void Run()
    {
        var w = new MainWindow(autoStart: false);
        var errors = new List<string>();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var header = (Border?)typeof(MainWindow).GetField("_mainHeader", flags)!.GetValue(w);
        if (header?.Parent is not StackPanel) errors.Add("Startup must group the sidebar before any network response or port click.");
        if (!w.FindControl<Button>("NavMuralBtn")!.IsVisible) errors.Add("Mural navigation must be available while the server is pending.");
        typeof(MainWindow).GetMethod("ShowMural", flags)!.Invoke(w, null);
        var list = w.FindControl<StackPanel>("MuralList")!;
        if (list.Children.OfType<TextBlock>().Single().Text != Tr.T("Carregando…"))
            errors.Add("A pending mural must show loading, not an empty wall.");

        // Um servidor que aceita a conexão, mas não responde: dois acessos devem compartilhar o pedido.
        using var stalled = new TcpListener(IPAddress.Loopback, 0);
        stalled.Start();
        var cfg = (Config)typeof(MainWindow).GetField("_cfg", flags)!.GetValue(w)!;
        cfg.OnlineUrl = $"http://127.0.0.1:{((IPEndPoint)stalled.LocalEndpoint).Port}";
        var load = typeof(MainWindow).GetMethod("LoadMuralItemsAsync", flags)!;
        var first = (Task)load.Invoke(w, null)!;
        var second = (Task)load.Invoke(w, null)!;
        if (!ReferenceEquals(first, second)) errors.Add("Opening the mural must reuse its pending request.");
        var cts = (CancellationTokenSource)typeof(MainWindow).GetField("_cts", flags)!.GetValue(w)!;
        var until = DateTime.UtcNow.AddSeconds(13);
        while (!first.IsCompleted && DateTime.UtcNow < until) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        if (!first.IsCompleted)
        {
            errors.Add("A stalled mural must time out, rather than wait for the 30-minute download timeout.");
            cts.Cancel();
        }
        typeof(MainWindow).GetMethod("ShowMural", flags)!.Invoke(w, null);
        if (list.Children.OfType<TextBlock>().Single().Text != Tr.T("Não deu para carregar o mural. Abra novamente para tentar de novo."))
            errors.Add("A failed request must show a retry instruction, not an empty wall.");
        if (!w.FindControl<Button>("NavMuralBtn")!.IsVisible) errors.Add("Failure must not remove mural navigation.");
        cfg.OnlineUrl = "";
        cfg.DonationPixKey = "fixture";
        typeof(MainWindow).GetField("_muralLoadFailed", flags)!.SetValue(w, false);
        typeof(MainWindow).GetMethod("ShowMural", flags)!.Invoke(w, null);
        if (list.Children.OfType<TextBlock>().Single().Text == Tr.T("Carregando…"))
            errors.Add("An offline mural with fixed Pix must not show endless loading.");

        using var healthy = new TcpListener(IPAddress.Loopback, 0);
        healthy.Start();
        cfg.OnlineUrl = $"http://127.0.0.1:{((IPEndPoint)healthy.LocalEndpoint).Port}";
        var reply = Task.Run(async () =>
        {
            using var client = await healthy.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, leaveOpen: true);
            while (await reader.ReadLineAsync() is { Length: > 0 }) { }
            var json = "{\"mensagens\":[{\"id\":1,\"nick\":\"fixture\",\"msg\":\"recado\",\"ts\":1700000000}]}";
            var bytes = System.Text.Encoding.UTF8.GetBytes(json);
            await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n"));
            await stream.WriteAsync(bytes);
        });
        var retry = (Task)load.Invoke(w, null)!;
        until = DateTime.UtcNow.AddSeconds(5);
        while (!retry.IsCompleted && DateTime.UtcNow < until) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        if (!retry.IsCompleted || !(bool)typeof(MainWindow).GetField("_muralLoaded", flags)!.GetValue(w)!)
            errors.Add("Reopening after failure must load successfully when the server recovers.");
        typeof(MainWindow).GetMethod("ShowMural", flags)!.Invoke(w, null);
        if (list.Children.Count != 1 || list.Children[0] is TextBlock)
            errors.Add("Recovered mural must display the received note.");
        cts.Cancel();
        w.Close();
        if (errors.Count > 0) throw new Exception(string.Join(Environment.NewLine, errors));
        Console.WriteLine("Startup checks passed: sidebar groups, mural access, loading, shared request, timeout, offline Pix and recovery.");
    }
}
