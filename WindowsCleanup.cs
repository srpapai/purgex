using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace PurgeX;

/// <summary>Item de limpeza de arquivos do Windows (temp, cache, lixeira...) com tamanho calculado e seleção.</summary>
public sealed class CleanupItem : INotifyPropertyChanged
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public bool NeedsAdmin { get; init; }
    public bool Dangerous { get; init; }

    public string SafetyBadge => Dangerous ? "Irreversível" : "Seguro";
    public string AdminBadge => NeedsAdmin ? "Precisa de administrador" : "";
    public string ExtraBadge => Id == "thumbcache" ? "Fecha Explorer" : "";

    private long _sizeBytes;
    public long SizeBytes
    {
        get => _sizeBytes;
        set { _sizeBytes = value; Changed(nameof(SizeBytes)); Changed(nameof(SizeText)); }
    }
    public string SizeText => _sizeBytes <= 0 ? "0 MB" : $"{_sizeBytes / 1048576.0:N0} MB";

    private bool _selected;
    public bool Selected
    {
        get => _selected;
        set { _selected = value; Changed(nameof(Selected)); }
    }
    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        set { _isBusy = value; Changed(nameof(IsBusy)); }
    }
    private string _status = "";
    public string Status
    {
        get => _status;
        set { _status = value; Changed(nameof(Status)); }
    }

    private void Changed(string p) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
    public event PropertyChangedEventHandler? PropertyChanged;
}

public static class WindowsCleanup
{
    public static List<CleanupItem> ListItems() => new()
    {
        new CleanupItem { Id = "temp_user", Title = "Arquivos temporários do usuário (%TEMP%)",
            Description = "Arquivos temporários criados por programas e pelo Windows. Seguro de remover.",
            NeedsAdmin = false, Selected = true },
        new CleanupItem { Id = "temp_windows", Title = "Arquivos temporários do Windows (C:\\Windows\\Temp)",
            Description = "Temporários do sistema. Seguro de remover.",
            NeedsAdmin = true, Selected = true },
        new CleanupItem { Id = "thumbcache", Title = "Cache de miniaturas e ícones",
            Description = "Miniaturas de imagens e ícones. O Windows recria depois. O Explorer pode fechar e abrir de novo.",
            NeedsAdmin = false, Selected = true },
        new CleanupItem { Id = "wer", Title = "Relatórios de erro do Windows (WER)",
            Description = "Relatórios de travamento de programas e do sistema. Seguro de remover.",
            NeedsAdmin = true, Selected = true },
        new CleanupItem { Id = "prefetch", Title = "Cache de Prefetch (C:\\Windows\\Prefetch)",
            Description = "Arquivos de pré-carregamento usados para abrir programas mais rápido. O Windows recria; pode deixar a primeira abertura mais lenta por alguns dias.",
            NeedsAdmin = true, Selected = false },
        new CleanupItem { Id = "wu_cache", Title = "Cache de download do Windows Update",
            Description = "Arquivos baixados pelo Windows Update. Para e reinicia o serviço automaticamente. Seguro após instalar as atualizações.",
            NeedsAdmin = true, Selected = true },
        new CleanupItem { Id = "do_cache", Title = "Cache do Delivery Optimization",
            Description = "Cache de atualizações compartilhadas na rede local. Seguro de remover.",
            NeedsAdmin = true, Selected = true },
        new CleanupItem { Id = "recycle", Title = "Lixeira",
            Description = "Esvazia a Lixeira de todas as unidades. Ação irreversível.",
            NeedsAdmin = false, Selected = false, Dangerous = true },
        new CleanupItem { Id = "minidump", Title = "Dumps de memória (minidumps e Memory.dmp)",
            Description = "Arquivos de diagnóstico de tela azul. Úteis para análise; remova só se não precisar investigar.",
            NeedsAdmin = true, Selected = false, Dangerous = true },
        new CleanupItem { Id = "browser_cache", Title = "Cache de navegadores (Edge/Chrome)",
            Description = "Cache de páginas, imagens e código dos navegadores. Libera espaço; a primeira carga de sites fica mais lenta.",
            NeedsAdmin = false, Selected = true },
        new CleanupItem { Id = "windows_old", Title = "Windows.old (instalação anterior)",
            Description = "Pasta da instalação anterior do Windows. Só existe após upgrade. Ação irreversível e pode liberar vários GB.",
            NeedsAdmin = true, Selected = false, Dangerous = true },
    };

    public static async Task CalculateSizesAsync(IEnumerable<CleanupItem> items, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        foreach (var it in items)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report($"Calculando: {it.Title}…");
            try { it.SizeBytes = await Task.Run(() => SizeOf(it.Id), ct); }
            catch { it.SizeBytes = 0; }
        }
        progress?.Report("Cálculo concluído.");
    }

    private static long SizeOf(string id) => id switch
    {
        "temp_user" => DirSize(Environment.GetEnvironmentVariable("TEMP") ?? Path.GetTempPath()),
        "temp_windows" => DirSize(@"C:\Windows\Temp"),
        "thumbcache" => FileSizeGlob(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Explorer"), "thumbcache_*.db")
                      + FileSizeGlob(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Explorer"), "iconcache_*.db"),
        "wer" => DirSize(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "WER"))
               + DirSize(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "WER")),
        "prefetch" => FileSizeGlob(@"C:\Windows\Prefetch", "*.pf"),
        "wu_cache" => DirSize(@"C:\Windows\SoftwareDistribution\Download"),
        "do_cache" => DirSize(@"C:\Windows\SoftwareDistribution\DeliveryOptimization\Cache"),
        "recycle" => RecycleBinSize(),
        "minidump" => DirSize(@"C:\Windows\Minidump") + FileSize(@"C:\Windows\Memory.dmp"),
        "browser_cache" => BrowserCacheSize(),
        "windows_old" => DirSize(@"C:\Windows.old"),
        _ => 0,
    };

    public static async Task<(long FreedBytes, int Errors, List<string> Messages)> CleanAsync(IEnumerable<CleanupItem> items, IProgress<string>? progress = null, CancellationToken ct = default, IProgress<(int done, int total, string text)>? numeric = null)
    {
        long freed = 0;
        int errors = 0;
        var messages = new List<string>();
        var work = items.Where(i => i.Selected).ToList();
        int total = work.Count;
        int done = 0;
        foreach (var it in work)
        {
            ct.ThrowIfCancellationRequested();
            it.IsBusy = true;
            it.Status = "Limpando…";
            string stepText = $"Limpando: {it.Title}…";
            progress?.Report(stepText);
            numeric?.Report((done, total, stepText));
            long before = it.SizeBytes;
            try
            {
                await Task.Run(() => CleanOne(it.Id), ct);
                // recalcula
                long after = await Task.Run(() => SizeOf(it.Id), ct);
                long gained = Math.Max(0, before - after);
                freed += gained;
                it.SizeBytes = after;
                it.Status = gained > 0 ? $"Liberados {gained / 1048576.0:N0} MB." : "Nada a remover (arquivos em uso).";
                messages.Add($"{it.Title}: {it.Status}");
            }
            catch (Exception ex)
            {
                errors++;
                it.Status = "Não foi possível concluir: " + ex.Message;
                messages.Add($"{it.Title}: {it.Status}");
            }
            finally
            {
                it.IsBusy = false;
                done++;
                numeric?.Report((done, total, done >= total ? "Concluindo…" : it.Title));
            }
        }
        return (freed, errors, messages);
    }

    private static void CleanOne(string id)
    {
        switch (id)
        {
            case "temp_user":
                EmptyDir(Environment.GetEnvironmentVariable("TEMP") ?? Path.GetTempPath(), deleteRoot: false);
                break;
            case "temp_windows":
                EmptyDir(@"C:\Windows\Temp", deleteRoot: false);
                break;
            case "thumbcache":
                DeleteGlob(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Explorer"), "thumbcache_*.db");
                DeleteGlob(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Explorer"), "iconcache_*.db");
                // reinicia o explorer para recriar
                try { foreach (var p in Process.GetProcessesByName("explorer")) p.Kill(); } catch { }
                break;
            case "wer":
                EmptyDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "WER"), false);
                EmptyDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "WER"), false);
                break;
            case "prefetch":
                DeleteGlob(@"C:\Windows\Prefetch", "*.pf");
                break;
            case "wu_cache":
                RunCmd("net stop wuauserv");
                RunCmd("net stop bits");
                EmptyDir(@"C:\Windows\SoftwareDistribution\Download", false);
                RunCmd("net start bits");
                RunCmd("net start wuauserv");
                break;
            case "do_cache":
                EmptyDir(@"C:\Windows\SoftwareDistribution\DeliveryOptimization\Cache", false);
                break;
            case "recycle":
                string? error = EmptyRecycleBin();
                if (error != null) throw new InvalidOperationException(error);
                break;
            case "minidump":
                EmptyDir(@"C:\Windows\Minidump", false);
                TryDelete(@"C:\Windows\Memory.dmp");
                break;
            case "browser_cache":
                CleanBrowserCaches();
                break;
            case "windows_old":
                // takeown + rd
                RunCmd("takeown /F C:\\Windows.old /A /R /D Y");
                RunCmd("icacls C:\\Windows.old /grant *S-1-3-4:F /T /C /Q");
                if (RunCmd("rd /s /q C:\\Windows.old") != 0)
                    throw new InvalidOperationException("não foi possível remover C:\\Windows.old (arquivos em uso ou permissão negada)");
                break;
        }
    }

    // ------------------------------------------------------------------ cache de navegadores
    private static readonly string[] BrowserCacheFolders = { "Cache", "Code Cache", "GPUCache", "Service Worker\\CacheStorage", "ShaderCache" };

    private static IEnumerable<string> BrowserProfileDirs()
    {
        var bases = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "User Data"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Edge", "User Data"),
        };
        foreach (var b in bases)
        {
            if (!Directory.Exists(b)) continue;
            // Default + Profile *
            yield return Path.Combine(b, "Default");
            foreach (var d in Directory.EnumerateDirectories(b, "Profile *"))
                yield return d;
        }
    }

    private static long BrowserCacheSize()
    {
        long total = 0;
        foreach (var profile in BrowserProfileDirs())
        {
            foreach (var sub in BrowserCacheFolders)
            {
                string p = Path.Combine(profile, sub);
                if (Directory.Exists(p)) total += DirSize(p);
            }
        }
        return total;
    }

    private static void CleanBrowserCaches()
    {
        foreach (var profile in BrowserProfileDirs())
        {
            foreach (var sub in BrowserCacheFolders)
            {
                string p = Path.Combine(profile, sub);
                if (Directory.Exists(p)) EmptyDir(p, false);
            }
        }
    }

    // ------------------------------------------------------------------ helpers
    private static long DirSize(string path)
    {
        if (!Directory.Exists(path)) return 0;
        long total = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                try { total += new FileInfo(f).Length; } catch { }
            }
        }
        catch { }
        return total;
    }
    private static long FileSize(string path) { try { return File.Exists(path) ? new FileInfo(path).Length : 0; } catch { return 0; } }
    private static long FileSizeGlob(string dir, string pattern)
    {
        if (!Directory.Exists(dir)) return 0;
        long total = 0;
        try { foreach (var f in Directory.GetFiles(dir, pattern)) try { total += new FileInfo(f).Length; } catch { } } catch { }
        return total;
    }
    private static void EmptyDir(string path, bool deleteRoot)
    {
        if (!Directory.Exists(path)) return;
        foreach (var f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            try { File.Delete(f); } catch { }
        }
        // remove subdirectories bottom-up
        foreach (var d in Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length))
        {
            try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { }
        }
    }
    private static void DeleteGlob(string dir, string pattern)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var f in Directory.GetFiles(dir, pattern))
            try { File.Delete(f); } catch { }
    }
    private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
    /// <summary>Roda um comando e devolve o código de saída (negativo se nem chegou a iniciar).</summary>
    private static int RunCmd(string cmd)
    {
        try
        {
            var psi = new ProcessStartInfo("cmd.exe", "/c " + cmd) { UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi)!;
            p.WaitForExit(60000);
            return p.HasExited ? p.ExitCode : -1;
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"RunCmd {cmd}: {ex.Message}"); return -1; }
    }

    /// <summary>Esvazia a lixeira. Devolve null em caso de sucesso ou a mensagem de erro.</summary>
    public static string? EmptyRecycleBin()
    {
        try
        {
            int hr = SHEmptyRecycleBin(IntPtr.Zero, null, 0x00000001 | 0x00000002 | 0x00000004);
            return hr == 0 ? null : $"o Windows não esvaziou a lixeira (0x{hr:X8})";
        }
        catch (Exception ex) { return ex.Message; }
    }
    private static long RecycleBinSize()
    {
        // Aproximação: soma os arquivos em $Recycle.Bin de todas as unidades.
        long total = 0;
        foreach (var d in DriveInfo.GetDrives())
        {
            if (!d.IsReady) continue;
            string rb = Path.Combine(d.RootDirectory.FullName, "$Recycle.Bin");
            total += DirSize(rb);
        }
        return total;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);
}