using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace PurgeX;

/// <summary>
/// Modo avançado: ações com efeito permanente ou alto impacto ficam desativadas até o usuário
/// confirmar explicitamente que quer acessá-las. A preferência fica só neste PC.
/// </summary>
public partial class MainWindow
{
    private const string AdvancedHint = "Requer modo avançado — clique no cadeado na barra de título";

    /// <summary>Controles marcados no XAML, descobertos uma vez e reaproveitados na troca de páginas.</summary>
    private readonly HashSet<FrameworkElement> _gatedControls = new();
    private readonly Dictionary<FrameworkElement, bool> _advancedOriginalState = new();
    private readonly Dictionary<FrameworkElement, object?> _advancedOriginalTooltips = new();
    private bool _advancedRecheckScheduled;

    private void BtnAdvanced_Click(object sender, RoutedEventArgs e) => RequestAdvancedMode();

    /// <summary>
    /// Único caminho de troca de modo: o cadeado da barra e o botão do cartão inicial chamam aqui,
    /// então a confirmação e os 48 gates continuam exatamente os mesmos.
    /// </summary>
    private void RequestAdvancedMode()
    {
        if (!_settings.AdvancedMode)
        {
            var r = MessageBox.Show(
                "Ativar o modo avançado?\n\n" +
                "Ele libera ações como restaurar configurações, alterar drivers e reservas de COM, aplicar OC, " +
                "reiniciar na BIOS e rodar testes de carga. Essas ações podem mudar o PC de forma permanente.\n\nContinuar?",
                "PURGEX · Modo avançado", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
        }
        // O usuário pode ter chegado aqui depois de uma lista assíncrona criar novos botões.
        ApplyAdvancedMode(!_settings.AdvancedMode, discover: true);
    }

    /// <summary>
    /// Aplica o travamento. Só varre a árvore visual quando discover=true; a troca de página
    /// reutiliza a lista em cache e não paga esse custo.
    /// </summary>
    private void ApplyAdvancedMode(bool enabled, bool save = true, bool allowRecheck = true, bool discover = false)
    {
        if (discover)
        {
            foreach (FrameworkElement control in FindVisualChildren<FrameworkElement>(this))
                if (AdvancedGate.GetIsGated(control)) _gatedControls.Add(control);
        }

        foreach (FrameworkElement control in _gatedControls)
        {
            if (enabled)
            {
                // Só devolve como estava antes: um botão que já era inválido por hardware continua inválido.
                if (_advancedOriginalState.TryGetValue(control, out bool original)) control.IsEnabled = original;
                if (_advancedOriginalTooltips.TryGetValue(control, out object? tip)) control.ToolTip = tip;
            }
            else
            {
                if (!_advancedOriginalState.ContainsKey(control)) _advancedOriginalState[control] = control.IsEnabled;
                control.IsEnabled = false;
                if (!_advancedOriginalTooltips.ContainsKey(control)) _advancedOriginalTooltips[control] = control.ToolTip;
                control.ToolTip = AdvancedHint;
            }
        }

        BtnAdvanced.Content = enabled ? "\uE785" : "\uE72E"; // desbloqueado / cadeado
        BtnAdvanced.ToolTip = enabled ? "Modo avançado: ativado" : "Modo avançado: desativado";
        BtnAdvanced.Foreground = (Brush)FindResource(enabled ? "Accent" : "Muted");

        if (save && _settings.AdvancedMode != enabled)
        {
            _settings.AdvancedMode = enabled;
            _settings.Save();
        }

        // Cartão do dashboard acompanha o modo sem gravar nada por conta própria.
        PageDash.RefreshBeginnerMode(!enabled, AppSettings.FreshInstall);

        // Listas preenchidas de forma assíncrona podem criar botões depois desta passada.
        // allowRecheck:false na segunda passada evita um reagendamento infinito.
        if (allowRecheck && !enabled && !_advancedRecheckScheduled)
        {
            _advancedRecheckScheduled = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _advancedRecheckScheduled = false;
                ApplyAdvancedMode(false, save: false, allowRecheck: false, discover: true);
            }), DispatcherPriority.Background);
        }
    }
}

/// <summary>Marca controles que só podem ser usados com o modo avançado ativado.</summary>
public static class AdvancedGate
{
    public static readonly DependencyProperty IsGatedProperty =
        DependencyProperty.RegisterAttached("IsGated", typeof(bool), typeof(AdvancedGate),
                                            new PropertyMetadata(false));

    public static void SetIsGated(DependencyObject element, bool value) => element.SetValue(IsGatedProperty, value);
    public static bool GetIsGated(DependencyObject element) => (bool)element.GetValue(IsGatedProperty);
}
