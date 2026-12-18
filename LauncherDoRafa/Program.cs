using Avalonia;

namespace LauncherDoRafa;

internal static class Program
{
    private const string InstanceName = "LauncherDoRafa-instancia";
    private const string ShowSignal = "LauncherDoRafa-mostrar";

    /// <summary>Chamado (na thread da interface) quando alguém abre o launcher de novo enquanto este roda.</summary>
    public static Action? BringBack;

    /// <summary>
    /// A interface já começou (App.OnFrameworkInitializationCompleted). Antes disso, o aviso "abriram de novo" espera:
    /// tocar no Dispatcher antes de o Avalonia montar o dele cria um dispatcher errado, e a janela caía ao abrir com
    /// "PlatformNotSupportedException" (abrir o launcher duas vezes seguidas, com dois cliques, fazia isso).
    /// </summary>
    public static readonly ManualResetEventSlim UiReady = new(false);

    /// <summary>A trava de "uma instância só" (presa na thread principal, que é a da interface).</summary>
    private static Mutex? _instance;
    private static bool _instanceReleased;

    /// <summary>
    /// A auto-atualização já trocou o .exe e abriu a versão nova: este processo só está fechando. Depois da troca, o .exe
    /// deste processo não está mais no caminho dele (virou ".old"), e uma parte que ainda não tinha sido carregada (a do
    /// Discord, ao fechar) não acha mais o arquivo: FileNotFoundException no fechamento. Com isso ligado, um erro desses
    /// só encerra o processo, sem guardar "o launcher caiu" e sem o Windows gravar o crash (que levava ~14 s segurando a
    /// trava, e a versão nova desistia de abrir: "depois de atualizar, ele não abre mais", 11/12).
    /// </summary>
    public static bool Restarting { get; private set; }

    /// <summary>Chamado na thread da interface logo depois de abrir a versão nova: solta a trava para ela abrir na hora.</summary>
    public static void HandOverToNewVersion()
    {
        Restarting = true;
        if (_instance is null || _instanceReleased) return;
        try { _instance.ReleaseMutex(); _instanceReleased = true; } catch { /* não era desta thread: a nova espera fechar */ }
    }

    [STAThread]
    public static void Main(string[] args)
    {
        // Uma instância só. Abrir de novo com uma rodando (ex.: escondida perto do relógio, terminando um
        // download) avisa a que está rodando para aparecer, e esta sai. Espera um pouco antes de desistir:
        // na auto-atualização, no "abrir como administrador" e na troca de idioma a anterior está fechando.
        // o sinal com nome só existe no Windows: no Linux, a segunda abertura só sai (a primeira continua aberta)
        Coop.SaveInvite(args); // aberto pelo botão de um convite do co-op: a janela (desta ou da que já roda) pega o código
        PlayLink.Save(args); // "--play <port>" (atalho do port, Steam): a janela abre no port e clica em JOGAR
        using var show = OperatingSystem.IsWindows() ? new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignal) : null;
        using var mutex = new Mutex(false, InstanceName);
        _instance = mutex;
        var mine = false;
        try { mine = mutex.WaitOne(0); } catch (AbandonedMutexException) { mine = true; }
        if (!mine)
        {
            show?.Set();
            // a outra é a versão antiga fechando depois de se atualizar (o .exe dela virou ".old"): espera ela sair,
            // mesmo se cair no fechamento (versões até a 3.1.37 caíam, e o Windows segura o processo gravando o crash)
            var wait = OldVersionClosing() ? TimeSpan.FromSeconds(60) : TimeSpan.FromSeconds(4);
            try { mine = mutex.WaitOne(wait); } catch (AbandonedMutexException) { mine = true; }
            if (!mine) return; // a outra está viva e já apareceu
        }
        var listener = new Thread(() =>
        {
            while (show?.WaitOne() == true)
            {
                UiReady.Wait();
                Avalonia.Threading.Dispatcher.UIThread.Post(() => BringBack?.Invoke());
            }
        }) { IsBackground = true, Name = "mostrar" };
        listener.Start();
        // Se o launcher cair, guarda o erro: na próxima vez que abrir, ele vai para o canal de erros (ErrorReports)
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (Restarting) Environment.Exit(0); // fechando para a versão nova: não é queda (veja Restarting)
            SaveCrash(e.ExceptionObject as Exception);
            if (MissingPart(e.ExceptionObject as Exception)) ShowBrokenLauncher(); // ex.: MonoTorrent faltando ao abrir o presente
        };
        WarnIfInsideZip();
        Coop.RegisterLink();
        try { BuildAvaloniaApp().StartWithClassicDesktopLifetime(args); }
        catch (Exception ex) when (MissingPart(ex))
        {
            // uma peça do próprio launcher faltando (download cortado, antivírus): explica e leva para baixar de novo
            SaveCrash(ex);
            ShowBrokenLauncher();
        }
        catch (PlatformNotSupportedException ex)
        {
            // a janela não consegue rodar nesse sistema (Windows antigo, ou Wine/Proton no Linux e no Steam Deck)
            SaveCrash(ex);
            ShowUnsupportedSystem();
        }
        catch (Exception ex) { SaveCrash(ex); throw; }
        finally { if (!_instanceReleased) try { mutex.ReleaseMutex(); } catch { /* já liberado */ } }
    }

    /// <summary>
    /// A versão anterior fechando depois da atualização: há um "<este .exe>.old" ao lado e outro Launcher do Rafa roda do
    /// mesmo caminho deste .exe. O Windows mostra o caminho de quando o processo abriu, não o ".old" de depois da troca.
    /// </summary>
    private static bool OldVersionClosing()
    {
        if (!OperatingSystem.IsWindows() || Environment.ProcessPath is not { } exe) return false;
        if (!File.Exists(exe + ".old")) return false;
        try
        {
            var me = Environment.ProcessId;
            foreach (var p in System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                using (p)
                {
                    try { if (p.Id != me && string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) return true; }
                    catch { /* sem acesso a esse processo */ }
                }
        }
        catch { /* sem como listar: espera o normal */ }
        return false;
    }

    /// <summary>Faltou um arquivo do próprio launcher (Avalonia, MonoTorrent...): o .exe está incompleto ou foi mexido.</summary>
    private static bool MissingPart(Exception? ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if (e is FileNotFoundException or FileLoadException or BadImageFormatException) return true;
        return false;
    }

    private const string DownloadPage = "https://github.com/RParagon/Launcher-do-rafa/releases/latest";

    /// <summary>Janela do Windows (sem a interface do launcher, que é o que falhou) com o que fazer.</summary>
    private static void ShowBrokenLauncher()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            const uint MB_YESNO = 0x4, MB_ICONWARNING = 0x30, IDYES = 6;
            var answer = MessageBoxW(IntPtr.Zero,
                "O arquivo do Launcher do Rafa está incompleto ou foi bloqueado pelo antivírus, então ele não consegue abrir.\n\n" +
                "Baixe de novo o LauncherDoRafa.exe (a página abre se você clicar em Sim) e, se o antivírus reclamar, " +
                "adicione o launcher nas exclusões dele: é um falso positivo comum em programas novos.\n\n" +
                "Abrir a página para baixar de novo?",
                "Launcher do Rafa", MB_YESNO | MB_ICONWARNING);
            if (answer == IDYES)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(DownloadPage) { UseShellExecute = true });
        }
        catch { /* sem nem isso: o erro fica guardado e vai no próximo relatório */ }
    }

    /// <summary>
    /// Aberto de dentro do .zip (duplo clique no .zip pelo Explorer): o Windows extrai o .exe para uma pasta temporária
    /// (%TEMP%\Temp1_...zip) e apaga depois. As partes do launcher que ele carrega só mais tarde (o torrent, os avisos do
    /// Avalonia) somem no meio e ele cai com "arquivo não encontrado", e a atualização automática não acha onde gravar.
    /// Avisa uma vez, a cada abertura assim, e segue.
    /// </summary>
    private static void WarnIfInsideZip()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            var exe = Environment.ProcessPath ?? "";
            var temp = Path.GetTempPath();
            var insideZip = exe.StartsWith(temp, StringComparison.OrdinalIgnoreCase)
                && (exe.Contains(".zip\\", StringComparison.OrdinalIgnoreCase) || exe.Contains("\\Temp1_", StringComparison.OrdinalIgnoreCase)
                    || exe.Contains("\\Rar$", StringComparison.OrdinalIgnoreCase) || exe.Contains("\\7z", StringComparison.OrdinalIgnoreCase));
            if (!insideZip) return;
            MessageBoxW(IntPtr.Zero,
                "O Launcher do Rafa foi aberto de dentro do arquivo .zip (o Windows abre de uma pasta temporária e apaga depois).\n\n" +
                "Assim ele pode fechar sozinho no meio e não consegue se atualizar. Extraia o LauncherDoRafa.exe para uma pasta " +
                "(por exemplo, a Área de Trabalho ou C:\\Jogos) e abra por lá.",
                "Launcher do Rafa", 0x30 /* MB_ICONWARNING */);
        }
        catch { /* sem aviso: segue */ }
    }

    private static void ShowUnsupportedSystem()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            MessageBoxW(IntPtr.Zero,
                "O Launcher do Rafa não consegue abrir neste sistema.\n\n" +
                "Ele precisa do Windows 10 ou 11 (64 bits). Em Windows mais antigo, ou rodando por Wine/Proton (Linux, " +
                "Steam Deck), a janela do launcher não funciona.",
                "Launcher do Rafa", 0x30 /* MB_ICONWARNING */);
        }
        catch { /* o erro fica guardado e vai no próximo relatório */ }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint MessageBoxW(IntPtr owner, string text, string caption, uint type);

    private static void SaveCrash(Exception? ex)
    {
        if (ex is null) return;
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            File.WriteAllText(ErrorReports.PendingCrashFile, $"{DateTimeOffset.Now:O}\nLauncher v{AppInfo.Version.ToString(3)}\n{ex}");
        }
        catch { /* sem como guardar */ }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont();
    // Sem o .LogToTrace(): o TraceLogSink do Avalonia carrega o System.Diagnostics.TraceSource na primeira mensagem, e
    // quando essa DLL não carrega (painel, 25/11 a 02/12: 14 PCs, até a v3.0.70, vindo do watchdog do compositor), o
    // launcher caía só por tentar escrever um aviso. Os avisos do Avalonia não vão para lugar nenhum que alguém leia.
}
