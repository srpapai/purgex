using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PurgeX;

/// <summary>
/// Aba CORRIGIR ERROS: 15 reparos de rede, dispositivos e Windows. Cada aÃ§Ã£o pede confirmaÃ§Ã£o
/// (Enter ou botÃ£o) e as mudanÃ§as de serviÃ§o/adaptador ficam em repair-undo.json para a tecla R.
/// </summary>
public partial class RepairPage : UserControl
{
    private readonly StringBuilder _log = new();
    private RepairSnapshot _snapshot = new();
    private string _snapshotProblem = "";
    private bool _snapshotSaveFailed;
    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _previewCts;
    private bool _busy;
    private string _filter = "Todas";
    private string _previewText = "";

    public RepairPage()
    {
        InitializeComponent();
        ReloadSnapshot();
        ApplyFilter();
        UpdateUndoSummary();
        UpdateRevertButton();
        if (_snapshotProblem.Length > 0) SetStatus("AtenÃ§Ã£o: " + _snapshotProblem);
        else if (!_snapshot.IsEmpty) SetStatus("HÃ¡ uma correÃ§Ã£o anterior que ainda pode ser desfeita com R.");
    }

    /// <summary>Recarrega o registro do disco, a menos que a gravaÃ§Ã£o tenha falhado nesta sessÃ£o.</summary>
    private void ReloadSnapshot()
    {
        if (_snapshotSaveFailed && !_snapshot.IsEmpty) return;
        _snapshot = RepairTools.LoadSnapshot(out _snapshotProblem) ?? new();
        _snapshotSaveFailed = false;
    }

    /// <summary>Snapshot vÃ¡lida para usar agora: a do disco, ou a em memÃ³ria se o disco falhou.</summary>
    private RepairSnapshot CurrentSnapshot(out string problem)
    {
        if (_snapshotSaveFailed)
        {
            problem = "o registro da Ãºltima correÃ§Ã£o nÃ£o pÃ´de ser gravado; R usarÃ¡ o estado em memÃ³ria e serÃ¡ perdido ao fechar o app";
            return _snapshot;
        }
        var disk = RepairTools.LoadSnapshot(out problem);
        if (problem.Length > 0) _snapshotProblem = problem;
        if (disk is null && !_snapshot.IsEmpty)
        {
            problem = "arquivo de desfazer ausente; usando o estado em memÃ³ria desta sessÃ£o";
            return _snapshot;
        }
        return disk ?? new();
    }

    /// <summary>Evento da janela para o histÃ³rico/toast.</summary>
    public Action<string, string, string, string> AddEvent { get; set; } = (_, _, _, _) => { };

    private RepairTool? Selected => ToolList.SelectedItem as RepairTool;

    /// <summary>Chamado ao abrir a aba: recarrega o estado salvo caso outra instÃ¢ncia tenha revertido.</summary>
    public void Init()
    {
        ReloadSnapshot();
        UpdateUndoSummary();
        UpdateRevertButton();
        if (_snapshotProblem.Length > 0) SetStatus("AtenÃ§Ã£o: " + _snapshotProblem);
        else if (!_snapshot.IsEmpty) SetStatus("HÃ¡ uma correÃ§Ã£o anterior que ainda pode ser desfeita com R.");
        else SetStatus("Nada para desfazer. Selecione uma ferramenta e confirme com Enter.");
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

    // ---------------- Filtro e seleÃ§Ã£o ----------------

    /// <summary>Usado pelo atalho da pÃ¡gina Drivers: abre a aba jÃ¡ filtrada, sem executar nada.</summary>
    public void SetCategoryFilter(string category)
    {
        _filter = category;
        if (ToolSearch != null) ToolSearch.Text = "";
        foreach (var chip in RepairFilterChips.Children.OfType<RadioButton>())
            if (chip.Tag?.ToString() == category) chip.IsChecked = true;
        ApplyFilter();
    }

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
                "ReversÃ­veis" => t.Reversible,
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
            DetailCategory.Text = "Nenhuma seleÃ§Ã£o";
            DetailDescription.Text = "A descriÃ§Ã£o e o impacto aparecem aqui antes de confirmar.";
            DetailImpact.Text = "Impacto: â€”";
            DetailTarget.Text = "â€”";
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
        // NÃ£o sequestra as letras digitadas na caixa de busca.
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

    // ---------------- ExecuÃ§Ã£o ----------------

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
        if (ThemedDialog.Show(question, "PURGEX Â· Corrigir erros", MessageBoxButton.YesNo,
                            MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        _busy = true;
        _cts = new CancellationTokenSource();
        SetButtons();
        SetStatus($"Executando {tool.Title} ...");
        AppendLog($"{DateTime.Now:HH:mm:ss}  INICIO  {tool.Title} Â· {tool.TargetText}");
        var progress = new Progress<string>(line => AppendLog("         " + line));
        try
        {
            var result = await RepairTools.RunAsync(tool, _snapshot, progress, _cts.Token);
            tool.LastStatus = result.Ok ? "OK" : "FALHOU";
            string status = result.Message;
            if (!_snapshot.IsEmpty)
            {
                bool saved = RepairTools.TrySaveSnapshot(_snapshot, out string saveError);
                _snapshotSaveFailed = !saved;
                if (saved)
                {
                    _snapshotProblem = "";
                }
                else
                {
                    _snapshotProblem = "reparo executado, mas o registro para R nÃ£o pÃ´de ser salvo: " + saveError;
                    status += " | " + _snapshotProblem;
                }
            }
            SetStatus($"{tool.Title}: {status}");
            AppendLog($"{DateTime.Now:HH:mm:ss}  {(result.Ok ? "OK    " : "FALHA ")} {tool.Title} Â· {status}");
            AddEvent(result.Ok && !_snapshotSaveFailed ? "?" : "!", "PURGEX", "Corrigir erros", tool.Title + " â€” " + status);
            if (result.Output.Length > 0)
                foreach (string line in result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    AppendLog("         " + line);
        }
        catch (Exception ex)
        {
            tool.LastStatus = "FALHOU";
            SetStatus($"{tool.Title}: falhou â€” {ex.Message}");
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
        var snapshot = CurrentSnapshot(out string currentProblem);
        if (snapshot.IsEmpty)
        {
            SetStatus(currentProblem.Length > 0
                ? "Nada para reverter. AtenÃ§Ã£o: " + currentProblem
                : "Nada para reverter: nÃ£o hÃ¡ uma correÃ§Ã£o registrada.");
            return;
        }
        string what =
            $"ServiÃ§os: {snapshot.Services.Count} Â· adaptadores: {snapshot.Adapters.Count} Â· pastas: {snapshot.Renames.Count}";
        var preview = RepairLogic.RevertPreviewLines(snapshot);
        string previewText = string.Join("\n", preview.Select(l => "â€¢ " + l));
        string warning = currentProblem.Length > 0 ? "\n\nAtenÃ§Ã£o: " + currentProblem : "";
        string question = $"Reverter estados de serviÃ§os/adaptadores da Ãºltima correÃ§Ã£o?\n\n{what}\n\n" +
            $"O QUE SERÃ DESFEITO ({snapshot.At:dd/MM HH:mm}):\n{previewText}{warning}";
        if (ThemedDialog.Show(question, "PURGEX Â· Corrigir erros", MessageBoxButton.YesNo,
                            MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        foreach (string line in preview) AppendLog("         PREVIA  " + line);

        _busy = true;
        _cts = new CancellationTokenSource();
        SetButtons();
        SetStatus("Revertendo estado anterior ...");
        AppendLog($"{DateTime.Now:HH:mm:ss}  REVERTER  {what}");
        var progress = new Progress<string>(line => AppendLog("         " + line));
        try
        {
            var outcome = await RepairTools.RevertDetailedAsync(snapshot, progress, _cts.Token);
            _snapshot = outcome.Remaining;
            _snapshotSaveFailed = !outcome.StorageOk;
            _snapshotProblem = outcome.StorageOk ? "" : outcome.StorageProblem;
            SetStatus(outcome.Message);
            AppendLog($"{DateTime.Now:HH:mm:ss}  {(outcome.Ok ? "OK    " : "FALHA ")} {outcome.Message}");
            AddEvent(outcome.Ok && outcome.StorageOk ? "?" : "!", "PURGEX", "Corrigir erros", "Reverter â€” " + outcome.Message);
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
        BtnRepairRun.Content = _busy ? "EXECUTANDOâ€¦" : "CONFIRMAR (ENTER)";
    }

    private void UpdateUndoSummary()
    {
        var s = CurrentSnapshot(out _);
        UndoSummary.Text = s.IsEmpty
            ? "Nada para desfazer."
            : $"Ãšltima correÃ§Ã£o: {s.At:dd/MM HH:mm} Â· {s.Services.Count} serviÃ§os Â· {s.Adapters.Count} adaptadores Â· {s.Renames.Count} pastas";
    }

    private void UpdateRevertButton()
        => BtnRepairRevert.IsEnabled = !_busy && !CurrentSnapshot(out _).IsEmpty;

    private void SetStatus(string text) => RepairStatus.Text = text;

    private void AppendLog(string line)
    {
        _log.AppendLine(line);
        while (_log.Length > 24000) _log.Remove(0, Math.Min(2000, _log.Length));
        RepairLog.Text = _log.ToString();
        RepairLog.ScrollToEnd();
    }
}
