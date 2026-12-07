using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PurgeX;

public partial class App : Application
{
    // Uma única instância: abrir o PURGEX de novo só traz a janela que já está aberta para a frente.
    private static Mutex? _single;

    // Diagnóstico opcional: --profile grava marcos de inicialização em %TEMP%\purgex-profile.txt.
    public static bool Profile;
    public static readonly System.Diagnostics.Stopwatch ProfileClock = System.Diagnostics.Stopwatch.StartNew();

    public static void Mark(string step)
    {
        if (!Profile) return;
        try { File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "purgex-profile.txt"), $"{ProfileClock.ElapsedMilliseconds,6} ms  {step}\n"); }
        catch { }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? cls, string title);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string lpString);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    protected override async void OnStartup(StartupEventArgs e)
    {
        // Handlers async void não têm quem capture a exceção. Registramos e mostramos aviso em vez de
        // deixar a falha sumir em silêncio (ou derrubar o processo sem explicação).
        DispatcherUnhandledException += (_, args) =>
        {
            SupportReportContext.LastErrorPage = SupportReportContext.CurrentPage;
            SupportReportContext.LastResult = args.Exception.Message;
            ErrorLog.Append("interface", args.Exception);
            try
            {
                ThemedDialog.Show("Ocorreu um erro inesperado. Os detalhes foram salvos em %AppData%\\PurgeX\\erros.log.",
                                "PURGEX", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch { }
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                SupportReportContext.LastErrorPage = SupportReportContext.CurrentPage;
                SupportReportContext.LastResult = ex.Message;
                ErrorLog.Append("segundo plano", ex);
            }
        };

        bool first;
        try { _single = new Mutex(true, @"Local\PurgeX.SingleInstance", out first); }
        catch (UnauthorizedAccessException) { first = false; } // criado por outra instância com outro nível de permissão

        if (!first)
        {
            IntPtr h = FindWindow(null, "PURGEX");
            if (h != IntPtr.Zero)
            {
                // A janela pode estar oculta na bandeja (WPF Hide). Posta mensagem para o WPF restaurar corretamente.
                uint showMsg = RegisterWindowMessage("PurgeX.Show");
                PostMessage(h, showMsg, IntPtr.Zero, IntPtr.Zero);
                // Fallback Win32 caso a mensagem não seja processada.
                ShowWindow(h, IsIconic(h) ? 9 : 5);
                SetForegroundWindow(h);
            }
            Shutdown();
            return;
        }
        base.OnStartup(e);

        // --page=PageOptimize abre direto numa página (usado nos testes de UI e na captura de tela).
        // Lido antes da licença para que --profile também meça WMI/EULA, sem nenhum efeito colateral.
        string? startPage = null, screenshot = null;
        (double Width, double Height)? windowSize = null;
        foreach (string arg in e.Args)
        {
            if (arg.StartsWith("--page=", StringComparison.OrdinalIgnoreCase)) startPage = arg[7..];
            if (arg.StartsWith("--screenshot=", StringComparison.OrdinalIgnoreCase)) screenshot = arg[13..];
            if (arg.StartsWith("--window=", StringComparison.OrdinalIgnoreCase)) windowSize = CoreLogic.ParseWindowSize(arg[9..]);
            if (arg.Equals("--profile", StringComparison.OrdinalIgnoreCase)) Profile = true;
        }
        if (Profile)
        {
            try { File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "purgex-profile.txt"), ""); }
            catch { }
            Mark("app: inicio");
        }

        // Tranca: sem licença válida, só a janela de ativação aparece e o app não abre.
        Mark("licenca: inicio");
        var license = await Licensing.StatusOnlineAsync();
        if (!license.Ok)
        {
            if (new LicenseWindow(license.Message).ShowDialog() == true)
            {
                // A ativação já validou a chave (RSA local + servidor, quando configurado) e gravou o ticket.
                // A revalidação pode falhar por erro transitório; nesse caso, confiar na validação local
                // evita fechar o app sem nenhuma mensagem.
                license = await Licensing.StatusOnlineAsync();
                if (!license.Ok) license = Licensing.Status();
            }
            if (!license.Ok) { Shutdown(); return; }
        }
        Mark("licenca: ok");

        if (!Eula.Accepted)
        {
            if (new EulaWindow().ShowDialog() != true) { Shutdown(); return; }
        }
        Mark("eula: ok");

        var window = new MainWindow(startPage, license.Message,
                                    screenshot == null && startPage == null && !Profile);
        // Só os testes de layout usam isto: aplicado depois do FitToWorkArea para simular um monitor
        // maior que o real, sem alterar o comportamento normal da janela.
        if (windowSize.HasValue)
        {
            window.Width = windowSize.Value.Width;
            window.Height = windowSize.Value.Height;
        }
        if (windowSize is null && screenshot is null) window.WindowState = WindowState.Maximized;
        Mark("app: janela construida");
        if (!string.IsNullOrWhiteSpace(screenshot))
        {
            // Renderiza a janela dentro do WPF e sai: funciona mesmo sem framebuffer de desktop (CI, VM, tela bloqueada).
            var delay = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            delay.Tick += (_, _) =>
            {
                delay.Stop();
                try
                {
                    var bmp = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96,
                                                     System.Windows.Media.PixelFormats.Pbgra32);
                    bmp.Render(window);
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(bmp));
                    using var fs = File.Create(screenshot);
                    enc.Save(fs);
                }
                finally { window.Close(); }
            };
            delay.Start();
        }
        window.Show();
    }

    /// <summary>Encaminha a rolagem do mouse para o ScrollViewer pai quando o interno não pode rolar.
    /// Evita "travamento" em páginas com ScrollViewer aninhado.</summary>
    private void ScrollViewer_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (sender is not System.Windows.Controls.ScrollViewer sv || e.Handled) return;
        bool atTop = e.Delta > 0 && sv.VerticalOffset <= 0;
        bool atBottom = e.Delta < 0 && sv.VerticalOffset >= sv.ScrollableHeight;
        bool noScroll = sv.ScrollableHeight <= 0;
        if (!(atTop || atBottom || noScroll)) return;

        System.Windows.DependencyObject? parent = sv;
        while (parent != null)
        {
            parent = System.Windows.Media.VisualTreeHelper.GetParent(parent);
            if (parent is System.Windows.Controls.ScrollViewer) break;
        }
        if (parent is not System.Windows.Controls.ScrollViewer target) return;

        e.Handled = true;
        var ev = new System.Windows.Input.MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = System.Windows.UIElement.MouseWheelEvent,
            Source = sender
        };
        target.RaiseEvent(ev);
    }
}
