using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace PurgeX;

/// <summary>
/// Página isolada de sensores. A view agrupada é criada aqui a partir do monitor injetado;
/// a janela só avisa quando as leituras mudam ou quando o monitor abre.
/// </summary>
public partial class SensorsPage : UserControl
{
    private ICollectionView? _view;
    private string? _category;
    private string _search = "";
    private SensorMonitor? _energyMonitor;

    public SensorsPage() => InitializeComponent();

    private SensorMonitor? _monitor;

    /// <summary>Monitor compartilhado com o resto do app. Deve ser definido antes de <see cref="Bind"/>.</summary>
    public SensorMonitor? Monitor
    {
        get => _monitor;
        set
        {
            _monitor = value;
            if (SensorEnergyOverview is not null)
            {
                SensorEnergyOverview.Monitor = value;
                if (!ReferenceEquals(_energyMonitor, value) && value is not null)
                {
                    _energyMonitor = value;
                    _ = SensorEnergyOverview.ReloadAsync();
                }
            }
        }
    }

    /// <summary>
    /// Ponte com a navegação da janela. Usa o mesmo padrão das outras páginas (Runtime.NavigateTo):
    /// a DashPage sempre recebe o Runtime na inicialização e serve de fonte quando não há injeção direta.
    /// </summary>
    public PerfRuntime? Runtime { get; set; }

    public string Status
    {
        get => SensorStatusText?.Text ?? "";
        set
        {
            if (SensorStatusText == null) return;
            SensorStatusText.Text = value;
            bool isError = IsErrorStatus(value);
            SensorStatusText.SetResourceReference(TextBlock.ForegroundProperty, isError ? "Warn" : "Muted");
            SensorStatusIcon?.SetResourceReference(TextBlock.ForegroundProperty, isError ? "Warn" : "Info");
        }
    }

    /// <summary>Infere o tom do status: mensagens de falha viram aviso, as demais voltam ao tom normal.</summary>
    private static bool IsErrorStatus(string text)
    {
        string[] markers = { "indisponível", "indisponíveis", "não foi possível", "falhou", "erro" };
        return markers.Any(m => text.Contains(m, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Liga a grade ao monitor depois da injeção de dependência.</summary>
    public void Bind()
    {
        if (Monitor is null) return;
        _view = CollectionViewSource.GetDefaultView(Monitor.Rows);
        _view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SensorRow.Hardware)));
        SensorGrid.ItemsSource = _view;
        UpdateEmptyState();
    }

    /// <summary>Texto de status escrito pelo timer da janela.</summary>
    public void UpdateStatus()
    {
        if (Monitor is { IsOpen: true })
            Status = $"{Monitor.Rows.Count} sensores \u00B7 atualizado {DateTime.Now:HH:mm:ss}";
        UpdateEmptyState();
        SensorLiveChart.Push(Monitor?.CpuTemperature, Runtime?.MainGpuTemp());
    }

    /// <summary>Chips de categoria, criados depois que o monitor termina de abrir.</summary>
    public void AddCategoryChips()
    {
        CategoryChips.Children.Clear();
        _category = null;
        _search = "";
        SensorSearch.Text = "";
        AddChip("Todos", null, isChecked: true);
        if (Monitor is null) return;
        foreach (var c in Monitor.Rows.Select(r => r.Category).Distinct().OrderBy(x => x))
            AddChip(c, c);
        RefreshSources();
        UpdateEmptyState();
    }

    /// <summary>Inclui categorias que chegaram depois (discos/rede), sem limpar busca ou seleção do usuário.</summary>
    public void AddMissingCategoryChips()
    {
        if (Monitor is null) return;
        var existing = new HashSet<string>(
            CategoryChips.Children.OfType<RadioButton>().Select(r => r.Content?.ToString() ?? ""),
            StringComparer.OrdinalIgnoreCase);
        foreach (string category in Monitor.Rows.Select(r => r.Category).Distinct().OrderBy(x => x))
            if (!existing.Contains(category)) AddChip(category, category);
        RefreshSources();
        UpdateEmptyState();
    }

    public void RefreshSources()
    {
        if (SensorSources == null) return;
        SensorSources.Children.Clear();

        string lhm = Monitor is { IsOpen: true } ? $"ativo \u00B7 {Monitor.Rows.Count} leituras" : "iniciando…";
        AddSourceChip("Leitor de sensores", lhm, "CPU, placa-mãe, memória, discos e rede");

        string pawn = SensorMonitor.IsPawnIOInstalled ? "instalado" : "não instalado";
        AddSourceChip("PawnIO (CPU)", pawn, "Ajuda a ler temperatura e consumo da CPU");

        string nvml = Nvml.Available ? "disponível" : "não detectado";
        AddSourceChip("NVIDIA (NVML)", nvml, "Leituras extras para placas NVIDIA");

        string admin = SensorMonitor.IsElevated ? "sim" : "não";
        AddSourceChip("Administrador", admin, "Permite leituras mais completas do hardware");

        float? temp = Monitor?.CpuTemperature;
        string value = temp is float t ? $"{t:0} °C" : "sem leitura";
        string note = temp is not null ? "temperatura do pacote" : Monitor?.DiagnoseCpuSensors() switch
        {
            SensorMonitor.CpuSensorProblem.NotElevated => "abra o PurgeX como administrador",
            SensorMonitor.CpuSensorProblem.PawnIOMissing => "instale o PawnIO para ler a CPU",
            SensorMonitor.CpuSensorProblem.ReadFailed => "driver presente, mas a leitura falhou",
            _ => ""
        };
        AddSourceChip("CPU", value, note);
    }

    private void AddChip(string label, string? category, bool isChecked = false)
    {
        var chip = new RadioButton
        {
            Content = label,
            GroupName = "Category",
            Style = (Style)FindResource("Chip"),
            IsChecked = isChecked
        };
        chip.Checked += (_, _) => { _category = category; ApplySensorFilter(); };
        CategoryChips.Children.Add(chip);
    }

    private void SensorSearch_Changed(object sender, TextChangedEventArgs e)
    {
        _search = SensorSearch.Text.Trim();
        ApplySensorFilter();
    }

    private void ApplySensorFilter()
    {
        if (_view is null) { UpdateEmptyState(); return; }
        if (_category == null && _search.Length == 0) _view.Filter = null;
        else
        {
            _view.Filter = o =>
            {
                var r = (SensorRow)o;
                return (_category == null || r.Category == _category)
                    && (_search.Length == 0
                        || r.Name.Contains(_search, StringComparison.OrdinalIgnoreCase)
                        || r.Hardware.Contains(_search, StringComparison.OrdinalIgnoreCase)
                        || r.Category.Contains(_search, StringComparison.OrdinalIgnoreCase));
            };
        }
        _view.Refresh();
        UpdateEmptyState();
    }

    private void UpdateEmptyState()
    {
        if (NoSensorsText == null || SensorCountText == null) return;
        int total = Monitor?.Rows.Count ?? 0;
        int shown = 0;
        if (_view != null)
        {
            foreach (var _ in _view) shown++;
        }
        bool filtering = !string.IsNullOrWhiteSpace(_search) || _category != null;
        SensorCountText.Text = total == 0 ? "" : filtering ? $"{shown} de {total} sensores" : $"{total} sensores";

        bool empty = _view != null && shown == 0;
        NoSensorsPanel.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        NoSensorsText.Text = total == 0
            ? "Nenhum sensor disponível no momento."
            : "Nenhum sensor encontrado para esse filtro.";
    }

    private void AddSourceChip(string label, string value, string note)
    {
        var border = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 8, 8)
        };
        border.SetResourceReference(Border.BackgroundProperty, "Card");
        border.SetResourceReference(Border.BorderBrushProperty, "Line");

        var stack = new StackPanel();
        var titleText = new TextBlock
        {
            Text = label,
            FontSize = 10,
            FontWeight = FontWeights.Bold
        };
        titleText.SetResourceReference(TextBlock.ForegroundProperty, "Faint");
        stack.Children.Add(titleText);

        var valueText = new TextBlock
        {
            Text = value,
            FontSize = 13,
            Margin = new Thickness(0, 2, 0, 0)
        };
        valueText.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        stack.Children.Add(valueText);

        if (!string.IsNullOrWhiteSpace(note))
        {
            var noteText = new TextBlock
            {
                Text = note,
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0)
            };
            noteText.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            stack.Children.Add(noteText);
        }
        border.Child = stack;
        SensorSources.Children.Add(border);
    }

    /// <summary>Atalho para a página de energia: mesmo padrão do SystemGo_Click (Tag → Runtime.NavigateTo).</summary>
    private void SensorGo_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string page }) return;
        var runtime = Runtime;
        if (runtime == null && Window.GetWindow(this)?.FindName("PageDash") is DashPage dash)
            runtime = dash.Runtime;
        runtime?.NavigateTo(page);
    }
}
