using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PurgeX;

/// <summary>
/// Mini-gráfico em tempo real, reutilizável e leve: uma área e duas linhas desenhadas
/// com StreamGeometry congelada. Não tem timer próprio: quem o usa empurra amostras com Push().
/// </summary>
public partial class LiveSparkline : UserControl
{
    private readonly List<float?> _primary = new();
    private readonly List<float?> _secondary = new();
    private string _title = "";
    private string _unit = "";
    private int _maxPoints = 60;

    public LiveSparkline()
    {
        InitializeComponent();
        Plot.SizeChanged += (_, _) => Redraw();
        IsVisibleChanged += (_, _) => { if (IsVisible) Redraw(); };
    }

    /// <summary>Título exibido no canto superior esquerdo.</summary>
    public string Title
    {
        get => _title;
        set
        {
            _title = value ?? "";
            if (TitleText is not null) TitleText.Text = _title;
        }
    }

    /// <summary>Sufixo do valor atual (ex.: " °C").</summary>
    public string Unit
    {
        get => _unit;
        set
        {
            _unit = value ?? "";
            if (ValueText is not null) Redraw();
        }
    }

    /// <summary>Quantidade máxima de amostras mantidas na janela visível.</summary>
    public int MaxPoints
    {
        get => _maxPoints;
        set
        {
            _maxPoints = Math.Max(2, value);
            Trim();
            if (IsVisible) Redraw();
        }
    }

    /// <summary>Envia uma amostra; primary nulo não cria ponto zero na série.</summary>
    public void Push(float? primary, float? secondary = null)
    {
        if (primary is null) return;
        _primary.Add(primary);
        _secondary.Add(secondary);
        Trim();
        if (IsVisible) Redraw();
    }

    /// <summary>Limpa as séries e o desenho.</summary>
    public void Clear()
    {
        _primary.Clear();
        _secondary.Clear();
        Redraw();
    }

    private void Trim()
    {
        while (_primary.Count > _maxPoints)
        {
            _primary.RemoveAt(0);
            if (_secondary.Count > 0) _secondary.RemoveAt(0);
        }
    }

    private void Redraw()
    {
        if (Plot is null || AreaPath is null || LinePath is null || SecondPath is null || ValueText is null) return;
        double w = Plot.ActualWidth, h = Plot.ActualHeight;
        if (w <= 0 || h <= 0)
        {
            AreaPath.Data = null;
            LinePath.Data = null;
            SecondPath.Data = null;
            ValueText.Text = "—";
            return;
        }

        // Escala automática com um pequeno padding; sem leituras, o intervalo é 0..100.
        var values = new List<double>();
        foreach (var v in _primary) if (v is float f) values.Add(f);
        foreach (var v in _secondary) if (v is float f) values.Add(f);
        double min = 0, max = 100;
        if (values.Count > 0)
        {
            min = values.Min();
            max = values.Max();
            if (max - min < 1)
            {
                double mid = (min + max) / 2;
                min = mid - 0.5;
                max = mid + 0.5;
            }
            double pad = (max - min) * 0.08;
            min -= pad;
            max += pad;
        }

        int n = _primary.Count;
        double X(int i) => n <= 1 ? w / 2 : 1 + (w - 2) * i / (n - 1);
        double Y(double v) => 2 + (h - 4) * (1 - (Math.Clamp(v, min, max) - min) / (max - min));

        var main = new List<Point>();
        var second = new List<Point>();
        for (int i = 0; i < n; i++)
        {
            if (_primary[i] is float p) main.Add(new Point(X(i), Y(p)));
            if (_primary[i] is not null && _secondary[i] is float s) second.Add(new Point(X(i), Y(s)));
        }

        AreaPath.Data = BuildArea(main, h);
        LinePath.Data = BuildLine(main, w);
        SecondPath.Data = BuildLine(second, w);

        float? last = null;
        for (int i = n - 1; i >= 0; i--)
            if (_primary[i] is float v) { last = v; break; }
        ValueText.Text = last is float lastValue
            ? lastValue.ToString("0.#", CultureInfo.GetCultureInfo("pt-BR")) + _unit
            : "—";
    }

    private static StreamGeometry BuildLine(IReadOnlyList<Point> points, double width)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            if (points.Count == 1)
            {
                var p = points[0];
                context.BeginFigure(new Point(Math.Max(0, p.X - 2), p.Y), false, false);
                context.LineTo(new Point(Math.Min(width, p.X + 2), p.Y), true, false);
            }
            else if (points.Count > 1)
            {
                context.BeginFigure(points[0], false, false);
                for (int i = 1; i < points.Count; i++) context.LineTo(points[i], true, false);
            }
        }
        geometry.Freeze();
        return geometry;
    }

    private static StreamGeometry BuildArea(IReadOnlyList<Point> points, double bottom)
    {
        var geometry = new StreamGeometry();
        if (points.Count > 1)
        {
            using (var context = geometry.Open())
            {
                context.BeginFigure(points[0], true, true);
                for (int i = 1; i < points.Count; i++) context.LineTo(points[i], false, true);
                context.LineTo(new Point(points[^1].X, bottom), false, true);
                context.LineTo(new Point(points[0].X, bottom), false, true);
                context.Close();
            }
        }
        geometry.Freeze();
        return geometry;
    }
}
