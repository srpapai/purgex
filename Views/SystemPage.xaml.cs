using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>
/// Página isolada de Sistema. A janela injeta as categorias coletadas e um callback para atualizar
/// as unidades; o botão de relatório é ligado ao handler da janela, que continua com o estado global.
/// </summary>
public partial class SystemPage : UserControl
{
    private static readonly Dictionary<string, string> Hints = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Sistema operacional"] = "Versão, build e dados da instalação do Windows.",
        ["Placa-mãe e BIOS"] = "Fabricante, modelo do computador e versão da BIOS.",
        ["Processador"] = "Modelo do CPU, núcleos, cache e virtualização.",
        ["Memória RAM"] = "Módulos instalados, velocidade, canais e tensão.",
        ["Placa de vídeo"] = "Modelo da GPU, memória, drivers e leituras ao vivo.",
        ["Armazenamento"] = "Unidades, espaço livre e uso de cada disco.",
    };

    private IReadOnlyList<InfoNode> _allCategories = Array.Empty<InfoNode>();
    private string _search = "";

    public SystemPage() => InitializeComponent();

    public string Status
    {
        get => SystemStatusText?.Text ?? "";
        set { if (SystemStatusText != null) SystemStatusText.Text = value; }
    }

    public Button ReportButton => BtnReport;

    /// <summary>
    /// Ponte com a navegação da janela. Usa o mesmo padrão das outras páginas (Runtime.NavigateTo):
    /// a DashPage sempre recebe o Runtime na inicialização e serve de fonte quando não há injeção direta.
    /// </summary>
    public PerfRuntime? Runtime { get; set; }

    public IEnumerable<InfoNode>? Categories => _allCategories;

    public object? SelectedCategory => InfoCategories.SelectedItem;

    public bool StorageVisible => DrivesPanel.IsVisible;

    /// <summary>Monitor compartilhado de sensores, injetado pela janela.</summary>
    public SensorMonitor? Monitor { get; set; }

    /// <summary>GPUs coletadas pela janela; a primeira é considerada a principal.</summary>
    public IReadOnlyList<GpuInfo> Gpus { get; set; } = Array.Empty<GpuInfo>();

    /// <summary>Chamado quando a categoria Armazenamento é selecionada.</summary>
    public Action? RefreshDrives { get; set; }

    public void SetCategories(IEnumerable<InfoNode> info, int selectedIndex)
    {
        _allCategories = info?.ToList() ?? new List<InfoNode>();
        ApplyFilter(selectedIndex);
    }

    public void SetDrives(IEnumerable<DriveCard> drives)
    {
        var list = drives?.ToList() ?? new List<DriveCard>();
        DriveCards.ItemsSource = list;
        NoDrivesText.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public void SetDrivesSummary(string text) => DrivesSummary.Text = text;

    /// <summary>Atualiza os discos físicos dentro da categoria Armazenamento após hotplug.</summary>
    public async Task RefreshStorageNodeAsync()
    {
        if (_allCategories.Count == 0) return;
        if (_allCategories.FirstOrDefault(c => c.Header == "Armazenamento") is not { } storage) return;

        // Hotplug: a visão geral só é lida quando a categoria está aberta. Busy evita
        // repetir a leitura caso ShowCategory tenha acabado de disparar o reload.
        if (SystemDiskOverview.Visibility == Visibility.Visible && !SystemDiskOverview.Busy)
            await SystemDiskOverview.ReloadAsync();

        await Task.Run(() => SystemInfoCollector.RefreshDisks(storage));
        if (ReferenceEquals(InfoCategories.SelectedItem, storage))
            ShowCategory(storage);
    }

    private void ApplyFilter(int preferredIndex = -1)
    {
        IEnumerable<InfoNode> filtered = _allCategories;
        if (!string.IsNullOrWhiteSpace(_search))
        {
            filtered = _allCategories.Where(MatchesSearch).ToList();
        }

        var list = filtered.ToList();
        InfoCategories.ItemsSource = list;
        NoCategoriesText.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        InfoCategories.Visibility = list.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        if (list.Count == 0)
        {
            InfoTitle.Text = "Nenhuma informação encontrada";
            InfoHint.Text = string.IsNullOrWhiteSpace(_search) ? "As informações do PC ainda não foram carregadas." : "Tente outro termo de busca.";
            InfoHint.Visibility = Visibility.Visible;
            InfoDetails.ItemsSource = null;
            DrivesPanel.Visibility = Visibility.Collapsed;
            return;
        }

        int idx = preferredIndex >= 0 && preferredIndex < list.Count ? preferredIndex : 0;
        if (InfoCategories.SelectedItem is InfoNode current)
        {
            int currentIdx = list.FindIndex(n => ReferenceEquals(n, current) || string.Equals(n.Header, current.Header, StringComparison.OrdinalIgnoreCase));
            if (currentIdx >= 0) idx = currentIdx;
        }
        InfoCategories.SelectedIndex = idx;
        if (InfoCategories.SelectedItem == null && list.Count > 0)
        {
            InfoCategories.SelectedIndex = 0;
            ShowCategory(list[0]);
        }
    }

    private bool MatchesSearch(InfoNode node)
    {
        if (string.IsNullOrWhiteSpace(_search)) return true;
        if (node.Header.Contains(_search, StringComparison.OrdinalIgnoreCase)) return true;
        if (node.Value?.Contains(_search, StringComparison.OrdinalIgnoreCase) == true) return true;
        return node.Children.Any(MatchesSearch);
    }

    private void InfoSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        _search = InfoSearchBox?.Text?.Trim() ?? "";
        ApplyFilter();
    }

    private void InfoCategories_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (InfoCategories.SelectedItem is not InfoNode node) return;
        ShowCategory(node);
    }

    private void ShowCategory(InfoNode node)
    {
        InfoTitle.Text = node.Header;
        string hint = Hints.TryGetValue(node.Header, out var h) ? h : "";
        InfoHint.Text = hint;
        InfoHint.Visibility = string.IsNullOrWhiteSpace(hint) ? Visibility.Collapsed : Visibility.Visible;

        IEnumerable<InfoNode> details = node.Children;
        if (!string.IsNullOrWhiteSpace(_search))
            details = FilterDetails(node.Children).ToList();
        InfoDetails.ItemsSource = details;
        NoDetailsText.Visibility = details.Any() ? Visibility.Collapsed : Visibility.Visible;

        bool storage = node.Header == "Armazenamento";
        bool gpu = node.Header == "Placa de vídeo";
        bool wasDiskVisible = SystemDiskOverview.Visibility == Visibility.Visible;

        DrivesPanel.Visibility = storage ? Visibility.Visible : Visibility.Collapsed;
        SystemDiskOverview.Visibility = storage ? Visibility.Visible : Visibility.Collapsed;
        SystemGpuOverview.Visibility = gpu ? Visibility.Visible : Visibility.Collapsed;

        if (gpu)
        {
            // SetGpu filtra as leituras com Monitor: injete antes de preencher o card.
            SystemGpuOverview.Monitor = Monitor;
            if (Gpus.Count > 0)
            {
                SystemGpuOverview.SetGpu(Gpus[0]);
                SystemGpuOverview.UpdateLive();
            }
            else SystemGpuOverview.Clear();
        }

        if (storage && !wasDiskVisible && !SystemDiskOverview.Busy)
        {
            // Só na primeira entrada na categoria: não repetir WMI a cada filtro/refresh.
            SystemDiskOverview.Monitor = Monitor;
            _ = SystemDiskOverview.ReloadAsync();
        }

        if (storage) RefreshDrives?.Invoke();
    }

    /// <summary>Atualiza os sensores da GPU somente quando a categoria está visível.</summary>
    public void UpdateGpuLive()
    {
        if (SystemGpuOverview.Visibility == Visibility.Visible)
            SystemGpuOverview.UpdateLive();
    }

    /// <summary>Atalhos para páginas com mais detalhe: mesmo padrão do DashGo_Click (Tag → Runtime.NavigateTo).</summary>
    private void SystemGo_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string page }) return;
        var runtime = Runtime;
        if (runtime == null && Window.GetWindow(this)?.FindName("PageDash") is DashPage dash)
            runtime = dash.Runtime;
        runtime?.NavigateTo(page);
    }

    private IEnumerable<InfoNode> FilterDetails(IEnumerable<InfoNode> nodes)
    {
        foreach (var n in nodes)
        {
            bool self = n.Header.Contains(_search, StringComparison.OrdinalIgnoreCase) || (n.Value?.Contains(_search, StringComparison.OrdinalIgnoreCase) == true);
            var children = FilterDetails(n.Children).ToList();
            if (self || children.Count > 0)
            {
                if (!self && children.Count > 0)
                {
                    var clone = new InfoNode { Header = n.Header, Value = n.Value ?? "" };
                    foreach (var c in children) clone.Children.Add(c);
                    yield return clone;
                }
                else yield return n;
            }
        }
    }
}
