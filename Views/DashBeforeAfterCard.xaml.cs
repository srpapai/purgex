using System;
using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

public partial class DashBeforeAfterCard : UserControl
{
    public DashBeforeAfterCard()
    {
        InitializeComponent();
    }

    public void SetResult(string? actionName, DateTime? when, int adjustments, double ramBeforeGb, double ramAfterGb, double ramTotalGb, int procBefore, int procAfter)
    {
        bool has = !string.IsNullOrWhiteSpace(actionName);
        RootPanel.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        if (!has)
        {
            ActionText.Text = ChangesText.Text = DetailText.Text = "";
            return;
        }

        string whenText = when.HasValue ? $" · {when.Value.ToLocalTime():dd/MM HH:mm}" : "";
        ActionText.Text = $"{actionName}{whenText}";

        var changes = new System.Collections.Generic.List<string>();
        if (adjustments > 0)
            changes.Add(adjustments == 1 ? "1 ajuste aplicado" : $"{adjustments} ajustes aplicados");
        ChangesText.Text = changes.Count > 0 ? string.Join(" · ", changes) : "Ação registrada.";

        var details = new System.Collections.Generic.List<string>();
        if (ramTotalGb > 0 && (ramBeforeGb > 0 || ramAfterGb > 0))
        {
            double diff = ramBeforeGb - ramAfterGb;
            string ramLine = $"Memória RAM: {ramBeforeGb:0.0} GB em uso antes → {ramAfterGb:0.0} GB depois (de {ramTotalGb:0.0} GB)";
            if (Math.Abs(diff) >= 0.1)
                ramLine += diff > 0 ? $" — ficou {diff:0.0} GB mais leve." : $" — aumentou {Math.Abs(diff):0.0} GB em uso.";
            else
                ramLine += " — ficou praticamente estável.";
            details.Add(ramLine);
        }
        if (procBefore > 0 && procAfter > 0)
            details.Add($"Programas em execução: {procBefore} antes → {procAfter} depois.");
        DetailText.Text = details.Count > 0
            ? string.Join("\n", details)
            : "Não há comparação de antes/depois medida para esta ação, mas a ação foi registrada com sucesso.";
        DetailText.Visibility = Visibility.Visible;
    }

    // Compatibilidade com chamadas antigas
    public void SetResult(string? text)
    {
        bool has = !string.IsNullOrWhiteSpace(text);
        RootPanel.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        ActionText.Text = has ? "Última ação registrada" : "";
        ChangesText.Text = "";
        DetailText.Text = text ?? "";
    }
}
