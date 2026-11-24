using System.Text.RegularExpressions;

namespace PurgeX;

/// <summary>
/// Entrada pura (sem WMI, NVML ou WPF) para o analisador de overclock.
/// Valores ausentes ficam em branco/nulos: o analisador nunca inventa leitura.
/// </summary>
public sealed class OcAdviceInput
{
    public string CpuName { get; init; } = "";
    public string BoardMaker { get; init; } = "";
    public string BoardModel { get; init; } = "";
    public int CpuBaseMhz { get; init; }
    public float? CpuTempC { get; init; }
    public float? CpuLoadPct { get; init; }
    public float? CpuPowerW { get; init; }
    public bool CpuSensorsOk { get; init; }
    public bool RyzenMasterInstalled { get; init; }

    public int RamConfiguredMhz { get; init; }
    public int RamRatedMhz { get; init; }
    public int RamLabelMhz { get; init; }
    public int RamModules { get; init; }
    public bool RamMixedKits { get; init; }
    public bool RamDualChannel { get; init; } = true;

    public string GpuName { get; init; } = "";
    public bool GpuIsNvidia { get; init; }
    public bool GpuNvmlAvailable { get; init; }
    public float? GpuTempC { get; init; }
    public float? GpuPowerW { get; init; }
    public float? GpuPowerLimitW { get; init; }
    public float? GpuPowerDefaultW { get; init; }
    public string GpuPerfCap { get; init; } = "";

    public int WheaErrors { get; init; }
    public int GpuResets { get; init; }
}

/// <summary>Uma recomendação exibida na aba PURGEX OC.</summary>
public sealed record OcAdvice(
    string Title,
    string Priority,
    int Order,
    string Current,
    string Suggestion,
    string Where,
    string Why,
    string Risk)
{
    /// <summary>Texto pronto para copiar com o botão "Copiar passos".</summary>
    public string Step => $"{Title}\nOnde: {Where}\nColocar: {Suggestion}\nPor quê: {Why}\nRisco: {Risk}";
}

/// <summary>
/// Regras que transformam leituras reais em sugestões concretas de ajuste.
/// É estritamente somente leitura: nunca aplica nada, nem no Windows, nem na BIOS.
/// </summary>
public static class OcAdvisor
{
    private static readonly Regex LabelSpeed = new(
        @"(?<!\d)(2133|2400|2666|2933|3000|3200|3466|3600|3733|3800|4000|4133|4266|4400|4800|5200|5600|5800|6000|6200|6400|6600|6800|7000|7200|7400|7600|7800|8000)(?!\d)",
        RegexOptions.Compiled);

    /// <summary>Extrai a velocidade escrita no part number do módulo de memória.</summary>
    public static int LabelMhz(string partNumber)
    {
        if (string.IsNullOrWhiteSpace(partNumber)) return 0;
        var m = LabelSpeed.Match(partNumber);
        return m.Success ? int.Parse(m.Value) : 0;
    }

    public static List<OcAdvice> Analyze(OcAdviceInput s)
    {
        var list = new List<OcAdvice>();
        string maker = s.BoardMaker ?? "";
        bool asus = maker.Contains("ASUS", StringComparison.OrdinalIgnoreCase);
        bool gigabyte = maker.Contains("Gigabyte", StringComparison.OrdinalIgnoreCase);
        bool msi = maker.Contains("MSI", StringComparison.OrdinalIgnoreCase) ||
                   maker.Contains("Micro-Star", StringComparison.OrdinalIgnoreCase);
        bool asrock = maker.Contains("ASRock", StringComparison.OrdinalIgnoreCase);
        bool ryzen = s.CpuName.Contains("Ryzen", StringComparison.OrdinalIgnoreCase);
        bool intel = s.CpuName.Contains("Intel", StringComparison.OrdinalIgnoreCase) ||
                     s.CpuName.Contains("Core", StringComparison.OrdinalIgnoreCase);
        bool unstable = s.WheaErrors > 0 || s.GpuResets > 0;
        bool hotCpu = s.CpuTempC is >= 90f;
        bool hotGpu = s.GpuTempC is >= 85f;

        if (unstable)
        {
            list.Add(new OcAdvice(
                "Estabilize antes de qualquer overclock",
                "ALTA", 0,
                $"{s.WheaErrors} erro(s) WHEA e {s.GpuResets} reinício(s) do driver de vídeo nos últimos 7 dias.",
                "Volte tudo ao padrão (BIOS: Load Optimized Defaults; GPU: restaurar padrão no painel) e rode o verificador antes de tentar de novo.",
                "BIOS > Save & Exit > Load Optimized Defaults; PURGEX OC > RESTAURAR PADRÃO",
                "Erro WHEA ou reset de driver é sinal de instabilidade. Aumentar clocks agora só esconde o problema e pode corromper dados.",
                "Alto — ignorar pode causar perda de dados"));
        }

        if (!s.CpuSensorsOk)
        {
            list.Add(new OcAdvice(
                "Libere os sensores internos da CPU",
                "ALTA", 1,
                "Temperatura/consumo da CPU indisponíveis.",
                "Instale o driver PawnIO (gratuito e assinado) e reabra o PURGEX como administrador.",
                "PURGEX > aviso de sensores da CPU > Instalar PawnIO; depois reinicie o app",
                "Sem essas leituras o analisador não sabe se há folga térmica e não pode sugerir PBO com segurança.",
                "Nenhum — é apenas driver de leitura"));
        }

        if (hotCpu)
        {
            list.Add(new OcAdvice(
                "Resolva o calor da CPU antes de aumentar desempenho",
                "ALTA", 2,
                $"CPU em {s.CpuTempC:0} °C.",
                "Limpe o cooler, troque a pasta térmica ou aumente a curva das ventoinhas. Não ative PBO ainda.",
                "BIOS > Monitor/Hardware Monitor > configurar curva de fan; limpeza física do cooler",
                "Acima de 90 °C o boost já está sendo limitado por temperatura; mais energia só aumenta o Thermal Throttling.",
                "Alto — calor excessivo encurta a vida útil do processador"));
        }

        if (hotGpu)
        {
            list.Add(new OcAdvice(
                "Resolva o calor da GPU antes de mexer nela",
                "ALTA", 3,
                $"GPU em {s.GpuTempC:0} °C.",
                "Aumente a curva das ventoinhas ou limpe o dissipador. Deixe o limite de energia no padrão.",
                "AMD Adrenalin > Desempenho > Ajuste > Curva de ventoinha; ou MSI Afterburner",
                "Acima de 85 °C a placa reduz clock sozinha; overclock não traz ganho sustentado nessa condição.",
                "Alto — calor excessivo encurta a vida útil da placa"));
        }

        bool profileOff = (s.RamLabelMhz > 0 && s.RamConfiguredMhz > 0 && s.RamConfiguredMhz < s.RamLabelMhz * 0.95) ||
                          (s.RamRatedMhz > 0 && s.RamConfiguredMhz > 0 && s.RamConfiguredMhz < s.RamRatedMhz);
        if (profileOff && s.RamModules > 0)
        {
            string profile = s.RamLabelMhz > 0 ? $"EXPO/XMP de {s.RamLabelMhz} MT/s" : "EXPO I (ou D.O.C.P / XMP)";
            list.Add(new OcAdvice(
                "Ative o perfil da memória",
                "ALTA", 4,
                $"RAM rodando a {s.RamConfiguredMhz} MT/s" + (s.RamLabelMhz > 0 ? $", etiqueta indica {s.RamLabelMhz} MT/s" : "") + ".",
                profile + ", um perfil por vez. Depois rode o verificador CPU + RAM por 15 min.",
                RamWhere(asus, gigabyte, msi, asrock),
                "É o ganho mais seguro em jogos: a memória sai da velocidade lenta padrão e vai para a velocidade da etiqueta.",
                "Médio — se der erro, entre na BIOS e baje o perfil ou a velocidade"));
        }

        if (s.RamModules >= 2 && s.RamMixedKits)
        {
            list.Add(new OcAdvice(
                "Kits de memória diferentes: não force velocidade alta",
                "MÉDIA", 5,
                $"{s.RamModules} módulos de fabricantes/part numbers distintos, {s.RamConfiguredMhz} MT/s.",
                s.RamConfiguredMhz > 0
                    ? $"Mantenha {s.RamConfiguredMhz} MT/s. Se quiser testar um passo acima, faça isoladamente e rode o verificador."
                    : "Use um único kit com módulos iguais antes de subir a velocidade.",
                RamWhere(asus, gigabyte, msi, asrock),
                "Misturar kits obriga a placa a usar os timings/tensões mais fracos; o perfil EXPO/XMP pode falhar mesmo com módulos bons.",
                "Médio — instabilidade aparece como WHEA ou erro no teste de RAM"));
        }

        if (s.RamModules >= 2 && !s.RamDualChannel)
        {
            list.Add(new OcAdvice(
                "Coloque a memória em dual channel",
                "ALTA", 6,
                "Os módulos parecem estar no mesmo canal.",
                "Mova um módulo para o slot A2 e o outro para o B2 (confira o manual da placa).",
                "Desligue o PC, tire a memória e reinstale nos slots indicados pela placa",
                "Dual channel dobra a largura de banda da memória e costuma ajudar mais que subir o clock.",
                "Baixo — só não ligar se o módulo não encaixar até o fim"));
        }

        if (ryzen && !unstable && !hotCpu && s.CpuSensorsOk)
        {
            string pbo = PboWhere(asus, gigabyte, msi, asrock);
            if (s.RyzenMasterInstalled)
                pbo = "No Windows: Ryzen Master > Advanced Mode > Precision Boost Overdrive > Curve Optimizer. " +
                      "Na BIOS (persistente): " + pbo;
            list.Add(new OcAdvice(
                "Precision Boost Overdrive (PBO)",
                "MÉDIA", 7,
                "Ryzen desbloqueado; PBO não pode ser confirmado pelo Windows.",
                "PBO Limits = Motherboard; Curve Optimizer = All Cores, Negative, -10. Teste, depois tente -15 e -20.",
                pbo,
                (s.RyzenMasterInstalled
                    ? "O Ryzen Master aplica isso em tempo real pelo driver AMD e reaplica o perfil no login; a BIOS grava a configuração de forma permanente. "
                    : "A BIOS grava a configuração de forma permanente. ")
                + "O undervolt reduz temperatura e permite mais clock sem mais energia.",
                "Médio — Curve negativo demais causa WHEA em uso leve; use o PC um dia e confira os erros recentes"));

            list.Add(new OcAdvice(
                "Max CPU Boost Clock Override (opcional)",
                "BAIXA", 8,
                "Só depois do Curve Optimizer estável.",
                "+100 MHz de Boost Clock Override. Teste; se passar, tente +200 MHz.",
                pbo,
                "Ganho pequeno em jogos, mas pode exigir reduzir o Curve Optimizer para manter estabilidade.",
                "Médio — é o último passo, não o primeiro"));
        }
        else if (intel && !unstable && !hotCpu && s.CpuSensorsOk)
        {
            list.Add(new OcAdvice(
                "Intel: limite de energia e undervolt leve",
                "MÉDIA", 7,
                "Processador Intel; multiplicador pode estar travado.",
                "PL1/PL2 = valores do fabricante (ou +10%); CPU Core Voltage Offset = -0,05 V. Aumente o offset negativo de 0,05 em 0,05 até falhar, depois volte um passo.",
                "BIOS > Tweaker / Ai Tweaker > CPU Power Management",
                "Em Intel moderno, undervolt e limites de energia dão mais desempenho sustentado do que multiplicador.",
                "Médio — alguns BIOS bloqueiam undervolt; nesse caso mantenha o padrão"));
        }

        if (s.GpuIsNvidia && s.GpuNvmlAvailable)
        {
            float limit = s.GpuPowerLimitW ?? 0f;
            float def = s.GpuPowerDefaultW ?? 0f;
            if (def > 0 && limit > def * 1.05f)
            {
                list.Add(new OcAdvice(
                    "GPU NVIDIA já está acima do limite de fábrica",
                    "BAIXA", 9,
                    $"Limite atual {limit:0} W; padrão {def:0} W.",
                    $"Volte para {def:0} W e rode o verificador antes de subir de novo.",
                    "PURGEX OC > LIMITE DE ENERGIA > RESTAURAR PADRÃO",
                    "Um limite alto sem teste de estabilidade é a causa mais comum de queda de driver.",
                    "Médio — estabilidade primeiro, desempenho depois"));
            }
            else
            {
                float target = limit > 0 ? limit * 1.10f : 0f;
                list.Add(new OcAdvice(
                    "GPU NVIDIA: mais desempenho",
                    "BAIXA", 9,
                    $"Limite atual " + (limit > 0 ? $"{limit:0} W" : "—") + (string.IsNullOrWhiteSpace(s.GpuPerfCap) ? "" : $"; limitador: {s.GpuPerfCap}"),
                    target > 0
                        ? $"Suba o limite de energia para {target:0} W (+10%) no painel e teste. Depois experimente GPU clock +100 MHz."
                        : "Suba o limite de energia em +10% no painel e teste. Depois experimente GPU clock +100 MHz.",
                    "PURGEX OC > LIMITE DE ENERGIA > APLICAR (temporário, volta ao reiniciar)",
                    "Mais energia sustenta clocks mais altos; o verificador confirma se a placa aguenta.",
                    "Médio — mais calor e consumo; pare se aparecer WHEA ou reset de driver"));
            }
        }
        else if (!string.IsNullOrWhiteSpace(s.GpuName))
        {
            list.Add(new OcAdvice(
                "GPU AMD: ajuste no Adrenalin",
                "BAIXA", 9,
                $"{s.GpuName}" + (string.IsNullOrWhiteSpace(s.GpuPerfCap) ? "" : $"; limitador: {s.GpuPerfCap}"),
                "Comece com GPU clock +50 MHz, VRAM +0 MHz e Power Limit 0%. Teste; se estiver estável, suba para +100 MHz. Use " +
                "\"Substituir clock\" só depois de encontrar um valor estável.",
                "AMD Software: Adrenalin Edition > Desempenho > Ajuste > GPU",
                "NVML não controla placas AMD; o ajuste tem que ser feito no painel oficial da AMD. VRAM já costuma vir no limite.",
                "Médio — clock alto demais causa travamento; use o botão Restaurar no Adrenalin"));
        }

        if (list.Count == 0)
        {
            list.Add(new OcAdvice(
                "Nada seguro para melhorar agora",
                "INFO", 99,
                "Leituras disponíveis não indicam gargalo térmico nem erro recente.",
                "Mantenha a configuração atual. Rode o verificador depois de qualquer mudança.",
                "PURGEX OC > VERIFICADOR DE ESTABILIDADE",
                "Sem erro, calor excessivo ou perfil desligado, não há ajuste com ganho previsível.",
                "Nenhum"));
        }

        var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["ALTA"] = 0, ["MÉDIA"] = 1, ["BAIXA"] = 2, ["INFO"] = 3
        };
        return list.OrderBy(a => rank.TryGetValue(a.Priority, out int r) ? r : 9).ThenBy(a => a.Order).ToList();
    }

    private static string RamWhere(bool asus, bool gigabyte, bool msi, bool asrock) => asus
        ? "BIOS > AI Tweaker > Ai Overclock Tuner > EXPO I (ou D.O.C.P)"
        : gigabyte
            ? "BIOS > Tweaker > Extreme Memory Profile (X.M.P.) > EXPO1"
            : msi
                ? "BIOS > OC > A-XMP/EXPO > Profile 1"
                : asrock
                    ? "BIOS > Advanced > DRAM Timing Configuration > Load EXPO/XMP Profile"
                    : "BIOS > procure EXPO / XMP no menu de memória";

    private static string PboWhere(bool asus, bool gigabyte, bool msi, bool asrock) => asus
        ? "BIOS > Advanced > AMD Overclocking > Precision Boost Overdrive (ou AI Tweaker > PBO)"
        : gigabyte
            ? "BIOS > Tweaker > Advanced CPU Settings > Precision Boost Overdrive"
            : msi
                ? "BIOS > OC > Advanced CPU Configuration > AMD Overclocking > Precision Boost Overdrive"
                : asrock
                    ? "BIOS > Advanced > AMD Overclocking > Precision Boost Overdrive"
                    : "BIOS > Advanced > AMD Overclocking > Precision Boost Overdrive";
}
