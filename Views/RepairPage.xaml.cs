using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PurgeX;

/// <summary>
/// Aba CORRIGIR ERROS: 15 reparos de rede, dispositivos e Windows. Cada ação pede confirmação
/// (Enter ou botão) e as mudanças de serviço/adaptador ficam em repair-undo.json para a tecla R.
/// </summary>
public partial class RepairPage : UserControl
{
    private readonly StringBuilder _log = new();
    private RepairSnapshot _snapshot = RepairTools.LoadSnapshot() ?? new();
    private CancellationTokenSource? _cts;
    private bool _busy;

    public RepairPage()
    {
        InitializeComponent();
        ToolList.ItemsSource = RepairTools.Catalog;
        UpdateRevertButton();
        if (!_snapshot.IsEmpty) SetStatus("Há uma correção anterior que ainda pode ser desfeita com R.");
    }

    /// <summary>Evento da janela para o histórico/toast.</summary>
    public Action<string, string, string, string> AddEvent { get; set; } = (_, _, _, _) => { };

    private RepairTool? Selected => ToolList.SelectedItem as RepairTool;

    /// <summary>Chamado ao abrir a aba: recarrega o estado salvo caso outra instância tenha revertido.</summary>
    public void Init()
    {
        _snapshot = RepairTools.LoadSnapshot() ?? new();
        UpdateRevertButton();
        Focus();
    }

    /// <summary>Fechamento da janela: interrompe qualquer reparo em andamento.</summary>
    public void Shutdown() => _cts?.Cancel();

    private void ToolList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Selected is RepairTool t)
            SelectedToolText.Text = $"{t.Category} · {t.Title}";
        else
            SelectedToolText.Text = "Selecione uma ferramenta e pressione Enter.";
    }

    private void Page_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_busy)
        {
            if (e.Key == Key.Escape) { _cts?.Cancel(); e.Handled = true; }
            return;
        }
        if (e.Key == Key.Enter)
        {
            _ = RunSelectedAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.R)
        {
            _ = RevertAsync();
            e.Handled = true;
        }
    }

    private async void BtnRepairRun_Click(object sender, RoutedEventArgs e) => await RunSelectedAsync();

    private async void BtnRepairRevert_Click(object sender, RoutedEventArgs e) => await RevertAsync();

    private void BtnRepairCancel_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private async Task RunSelectedAsync()
    {
        if (_busy) return;
        var tool = Selected;
        if (tool is null)
        {
            SetStatus("Selecione uma ferramenta antes de confirmar.");
            return;
        }

        string detail = tool.TargetText;
        string question = $"Executar \"{tool.Title}\"?\n\n{tool.Description}\n\n{tool.Impact}\n\n{tool.TargetText}";
        if (MessageBox.Show(question, "PURGEX · Corrigir erros", MessageBoxButton.YesNo,
                            MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        _busy = true;
        _cts = new CancellationTokenSource();
        SetButtons();
        SetStatus($"Executando {tool.Title} ...");
        AppendLog($"{DateTime.Now:HH:mm:ss}  INICIO  {tool.Title} · {detail}");
        var progress = new Progress<string>(line => AppendLog("         " + line));
        try
        {
            var result = await RepairTools.RunAsync(tool, _snapshot, progress, _cts.Token);
            tool.LastStatus = result.Ok ? "OK" : "FALHOU";
            if (!_snapshot.IsEmpty) RepairTools.SaveSnapshot(_snapshot);
            SetStatus($"{tool.Title}: {result.Message}");
            AppendLog($"{DateTime.Now:HH:mm:ss}  {(result.Ok ? "OK    " : "FALHA ")} {tool.Title} · {result.Message}");
            AddEvent(result.Ok ? "?" : "!", "PURGEX", "Corrigir erros", tool.Title + " — " + result.Message);
            if (result.Output.Length > 0)
                foreach (string line in result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    AppendLog("         " + line);
        }
        catch (Exception ex)
        {
            tool.LastStatus = "FALHOU";
            SetStatus($"{tool.Title}: falhou — {ex.Message}");
            AppendLog($"{DateTime.Now:HH:mm:ss}  FALHA  {ex.Message}");
            AddEvent("!", "PURGEX", "Corrigir erros", ex.Message);
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            _busy = false;
            SetButtons();
            UpdateRevertButton();
            ToolList.Items.Refresh();
        }
    }

    private async Task RevertAsync()
    {
        if (_busy) return;
        var snapshot = RepairTools.LoadSnapshot() ?? _snapshot;
        if (snapshot.IsEmpty)
        {
            SetStatus("Nada para reverter: não há uma correção registrada.");
            return;
        }
        string what =
            $"Serviços: {snapshot.Services.Count} · adaptadores: {snapshot.Adapters.Count} · pastas: {snapshot.Renames.Count}";
        if (MessageBox.Show($"Reverter estados de serviços/adaptadores da última correção?\n\n{what}",
                            "PURGEX · Corrigir erros", MessageBoxButton.YesNo,
                            MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        _busy = true;
        _cts = new CancellationTokenSource();
        SetButtons();
        SetStatus("Revertendo estado anterior ...");
        AppendLog($"{DateTime.Now:HH:mm:ss}  REVERTER  {what}");
        var progress = new Progress<string>(line => AppendLog("         " + line));
        try
        {
            var result = await RepairTools.RevertAsync(snapshot, progress, _cts.Token);
            if (result.Ok) RepairTools.ClearSnapshot();
            _snapshot = result.Ok ? new() : snapshot;
            SetStatus(result.Message);
            AppendLog($"{DateTime.Now:HH:mm:ss}  {(result.Ok ? "OK    " : "FALHA ")} {result.Message}");
            AddEvent(result.Ok ? "?" : "!", "PURGEX", "Corrigir erros", "Reverter — " + result.Message);
        }
        catch (Exception ex)
        {
            SetStatus($"Falhou: {ex.Message}");
            AppendLog($"{DateTime.Now:HH:mm:ss}  FALHA  {ex.Message}");
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            _busy = false;
            SetButtons();
            UpdateRevertButton();
        }
    }

    private void SetButtons()
    {
        BtnRepairRun.IsEnabled = !_busy;
        BtnRepairRevert.IsEnabled = !_busy;
        BtnRepairCancel.IsEnabled = _busy;
        BtnRepairRun.Content = _busy ? "EXECUTANDO…" : "CONFIRMAR (ENTER)";
    }

    private void UpdateRevertButton()
        => BtnRepairRevert.IsEnabled = !_busy && !(RepairTools.LoadSnapshot() ?? _snapshot).IsEmpty;

    private void SetStatus(string text) => RepairStatus.Text = text;

    private void AppendLog(string line)
    {
        _log.AppendLine(line);
        while (_log.Length > 24000) _log.Remove(0, Math.Min(2000, _log.Length));
        RepairLog.Text = _log.ToString();
        RepairLog.ScrollToEnd();
    }
}
