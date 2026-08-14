using System.IO;
using GameLauncher.App.Infrastructure;
using GameLauncher.Core.Entities;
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
    // Recuo de parágrafo aplicado no início da descrição: três espaços
    // "em" ( ), mais largos que um espaço normal, pra ficar visível.
    private const string ParagraphIndent = "   ";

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

        // Se o arquivo foi apagado manualmente do disco depois de
        // capturado, o registro no banco fica órfão — filtra da lista (a
        // miniatura simplesmente não aparece mais) e já aproveita pra
        // limpar o registro, pra não ficar checando ele pra sempre.
        var allScreenshots = screenshotRepository.GetByGame(game.Game.Id);
        var existingScreenshots = new List<Screenshot>();
        foreach (var screenshot in allScreenshots)
        {
            if (File.Exists(screenshot.FilePath))
                existingScreenshots.Add(screenshot);
            else
                screenshotRepository.Delete(screenshot.Id);
        }

        Screenshots = existingScreenshots
            .Select(s => new ScreenshotThumbnailViewModel(s.FilePath))
            .ToList();

        LaunchCommand = new RelayCommand(launch);
        RemoveCommand = new RelayCommand(remove);
        BackCommand = new RelayCommand(back);

        var descriptionTask = game.Game.Platform == CorePlatform.Steam
            ? descriptionService.GetDescriptionAsync(game.Game.PlatformGameId)
            : descriptionService.SearchDescriptionByNameAsync(game.Game.Name);
        _ = LoadDescriptionAsync(descriptionTask);
    }

    private async Task LoadDescriptionAsync(Task<string?> descriptionTask)
    {
        var description = await descriptionTask;

        // TextBlock preserva espaços quando o texto vem de binding (só o
        // XAML literal é que é aparado), então dá pra simular um recuo de
        // parágrafo assim, sem precisar de FlowDocument.
        Description = string.IsNullOrWhiteSpace(description) ? description : ParagraphIndent + description;
    }
}
