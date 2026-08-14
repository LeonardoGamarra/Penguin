using System.Windows;

namespace GameLauncher.App;

public partial class RenameGameWindow : Window
{
    public string NewName => NameTextBox.Text.Trim();

    public RenameGameWindow(string currentName)
    {
        InitializeComponent();

        NameTextBox.Text = currentName;
        NameTextBox.Focus();
        NameTextBox.SelectAll();
    }

    private void OnRenameClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NewName))
        {
            MessageBox.Show(this, "Digite um nome para o jogo.", "Nome obrigatório", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
