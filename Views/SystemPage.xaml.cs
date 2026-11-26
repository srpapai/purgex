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
        ["Placa de vídeo"] = "GPU, versão do driver e resolução atual.",
        ["Armazenamento"] = "Espaço usado nas unidades e discos físicos detectados.",
    };

    public SystemPage() => InitializeComponent();

    public string Status
    {
        get => SystemSub.Text;
        set => SystemSub.Text = value;
    }

    public Button ReportButton => BtnReport;

    public IEnumerable<InfoNode>? Categories => InfoCategories.ItemsSource as IEnumerable<InfoNode>;

    public object? SelectedCategory => InfoCategories.SelectedItem;

    public bool StorageVisible => DrivesPanel.IsVisible;

    /// <summary>Chamado quando a categoria Armazenamento é selecionada.</summary>
    public Action? RefreshDrives { get; set; }

    public void SetCategories(IEnumerable<InfoNode> info, int selectedIndex)
    {
        InfoCategories.ItemsSource = info;
        InfoCategories.SelectedIndex = selectedIndex;
    }

    public void SetDrives(IEnumerable<DriveCard> drives) => DriveCards.ItemsSource = drives;

    public void SetDrivesSummary(string text) => DrivesSummary.Text = text;

    /// <summary>Atualiza os discos físicos dentro da categoria Armazenamento após hotplug.</summary>
    public async Task RefreshStorageNodeAsync()
    {
        if (Categories is null) return;
        if (Categories.FirstOrDefault(c => c.Header == "Armazenamento") is not { } storage) return;
        await Task.Run(() => SystemInfoCollector.RefreshDisks(storage));
        if (ReferenceEquals(InfoCategories.SelectedItem, storage))
        {
            InfoDetails.ItemsSource = null;
            InfoDetails.ItemsSource = storage.Children;
        }
    }

    private void InfoCategories_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (InfoCategories.SelectedItem is not InfoNode node) return;
        InfoTitle.Text = node.Header;
        InfoHint.Text = Hints.TryGetValue(node.Header, out var hint) ? hint : "";
        InfoDetails.ItemsSource = node.Children;
        bool storage = node.Header == "Armazenamento";
        DrivesPanel.Visibility = storage ? Visibility.Visible : Visibility.Collapsed;
        if (storage) RefreshDrives?.Invoke();
    }
}
