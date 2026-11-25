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
    private CancellationTokenSource? _previewCts;
    private bool _busy;
    private string _filter = "Todas";
    private string _previewText = "";

    public RepairPage()
    {
        InitializeComponent();
        ApplyFilter();
        UpdateUndoSummary();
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
        UpdateUndoSummary();
        UpdateRevertButton();
        Focus();
    }

    /// <summary>Fechamento da janela: interrompe reparo e leitura de estado em andamento.</summary>
    public void Shutdown()
    {
        _cts?.Cancel();
        _previewCts?.Cancel();
        _previewCts?.Dispose();
        _previewCts = null;
    }

    // ---------------- Filtro e seleção ----------------

    private void Filter_Checked(object sender, RoutedEventArgs e)
    {
        _filter = (sender as RadioButton)?.Tag?.ToString() ?? "Todas";
        ApplyFilter();
    }

    private void ToolSearch_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private IEnumerable<RepairTool> FilteredTools()
    {
        string q = ToolSearch?.Text?.Trim() ?? "";
        return RepairTools.Catalog.Where(t =>
        {
            bool byGroup = _filter switch
            {
                "Reversíveis" => t.Reversible,
                "Todas" => true,
                _ => t.Category == _filter
            };
            if (!byGroup) return false;
            return q.Length == 0
                || t.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || t.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                || t.TargetText.Contains(q, StringComparison.OrdinalIgnoreCase);
        });
    }

    private void ApplyFilter()
    {
        // O primeiro chip dispara Checked ainda durante InitializeComponent, antes dos campos x:Name existirem.
        if (ToolList is null || FilterCount is null || NoTools is null) return;

        var list = FilteredTools().ToList();
        ToolList.ItemsSource = list;
        FilterCount.Text = $"{list.Count} de {RepairTools.Catalog.Count}";
        NoTools.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ToolList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var tool = Selected;
        UpdateDetail(tool);

        _previewCts?.Cancel();
        _previewCts?.Dispose();
        _previewCts = null;
        _previewText = "";

        if (tool is null)
        {
            DetailPreview.Text = "Selecione uma ferramenta para ler o que ela vai tocar.";
            return;
        }

        _previewCts = new CancellationTokenSource();
        _ = LoadPreviewAsync(tool, _previewCts.Token);
    }

    private void UpdateDetail(RepairTool? tool)
    {
        if (tool is null)
        {
            DetailTitle.Text = "Selecione uma ferramenta";
            DetailCategory.Text = "Nenhuma seleção";
            DetailDescription.Text = "A descrição e o impacto aparecem aqui antes de confirmar.";
            DetailImpact.Text = "Impacto: —";
            DetailTarget.Text = "—";
            DetailPreview.Text = "Selecione uma ferramenta para ler o que ela vai tocar.";
            return;
        }

        DetailTitle.Text = tool.Title;
        DetailCategory.Text = tool.Category;
        DetailDescription.Text = tool.Description;
        DetailImpact.Text = "Impacto: " + tool.Impact;
        DetailTarget.Text = tool.TargetText;
        DetailPreview.Text = "Lendo estado atual ...";
    }

    private async Task LoadPreviewAsync(RepairTool tool, CancellationToken ct)
    {
        string text = await RepairTools.DescribeStateAsync(tool, ct).ConfigureAwait(true);
        if (ct.IsCancellationRequested || !ReferenceEquals(Selected, tool)) return;
        _previewText = text;
        DetailPreview.Text = text;
    }

    private void Page_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Não sequestra as letras digitadas na caixa de busca.
        if (e.OriginalSource is TextBox && e.Key != Key.Escape) return;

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

    // ---------------- Execução ----------------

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

        string preview = string.IsNullOrWhiteSpace(_previewText) ? "" : $"\nEstado atual:\n{_previewText}\n";
        string question = $"Executar \"{tool.Title}\"?\n\n{tool.Description}\n\nImpacto: {tool.Impact}{preview}\nAlvo: {tool.TargetText}";
        if (MessageBox.Show(question, "PURGEX · Corrigir erros", MessageBoxButton.YesNo,
                            MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        _busy = true;
        _cts = new CancellationTokenSource();
        SetButtons();
        SetStatus($"Executando {tool.Title} ...");
        AppendLog($"{DateTime.Now:HH:mm:ss}  INICIO  {tool.Title} · {tool.TargetText}");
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
            UpdateUndoSummary();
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
            UpdateUndoSummary();
            UpdateRevertButton();
        }
    }

    // ---------------- Estado visual ----------------

    private void SetButtons()
    {
        BtnRepairRun.IsEnabled = !_busy;
        BtnRepairRevert.IsEnabled = !_busy;
        BtnRepairCancel.IsEnabled = _busy;
        BtnRepairRun.Content = _busy ? "EXECUTANDO…" : "CONFIRMAR (ENTER)";
    }

    private void UpdateUndoSummary()
    {
        var s = RepairTools.LoadSnapshot() ?? _snapshot;
        UndoSummary.Text = s.IsEmpty
            ? "Nada para desfazer."
            : $"Última correção: {s.At:dd/MM HH:mm} · {s.Services.Count} serviços · {s.Adapters.Count} adaptadores · {s.Renames.Count} pastas";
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
