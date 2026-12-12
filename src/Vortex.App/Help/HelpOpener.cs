using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Vortex.App.Views;

namespace Vortex.App.Help;

public static class HelpOpener
{
    public static readonly DependencyProperty TopicProperty =
        DependencyProperty.RegisterAttached(
            "Topic",
            typeof(string),
            typeof(HelpOpener),
            new PropertyMetadata(null, OnTopicChanged));

    public static void SetTopic(DependencyObject element, string? value) => element.SetValue(TopicProperty, value);

    public static string? GetTopic(DependencyObject element) => (string?)element.GetValue(TopicProperty);

    private static void OnTopicChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
    {
        if (element is not Button button)
            return;

        button.Click -= Open;
        if (args.NewValue is string)
            button.Click += Open;
    }

    private static void Open(object sender, RoutedEventArgs args)
    {
        if (sender is not Button button)
            return;

        var key = GetTopic(button);
        if (key is null || !HelpCatalog.TryGet(key, out var topic))
            return;

        var window = new HelpWindow(topic)
        {
            Owner = Window.GetWindow(button) ?? Application.Current.MainWindow
        };
        window.ShowDialog();
    }
}

public static class ColumnTips
{
    public static readonly DependencyProperty TopicProperty =
        DependencyProperty.RegisterAttached(
            "Topic",
            typeof(string),
            typeof(ColumnTips),
            new PropertyMetadata(null, OnTopicChanged));

    public static void SetTopic(DependencyObject element, string? value) => element.SetValue(TopicProperty, value);

    public static string? GetTopic(DependencyObject element) => (string?)element.GetValue(TopicProperty);

    private static void OnTopicChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
    {
        if (element is not DataGrid grid)
            return;

        grid.Loaded -= Apply;
        if (args.NewValue is string)
            grid.Loaded += Apply;
    }

    private static void Apply(object sender, RoutedEventArgs args)
    {
        if (sender is not DataGrid grid)
            return;

        var key = GetTopic(grid);
        if (key is null || !HelpCatalog.TryGet(key, out var topic))
            return;

        foreach (var column in grid.Columns)
        {
            var header = column.Header as string;
            var field = string.IsNullOrEmpty(header) ? topic.Find("Ikona") : topic.Find(header);
            if (field is null)
                continue;

            var style = new Style(typeof(DataGridColumnHeader), column.HeaderStyle ?? grid.ColumnHeaderStyle);
            style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, field.Text));
            style.Setters.Add(new Setter(ToolTipService.ShowDurationProperty, 60000));
            style.Setters.Add(new Setter(ToolTipService.InitialShowDelayProperty, 350));
            column.HeaderStyle = style;
        }
    }
}
