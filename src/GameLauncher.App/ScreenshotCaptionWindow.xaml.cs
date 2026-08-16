using System.Windows;

namespace GameLauncher.App;

public partial class ScreenshotCaptionWindow : Window
{
    /// <summary>Null quando o usuário deixou o campo em branco -- interpretado como "remover legenda" (ver IScreenshotRepository.SetCaption).</summary>
    public string? Caption => string.IsNullOrWhiteSpace(CaptionTextBox.Text) ? null : CaptionTextBox.Text.Trim();

    public ScreenshotCaptionWindow(string? currentCaption)
    {
        InitializeComponent();

        CaptionTextBox.Text = currentCaption ?? string.Empty;
        CaptionTextBox.Focus();
        CaptionTextBox.SelectAll();
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
