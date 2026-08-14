using GameLauncher.App.Infrastructure;
using GameLauncher.Core.Interfaces;
using CorePlatform = GameLauncher.Core.Entities.Platform;

namespace GameLauncher.App.ViewModels;

/// <summary>
/// Estado da "página do jogo" (aberta ao clicar num card da biblioteca):
/// descrição (Steam, carregada de forma assíncrona), miniaturas das
/// screenshots já capturadas, e os atalhos pra jogar/remover/voltar.
/// </summary>
public class GameDetailViewModel : ObservableObject
{
    public GameViewModel Game { get; }

    public RelayCommand LaunchCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand BackCommand { get; }

    public IReadOnlyList<ScreenshotThumbnailViewModel> Screenshots { get; }
    public bool HasScreenshots => Screenshots.Count > 0;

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

    public GameDetailViewModel(
        GameViewModel game,
        IScreenshotRepository screenshotRepository,
        ISteamDescriptionService descriptionService,
        Action launch,
        Action remove,
        Action back)
    {
        Game = game;
        Screenshots = screenshotRepository.GetByGame(game.Game.Id)
            .Select(s => new ScreenshotThumbnailViewModel(s.FilePath))
            .ToList();

        LaunchCommand = new RelayCommand(launch);
        RemoveCommand = new RelayCommand(remove);
        BackCommand = new RelayCommand(back);

        if (game.Game.Platform == CorePlatform.Steam)
            _ = LoadDescriptionAsync(descriptionService, game.Game.PlatformGameId);
    }

    private async Task LoadDescriptionAsync(ISteamDescriptionService descriptionService, string appId)
    {
        var description = await descriptionService.GetDescriptionAsync(appId);
        Description = description;
    }
}
