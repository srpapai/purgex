using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PurgeX;

public partial class App : Application
{
    // Uma Ãºnica instÃ¢ncia: abrir o PURGEX de novo sÃ³ traz a janela que jÃ¡ estÃ¡ aberta para a frente.
    private static Mutex? _single;

    // DiagnÃ³stico opcional: --profile grava marcos de inicializaÃ§Ã£o em %TEMP%\purgex-profile.txt.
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

    protected override void OnStartup(StartupEventArgs e)
    {
        // Handlers async void nÃ£o tÃªm quem capture a exceÃ§Ã£o. Registramos e mostramos aviso em vez de
        // deixar a falha sumir em silÃªncio (ou derrubar o processo sem explicaÃ§Ã£o).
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
        catch (UnauthorizedAccessException) { first = false; } // criado por outra instÃ¢ncia com outro nÃ­vel de permissÃ£o

        if (!first)
        {
            IntPtr h = FindWindow(null, "PURGEX");
            if (h != IntPtr.Zero)
            {
                if (IsIconic(h)) ShowWindow(h, 9); // SW_RESTORE
                SetForegroundWindow(h);
            }
            Shutdown();
            return;
        }
        base.OnStartup(e);

        // --page=PageOptimize abre direto numa pÃ¡gina (usado nos testes de UI e na captura de tela).
        // Lido antes da licenÃ§a para que --profile tambÃ©m meÃ§a WMI/EULA, sem nenhum efeito colateral.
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

        // Tranca: sem licenÃ§a vÃ¡lida, sÃ³ a janela de ativaÃ§Ã£o aparece e o app nÃ£o abre.
        Mark("licenca: inicio");
        var license = Licensing.StatusOnline();
        if (!license.Ok)
        {
            if (new LicenseWindow(license.Message).ShowDialog() == true) license = Licensing.StatusOnline();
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
        // SÃ³ os testes de layout usam isto: aplicado depois do FitToWorkArea para simular um monitor
        // maior que o real, sem alterar o comportamento normal da janela.
        if (windowSize.HasValue)
        {
            window.Width = windowSize.Value.Width;
            window.Height = windowSize.Value.Height;
        }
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
}
