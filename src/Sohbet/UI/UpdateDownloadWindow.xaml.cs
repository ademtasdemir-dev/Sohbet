using System.Windows;

namespace Sohbet.UI;

public partial class UpdateDownloadWindow : Window
{
    private readonly CancellationTokenSource _cts = new();

    public CancellationToken CancellationToken => _cts.Token;

    public UpdateDownloadWindow(string versionText)
    {
        InitializeComponent();
        DetailText.Text = $"Sohbet {versionText} – bitte einen Moment Geduld.";
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        Closed += (_, _) => _cts.Cancel();
    }

    public void ReportProgress(double percent)
    {
        Progress.Value = percent;
        TitleText.Text = $"Update wird heruntergeladen… {percent:0} %";
    }

    public void SetInstalling()
    {
        TitleText.Text = "Installation wird gestartet…";
        CancelButton.IsEnabled = false;
        Progress.Value = 100;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        _cts.Cancel();
        Close();
    }
}
