using System.Windows;
using GameLauncher.App.Localization;

namespace GameLauncher.App;

/// <summary>
/// Diálogo simples pra confirmar/ajustar o nome de um jogo adicionado
/// manualmente antes de salvá-lo na biblioteca.
/// </summary>
public partial class AddManualGameWindow : Window
{
    public string ExecutablePath { get; }

    public string GameName => NameTextBox.Text.Trim();

    public AddManualGameWindow(string executablePath, string suggestedName)
    {
        InitializeComponent();

        ExecutablePath = executablePath;
        ExecutablePathTextBlock.Text = executablePath;
        NameTextBox.Text = suggestedName;
        NameTextBox.Focus();
        NameTextBox.SelectAll();
    }

    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(GameName))
        {
            MessageBox.Show(this, Loc.Instance["Dialog_NameRequiredMessage"], Loc.Instance["Dialog_NameRequiredTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
