using System.IO;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Uma linha do diagnóstico: o que existe, o valor lido e o motivo de não existir.</summary>
public sealed record DiagnosticItem(string Group, string Name, string Value, string Detail);

/// <summary>
/// Página isolada de diagnóstico. Toda a leitura depende apenas do <see cref="SensorMonitor"/> injetado,
/// então a página pode ser instanciada e testada sem referenciar a janela principal.
/// </summary>
public partial class DiagPage : UserControl
{
    private bool _loading;

    public DiagPage() => InitializeComponent();

    /// <summary>Sensor compartilhado com a aba Sensores; atribuído pela janela ao abrir.</summary>
    public SensorMonitor? Monitor { get; set; }
    /// <summary>Atualiza o indicador do menu lateral quando houver problemas.</summary>
    public Action<bool>? SetDiagDot { get; set; }
    /// <summary>Solicita instalação do PawnIO (fluxo já existente na janela principal).</summary>
    public Action? RequestPawnIoInstall { get; set; }

    /// <summary>Força uma nova leitura. Usado pelo botão da página e pela navegação.</summary>
    public void Reload(bool force = false) => _ = LoadAsync(force);

    private void BtnDiagRefresh_Click(object sender, RoutedEventArgs e) => Reload(force: true);

    private void BtnDiagInstallPawnIO_Click(object sender, RoutedEventArgs e)
    {
        RequestPawnIoInstall?.Invoke();
    }

    private async Task LoadAsync(bool force)
    {
        if (_loading) return;
        if (Monitor is null)
        {
            DiagSub.Text = "Aguardando os sensores…";
            DiagList.ItemsSource = null;
            NoDiagText.Text = "Aguardando os sensores…";
            NoDiagPanel.Visibility = Visibility.Visible;
            return;
        }

        _loading = true;
        BtnDiagRefresh.IsEnabled = false;
        DiagSub.Text = "Verificando o que este PC consegue ler…";
        NoDiagText.Text = "Verificando…";
        NoDiagPanel.Visibility = Visibility.Visible;
        DiagList.ItemsSource = null;
        var diagNumeric = new Progress<(int done, int total, string text)>(p =>
        {
            if (DiagProgress != null)
            {
                DiagProgress.IsIndeterminate = false;
                DiagProgress.Maximum = Math.Max(1, p.total);
                DiagProgress.Value = Math.Min(p.done, Math.Max(1, p.total));
            }
            NoDiagText.Text = $"Etapa {p.done}/{p.total} · {p.text}";
        });
        try
        {
            var items = await Task.Run(() => CollectDiagnostics(Monitor, force, diagNumeric));
            DiagList.ItemsSource = items;
            NoDiagPanel.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (DiagProgress != null) { DiagProgress.Visibility = Visibility.Collapsed; DiagProgress.IsIndeterminate = true; }
            if (items.Count == 0) NoDiagText.Text = "Nenhuma verificação disponível. Clique em VERIFICAR DE NOVO.";
            DiagSub.Text = items.Count == 0 ? "Nenhuma verificação disponível." : $"{items.Count} verificações · {DateTime.Now:HH:mm:ss}";
            try
            {
                AppSettings.Load().RecordLastAction($"Verificação: {items.Count} itens");
                AppSettings.Load().Save();
            }
            catch { }

            bool monitorNotReady = Monitor is null || !Monitor.IsOpen;
            bool hasIssue = items.Any(i =>
            {
                if (i.Value.Contains("(opcional)", StringComparison.OrdinalIgnoreCase)) return false;
                bool unavailable = i.Value.Contains("indisponível", StringComparison.OrdinalIgnoreCase)
                                || i.Value.Contains("sem leitura", StringComparison.OrdinalIgnoreCase);
                if (unavailable && monitorNotReady) return false;
                return unavailable
                    || (i.Name.Contains("Administrador", StringComparison.OrdinalIgnoreCase) && i.Value.Equals("não", StringComparison.OrdinalIgnoreCase))
                    || (i.Name.Contains("PawnIO", StringComparison.OrdinalIgnoreCase) && i.Value.Contains("não instalado", StringComparison.OrdinalIgnoreCase))
                    || (i.Name.Contains("Erros de hardware", StringComparison.OrdinalIgnoreCase) && (i.Value.Contains("WHEA") && !i.Value.StartsWith("0 WHEA", StringComparison.OrdinalIgnoreCase) || i.Value.Contains("resets") && !i.Value.Contains("0 resets", StringComparison.OrdinalIgnoreCase)));
            });
            SetDiagDot?.Invoke(hasIssue);

            var actions = new System.Collections.Generic.List<string>();
            bool pawnMissing = items.Any(i => i.Name.Contains("PawnIO", StringComparison.OrdinalIgnoreCase) && i.Value.Contains("não instalado", StringComparison.OrdinalIgnoreCase));
            bool notAdmin = items.Any(i => i.Name.Contains("Administrador", StringComparison.OrdinalIgnoreCase) && i.Value.Equals("não", StringComparison.OrdinalIgnoreCase));
            if (notAdmin) actions.Add("Abra o PurgeX como administrador para liberar leituras e correções que precisam dessa permissão.");
            if (pawnMissing) actions.Add("O PawnIO não está instalado. Instale-o para liberar leituras de sensores da CPU.");
            if (actions.Count > 0)
            {
                DiagActionCard.Visibility = Visibility.Visible;
                DiagActionText.Text = string.Join(" ", actions);
                BtnDiagInstallPawnIO.Visibility = pawnMissing ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                DiagActionCard.Visibility = Visibility.Collapsed;
                BtnDiagInstallPawnIO.Visibility = Visibility.Collapsed;
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Append("Diagnóstico", ex);
            const string friendlyError = "Não foi possível concluir a verificação. Tente novamente em instantes.";
            DiagSub.Text = friendlyError;
            DiagList.ItemsSource = null;
            NoDiagText.Text = friendlyError;
            if (DiagProgress != null) DiagProgress.Visibility = Visibility.Collapsed;
            NoDiagPanel.Visibility = Visibility.Visible;
        }
        finally
        {
            BtnDiagRefresh.IsEnabled = true;
            _loading = false;
        }
    }

    /// <summary>
    /// Reúne num só lugar o estado de cada fonte que o app usa. Roda em segundo plano:
    /// NVML, D3D12, Event Log e a sonda do OpenRGB podem demorar e não devem travar a interface.
    /// </summary>
    private static List<DiagnosticItem> CollectDiagnostics(SensorMonitor monitor, bool force, IProgress<(int done, int total, string text)>? numeric = null)
    {
        var list = new List<DiagnosticItem>();
        const int total = 12;
        int step = 0;

        // Acesso
        numeric?.Report((++step, total, "Acesso"));
        bool admin = SensorMonitor.IsElevated;
        list.Add(new("Acesso", "Administrador", admin ? "sim" : "não",
            admin ? "Registro, drivers e leituras internas da CPU liberados."
                  : "Abra o PURGEX aceitando o pedido de administrador para liberar todas as áreas."));

        // Sensores
        numeric?.Report((++step, total, "LibreHardwareMonitor"));
        string lhm = monitor.IsOpen ? $"ativo \u00B7 {monitor.Rows.Count} leituras" : "iniciando…";
        list.Add(new("Sensores", "LibreHardwareMonitor", lhm,
            "CPU, placa-mãe, memória, discos e rede. Ventoinhas e tensões dependem do que a placa expõe."));

        numeric?.Report((++step, total, "PawnIO"));
        bool pawn = SensorMonitor.IsPawnIOInstalled;
        list.Add(new("Sensores", "PawnIO", pawn ? "instalado" : "não instalado",
            pawn ? "Driver da temperatura e do consumo da CPU."
                 : "Sem ele não há temperatura/consumo da CPU. Instale pelo botão CORRIGIR em Sensores."));

        numeric?.Report((++step, total, "Temperatura da CPU"));
        float? temp = monitor.CpuTemperature;
        list.Add(new("Sensores", "Temperatura da CPU", temp is float t ? $"{t:0} °C" : "sem leitura",
            temp is not null ? "Leitura do pacote via PawnIO."
                             : SensorMonitor.Explain(monitor.DiagnoseCpuSensors())));

        // Vídeo
        numeric?.Report((++step, total, "NVML"));
        bool nvml = Nvml.Available;
        list.Add(new("Vídeo", "NVML", nvml ? $"disponível \u00B7 {Nvml.Devices().Count} GPU" : "sem driver NVIDIA (opcional)",
            nvml ? $"Driver NVIDIA {Nvml.DriverVersion() ?? "—"}. Habilita detalhes e ajustes temporários de energia/clock."
                 : "GPU AMD/Intel não usam NVML; os ajustes de OC por driver não se aplicam."));

        numeric?.Report((++step, total, "Ray tracing"));
        string? dxr = GpuRtBench.CheckSupport("");
        list.Add(new("Vídeo", "Ray tracing (DXR 1.1)", dxr is null ? "com suporte" : "indisponível (opcional)",
            dxr ?? "Núcleos RT de hardware disponíveis para o benchmark DXR."));

        // Confiabilidade
        numeric?.Report((++step, total, "Erros de hardware"));
        try
        {
            var errors = OcCheck.ErrorsSince(DateTime.Now.AddDays(-7), force: force);
            list.Add(new("Confiabilidade", "Erros de hardware", $"{errors.Whea} WHEA \u00B7 {errors.GpuResets} resets",
                errors.Error ?? "Contagem dos últimos 7 dias no registro de eventos do Windows."));
        }
        catch (Exception ex)
        {
            list.Add(new("Confiabilidade", "Erros de hardware", "indisponível", ex.Message));
        }

        // Integrações
        numeric?.Report((++step, total, "Ryzen Master"));
        bool ryzen = RyzenMasterDetector.Installed();
        list.Add(new("Integrações", "Ryzen Master", ryzen ? "instalado" : "não instalado (opcional)",
            ryzen ? "Opção citada nos passos de Curve Optimizer; a BIOS continua sendo o caminho permanente."
                  : "Sem ele, os ajustes de CPU/RAM são feitos direto na BIOS."));

        numeric?.Report((++step, total, "SDK Corsair"));
        string corsairDll = Path.Combine(AppSettings.Folder, "iCUESDK.x64_2019.dll");
        bool corsair = File.Exists(corsairDll);
        list.Add(new("Integrações", "SDK Corsair", corsair ? "presente" : "não instalado (opcional)",
            corsair ? "DLL do iCUE pronta para a integração de iluminação."
                    : "Use o botão BAIXAR O SDK DA CORSAIR em Integração, se tiver hardware Corsair."));

        numeric?.Report((++step, total, "OpenRGB"));
        string openRgb = OpenRgbStatus();
        if (openRgb == "sem servidor") openRgb += " (opcional)";
        list.Add(new("Integrações", "OpenRGB", openRgb,
            "Servidor SDK em 127.0.0.1:6742. Cobre Aura, Mystic Light, RGB Fusion e outros."));

        // Ferramentas
        numeric?.Report((++step, total, "winget"));
        bool winget = AppInstaller.WingetAvailable;
        list.Add(new("Ferramentas", "winget", winget ? "disponível" : "não encontrado (opcional)",
            winget ? "Instalador dos catálogos de apps, drivers e IDE Arduino."
                   : "Instale o App Installer da Microsoft Store; em PC recém-formatado ele aparece após atualizar."));

        numeric?.Report((++step, total, "Drivers seriais"));
        list.Add(new("Ferramentas", "Drivers seriais embutidos", $"{MakerDrivers.Chips.Length} chips",
            "Drivers oficiais incluídos no pacote, instaláveis sem internet em PURGEX MAKER."));

        numeric?.Report((total, total, "Concluindo…"));
        return list;
    }

    private static string OpenRgbStatus()
    {
        try
        {
            using var tcp = new TcpClient();
            return tcp.ConnectAsync("127.0.0.1", 6742).Wait(1200) ? "servidor ativo" : "sem servidor";
        }
        catch { return "sem servidor"; }
    }
}
