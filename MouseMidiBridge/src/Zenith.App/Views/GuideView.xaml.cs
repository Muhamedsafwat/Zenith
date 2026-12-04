using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace Zenith.App.Views;

public partial class GuideView : UserControl
{
    public GuideView()
    {
        InitializeComponent();
    }

    private void CloseGuide_Click(object sender, RoutedEventArgs e)
    {
        System.Windows.Window.GetWindow(this)?.Close();
    }

    private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // Opening an external link must never crash the app.
        }

        e.Handled = true;
    }
}
