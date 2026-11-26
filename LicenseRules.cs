using System;

namespace PurgeX;

/// <summary>
/// Regras puras da licença: relógio monotônico e texto de validade.
/// Sem leitura de arquivo, sem relógio do sistema e sem efeito colateral.
/// </summary>
public static class LicenseRules
{
    /// <summary>Maior data entre a hora atual e a última vista: o relógio nunca volta.</summary>
    public static DateTime EffectiveUtc(DateTime nowUtc, DateTime? lastSeenUtc)
        => lastSeenUtc.HasValue && lastSeenUtc.Value > nowUtc ? lastSeenUtc.Value : nowUtc;

    /// <summary>Dias inteiros restantes, arredondando para cima; nunca negativo.</summary>
    public static int RemainingDays(DateTime expiresUtc, DateTime nowUtc)
    {
        double days = (expiresUtc - nowUtc).TotalDays;
        return days <= 0 ? 0 : (int)Math.Ceiling(days);
    }

    /// <summary>Texto da licença ativa, com dias restantes quando a chave tem validade.</summary>
    public static string StatusMessage(string name, DateTime? expiresUtc, DateTime nowUtc)
    {
        if (expiresUtc is not DateTime exp)
            return $"Licença perpétua de {name}.";
        int days = RemainingDays(exp, nowUtc);
        return days == 0
            ? $"Licença de {name}, vence hoje ({exp:dd/MM/yyyy})."
            : $"Licença de {name}, válida até {exp:dd/MM/yyyy} (faltam {days} dia(s)).";
    }

    /// <summary>Texto mostrado logo após a ativação.</summary>
    public static string ActivatedMessage(string name, DateTime? expiresUtc, DateTime nowUtc)
        => "Ativado! " + StatusMessage(name, expiresUtc, nowUtc);
}
