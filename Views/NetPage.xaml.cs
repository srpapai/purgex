using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>
/// Página isolada do teste de rede. O resultado fica disponível em <see cref="LastNet"/> para o relatório
/// e o cancelamento é independente da janela (o teste pode seguir enquanto se navega para outra aba).
/// </summary>
public partial class NetPage : UserControl
{
    private CancellationTokenSource? _cts;
    private bool _running;
    private List<DiskHealthCard>? _lastNet;

    public NetPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => { if (_quickChecked) return; _quickChecked = true; await RunQuickCheckAsync(); };
    }

    private bool _quickChecked;
    private bool _quickRunning;

    /// <summary>Quando outro benchmark está ativo, o teste de rede não compete por largura de banda.</summary>
    public Func<bool> OtherTestRunning { get; set; } = () => false;

    /// <summary>Último resultado concluído, usado pelo relatório exportável.</summary>
    public IReadOnlyList<DiskHealthCard>? LastNet => _lastNet;

    public void Cancel() => _cts?.Cancel();

    private void BtnNetTest_Click(object sender, RoutedEventArgs e) => _ = RunAsync();

    private async void BtnNetQuick_Click(object sender, RoutedEventArgs e) => await RunQuickCheckAsync();

    private async Task RunQuickCheckAsync()
    {
        if (_quickRunning) return;
        _quickRunning = true;
        BtnNetQuick.IsEnabled = false;
        NetQuickStatus.Text = "Verificando conexão...";
        NetQuickIcon.Text = "\uE946";
        try
        {
            bool hasNet = NetworkInterface.GetIsNetworkAvailable();
            if (!hasNet)
            {
                NetQuickStatus.Text = "Sem conexão de rede detectada.";
                NetQuickIcon.Text = "\uEA39";
                return;
            }

            long? latencyMs = null;
            string? err = null;
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync("1.1.1.1", 2500);
                if (reply.Status == IPStatus.Success) latencyMs = reply.RoundtripTime;
                else err = reply.Status.ToString();
            }
            catch (Exception ex) { err = ex.GetType().Name; }

            if (latencyMs.HasValue)
            {
                NetQuickStatus.Text = $"Conectado · latência aproximada: {latencyMs.Value} ms (1.1.1.1).";
                NetQuickIcon.Text = "\uE73E";
            }
            else
            {
                NetQuickStatus.Text = $"Conectado, mas o teste de latência não respondeu ({err ?? "sem resposta"}).";
                NetQuickIcon.Text = "\uE7BA";
            }
        }
        catch (Exception ex)
        {
            NetQuickStatus.Text = "Não foi possível verificar a conexão agora. (" + ex.Message + ")";
            NetQuickIcon.Text = "\uEA39";
        }
        finally
        {
            _quickRunning = false;
            BtnNetQuick.IsEnabled = true;
        }
    }

    private async Task RunAsync()
    {
        if (_running) { Cancel(); return; }
        if (OtherTestRunning()) { NetStatus.Text = "Termine o outro teste antes."; return; }

        _running = true;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        BtnNetTest.Content = "CANCELAR";
        System.Windows.Automation.AutomationProperties.SetName(BtnNetTest, "Cancelar teste de rede");
        NetCards.ItemsSource = null;
        NoNetPanel.Visibility = Visibility.Visible;
        NoNetText.Text = "Testando conexão... aguarde.";
        NetProgress.ScaleX = 0;
        try
        {
            var cards = await NetworkTest.Run((text, frac) => Dispatcher.BeginInvoke(new Action(() =>
            {
                NetStatus.Text = text;
                NetProgress.ScaleX = Math.Clamp(frac, 0, 1);
            })), ct);
            var list = cards?.ToList() ?? new List<DiskHealthCard>();
            _lastNet = list;
            NetCards.ItemsSource = list;
            NoNetPanel.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            NoNetText.Text = "Nenhum resultado disponível. Clique em TESTAR para tentar novamente.";
            NetStatus.Text = list.Count == 0
                ? "O teste terminou, mas não foi possível obter resultado. Tente novamente."
                : $"Concluído às {DateTime.Now:HH:mm:ss}. Você pode salvar essas informações no relatório do sistema.";
            NetProgress.ScaleX = 1;
        }
        catch (OperationCanceledException) { NetStatus.Text = "Teste cancelado."; NetProgress.ScaleX = 0; NoNetPanel.Visibility = Visibility.Visible; NoNetText.Text = "Teste cancelado. Clique em TESTAR para tentar novamente."; }
        catch (Exception ex) { NetStatus.Text = "Não foi possível concluir o teste de rede. Verifique sua conexão e tente novamente. (" + ex.Message + ")"; NetProgress.ScaleX = 0; NoNetPanel.Visibility = Visibility.Visible; NoNetText.Text = "O teste falhou. Clique em TESTAR para tentar novamente."; }
        finally
        {
            _running = false;
            _cts?.Dispose();
            _cts = null;
            BtnNetTest.Content = "TESTAR";
        System.Windows.Automation.AutomationProperties.SetName(BtnNetTest, "Testar rede");
        }
    }
}
