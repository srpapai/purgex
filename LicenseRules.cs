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

    /// <summary>Maior data entre a hora real, a última vista no PC e a hora informada pelo servidor.</summary>
    public static DateTime EffectiveUtc(DateTime nowUtc, DateTime? lastSeenUtc, DateTime? serverUtc)
    {
        DateTime effective = EffectiveUtc(nowUtc, lastSeenUtc);
        return serverUtc.HasValue && serverUtc.Value > effective ? serverUtc.Value : effective;
    }

    /// <summary>Sem conexão: o ticket assinado só vale até a graça enviada pelo servidor.</summary>
    public static bool GraceExpired(DateTime nowUtc, DateTime? graceUtc)
        => graceUtc.HasValue && nowUtc >= graceUtc.Value;

    /// <summary>A validade da chave informada no ticket também limita o modo offline.</summary>
    public static bool TicketExpired(DateTime nowUtc, DateTime? expiresUtc)
        => expiresUtc.HasValue && nowUtc >= expiresUtc.Value;

    /// <summary>
    /// Política de abertura sem conexão e sem ticket: a assinatura RSA já verificada pela
    /// validação local continua sendo a autoridade; o ticket é apenas um reforço de graça.
    /// </summary>
    public static bool OfflineWithoutTicketAllowsLocal(bool localOk) => localOk;

    /// <summary>Offline: a RSA local válida autoriza mesmo com ticket vencido/ausente.</summary>
    public static bool OfflineAllowsLocal(bool localOk, bool ticketPresent, bool ticketExpired, bool graceExpired)
        => localOk; // ticket expirado nunca revoga a autoridade local já provada pela RSA

    /// <summary>Motivo de uma resposta não-2xx: prefere o reason do servidor, senão infere pelo status.</summary>
    public static string ServerFailureReason(int statusCode, string? serverReason)
    {
        string? reason = serverReason?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(reason)) return reason;
        // Sem reason do servidor, o status fala por si — evita chamar 401/403/404 de "indisponível".
        return statusCode switch
        {
            401 or 403 => "unauthorized",
            404 => "not_found",
            429 => "rate_limited",
            502 or 503 or 504 => "service_unavailable",
            >= 500 => "upstream_error",
            _ => "server_unavailable"
        };
    }

    /// <summary>502/5xx e 429 liberam com a validação local, mas recusa explícita nunca é fail-open.</summary>
    public static bool FailOpenOnServerFailure(int status, string? reason)
    {
        string r = (reason ?? "").Trim().ToLowerInvariant();
        // Recusa explícita da licença nunca é fail-open, mesmo que venha com status 5xx.
        if (r is "invalid_signature" or "machine_mismatch" or "expired" or "revoked" or "activation_limit")
            return false;
        return status >= 500
            || r == "rate_limited"
            || string.Equals(ServerFailureReason(status, reason), "rate_limited", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Intervalo mínimo entre duas contagens de uso na mesma máquina.</summary>
    // Espelho documental da regra da RPC SQL px_registrar_validacao; a regra real vive lá.
    public static readonly TimeSpan UsageCountInterval = TimeSpan.FromMinutes(15);

    /// <summary>Texto amigável para cada motivo de recusa do servidor de licenças.</summary>
    public static string ReasonMessage(string reason) => (reason ?? "").Trim().ToLowerInvariant() switch
    {
        "invalid_signature" => "Chave inválida. Confira se copiou tudo, inclusive os pontos e o final.",
        "machine_mismatch" => "Chave emitida para outro computador.",
        "expired" => "Licença expirada. Peça uma chave nova.",
        "revoked" => "Esta chave foi revogada. Peça uma chave nova.",
        "activation_limit" => "Esta chave já está em uso em outra máquina. Peça a liberação.",
        "rate_limited" => "Muitas tentativas. Aguarde um momento e tente de novo.",
        "server_unavailable" => "Servidor de licenças indisponível. Tente novamente em instantes.",
        "service_unavailable" => "Servidor de licenças indisponível. Tente novamente em instantes.",
        "offline_unreachable" => "Sem conexão com o servidor de licenças. Conecte-se e tente novamente.",
        "upstream_error" => "O serviço de licenças está temporariamente indisponível. Tente em instantes.",
        "internal_error" => "Houve um problema no serviço de licenças. Tente em instantes.",
        "unauthorized" => "Não foi possível identificar o serviço de licenças. Atualize o PurgeX.",
        "server_misconfigured" => "A configuração do serviço de licenças está incompleta. Contate o vendedor.",
        "mfa_required" => "Confirme o autenticador no painel e tente novamente.",
        "challenge_failed" => "A verificação de segurança não passou. Tente novamente.",
        "not_found" => "Chave não encontrada. Confira se copiou tudo e peça outra se necessário.",
        _ => "Não foi possível validar a chave agora. Tente novamente em instantes."
    };
}
