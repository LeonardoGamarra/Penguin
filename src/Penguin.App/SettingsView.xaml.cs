using System.Diagnostics;
using System.IO;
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

        if (e.NewValue is true && DataContext is MainViewModel viewModel)
            viewModel.RefreshNvidiaAvailability(); // o usuário pode ter instalado/ligado o app da NVIDIA com o Penguin aberto
    }

    /// <summary>Exporta o histórico (sessões, campanhas, marcações) pra um arquivo JSON escolhido pelo usuário.</summary>
    private void OnExportHistoryClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || !viewModel.CanTransferHistory)
            return;

        var owner = Window.GetWindow(this);
        var dialog = new SaveFileDialog
        {
            Title = Loc.Instance["Settings_ExportHistory"],
            Filter = Loc.Instance["Dialog_HistoryFileFilter"],
            FileName = $"penguin-historico-{DateTime.Now:yyyyMMdd}.json",
            DefaultExt = ".json",
        };

        if (dialog.ShowDialog(owner) != true)
            return;

        try
        {
            var result = viewModel.ExportHistory(dialog.FileName);
            ThemedDialog.Show(owner, Loc.Instance.Format("Settings_DataExportDone", result.Games, result.Sessions),
                Loc.Instance["Settings_ExportHistory"], MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ThemedDialog.Show(owner, Loc.Instance.Format("Settings_ExportFailed", ex.Message),
                Loc.Instance["Settings_ExportHistory"], MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Refaz o tutorial de primeiro uso (o mesmo que abre sozinho na primeira vez).</summary>
    private void OnStartTutorialClick(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow window)
            window.StartTutorial();
    }

    /// <summary>Importa as horas antigas da Steam e conta o resultado (ou avisa que não achou a Steam).</summary>
    private void OnImportSteamPlaytimeClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || !viewModel.CanImportSteamPlaytime)
            return;

        var owner = Window.GetWindow(this);
        try
        {
            var result = viewModel.ImportSteamPlaytime();
            var message = result.SteamFound
                ? Loc.Instance.Format("Settings_SteamPlaytimeSummaryFormat", result.GamesUpdated, CalendarViewModel.FormatDuration(result.Imported))
                : Loc.Instance["Settings_SteamPlaytimeNotFound"];
            ThemedDialog.Show(owner, message, Loc.Instance["Settings_ImportSteamPlaytime"], MessageBoxButton.OK,
                result.SteamFound ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ThemedDialog.Show(owner, ex.Message, Loc.Instance["Settings_ImportSteamPlaytime"], MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Importa um histórico exportado: junta ao que já existe (não duplica) e mostra o resumo, incluindo jogos que não estão nesta biblioteca.</summary>
    private void OnImportHistoryClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || !viewModel.CanTransferHistory)
            return;

        var owner = Window.GetWindow(this);
        var dialog = new OpenFileDialog
        {
            Title = Loc.Instance["Settings_ImportHistory"],
            Filter = Loc.Instance["Dialog_HistoryFileFilter"],
        };

        if (dialog.ShowDialog(owner) != true)
            return;

        try
        {
            var result = viewModel.ImportHistory(dialog.FileName);

            var message = Loc.Instance.Format("Settings_ImportSummaryFormat",
                result.GamesMatched, result.SessionsAdded, result.SessionsSkipped, result.CampaignsAdded, result.CampaignsSkipped);
            if (result.GamesNotFound.Count > 0)
            {
                const int shownNames = 8;
                var names = string.Join(", ", result.GamesNotFound.Take(shownNames));
                if (result.GamesNotFound.Count > shownNames)
                    names += $" (+{result.GamesNotFound.Count - shownNames})";
                message += Loc.Instance.Format("Settings_ImportNotFoundFormat", result.GamesNotFound.Count, names);
            }

            ThemedDialog.Show(owner, message, Loc.Instance["Settings_ImportTitle"], MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (InvalidDataException)
        {
            ThemedDialog.Show(owner, Loc.Instance["Settings_ImportInvalid"], Loc.Instance["Settings_ImportTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ThemedDialog.Show(owner, ex.Message, Loc.Instance["Settings_ImportTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>
    /// Restaurar uma cópia do banco: escolhe o arquivo na pasta de backups, confirma e reinicia o app. A troca em
    /// si acontece na abertura seguinte (o banco atual está em uso), guardando antes o estado de agora.
    /// </summary>
    private void OnRestoreBackupClick(object sender, RoutedEventArgs e)
    {
        var owner = Window.GetWindow(this);
        var backupDirectory = Penguin.Infrastructure.Persistence.DatabaseBackupService.GetDefaultBackupDirectory();
        Directory.CreateDirectory(backupDirectory);

        var dialog = new OpenFileDialog
        {
            Title = Loc.Instance["Settings_RestoreBackup"],
            Filter = Loc.Instance["Dialog_BackupFileFilter"],
            InitialDirectory = backupDirectory,
        };

        if (dialog.ShowDialog(owner) != true)
            return;

        var confirmed = ThemedDialog.Show(owner,
            Loc.Instance.Format("Settings_RestoreConfirmFormat", Path.GetFileName(dialog.FileName)),
            Loc.Instance["Settings_RestoreTitle"], MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirmed != MessageBoxResult.Yes)
            return;

        try
        {
            Penguin.Infrastructure.Persistence.DatabaseBackupService.PrepareRestore(
                dialog.FileName, Penguin.Infrastructure.Persistence.DatabaseInitializer.GetDefaultDatabasePath());
        }
        catch (InvalidDataException)
        {
            ThemedDialog.Show(owner, Loc.Instance["Settings_RestoreInvalid"], Loc.Instance["Settings_RestoreTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ThemedDialog.Show(owner, ex.Message, Loc.Instance["Settings_RestoreTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        (owner as MainWindow)?.RestartApplication();
    }

    private void OnOpenBackupsFolderClick(object sender, RoutedEventArgs e)
    {
        var directory = Penguin.Infrastructure.Persistence.DatabaseBackupService.GetDefaultBackupDirectory();
        System.IO.Directory.CreateDirectory(directory);
        Process.Start(new ProcessStartInfo { FileName = directory, UseShellExecute = true });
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
