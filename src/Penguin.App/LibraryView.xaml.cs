using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Penguin.App.Infrastructure;
using Penguin.App.Localization;
using Penguin.App.ViewModels;
using Microsoft.Win32;

namespace Penguin.App;

public partial class LibraryView : UserControl
{
    private MainViewModel ViewModel => (MainViewModel)DataContext;

    public LibraryView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>
    /// Monta a grade (jogos + card fixo "Adicionar Jogo" no final) aqui,
    /// não em XAML: CollectionContainer não é FrameworkElement, então
    /// {Binding GamesView} dentro dele não herda DataContext e falha
    /// silenciosamente — só o card de adicionar aparecia.
    /// </summary>
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        GamesItemsControl.ItemsSource = new CompositeCollection
        {
            new CollectionContainer { Collection = viewModel.GamesView },
            AddGameTileViewModel.Instance,
        };

        viewModel.UpdateLibraryViewportWidth(LibraryScrollViewer.ActualWidth);
    }

    /// <summary>Largura 0 acontece quando a grade está escondida (página de detalhes aberta) — ignora, senão os cards voltariam ao tamanho padrão por um instante ao voltar pra biblioteca.</summary>
    private void OnLibraryScrollViewerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel && e.NewSize.Width > 0)
            viewModel.UpdateLibraryViewportWidth(e.NewSize.Width);
    }

    private void OnAddManualGame()
    {
        var owner = Window.GetWindow(this);

        var fileDialog = new OpenFileDialog
        {
            Title = Loc.Instance["Dialog_SelectExecutable"],
            Filter = Loc.Instance["Dialog_ExecutableFilter"],
        };

        if (fileDialog.ShowDialog(owner) != true)
            return;

        var suggestedName = System.IO.Path.GetFileNameWithoutExtension(fileDialog.FileName);
        var nameDialog = new AddManualGameWindow(fileDialog.FileName, suggestedName) { Owner = owner };

        if (nameDialog.ShowDialog() != true)
            return;

        ViewModel.AddManualGame(nameDialog.ExecutablePath, nameDialog.GameName);
    }

    private void OnAddGameCardClick(object sender, RoutedEventArgs e) => OnAddManualGame();

    private long _filterPopupClosedAtTicks;

    /// <summary>
    /// Com StaysOpen=False, clicar no botão com o popup aberto primeiro
    /// FECHA o popup (clique "fora" dele) e só depois dispara o Click, que
    /// reabriria na hora -- o botão nunca conseguiria fechar. Ignora o
    /// Click que vem logo depois de um fechamento, pra o segundo clique
    /// funcionar como "fechar".
    /// </summary>
    private void OnFilterButtonClick(object sender, RoutedEventArgs e)
    {
        if (Environment.TickCount64 - _filterPopupClosedAtTicks < 250)
            return;

        FilterPopup.IsOpen = true;
    }

    private void OnFilterPopupClosed(object? sender, EventArgs e) => _filterPopupClosedAtTicks = Environment.TickCount64;

    private void OnPlayGameClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GameViewModel gameViewModel)
            ViewModel.LaunchGameCommand.Execute(gameViewModel);
    }

    private void OnShowDetailClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GameViewModel gameViewModel)
            ViewModel.ShowGameDetailCommand.Execute(gameViewModel);
    }

    private void OnOpenScreenshotsFolderClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GameViewModel gameViewModel)
            ViewModel.OpenScreenshotsFolderCommand.Execute(gameViewModel);
    }

    private void OnRenameGameClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GameViewModel gameViewModel)
            return;

        var owner = Window.GetWindow(this);
        var dialog = new RenameGameWindow(gameViewModel.Name) { Owner = owner };

        if (dialog.ShowDialog() == true)
            ViewModel.RenameGame(gameViewModel, dialog.NewName);
    }

    /// <summary>Corrige manualmente o executável de um jogo -- mesma ideia de OnAddManualGame (seletor de arquivo nativo), sem janela de nome (o nome do jogo não muda aqui).</summary>
    private void OnEditExecutablePathClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GameViewModel gameViewModel)
            return;

        var owner = Window.GetWindow(this);
        var fileDialog = new OpenFileDialog
        {
            Title = Loc.Instance["Dialog_SelectExecutable"],
            Filter = Loc.Instance["Dialog_ExecutableFilter"],
        };

        if (fileDialog.ShowDialog(owner) != true)
            return;

        ViewModel.EditExecutablePath(gameViewModel, fileDialog.FileName);
    }

    /// <summary>
    /// Alternativa a OnEditExecutablePathClick pra quando o usuário não sabe
    /// (ou não consegue achar) o caminho do .exe de verdade, mas o jogo já
    /// está rodando no momento -- escolhe o processo certo numa lista (ou
    /// informa o PID) em vez de navegar até o arquivo no Explorer.
    /// </summary>
    private void OnSelectRunningProcessClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GameViewModel gameViewModel)
            return;

        var owner = Window.GetWindow(this);
        var dialog = new SelectProcessWindow(gameViewModel.Name) { Owner = owner };

        if (dialog.ShowDialog() != true)
            return;

        if (dialog.SelectedExecutablePath is not null)
            ViewModel.EditExecutablePath(gameViewModel, dialog.SelectedExecutablePath);
        else if (dialog.SelectedProcessNameOnly is not null)
            ViewModel.SetProcessNameOnly(gameViewModel, dialog.SelectedProcessNameOnly);
    }

    /// <summary>
    /// Correção manual pra quando o detector automático da pasta da
    /// NVIDIA (nome do jogo, depois nome do executável) não bate com a
    /// pasta de verdade -- abre direto dentro de Vídeos\NVIDIA\ pra
    /// facilitar, o usuário só precisa entrar na subpasta certa e
    /// confirmar (ver NvidiaOverlayScreenshotCapturer).
    /// </summary>
    private void OnEditNvidiaScreenshotFolderClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GameViewModel gameViewModel)
            return;

        var nvidiaRoot = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "NVIDIA");

        var owner = Window.GetWindow(this);
        var folderDialog = new OpenFolderDialog
        {
            Title = Loc.Instance["Dialog_SelectNvidiaFolder"],
            InitialDirectory = System.IO.Directory.Exists(nvidiaRoot) ? nvidiaRoot : null,
        };

        if (folderDialog.ShowDialog(owner) != true)
            return;

        var folderName = System.IO.Path.GetFileName(folderDialog.FolderName.TrimEnd('\\'));
        ViewModel.EditNvidiaScreenshotFolder(gameViewModel, folderName);
    }

    /// <summary>Ocultar/desocultar é reversível com um clique só — não precisa de confirmação, diferente de remover.</summary>
    private void OnToggleHiddenClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GameViewModel gameViewModel)
            ViewModel.ToggleHiddenCommand.Execute(gameViewModel);
    }

    private void OnToggleFavoriteClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GameViewModel gameViewModel)
            ViewModel.ToggleFavoriteCommand.Execute(gameViewModel);
    }

    /// <summary>Fecha o popup de status da página do jogo assim que o usuário escolhe uma opção -- sobe a árvore lógica até achar o Popup (o filho de um Popup tem ele como Parent).</summary>
    private void OnDetailStatusSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Só reage a escolha do usuário (clique); mudanças vindas do código
        // (ex.: status trocado pelo menu de contexto da grade) acontecem
        // com o popup fechado.
        if (e.AddedItems.Count == 0)
            return;

        DependencyObject? current = sender as DependencyObject;
        while (current is not null and not System.Windows.Controls.Primitives.Popup)
            current = LogicalTreeHelper.GetParent(current);

        if (current is System.Windows.Controls.Primitives.Popup popup)
            popup.IsOpen = false;
    }

    /// <summary>Marca com check o item do status atual do jogo cada vez que o submenu abre.</summary>
    private void OnStatusMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem parent || parent.DataContext is not GameViewModel gameViewModel)
            return;

        foreach (var item in parent.Items.OfType<MenuItem>())
            item.IsChecked = item.Tag is Penguin.Core.Entities.GameStatus status && status == gameViewModel.Status;
    }

    private void OnSetStatusClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: Penguin.Core.Entities.GameStatus status } item && item.DataContext is GameViewModel gameViewModel)
            ViewModel.SetStatus(gameViewModel, status);
    }

    private void OnToggleUninstalledClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GameViewModel gameViewModel)
            ViewModel.ToggleUninstalledCommand.Execute(gameViewModel);
    }

    private void OnRemoveGameClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GameViewModel gameViewModel)
            return;

        var owner = Window.GetWindow(this);
        var result = MessageBox.Show(
            owner,
            Loc.Instance.Format("Dialog_RemoveGameMessageFormat", gameViewModel.Name),
            Loc.Instance["Dialog_RemoveGameTitle"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
            ViewModel.RemoveGame(gameViewModel);
    }

    /// <summary>
    /// Um botão só, cuja ação depende do estado atual da campanha — tanto
    /// concluir quanto resetar pedem confirmação, porque as duas ações
    /// gravam/apagam dado permanente e não devem ser acidentais.
    /// </summary>
    private void OnCampaignButtonClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GameDetailViewModel detail)
            return;

        var owner = Window.GetWindow(this);

        switch (detail.CampaignState)
        {
            case CampaignState.NotStarted:
                detail.StartCampaign();
                break;

            case CampaignState.InProgress:
                var completeResult = MessageBox.Show(
                    owner,
                    Loc.Instance.Format("Dialog_CompleteCampaignMessageFormat", detail.Game.Name),
                    Loc.Instance["Dialog_CompleteCampaignTitle"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (completeResult == MessageBoxResult.Yes)
                    detail.CompleteCampaign();
                break;

            case CampaignState.Completed:
                var resetResult = MessageBox.Show(
                    owner,
                    Loc.Instance.Format("Dialog_ResetCampaignMessageFormat", detail.Game.Name),
                    Loc.Instance["Dialog_ResetCampaignTitle"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (resetResult == MessageBoxResult.Yes)
                    detail.ResetCampaign();
                break;
        }
    }

    /// <summary>Abre a screenshot no visualizador de imagens padrão do Windows -- mesma ideia do menu de contexto da galeria de Memórias (ver MemoriesView.OnOpenExternallyClick).</summary>
    private void OnScreenshotOpenExternallyClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ScreenshotThumbnailViewModel screenshot)
            return;

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = screenshot.FilePath,
            UseShellExecute = true,
        });
    }

    /// <summary>Abre o Explorer já com o arquivo selecionado (não só a pasta) -- mesma ideia do menu de contexto da galeria de Memórias (ver MemoriesView.OnOpenContainingFolderClick).</summary>
    private void OnScreenshotOpenContainingFolderClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ScreenshotThumbnailViewModel screenshot)
            return;

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"/select,\"{screenshot.FilePath}\"",
        });
    }

    /// <summary>Abre o diálogo de legenda pré-preenchido com a legenda atual (se tiver) -- mesma ideia do menu de contexto da galeria de Memórias (ver MemoriesView.OnAddCaptionClick).</summary>
    private void OnScreenshotAddCaptionClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ScreenshotThumbnailViewModel screenshot)
            return;
        if (ViewModel.SelectedGameDetail is not { } detail)
            return;

        CaptionPanel.ShowFor(CaptionPanel.MenuTarget(sender) ?? this, screenshot.Caption, caption => detail.SetScreenshotCaption(screenshot, caption));
    }

    /// <summary>Monta o submenu de tags a cada abertura (as tags e os checks mudam) -- ver TagMenuBuilder; o alvo é a selecionada(s) se a clicada faz parte da seleção.</summary>

    private void OnScreenshotContextMenuOpening(object sender, ContextMenuEventArgs e) =>
        TagMenuBuilder.UpdateTagsItemVisibility((FrameworkElement)sender, ViewModel.TagCatalog);
    private void OnScreenshotTagsMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: ScreenshotThumbnailViewModel screenshot } menu && ViewModel.SelectedGameDetail is { } detail)
            TagMenuBuilder.Populate(menu, ViewModel.TagCatalog, detail.GetTagTargets(screenshot), Window.GetWindow(this));
    }

    /// <summary>Apaga a screenshot clicada no menu de contexto da fileira de miniaturas -- pede confirmação primeiro (irreversível, apaga o arquivo do disco).</summary>
    private void OnScreenshotDeleteClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ScreenshotThumbnailViewModel screenshot)
            return;

        DeleteScreenshotWithConfirmation(screenshot);
    }

    /// <summary>Mesma ideia, mas a partir do botão de lixeira no visualizador em tela cheia -- mesma confirmação, mesmo destino final (ver MemoriesView.OnViewerDeleteClick).</summary>
    private void OnScreenshotViewerDeleteClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedGameDetail?.SelectedScreenshot is { } screenshot)
            DeleteScreenshotWithConfirmation(screenshot);
    }

    private void OnViewerDeleteRequested(object? sender, EventArgs e)
    {
        if (ViewModel.SelectedGameDetail?.SelectedScreenshot is { } screenshot)
            DeleteScreenshotWithConfirmation(screenshot);
    }

    /// <summary>Legenda editada no próprio visualizador: persiste e atualiza a miniatura.</summary>
    private void OnViewerCaptionCommitted(object? sender, string? caption)
    {
        if (ViewModel.SelectedGameDetail is { SelectedScreenshot: { } screenshot } detail)
            detail.SetScreenshotCaption(screenshot, caption);
    }

    private void DeleteScreenshotWithConfirmation(ScreenshotThumbnailViewModel screenshot)
    {
        if (ViewModel.SelectedGameDetail is not { } detail)
            return;

        var owner = Window.GetWindow(this);
        var result = MessageBox.Show(
            owner,
            Loc.Instance["Dialog_DeleteScreenshotMessage"],
            Loc.Instance["Dialog_DeleteScreenshotTitle"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
            detail.DeleteScreenshot(screenshot);
    }

    /// <summary>
    /// Ctrl+clique liga/desliga a seleção da miniatura (destaque azul, ver
    /// estilo do DataTemplate) sem abrir o visualizador; clique normal
    /// continua abrindo no visualizador como sempre. Delete com pelo menos
    /// uma selecionada apaga todas de uma vez (ver OnLibraryViewKeyDown).
    /// </summary>
    private object? _pressedThumbnail;

    /// <summary>Só o clique que COMEÇOU na miniatura vale: o clique que abre a página do jogo termina (mouse up) em cima de uma miniatura que acabou de aparecer, e abria o visualizador sem querer.</summary>
    private void OnScreenshotThumbnailDown(object sender, MouseButtonEventArgs e) => _pressedThumbnail = ((FrameworkElement)sender).DataContext;

    private void OnScreenshotThumbnailClick(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ScreenshotThumbnailViewModel screenshot)
            return;
        if (!ReferenceEquals(_pressedThumbnail, screenshot))
            return;
        _pressedThumbnail = null;
        if (ViewModel.SelectedGameDetail is not { } detail)
            return;

        if (Keyboard.Modifiers == ModifierKeys.Control)
            screenshot.IsSelected = !screenshot.IsSelected;
        else
            detail.OpenScreenshotViewerCommand.Execute(screenshot);
    }

    /// <summary>Delete apaga todas as screenshots marcadas via Ctrl+clique -- não faz nada se nenhuma estiver selecionada, pra não atrapalhar Delete usado em outro lugar (ex.: editando texto na busca).</summary>
    private void OnLibraryViewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete)
            return;
        if (ViewModel.SelectedGameDetail is not { } detail)
            return;

        var selectedCount = detail.Screenshots.Count(s => s.IsSelected);
        if (selectedCount == 0)
            return;

        var owner = Window.GetWindow(this);
        var result = MessageBox.Show(
            owner,
            Loc.Instance.Format("Dialog_DeleteMultipleScreenshotsMessageFormat", selectedCount),
            Loc.Instance["Dialog_DeleteScreenshotTitle"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
            detail.DeleteSelectedScreenshots();

        e.Handled = true;
    }
}
