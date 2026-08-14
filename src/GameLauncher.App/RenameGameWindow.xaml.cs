using System.Windows;
using GameLauncher.App.Localization;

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
