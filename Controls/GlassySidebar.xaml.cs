using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PurgeX;

/// <summary>
/// Barra lateral "glassmorphism" reutilizável, inspirada no componente "Glassy Sidebar".
/// Marca + navegação + seção de projetos + rodapé de usuário com consumo.
/// </summary>
public partial class GlassySidebar : UserControl
{
    public GlassySidebar()
    {
        InitializeComponent();

        NavItems = new ObservableCollection<GlassyNavItem>
        {
            new() { Title = "Home",    Icon = "\uE80F", Tag = "Home" },
            new() { Title = "Measure", Icon = "\uE9D9", Tag = "Measure" },
            new() { Title = "Analyze", Icon = "\uE9D2", Tag = "Analyze" },
            new() { Title = "Reduce",  Icon = "\uE74D", Tag = "Reduce" },
            new() { Title = "Report",  Icon = "\uE9F9", Tag = "Report" },
        };

        Projects = new ObservableCollection<GlassyProject>();

        NavCommand = new GlassyRelayCommand(OnNav);
        ProjectCommand = new GlassyRelayCommand(OnProject);
        AddProjectCommand = new GlassyRelayCommand(_ => AddProjectRequested?.Invoke(this, EventArgs.Empty));

        // seleciona o primeiro item por padrão
        if (NavItems.Count > 0) NavItems[0].IsSelected = true;
    }

    // ---------- Itens ----------
    public ObservableCollection<GlassyNavItem> NavItems { get; }
    public ObservableCollection<GlassyProject> Projects { get; }

    // ---------- Comandos ----------
    public ICommand NavCommand { get; }
    public ICommand ProjectCommand { get; }
    public ICommand AddProjectCommand { get; }

    // ---------- Eventos ----------
    public event Action<GlassyNavItem>? NavSelected;
    public event Action<GlassyProject>? ProjectSelected;
    public event EventHandler? AddProjectRequested;

    private void OnNav(object? parameter)
    {
        if (parameter is not GlassyNavItem item) return;
        foreach (var n in NavItems) n.IsSelected = ReferenceEquals(n, item);
        NavSelected?.Invoke(item);
    }

    private void OnProject(object? parameter)
    {
        if (parameter is not GlassyProject project) return;
        foreach (var p in Projects) p.IsSelected = ReferenceEquals(p, project);
        ProjectSelected?.Invoke(project);
    }

    // ================= Dependency Properties =================

    public static readonly DependencyProperty BrandTitleProperty =
        DependencyProperty.Register(nameof(BrandTitle), typeof(string), typeof(GlassySidebar),
            new PropertyMetadata("Glassy Sidebar"));
    public string BrandTitle
    {
        get => (string)GetValue(BrandTitleProperty);
        set => SetValue(BrandTitleProperty, value);
    }

    public static readonly DependencyProperty VersionProperty =
        DependencyProperty.Register(nameof(Version), typeof(string), typeof(GlassySidebar),
            new PropertyMetadata("v1.0"));
    public string Version
    {
        get => (string)GetValue(VersionProperty);
        set => SetValue(VersionProperty, value);
    }

    public static readonly DependencyProperty WorkspaceProperty =
        DependencyProperty.Register(nameof(Workspace), typeof(string), typeof(GlassySidebar),
            new PropertyMetadata("Climate workspace"));
    public string Workspace
    {
        get => (string)GetValue(WorkspaceProperty);
        set => SetValue(WorkspaceProperty, value);
    }

    public static readonly DependencyProperty ProjectsHeaderProperty =
        DependencyProperty.Register(nameof(ProjectsHeader), typeof(string), typeof(GlassySidebar),
            new PropertyMetadata("PROJECTS"));
    public string ProjectsHeader
    {
        get => (string)GetValue(ProjectsHeaderProperty);
        set => SetValue(ProjectsHeaderProperty, value);
    }

    public static readonly DependencyProperty UserNameProperty =
        DependencyProperty.Register(nameof(UserName), typeof(string), typeof(GlassySidebar),
            new PropertyMetadata("Ava Patel"));
    public string UserName
    {
        get => (string)GetValue(UserNameProperty);
        set => SetValue(UserNameProperty, value);
    }

    public static readonly DependencyProperty UserEmailProperty =
        DependencyProperty.Register(nameof(UserEmail), typeof(string), typeof(GlassySidebar),
            new PropertyMetadata("ava@aurora.app"));
    public string UserEmail
    {
        get => (string)GetValue(UserEmailProperty);
        set => SetValue(UserEmailProperty, value);
    }

    public static readonly DependencyProperty UserInitialsProperty =
        DependencyProperty.Register(nameof(UserInitials), typeof(string), typeof(GlassySidebar),
            new PropertyMetadata("AP"));
    public string UserInitials
    {
        get => (string)GetValue(UserInitialsProperty);
        set => SetValue(UserInitialsProperty, value);
    }

    public static readonly DependencyProperty ShowUsageProperty =
        DependencyProperty.Register(nameof(ShowUsage), typeof(bool), typeof(GlassySidebar),
            new PropertyMetadata(true));
    public bool ShowUsage
    {
        get => (bool)GetValue(ShowUsageProperty);
        set => SetValue(ShowUsageProperty, value);
    }

    public static readonly DependencyProperty UsageLabelProperty =
        DependencyProperty.Register(nameof(UsageLabel), typeof(string), typeof(GlassySidebar),
            new PropertyMetadata("Used"));
    public string UsageLabel
    {
        get => (string)GetValue(UsageLabelProperty);
        set => SetValue(UsageLabelProperty, value);
    }

    public static readonly DependencyProperty UsagePercentProperty =
        DependencyProperty.Register(nameof(UsagePercent), typeof(double), typeof(GlassySidebar),
            new PropertyMetadata(72.0));
    public double UsagePercent
    {
        get => (double)GetValue(UsagePercentProperty);
        set => SetValue(UsagePercentProperty, value);
    }

    public static readonly DependencyProperty UsageTextProperty =
        DependencyProperty.Register(nameof(UsageText), typeof(string), typeof(GlassySidebar),
            new PropertyMetadata("72% used"));
    public string UsageText
    {
        get => (string)GetValue(UsageTextProperty);
        set => SetValue(UsageTextProperty, value);
    }

    /// <summary>Comando simples interno (evita dependência externa de MVVM).</summary>
    private sealed class GlassyRelayCommand : ICommand
    {
        private readonly Action<object?> _execute;
        public GlassyRelayCommand(Action<object?> execute) => _execute = execute;
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => _execute(parameter);
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}
