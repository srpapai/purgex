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

    public NetPage() => InitializeComponent();

    /// <summary>Quando outro benchmark está ativo, o teste de rede não compete por largura de banda.</summary>
    public Func<bool> OtherTestRunning { get; set; } = () => false;

    /// <summary>Último resultado concluído, usado pelo relatório exportável.</summary>
    public IReadOnlyList<DiskHealthCard>? LastNet => _lastNet;

    public void Cancel() => _cts?.Cancel();

    private void BtnNetTest_Click(object sender, RoutedEventArgs e) => _ = RunAsync();

    private async Task RunAsync()
    {
        if (_running) { Cancel(); return; }
        if (OtherTestRunning()) { NetStatus.Text = "Termine o outro teste antes."; return; }

        _running = true;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        BtnNetTest.Content = "CANCELAR";
        NetCards.ItemsSource = null;
        NetProgress.ScaleX = 0;
        try
        {
            var cards = await NetworkTest.Run((text, frac) => Dispatcher.BeginInvoke(new Action(() =>
            {
                NetStatus.Text = text;
                NetProgress.ScaleX = Math.Clamp(frac, 0, 1);
            })), ct);
            _lastNet = cards;
            NetCards.ItemsSource = cards;
            NetStatus.Text = $"Concluído às {DateTime.Now:HH:mm:ss}. O resultado entra no relatório exportado.";
            NetProgress.ScaleX = 1;
        }
        catch (OperationCanceledException) { NetStatus.Text = "Teste cancelado."; NetProgress.ScaleX = 0; }
        catch (Exception ex) { NetStatus.Text = "Falhou: " + ex.Message; NetProgress.ScaleX = 0; }
        finally
        {
            _running = false;
            _cts?.Dispose();
            _cts = null;
            BtnNetTest.Content = "TESTAR";
        }
    }
}
