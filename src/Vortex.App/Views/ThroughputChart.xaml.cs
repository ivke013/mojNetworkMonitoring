using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Vortex.App.Views;

public partial class ThroughputChart : UserControl
{
    public static readonly DependencyProperty SendProperty = DependencyProperty.Register(
        nameof(Send), typeof(ObservableCollection<double>), typeof(ThroughputChart),
        new PropertyMetadata(null, OnSeriesChanged));

    public static readonly DependencyProperty ReceiveProperty = DependencyProperty.Register(
        nameof(Receive), typeof(ObservableCollection<double>), typeof(ThroughputChart),
        new PropertyMetadata(null, OnSeriesChanged));

    private ObservableCollection<double>? _send;
    private ObservableCollection<double>? _receive;

    public ThroughputChart()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Redraw();
    }

    public ObservableCollection<double>? Send
    {
        get => (ObservableCollection<double>?)GetValue(SendProperty);
        set => SetValue(SendProperty, value);
    }

    public ObservableCollection<double>? Receive
    {
        get => (ObservableCollection<double>?)GetValue(ReceiveProperty);
        set => SetValue(ReceiveProperty, value);
    }

    private static void OnSeriesChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var chart = (ThroughputChart)sender;
        if (args.Property == SendProperty)
            chart.Hook(ref chart._send, args.NewValue as ObservableCollection<double>);
        else
            chart.Hook(ref chart._receive, args.NewValue as ObservableCollection<double>);
        chart.Redraw();
    }

    private void Hook(ref ObservableCollection<double>? field, ObservableCollection<double>? next)
    {
        if (field is not null)
            field.CollectionChanged -= OnCollectionChanged;
        field = next;
        if (field is not null)
            field.CollectionChanged += OnCollectionChanged;
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Redraw();

    private void Redraw()
    {
        Surface.Children.Clear();
        var width = Surface.ActualWidth;
        var height = Surface.ActualHeight;
        if (width < 2 || height < 2)
            return;

        var max = 1d;
        foreach (var value in Send ?? Enumerable.Empty<double>())
            max = Math.Max(max, value);
        foreach (var value in Receive ?? Enumerable.Empty<double>())
            max = Math.Max(max, value);

        AddLine(Send, width, height, max, Color.FromRgb(37, 99, 235));
        AddLine(Receive, width, height, max, Color.FromRgb(14, 165, 233));
    }

    private void AddLine(IReadOnlyList<double>? values, double width, double height, double max, Color color)
    {
        if (values is null || values.Count == 0)
            return;

        var line = new Polyline
        {
            Stroke = new SolidColorBrush(color),
            StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round
        };
        var step = values.Count == 1 ? 0 : width / (values.Count - 1);
        for (var i = 0; i < values.Count; i++)
        {
            var y = height - (values[i] / max * (height - 8)) - 4;
            line.Points.Add(new Point(i * step, y));
        }

        Surface.Children.Add(line);
    }
}
