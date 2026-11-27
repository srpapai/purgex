using System.Net;
using System.Text;
using System.Text.Json;

namespace PurgeX;

public sealed record ReportNode(string Name, string? Value, List<ReportNode>? Children);
public sealed record ReportSensor(string Hardware, string Category, string Name, string Value, string Min, string Max);
public sealed record ReportBench(DateTime Date, string Test, string Summary);
public sealed record ReportChange(DateTime Date, string Kind, string Name, string Detail, string CanUndo);
public sealed record ReportAlert(DateTime Date, string Kind, string Message, string Value);
public sealed record ReportDisk(string Name, string Details, string Verdict, string Reasons, List<KeyValuePair<string, string>> Metrics);
public sealed record ReportGpu(string Name, string Subtitle, List<ReportNode> Sections);
public sealed record ReportTweak(string Categoria, string Titulo, string Id, string ValorAtual,
    string? Situacao, string? Backup);

/// <summary>Tudo que entra no relatório exportado.</summary>
public sealed class ReportData
{
    public DateTime Date { get; init; } = DateTime.Now;
    public string Machine { get; init; } = Environment.MachineName;
    public string AppVersion { get; init; } = "";
    public string? LogoBase64 { get; init; }
    public List<ReportNode> System { get; init; } = new();
    public List<ReportGpu> Gpus { get; init; } = new();
    public List<ReportDisk> Disks { get; init; } = new();
    public List<ReportDisk> Power { get; init; } = new();
    public List<ReportDisk> Network { get; init; } = new();
    public List<ReportSensor> Sensors { get; init; } = new();
    public List<ReportBench> Benchmarks { get; init; } = new();
    public List<ReportChange> Changes { get; init; } = new();
    public List<ReportTweak> Tweaks { get; init; } = new();
    public List<ReportAlert> Alerts { get; init; } = new();
    public List<string> Errors { get; init; } = new();
    public List<string> OcAdvice { get; init; } = new();
}

/// <summary>Gera o relatório em HTML (arquivo único, abre em qualquer navegador) ou JSON. Números de série ficam de fora.</summary>
public static class ReportBuilder
{
    public static ReportNode? ToNode(InfoNode n)
    {
        string h = n.Header ?? "";
        // privacidade: o relatório costuma ser enviado a terceiros
        if (h.Contains("série", StringComparison.OrdinalIgnoreCase) || h.Contains("serial", StringComparison.OrdinalIgnoreCase)) return null;
        var kids = n.Children.Select(ToNode).Where(k => k != null).Cast<ReportNode>().ToList();
        return new ReportNode(h, string.IsNullOrEmpty(n.Value) ? null : n.Value, kids.Count > 0 ? kids : null);
    }

    /// <summary>Projeta um ajuste sem ler registry nem mudar o backup: usa só dados já carregados na interface.</summary>
    public static ReportTweak FromTweak(Tweak t, IReadOnlyDictionary<string, string?> backup)
    {
        string? b = string.Join(" \u00B7 ", CoreLogic.TweakBackupKeysFor(t.Id, backup.Keys)
            .Select(k => $"{k} = {CoreLogic.FormatBackupValue(backup[k])}"));
        return new ReportTweak(t.Category ?? "", t.Title, t.Id, t.IsOn ? "Ligado" : "Desligado",
            string.IsNullOrWhiteSpace(t.Status) ? null : t.Status,
            string.IsNullOrEmpty(b) ? null : b);
    }

    public static string Json(ReportData d) => JsonSerializer.Serialize(new
    {
        gerado_em = d.Date.ToString("s"),
        computador = d.Machine,
        versao_do_programa = d.AppVersion,
        sistema = d.System,
        placas_de_video = d.Gpus,
        discos = d.Disks.Select(x => new
        {
            x.Name, x.Details, saude = x.Verdict, x.Reasons,
            metricas = x.Metrics.ToDictionary(m => m.Key, m => m.Value)
        }),
        energia = d.Power.Select(x => new { x.Name, x.Details, estado = x.Verdict, x.Reasons, metricas = x.Metrics.ToDictionary(m => m.Key, m => m.Value) }),
        rede = d.Network.Select(x => new { x.Name, x.Details, estado = x.Verdict, x.Reasons, metricas = x.Metrics.ToDictionary(m => m.Key, m => m.Value) }),
        sensores = d.Sensors,
        benchmarks = d.Benchmarks,
        historico_de_alteracoes = d.Changes.Select(c => new { data = c.Date.ToString("s"), tipo = c.Kind, nome = c.Name, detalhe = c.Detail, desfazer = c.CanUndo }),
        ajustes = d.Tweaks.Select(t => new { categoria = t.Categoria, titulo = t.Titulo, id = t.Id,
            valor_atual = t.ValorAtual, situacao = t.Situacao, backup = t.Backup }),
        alertas = d.Alerts.Select(a => new { data = a.Date.ToString("s"), tipo = a.Kind, mensagem = a.Message, valor = a.Value }),
        erros_recentes = d.Errors,
        analise_de_overclock = d.OcAdvice,
    }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private static void Section(StringBuilder sb, string title, List<ReportDisk> items)
    {
        if (items.Count == 0) return;
        sb.Append($"<section><h2>{E(title)}</h2>");
        foreach (var disk in items)
        {
            string cls = disk.Verdict switch { "SAUDÁVEL" or "ESTÁVEL" or "EM USO" => "ok", "SEM DADOS" => "na", _ => "bad" };
            sb.Append($"<div class=\"card\"><div class=\"row\"><b>{E(disk.Name)}</b><span class=\"badge {cls}\">{E(disk.Verdict)}</span></div>");
            if (disk.Details.Length > 0) sb.Append($"<p class=\"muted\">{E(disk.Details)}</p>");
            sb.Append($"<p>{E(disk.Reasons)}</p>");
            if (disk.Metrics.Count > 0)
            {
                sb.Append("<table>");
                foreach (var m in disk.Metrics) sb.Append($"<tr><td class=\"k\">{E(m.Key)}</td><td>{E(m.Value)}</td></tr>");
                sb.Append("</table>");
            }
            sb.Append("</div>");
        }
        sb.Append("</section>");
    }

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    public static string Html(ReportData d)
    {
        var sb = new StringBuilder(64 * 1024);
        sb.Append("<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.Append($"<title>PURGEX \u00B7 Relatório \u00B7 {E(d.Machine)}</title><style>{Css}</style></head><body><div class=\"wrap\">");

        sb.Append("<header>");
        if (!string.IsNullOrEmpty(d.LogoBase64)) sb.Append($"<img class=\"logo\" alt=\"\" src=\"data:image/png;base64,{d.LogoBase64}\">");
        sb.Append($"<div><h1>PURGEX</h1><p class=\"sub\">Relatório de hardware \u00B7 {E(d.Machine)} \u00B7 {d.Date:dd/MM/yyyy HH:mm}");
        if (d.AppVersion.Length > 0) sb.Append($" \u00B7 v{E(d.AppVersion)}");
        sb.Append("</p></div></header>");
        sb.Append("<p class=\"note\">Números de série foram omitidos deste relatório.</p>");

        // Resumo dos discos no topo (o que mais interessa de imediato)
        Section(sb, "Saúde dos discos", d.Disks);
        Section(sb, "Bateria e energia", d.Power);
        Section(sb, "Teste de rede", d.Network);

        if (d.System.Count > 0)
        {
            sb.Append("<section><h2>Sistema</h2>");
            foreach (var n in d.System) { sb.Append($"<div class=\"card\"><h3>{E(n.Name)}</h3>"); Tree(sb, n.Children, 0); sb.Append("</div>"); }
            sb.Append("</section>");
        }

        foreach (var g in d.Gpus)
        {
            sb.Append($"<section><h2>Placa de vídeo \u00B7 {E(g.Name)}</h2>");
            if (g.Subtitle.Length > 0) sb.Append($"<p class=\"muted\">{E(g.Subtitle)}</p>");
            foreach (var s in g.Sections) { sb.Append($"<div class=\"card\"><h3>{E(s.Name)}</h3>"); Tree(sb, s.Children, 0); sb.Append("</div>"); }
            sb.Append("</section>");
        }

        if (d.Sensors.Count > 0)
        {
            sb.Append("<section><h2>Sensores (leitura no momento da exportação)</h2>");
            foreach (var grp in d.Sensors.GroupBy(s => s.Hardware))
            {
                sb.Append($"<div class=\"card\"><h3>{E(grp.Key)}</h3><table><tr><th>Categoria</th><th>Sensor</th><th>Valor</th><th>Mín.</th><th>Máx.</th></tr>");
                foreach (var s in grp)
                    sb.Append($"<tr><td class=\"muted\">{E(s.Category)}</td><td>{E(s.Name)}</td><td class=\"num\">{E(s.Value)}</td><td class=\"num muted\">{E(s.Min)}</td><td class=\"num muted\">{E(s.Max)}</td></tr>");
                sb.Append("</table></div>");
            }
            sb.Append("</section>");
        }

        if (d.Benchmarks.Count > 0)
        {
            sb.Append("<section><h2>Benchmarks e testes recentes</h2><div class=\"card\"><table><tr><th>Data</th><th>Teste</th><th>Resultado</th></tr>");
            foreach (var b in d.Benchmarks)
                sb.Append($"<tr><td class=\"muted\">{b.Date:dd/MM/yyyy HH:mm}</td><td>{E(b.Test)}</td><td>{E(b.Summary)}</td></tr>");
            sb.Append("</table></div></section>");
        }

        if (d.Changes.Count > 0)
        {
            sb.Append("<section><h2>Histórico de alterações</h2><div class=\"card\"><table><tr><th>Data</th><th>Tipo</th><th>O que mudou</th><th>Como voltar</th></tr>");
            foreach (var c in d.Changes.AsEnumerable().Reverse())
                sb.Append($"<tr><td class=\"muted\">{c.Date:dd/MM HH:mm}</td><td>{E(c.Kind)}</td><td>{E(c.Name)}{(c.Detail.Length > 0 ? " \u00B7 " + E(c.Detail) : "")}</td><td>{E(c.CanUndo)}</td></tr>");
            sb.Append("</table></div></section>");
        }

        if (d.Alerts.Count > 0)
        {
            sb.Append("<section><h2>Alertas de hardware</h2><div class=\"card\"><table><tr><th>Data</th><th>Tipo</th><th>Aviso</th><th>Valor</th></tr>");
            foreach (var a in d.Alerts.AsEnumerable().Reverse())
                sb.Append($"<tr><td class=\"muted\">{a.Date:dd/MM HH:mm}</td><td>{E(a.Kind)}</td><td>{E(a.Message)}</td><td>{E(a.Value)}</td></tr>");
            sb.Append("</table></div></section>");
        }

        if (d.OcAdvice.Count > 0)
        {
            sb.Append("<section><h2>Análise de overclock</h2><div class=\"card\"><ul>");
            foreach (string line in d.OcAdvice) sb.Append($"<li>{E(line)}</li>");
            sb.Append("</ul><p class=\"muted\">Sugestões lidas do hardware; o PURGEX não escreve na BIOS.</p></div></section>");
        }

        if (d.Errors.Count > 0)
        {
            sb.Append("<section><h2>Erros recentes do aplicativo</h2><div class=\"card\"><ul>");
            foreach (string line in d.Errors) sb.Append($"<li>{E(line)}</li>");
            sb.Append("</ul><p class=\"muted\">Registro local em %AppData%\\PurgeX\\erros.log.</p></div></section>");
        }

        sb.Append("<footer>Gerado pelo PURGEX. Dados lidos do Windows, do driver da placa de vídeo e dos sensores da placa-mãe; podem variar conforme o hardware.</footer>");
        sb.Append("</div></body></html>");
        return sb.ToString();
    }

    /// <summary>Relatório exclusivo dos ajustes: somente leitura, sem registry, backup ou hardware.</summary>
    public static string HtmlTweaks(ReportData d)
    {
        var sb = new StringBuilder(32 * 1024);
        sb.Append("<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.Append($"<title>PURGEX \u00B7 Ajustes \u00B7 {E(d.Machine)}</title><style>{Css}</style></head><body><div class=\"wrap\">");
        sb.Append("<header><div><h1>PURGEX</h1>");
        sb.Append($"<p class=\"sub\">Relatório de ajustes \u00B7 {E(d.Machine)} \u00B7 {d.Date:dd/MM/yyyy HH:mm}");
        if (d.AppVersion.Length > 0) sb.Append($" \u00B7 v{E(d.AppVersion)}");
        sb.Append("</p></div></header>");
        sb.Append("<section><h2>Ajustes do Windows (somente leitura)</h2><div class=\"card\"><table>");
        sb.Append("<tr><th>Categoria</th><th>Ajuste</th><th>ID</th><th>Valor atual</th><th>Status</th><th>Backup original</th></tr>");
        foreach (var t in d.Tweaks)
            sb.Append($"<tr><td class=\"muted\">{E(t.Categoria)}</td><td>{E(t.Titulo)}</td>" +
                      $"<td class=\"muted\">{E(t.Id)}</td><td>{E(t.ValorAtual)}</td>" +
                      $"<td>{E(t.Situacao)}</td><td>{E(t.Backup ?? "—")}</td></tr>");
        sb.Append("</table><p class=\"muted\">Estado lido da interface e valores lidos de AppSettings.TweakBackup. " +
                  "Este relatório não altera o Windows, o registry nem o backup.</p></div></section>");
        sb.Append("<footer>Gerado pelo PURGEX. Nenhum ajuste foi aplicado ao gerar este arquivo.</footer>");
        sb.Append("</div></body></html>");
        return sb.ToString();
    }

    private static void Tree(StringBuilder sb, List<ReportNode>? nodes, int depth)
    {
        if (nodes == null || nodes.Count == 0) return;
        sb.Append(depth == 0 ? "<table>" : "<table class=\"nested\">");
        foreach (var n in nodes)
        {
            if (n.Children != null)
            {
                sb.Append($"<tr><td colspan=\"2\" class=\"grp\">{E(n.Name)}{(n.Value != null ? " \u00B7 " + E(n.Value) : "")}</td></tr><tr><td colspan=\"2\" class=\"inner\">");
                Tree(sb, n.Children, depth + 1);
                sb.Append("</td></tr>");
            }
            else sb.Append($"<tr><td class=\"k\">{E(n.Name)}</td><td>{E(n.Value)}</td></tr>");
        }
        sb.Append("</table>");
    }

    private const string Css = @"
:root{--bg:#fff;--fg:#111;--muted:#666;--line:#e3e3e3;--card:#fafafa;--ok:#111;--badbg:#111;--badfg:#fff}
@media (prefers-color-scheme:dark){:root{--bg:#000;--fg:#f2f2f2;--muted:#8c8c8c;--line:#222;--card:#0c0c0c;--ok:#f2f2f2;--badbg:#f2f2f2;--badfg:#000}}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--fg);font:14px/1.5 'Segoe UI',system-ui,sans-serif}
.wrap{max-width:980px;margin:0 auto;padding:32px 20px 60px}
header{display:flex;gap:16px;align-items:center;margin-bottom:6px}.logo{width:44px;height:44px}
h1{margin:0;font-size:26px;letter-spacing:.5px}h2{margin:34px 0 12px;font-size:17px;letter-spacing:.4px}h3{margin:0 0 8px;font-size:14px}
.sub,.muted{color:var(--muted)}.sub{margin:2px 0 0}.note{color:var(--muted);font-size:12px;margin:0 0 4px}
.card{background:var(--card);border:1px solid var(--line);border-radius:6px;padding:14px 16px;margin:0 0 12px}
.row{display:flex;justify-content:space-between;gap:12px;align-items:center}
.badge{font-size:11px;font-weight:600;letter-spacing:.6px;padding:3px 10px;border-radius:3px;border:1px solid var(--ok);color:var(--ok)}
.badge.bad,.badge.na{background:var(--badbg);color:var(--badfg);border-color:var(--badbg)}.badge.na{opacity:.6}
table{width:100%;border-collapse:collapse}td,th{padding:5px 8px;border-bottom:1px solid var(--line);vertical-align:top;text-align:left}
th{color:var(--muted);font-weight:600;font-size:12px}.k{color:var(--muted);width:38%}.num{font-family:Consolas,monospace;text-align:right;white-space:nowrap}
.grp{font-weight:600;padding-top:12px}.inner{padding:0 0 0 14px;border-bottom:0}.nested td{font-size:13px}
footer{margin-top:40px;color:var(--muted);font-size:12px}
@media print{body{background:#fff;color:#000}.card{break-inside:avoid}}
";
}
