using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
namespace PurgeX;

public partial class BottleneckPage : System.Windows.Controls.UserControl
{
    /// <summary>Serviços compartilhados com a janela e com as outras páginas de desempenho.</summary>
    public BottleneckPage() => InitializeComponent();

    public PerfRuntime Runtime { get; set; } = null!;

    private BottleneckSession? _bnSession;
    private double _balanceRatio = 1;

    public bool SessionActive => _bnSession != null;

    private static string? CheckedTag(Panel panel)
        => panel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string;

// ---------------- Gargalo ----------------

    public void Init()
    {
        Runtime.Frames.Start();

        var (ratio, text) = BottleneckAnalyzer.Balance(Runtime.GpuIdx, Runtime.CpuIdx);
        _balanceRatio = ratio;
        BnCpuName.Text = $"CPU \u00B7 {GameCatalog.ShortCpuName(Runtime.CpuName)}";
        BnGpuName.Text = $"GPU \u00B7 {GameCatalog.ShortGpuName(Runtime.GpuName)}";
        BnBalanceText.Text = text;

        BnMeters.ItemsSource = new[]
        {
            Meter("Carga da GPU", null),
            Meter("Carga total da CPU", null),
            Meter("Núcleo mais ocupado", null),
            Meter("VRAM em uso", null),
            Meter("RAM em uso", null),
            new MeterItem("Temperaturas (GPU / CPU)", "— / —", 0),
        };
    }


    /// <summary>Posição do marcador: escala logarítmica da razão GPU/CPU (0,4× … 2,5×), centro = equilibrado.</summary>
    private void BnBalanceCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double w = BnBalanceCanvas.ActualWidth;
        double t = Math.Clamp((Math.Log(_balanceRatio) - Math.Log(0.4)) / (Math.Log(2.5) - Math.Log(0.4)), 0, 1);
        Canvas.SetLeft(BnBalanceDot, t * (w - BnBalanceDot.Width));
    }

    private static MeterItem Meter(string label, double? pct, string? suffix = null)
        => new(label, pct == null ? "—" : $"{pct:0} %{suffix}", Math.Clamp((pct ?? 0) / 100, 0, 1));

    public void Update()
    {
        var frames = Runtime.Frames.GetForegroundStats();
        var s = BottleneckAnalyzer.Sample(Runtime.Monitor, Runtime.Gpus.FirstOrDefault(), frames);
        var lim = s.Classify();

        if (IsVisible || _bnSession != null)
        {
            // Sem jogo em primeiro plano (ou sem leituras de sensores) não há diagnóstico: apenas aguardamos.
            bool awaiting = frames == null ||
                (s.GpuLoad == null && s.CpuTotal == null && s.CpuMaxCore == null &&
                 s.VramPct == null && s.RamPct == null);
            bool alert = !awaiting && lim is Limiter.Cpu or Limiter.Vram or Limiter.Ram or Limiter.Thermal;
            bool ok = !awaiting && lim is Limiter.Gpu; // GPU no limite é o cenário normal/ideal

            BnLiveTitle.Text = awaiting ? "Aguardando jogo…" : BottleneckAnalyzer.Title(lim);
            BnLiveAdvice.Text = awaiting
                ? "O diagnóstico aparece quando um jogo estiver em primeiro plano."
                : BottleneckAnalyzer.Advice(lim);
            BnLiveGame.Text = frames != null
                ? $"{frames.ProcessName} \u00B7 {frames.Fps:0} FPS \u00B7 1% low {frames.Low1Fps:0}"
                : "Nenhum jogo em primeiro plano (o FPS aparece quando o jogo estiver na tela)";

            string bgKey = alert ? "WarnSoft" : ok ? "SuccessSoft" : "Card";
            string titleKey = alert ? "Warn" : ok ? "Success" : "Info";
            string textKey = alert ? "Warn" : ok ? "Success" : "Muted";
            BnLiveCard.SetResourceReference(Border.BackgroundProperty, bgKey);
            BnLiveTitle.SetResourceReference(TextBlock.ForegroundProperty, titleKey);
            BnLiveLabel.SetResourceReference(TextBlock.ForegroundProperty, textKey);
            BnLiveGame.SetResourceReference(TextBlock.ForegroundProperty, textKey);
            BnLiveAdvice.SetResourceReference(TextBlock.ForegroundProperty, textKey);

            BnMeters.ItemsSource = new[]
            {
                Meter("Carga da GPU", s.GpuLoad),
                Meter("Carga total da CPU", s.CpuTotal),
                Meter(s.BusiestCore != null ? $"Núcleo mais ocupado ({s.BusiestCore})" : "Núcleo mais ocupado", s.CpuMaxCore),
                Meter("VRAM em uso", s.VramPct),
                Meter("RAM em uso", s.RamPct),
                new MeterItem("Temperaturas (GPU / CPU)",
                              $"{(s.GpuTemp is float g ? $"{g:0} °C" : "—")} / {(s.CpuTemp is float c ? $"{c:0} °C" : "—")}",
                              Math.Clamp(Math.Max(s.GpuTemp ?? 0, s.CpuTemp ?? 0) / 100.0, 0, 1)),
            };
        }

        if (_bnSession != null)
        {
            _bnSession.Add(s);
            var el = DateTime.Now - _bnSession.Start;
            BnSessionStatus.Text = $"Coletando… {el:m\\:ss} de {_bnSession.Duration:m\\:ss} \u00B7 {_bnSession.Count} amostras \u00B7 " +
                                   (frames != null ? $"jogo detectado: {frames.ProcessName}" : "abra o jogo agora");
            if (_bnSession.Done) FinishBottleneckSession();
        }
    }

    private void BtnBnSession_Click(object sender, RoutedEventArgs e)
    {
        if (_bnSession != null)
        {
            _bnSession = null;
            Runtime.BnSessionActive = false;
            BtnBnSession.Content = "INICIAR ANÁLISE";
            BtnBnSession.Style = (Style)FindResource("PrimaryButton");
            System.Windows.Automation.AutomationProperties.SetName(BtnBnSession, "Iniciar análise de sessão de gargalo");
            BnDurationPanel.IsEnabled = true;
            BnSessionStatus.Text = "Análise cancelada.";
            return;
        }
        int minutes = int.Parse(CheckedTag(BnDurationPanel) ?? "1");
        _bnSession = new BottleneckSession { Duration = TimeSpan.FromMinutes(minutes) };
        Runtime.BnSessionActive = true;
        BnResult.Visibility = Visibility.Collapsed;
        BtnBnSession.Content = "CANCELAR";
        BtnBnSession.Style = (Style)FindResource("OutlineButton");
        System.Windows.Automation.AutomationProperties.SetName(BtnBnSession, "Cancelar análise de sessão de gargalo");
        BnDurationPanel.IsEnabled = false;
        BnSessionStatus.Text = "Coletando… abra o jogo agora.";
    }

    private void FinishBottleneckSession()
    {
        var sess = _bnSession!;
        _bnSession = null;
        Runtime.BnSessionActive = false;
        BtnBnSession.Content = "INICIAR ANÁLISE";
        BtnBnSession.Style = (Style)FindResource("PrimaryButton");
        System.Windows.Automation.AutomationProperties.SetName(BtnBnSession, "Iniciar análise de sessão de gargalo");
        BnDurationPanel.IsEnabled = true;
        BnSessionStatus.Text = $"Análise concluída às {DateTime.Now:HH:mm} ({sess.Count} amostras).";

        var main = sess.Main ?? Limiter.Capped;
        BnResultTitle.Text = $"Resultado: {BottleneckAnalyzer.Title(main)}";
        var parts = new List<string>();
        if (sess.AvgFps is double fps) parts.Add($"FPS médio {fps:0}");
        if (sess.Avg(x => x.GpuLoad) is double g) parts.Add($"GPU média {g:0} %");
        if (sess.Avg(x => x.CpuTotal) is double c) parts.Add($"CPU média {c:0} %");
        if (sess.Avg(x => x.CpuMaxCore) is double k) parts.Add($"núcleo mais ocupado {k:0} %");
        if (sess.Max(x => x.VramPct) is double v) parts.Add($"VRAM máx. {v:0} %");
        if (sess.Max(x => x.GpuTemp) is double gt) parts.Add($"GPU máx. {gt:0} °C");
        BnResultSummary.Text = string.Join(" \u00B7 ", parts);
        BnDistribution.ItemsSource = sess.Distribution()
            .Select(d => new MeterItem($"{BottleneckAnalyzer.Title(d.Limiter)} — % do tempo", $"{d.Pct:0} %", d.Pct / 100)).ToList();
        BnResultAdvice.Text = BottleneckAnalyzer.Advice(main);
        BnResult.Visibility = Visibility.Visible;
    }
}
