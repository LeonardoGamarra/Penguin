using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameLauncher.App.Infrastructure;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using CorePlatform = GameLauncher.Core.Entities.Platform;

namespace GameLauncher.App.ViewModels;

/// <summary>
/// Estado da "página do jogo" (aberta ao clicar num card da biblioteca):
/// descrição (Steam, carregada de forma assíncrona), carrossel de
/// screenshots já capturadas, e os atalhos pra jogar/remover/voltar.
/// </summary>
public class GameDetailViewModel : ObservableObject
{
    private readonly IReadOnlyList<Screenshot> _screenshots;

    public GameViewModel Game { get; }

    public RelayCommand LaunchCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand BackCommand { get; }
    public RelayCommand PreviousScreenshotCommand { get; }
    public RelayCommand NextScreenshotCommand { get; }

    private string? _description;
    public string? Description
    {
        get => _description;
        private set
        {
            SetField(ref _description, value);
            RaisePropertyChanged(nameof(HasDescription));
        }
    }

    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

    public bool HasScreenshots => _screenshots.Count > 0;

    private int _screenshotIndex;
    private ImageSource? _currentScreenshot;
    public ImageSource? CurrentScreenshot
    {
        get => _currentScreenshot;
        private set => SetField(ref _currentScreenshot, value);
    }

    public string ScreenshotPositionText => HasScreenshots ? $"{_screenshotIndex + 1} / {_screenshots.Count}" : string.Empty;

    public GameDetailViewModel(
        GameViewModel game,
        IScreenshotRepository screenshotRepository,
        ISteamDescriptionService descriptionService,
        Action launch,
        Action remove,
        Action back)
    {
        Game = game;
        _screenshots = screenshotRepository.GetByGame(game.Game.Id);

        LaunchCommand = new RelayCommand(launch);
        RemoveCommand = new RelayCommand(remove);
        BackCommand = new RelayCommand(back);
        PreviousScreenshotCommand = new RelayCommand(GoToPreviousScreenshot, () => _screenshotIndex > 0);
        NextScreenshotCommand = new RelayCommand(GoToNextScreenshot, () => _screenshotIndex < _screenshots.Count - 1);

        if (HasScreenshots)
            CurrentScreenshot = LoadImage(_screenshots[0].FilePath);

        if (game.Game.Platform == CorePlatform.Steam)
            _ = LoadDescriptionAsync(descriptionService, game.Game.PlatformGameId);
    }

    private void GoToPreviousScreenshot()
    {
        if (_screenshotIndex <= 0) return;
        _screenshotIndex--;
        RefreshScreenshotDisplay();
    }

    private void GoToNextScreenshot()
    {
        if (_screenshotIndex >= _screenshots.Count - 1) return;
        _screenshotIndex++;
        RefreshScreenshotDisplay();
    }

    private void RefreshScreenshotDisplay()
    {
        CurrentScreenshot = LoadImage(_screenshots[_screenshotIndex].FilePath);
        RaisePropertyChanged(nameof(ScreenshotPositionText));
    }

    private async Task LoadDescriptionAsync(ISteamDescriptionService descriptionService, string appId)
    {
        var description = await descriptionService.GetDescriptionAsync(appId);
        Description = description;
    }

    private static ImageSource? LoadImage(string filePath)
    {
        if (!File.Exists(filePath))
            return null;

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(filePath, UriKind.Absolute);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            if (bitmap.CanFreeze) bitmap.Freeze();
            return bitmap;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
