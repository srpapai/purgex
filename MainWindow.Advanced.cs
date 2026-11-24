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
    private readonly Dictionary<FrameworkElement, bool> _advancedOriginalState = new();
    private bool _advancedRecheckScheduled;

    private void BtnAdvanced_Click(object sender, RoutedEventArgs e)
    {
        if (!_settings.AdvancedMode)
        {
            var r = MessageBox.Show(
                "Ativar o modo avançado?\n\n" +
                "Ele libera ações como reiniciar na BIOS, alterar drivers e reservas de COM, aplicar OC e rodar testes de carga. " +
                "Essas ações podem mudar o PC de forma permanente.\n\nContinuar?",
                "PURGEX · Modo avançado", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
        }
        ApplyAdvancedMode(!_settings.AdvancedMode);
    }

    private void ApplyAdvancedMode(bool enabled, bool save = true, bool allowRecheck = true)
    {
        foreach (FrameworkElement control in FindVisualChildren<FrameworkElement>(this))
        {
            if (!AdvancedGate.GetIsGated(control)) continue;
            if (enabled)
            {
                // Só devolve como estava antes: um botão que já era inválido por hardware continua inválido.
                if (_advancedOriginalState.TryGetValue(control, out bool original)) control.IsEnabled = original;
            }
            else
            {
                if (!_advancedOriginalState.ContainsKey(control)) _advancedOriginalState[control] = control.IsEnabled;
                control.IsEnabled = false;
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

        // Listas preenchidas de forma assíncrona podem criar botões depois desta passada.
        // allowRecheck:false na segunda passada evita um reagendamento infinito.
        if (allowRecheck && !enabled && !_advancedRecheckScheduled)
        {
            _advancedRecheckScheduled = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _advancedRecheckScheduled = false;
                ApplyAdvancedMode(false, save: false, allowRecheck: false);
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
