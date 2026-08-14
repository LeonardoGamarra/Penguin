using System.ComponentModel;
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

    /// <summary>
    /// Null quando não há capa disponível — a UI mostra um placeholder
    /// com o nome do jogo nesse caso.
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

    /// <summary>
    /// Steam expõe a capa publicamente por uma URL previsível a partir do
    /// AppId, sem precisar de nenhuma API/chave. Para as outras
    /// plataformas, por enquanto só usamos Game.CoverImagePath se algo já
    /// tiver preenchido ele (ex.: cache local de uma busca no SteamGridDB,
    /// feature futura) — do contrário fica sem capa (placeholder).
    /// </summary>
    private static ImageSource? ResolveCoverImage(Game game)
    {
        var url = game.Platform == CorePlatform.Steam
            ? $"https://cdn.akamai.steamstatic.com/steam/apps/{game.PlatformGameId}/library_600x900.jpg"
            : game.CoverImagePath;

        if (string.IsNullOrWhiteSpace(url))
            return null;

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(url, UriKind.Absolute);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.EndInit();
            if (bitmap.CanFreeze) bitmap.Freeze();
            return bitmap;
        }
        catch (Exception)
        {
            // URL inválida, rede fora, imagem ainda não existe pra esse AppId
            // (jogos muito novos às vezes não têm capa vertical na Steam) —
            // qualquer falha aqui só vira "sem capa", nunca deve quebrar a UI.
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
