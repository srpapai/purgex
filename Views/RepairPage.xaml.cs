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
        if (_snapshotProblem.Length > 0) SetStatus("Atenção: " + _snapshotProblem);
        else if (!_snapshot.IsEmpty) SetStatus("Há uma correção anterior que ainda pode ser desfeita com R.");
    }

    /// <summary>Recarrega o registro do disco, a menos que a gravação tenha falhado nesta sessão.</summary>
    private void ReloadSnapshot()
    {
        if (_snapshotSaveFailed && !_snapshot.IsEmpty) return;
        _snapshot = RepairTools.LoadSnapshot(out _snapshotProblem) ?? new();
        _snapshotSaveFailed = false;
    }

    /// <summary>Snapshot válida para usar agora: a do disco, ou a em memória se o disco falhou.</summary>
    private RepairSnapshot CurrentSnapshot(out string problem)
    {
        if (_snapshotSaveFailed)
        {
            problem = "o registro da última correção não pôde ser gravado; R usará o estado em memória e será perdido ao fechar o app";
            return _snapshot;
        }
        var disk = RepairTools.LoadSnapshot(out problem);
        if (problem.Length > 0) _snapshotProblem = problem;
        if (disk is null && !_snapshot.IsEmpty)
        {
            problem = "arquivo de desfazer ausente; usando o estado em memória desta sessão";
            return _snapshot;
        }
        return disk ?? new();
    }

    /// <summary>Evento da janela para o histórico/toast.</summary>
    public Action<string, string, string, string> AddEvent { get; set; } = (_, _, _, _) => { };

    private RepairTool? Selected => ToolList.SelectedItem as RepairTool;

    /// <summary>Chamado ao abrir a aba: recarrega o estado salvo caso outra instância tenha revertido.</summary>
    public void Init()
    {
        ReloadSnapshot();
        UpdateUndoSummary();
        UpdateRevertButton();
        if (_snapshotProblem.Length > 0) SetStatus("Atenção: " + _snapshotProblem);
        else if (!_snapshot.IsEmpty) SetStatus("Há uma correção anterior que ainda pode ser desfeita com R.");
        else SetStatus("Selecione uma ferramenta para ver os detalhes e confirmar.");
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

    /// <summary>Usado pelo atalho da página Drivers: abre a aba já filtrada, sem executar nada.</summary>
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
            DetailPreview.Text = "Selecione uma ferramenta para ver o que será alterado.";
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
            DetailDescription.Text = "Escolha uma ferramenta na lista para ver a descrição e o impacto.";
            DetailImpact.Text = "Impacto: —";
            DetailTarget.Text = "—";
            DetailPreview.Text = "Selecione uma ferramenta para ver o que será alterado.";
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
        // Não sequestra teclas de controles interativos (busca, chips, lista, botões, combos).
        if ((e.OriginalSource is TextBox
             || e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase
             || e.OriginalSource is System.Windows.Controls.Primitives.Selector
             || e.OriginalSource is System.Windows.Controls.ComboBox)
            && e.Key != Key.Escape) return;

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
        string question = $"Executar \"{tool.Title}\"?\n\n{tool.Description}\n\nImpacto: {tool.Impact}{preview}\nO que será mexido: {tool.TargetText}";
        if (ThemedDialog.Show(question, "PURGEX \u00B7 Corrigir erros", MessageBoxButton.YesNo,
                            MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        _busy = true;
        _cts = new CancellationTokenSource();
        SetButtons();
        SetStatus($"Executando {tool.Title} ...");
        AppendLog($"{DateTime.Now:HH:mm:ss}  INICIO  {tool.Title} \u00B7 {tool.TargetText}");
        var progress = new Progress<string>(line => AppendLog("         " + line));
        try
        {
            RepairResult result = tool.Id switch
            {
                "FlushDns" => await RepairTools.RunFlushDnsAsync(line => ((System.IProgress<string>)progress).Report(line), _cts.Token),
                "Sfc" => await RepairTools.RunSfcAsync(line => ((System.IProgress<string>)progress).Report(line), _cts.Token),
                "Dism" => await RepairTools.RunDismAsync(line => ((System.IProgress<string>)progress).Report(line), _cts.Token),
                _ => await RepairTools.RunAsync(tool, _snapshot, progress, _cts.Token)
            };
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
                    _snapshotProblem = "reparo executado, mas o registro para R não pôde ser salvo: " + saveError;
                    status += " | " + _snapshotProblem;
                }
            }
            SetStatus($"{tool.Title}: {status}");
            AppendLog($"{DateTime.Now:HH:mm:ss}  {(result.Ok ? "OK    " : "FALHA ")} {tool.Title} \u00B7 {status}");
            AddEvent(result.Ok && !_snapshotSaveFailed ? "?" : "!", "PURGEX", "Corrigir erros", tool.Title + " — " + status);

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
        var snapshot = CurrentSnapshot(out string currentProblem);
        if (snapshot.IsEmpty)
        {
            SetStatus(currentProblem.Length > 0
                ? "Nada para reverter. Atenção: " + currentProblem
                : "Nada para reverter: não há uma correção registrada.");
            return;
        }
        string what =
            $"Serviços: {snapshot.Services.Count} \u00B7 adaptadores: {snapshot.Adapters.Count} \u00B7 pastas: {snapshot.Renames.Count}";
        var preview = RepairLogic.RevertPreviewLines(snapshot);
        string previewText = string.Join("\n", preview.Select(l => "• " + l));
        string warning = currentProblem.Length > 0 ? "\n\nAtenção: " + currentProblem : "";
        string question = $"Reverter estados de serviços/adaptadores da última correção?\n\n{what}\n\n" +
            $"O QUE SERÁ DESFEITO ({snapshot.At:dd/MM HH:mm}):\n{previewText}{warning}";
        if (ThemedDialog.Show(question, "PURGEX \u00B7 Corrigir erros", MessageBoxButton.YesNo,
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
            AddEvent(outcome.Ok && outcome.StorageOk ? "?" : "!", "PURGEX", "Corrigir erros", "Reverter — " + outcome.Message);

        }
        catch (Exception ex)
        {
            SetStatus("Não foi possível concluir o reparo. (" + ex.Message + ")");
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
        var s = CurrentSnapshot(out _);
        UndoSummary.Text = s.IsEmpty
            ? "Nada para desfazer."
            : $"Última correção: {s.At:dd/MM HH:mm} \u00B7 {s.Services.Count} serviços \u00B7 {s.Adapters.Count} adaptadores \u00B7 {s.Renames.Count} pastas";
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
