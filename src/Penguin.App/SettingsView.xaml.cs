using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Navigation;
using Microsoft.Win32;
using Penguin.App.Localization;
using Penguin.App.ViewModels;

namespace Penguin.App;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    /// <summary>Ao voltar pra aba, a página começa do topo (senão podia reaparecer rolada, escondendo o título).</summary>
    private void OnPageVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
            PageScroll.ScrollToTop();
    }

    private void OnSteamGridDbLinkClick(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo { FileName = e.Uri.AbsoluteUri, UseShellExecute = true });
        e.Handled = true;
    }

    private void OnChangeScreenshotsFolderClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        var owner = Window.GetWindow(this);
        var folderDialog = new OpenFolderDialog
        {
            Title = Loc.Instance["Dialog_SelectScreenshotsFolder"],
            InitialDirectory = System.IO.Directory.Exists(viewModel.ScreenshotsDirectory) ? viewModel.ScreenshotsDirectory : null,
        };

        if (folderDialog.ShowDialog(owner) != true)
            return;

        var newDirectory = folderDialog.FolderName;
        if (string.Equals(System.IO.Path.GetFullPath(newDirectory), System.IO.Path.GetFullPath(viewModel.ScreenshotsDirectory), StringComparison.OrdinalIgnoreCase))
            return;

        var migrateResult = ThemedDialog.Show(
            owner,
            Loc.Instance.Format("Dialog_MigrateScreenshotsMessageFormat", viewModel.ScreenshotsDirectory, newDirectory),
            Loc.Instance["Dialog_MigrateScreenshotsTitle"],
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question);

        if (migrateResult == MessageBoxResult.Cancel)
            return;

        viewModel.ChangeScreenshotsDirectory(newDirectory, migrateExisting: migrateResult == MessageBoxResult.Yes);
    }

    /// <summary>Irreversível (apaga histórico de sessão de todos os jogos) -- por isso pede confirmação aqui, igual "Remover jogo" na Biblioteca, em vez de ser um Command direto.</summary>
    private void OnResetPlaytimesClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        var owner = Window.GetWindow(this);
        var result = ThemedDialog.Show(
            owner,
            Loc.Instance["Dialog_ResetPlaytimesMessage"],
            Loc.Instance["Dialog_ResetPlaytimesTitle"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
            viewModel.ResetAllPlaytimes();
    }

    private void OnChangeScreenshotShortcutClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
            viewModel.BeginCaptureScreenshotShortcut();
    }

    /// <summary>O botão "Pressione uma tecla..." só existe visível enquanto está capturando -- foca nele assim que aparece, senão o PreviewKeyDown abaixo nunca recebe nada (elemento invisível não pode ter foco de teclado).</summary>
    private void OnScreenshotShortcutCaptureButtonVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
            ((UIElement)sender).Focus();
    }

    /// <summary>
    /// Captura a próxima tecla pressionada como o novo atalho. Ctrl/Alt
    /// /Shift/Win sozinhos não fecham a captura -- continuam esperando a
    /// tecla de verdade que normalmente vem junto (ex.: segurar Ctrl e
    /// depois apertar F10). Esc cancela sem trocar nada.
    /// </summary>
    private void OnScreenshotShortcutCaptureKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        e.Handled = true;

        // Com Alt envolvido, a tecla de verdade vem em SystemKey, não em
        // Key (Key vem como Key.System) -- peculiaridade do WPF.
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            viewModel.CancelCaptureScreenshotShortcut();
            return;
        }

        if (IsModifierKey(key))
            return;

        // TrySetScreenshotShortcut recusa combinações sem modificador que
        // não sejam tecla de função (ver comentário no ViewModel) -- nesse
        // caso continua capturando pro usuário tentar de novo.
        viewModel.TrySetScreenshotShortcut(Keyboard.Modifiers, key);
    }

    private static bool IsModifierKey(Key key) => key is Key.LeftCtrl or Key.RightCtrl
        or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
        or Key.LWin or Key.RWin;
}
