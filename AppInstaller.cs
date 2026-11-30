using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Win32;

namespace PurgeX;

/// <summary>App do catálogo "Instalar apps" (pós-formatação), instalado pelo winget.</summary>
public sealed class InstallableApp : INotifyPropertyChanged
{
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string WingetId { get; init; } = "";
    /// <summary>Começo do nome em "Aplicativos instalados" (Painel de Controle), para saber se já está instalado.</summary>
    public string DisplayPrefix { get; init; } = "";
    public bool PreSelect { get; init; } = true;

    private bool _selected, _installed;
    private string _status = "";

    public bool Selected { get => _selected; set => Set(ref _selected, value); }
    public bool Installed
    {
        get => _installed;
        set { Set(ref _installed, value); OnChanged(nameof(CanSelect)); }
    }
    public bool CanSelect => !Installed;
    public string Status { get => _status; set => Set(ref _status, value); }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? p = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
    private void Set<T>(ref T field, T value, [CallerMemberName] string? p = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnChanged(p);
    }
}

/// <summary>
/// Catálogo de apps essenciais e instalação silenciosa pelo winget (Gerenciador de Pacotes do Windows), que baixa
/// sempre a versão oficial mais recente do site do fabricante e confere o hash do instalador.
/// </summary>
public static class AppInstaller
{
    public static List<InstallableApp> Catalog() => new()
    {
        new() { Name = "Steam", Description = "Loja e biblioteca de jogos da Valve.", WingetId = "Valve.Steam", DisplayPrefix = "Steam" },
        new() { Name = "Google Chrome", Description = "Navegador do Google.", WingetId = "Google.Chrome", DisplayPrefix = "Google Chrome" },
        new() { Name = "Discord", Description = "Chat de voz e texto para jogar com os amigos.", WingetId = "Discord.Discord", DisplayPrefix = "Discord" },
        new() { Name = "Lightshot", Description = "Captura de tela rápida com a tecla Print Screen.", WingetId = "Skillbrains.Lightshot", DisplayPrefix = "Lightshot" },
        new() { Name = "7-Zip", Description = "Compactador gratuito (zip, rar, 7z). Abre e cria arquivos compactados.", WingetId = "7zip.7zip", DisplayPrefix = "7-Zip" },
        new() { Name = "WinRAR", Description = "Compactador clássico (pago após o teste). Escolha ele ou o 7-Zip.", WingetId = "RARLab.WinRAR", DisplayPrefix = "WinRAR", PreSelect = false },
        new() { Name = "VLC", Description = "Player de vídeo e música que abre qualquer formato.", WingetId = "VideoLAN.VLC", DisplayPrefix = "VLC media player" },

        // Gratuitos e verificados no winget em 26/11/2026. Os mais pesados (LibreOffice, GIMP, Audacity
        // e VS Code) começam sem seleção para não transformar a instalação padrão em uma carga grande.
        new() { Name = "Mozilla Firefox", Description = "Navegador gratuito e privado da Mozilla.", WingetId = "Mozilla.Firefox", DisplayPrefix = "Mozilla Firefox" },
        new() { Name = "Mozilla Thunderbird", Description = "Cliente de e-mail gratuito da Mozilla.", WingetId = "Mozilla.Thunderbird", DisplayPrefix = "Mozilla Thunderbird", PreSelect = false },
        new() { Name = "LibreOffice", Description = "Pacote de escritório gratuito: texto, planilhas e slides.", WingetId = "TheDocumentFoundation.LibreOffice", DisplayPrefix = "LibreOffice", PreSelect = false },
        new() { Name = "SumatraPDF", Description = "Leitor de PDF leve e rápido.", WingetId = "SumatraPDF.SumatraPDF", DisplayPrefix = "SumatraPDF" },
        new() { Name = "GIMP", Description = "Editor de imagens gratuito para retoques e desenho.", WingetId = "GIMP.GIMP", DisplayPrefix = "GIMP", PreSelect = false },
        new() { Name = "Audacity", Description = "Editor de áudio gratuito para gravar e cortar som.", WingetId = "Audacity.Audacity", DisplayPrefix = "Audacity", PreSelect = false },
        new() { Name = "KeePassXC", Description = "Gerenciador de senhas local, gratuito e sem nuvem.", WingetId = "KeePassXCTeam.KeePassXC", DisplayPrefix = "KeePassXC" },
        new() { Name = "Bitwarden", Description = "Gerenciador de senhas com sincronização gratuita.", WingetId = "Bitwarden.Bitwarden", DisplayPrefix = "Bitwarden" },
        new() { Name = "Visual Studio Code", Description = "Editor de código gratuito da Microsoft.", WingetId = "Microsoft.VisualStudioCode", DisplayPrefix = "Microsoft Visual Studio Code", PreSelect = false },
        new() { Name = "Notepad++", Description = "Editor de texto leve com realce de sintaxe.", WingetId = "Notepad++.Notepad++", DisplayPrefix = "Notepad++" },
    };

    public static string WingetPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");

    public static bool WingetAvailable => File.Exists(WingetPath);

    /// <summary>Nomes em "Aplicativos instalados" (máquina 64/32 bits e usuário atual).</summary>
    public static HashSet<string> InstalledNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        const string path = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32),
                                             (RegistryHive.CurrentUser, RegistryView.Default) })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(path);
                if (root == null) continue;
                foreach (var sub in root.GetSubKeyNames())
                {
                    using var k = root.OpenSubKey(sub);
                    if (k?.GetValue("DisplayName") is string n && !string.IsNullOrWhiteSpace(n)) names.Add(n.Trim());
                }
            }
            catch { }
        }
        return names;
    }

    public static void RefreshInstalled(IEnumerable<InstallableApp> apps) => ApplyInstalled(apps, InstalledNames());

    /// <summary>Aplica nomes já lidos (a leitura do registry pode rodar em segundo plano; aqui é só atribuição na UI).</summary>
    public static void ApplyInstalled(IEnumerable<InstallableApp> apps, HashSet<string> names)
    {
        foreach (var a in apps)
        {
            a.Installed = names.Any(n => n.StartsWith(a.DisplayPrefix, StringComparison.OrdinalIgnoreCase));
            if (a.Installed) a.Selected = false;
        }
    }

    /// <summary>Instala um app em silêncio. Retorna (ok, mensagem curta).</summary>
    public static async Task<(bool Ok, string Message)> InstallAsync(InstallableApp app, CancellationToken ct, bool upgrade = false)
    {
        var psi = new ProcessStartInfo(WingetPath,
            $"{(upgrade ? "upgrade" : "install")} --id {app.WingetId} -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        try
        {
            using var p = Process.Start(psi);
            if (p == null) return (false, "Não foi possível iniciar o winget.");
            var outTask = p.StandardOutput.ReadToEndAsync(ct);
            var errTask = p.StandardError.ReadToEndAsync(ct);
            try { await p.WaitForExitAsync(ct); }
            catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw; }
            string output = await outTask + await errTask;

            return p.ExitCode switch
            {
                0 => (true, "Instalado."),
                unchecked((int)0x8A15002B) or unchecked((int)0x8A150061) => (true, "Já estava instalado."),
                unchecked((int)0x8A150014) => (false, "Pacote não encontrado no winget."),
                unchecked((int)0x8A150008) => (false, "Falha no download: confira a internet e tente de novo."),
                _ => (false, $"Falhou (código 0x{p.ExitCode:X8}). {LastLine(output)}".Trim()),
            };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            try { ErrorLog.Append("AppInstaller.InstallAsync" + ": " + app.WingetId, ex); } catch { }
            return (false, "Não foi possível iniciar o winget: " + ex.Message);
        }
    }

    /// <summary>Última linha útil da saída do winget (sem as barras de progresso).</summary>
    private static string LastLine(string output) =>
        output.Split('\n', '\r').Select(l => l.Trim())
              .LastOrDefault(l => l.Length > 3 && !l.All(c => "-\\|/█▒ ".Contains(c)) && !l.Contains("KB /") && !l.Contains("MB /")) ?? "";
}
