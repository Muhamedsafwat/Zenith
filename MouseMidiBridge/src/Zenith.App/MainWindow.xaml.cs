using System.Windows;
using Zenith.App.ViewModels;

namespace Zenith.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        FitToWorkArea();
        _viewModel = new MainViewModel();
        DataContext = _viewModel;
        StateChanged += (_, _) => UpdateMaximizeGlyph();
    }

    private void FitToWorkArea()
    {
        var workArea = SystemParameters.WorkArea;
        if (workArea.Width > 0 && workArea.Height > 0)
        {
            Width = Math.Min(Width, Math.Max(MinWidth, workArea.Width - 24));
            Height = Math.Min(Height, Math.Max(MinHeight, workArea.Height - 24));
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.Shutdown();
        base.OnClosed(e);
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void HelpButton_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            "ZENITH Mouse-to-MIDI Bridge — Setup Guide\n\n" +
            "1. Connect the jog-wheel mice and let Windows detect them.\n" +
            "2. Open the Jogs page and assign each physical mouse to its jog.\n" +
            "3. Calibrate each jog using the requested rotation/count procedure.\n" +
            "4. Open the Output page and select a MIDI output (for example, a loopMIDI port).\n" +
            "5. Configure the matching MIDI mappings in your DJ software.\n\n" +
            "Tip: Keep this app running while using the controller. Use the profile controls to save your setup.",
            "ZENITH Setup Guide",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void UpdateMaximizeGlyph()
    {
        // The title bar glyph is static; window state is handled by WindowChrome.
    }
}
