using System.Windows;
using Vortex.App.Help;

namespace Vortex.App.Views;

public partial class HelpWindow : Window
{
    public HelpWindow(HelpTopic topic)
    {
        InitializeComponent();
        DataContext = new HelpWindowModel(topic);
    }

    private void CloseClick(object sender, RoutedEventArgs e) => Close();
}

public sealed class HelpWindowModel
{
    public HelpWindowModel(HelpTopic topic)
    {
        Title = topic.Title;
        WindowTitle = "Pomoć — " + topic.Title;
        About = topic.About;
        Purpose = topic.Purpose;
        Shows = topic.Shows;
        Fields = topic.Fields;
    }

    public string Title { get; }
    public string WindowTitle { get; }
    public string About { get; }
    public string Purpose { get; }
    public string Shows { get; }
    public IReadOnlyList<HelpField> Fields { get; }
}
