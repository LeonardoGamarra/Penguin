using System.ComponentModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameLauncher.App.Infrastructure;
using GameLauncher.Core.Entities;
using CorePlatform = GameLauncher.Core.Entities.Platform;

namespace GameLauncher.App.ViewModels;

/// <summary>
/// Envelope de exibição em volta de um Game — mantém a entidade de domínio
/// limpa e concentra aqui só o que é responsabilidade da UI (formatação,
/// estado "está rodando agora?", resolução de capa, etc.).
/// </summary>
public class GameViewModel : ObservableObject
{
    public Game Game { get; }

    public GameViewModel(Game game, TimeSpan totalPlaytime)
    {
        Game = game;
        _totalPlaytime = totalPlaytime;
        CoverImage = ResolveCoverImage(game);
    }

    public string Name => Game.Name;
    public string Platform => Game.Platform.ToString();
    public bool IsManual => Game.Platform == CorePlatform.Manual;
    public bool IsHidden => Game.IsHidden;

    /// <summary>Texto do item de menu que alterna a ocultação — muda de sentido conforme o estado atual.</summary>
    public string ToggleHiddenMenuText => IsHidden ? "Mostrar na biblioteca" : "Ocultar da biblioteca";

    /// <summary>
    /// Null quando não há capa disponível — a UI mostra um placeholder
    /// com o nome do jogo nesse caso. A capa em si já vem baixada e
    /// cacheada localmente (ver ICoverArtService/SteamCdnCoverArtService/
    /// SteamGridDbCoverArtService) — o ViewModel só lê o arquivo, não
    /// decide de onde ela vem.
    /// </summary>
    public ImageSource? CoverImage { get; }

    private TimeSpan _totalPlaytime;
    public TimeSpan TotalPlaytime
    {
        get => _totalPlaytime;
        set
        {
            SetField(ref _totalPlaytime, value);
            RaisePropertyChanged(nameof(TotalPlaytimeFormatted));
        }
    }

    public string TotalPlaytimeFormatted => FormatDuration(TotalPlaytime);

    private bool _isRunning;
    public bool IsRunning
    {
        get => _isRunning;
        set => SetField(ref _isRunning, value);
    }

    private static ImageSource? ResolveCoverImage(Game game)
    {
        if (string.IsNullOrWhiteSpace(game.CoverImagePath) || !File.Exists(game.CoverImagePath))
            return null;

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(game.CoverImagePath, UriKind.Absolute);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.EndInit();
            if (bitmap.CanFreeze) bitmap.Freeze();
            return bitmap;
        }
        catch (Exception)
        {
            // Arquivo corrompido/formato inesperado -- vira "sem capa",
            // nunca deve quebrar a UI.
            return null;
        }
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalHours >= 1)
            return $"{(int)duration.TotalHours}h {duration.Minutes}min";
        return $"{duration.Minutes}min";
    }
}
