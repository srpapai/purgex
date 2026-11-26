using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PurgeX;

/// <summary>Item de navegação da <see cref="GlassySidebar"/>.</summary>
public sealed class GlassyNavItem : INotifyPropertyChanged
{
    private string _title = "";
    private string _icon = "\uE80F"; // Segoe Fluent Icons
    private int _badge;
    private bool _isSelected;

    /// <summary>Texto exibido no item.</summary>
    public string Title
    {
        get => _title;
        set { _title = value; OnPropertyChanged(); }
    }

    /// <summary>Glifo de ícone (Segoe Fluent Icons / Segoe MDL2 Assets).</summary>
    public string Icon
    {
        get => _icon;
        set { _icon = value; OnPropertyChanged(); }
    }

    /// <summary>Selo numérico opcional (0 = oculto).</summary>
    public int Badge
    {
        get => _badge;
        set { _badge = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasBadge)); }
    }

    public bool HasBadge => _badge > 0;

    /// <summary>Item ativo/selecionado.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    /// <summary>Tag livre (ex.: nome da página).</summary>
    public object? Tag { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Projeto listado na seção "PROJECTS".</summary>
public sealed class GlassyProject : INotifyPropertyChanged
{
    private string _name = "";
    private string _icon = "\uE8B7"; // pasta
    private int _badge;
    private bool _isSelected;

    public string Name
    {
        get => _name;
        set { _name = value; OnPropertyChanged(); }
    }

    public string Icon
    {
        get => _icon;
        set { _icon = value; OnPropertyChanged(); }
    }

    public int Badge
    {
        get => _badge;
        set { _badge = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasBadge)); }
    }

    public bool HasBadge => _badge > 0;

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public object? Tag { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
