using System.ComponentModel;
using System.IO;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using System.Windows.Media.Imaging;
using Penguin.App.Infrastructure;
using Penguin.App.Localization;
using Penguin.Core.Entities;
using CorePlatform = Penguin.Core.Entities.Platform;

namespace Penguin.App.ViewModels;

/// <summary>
/// Envelope de exibição em volta de um Game — mantém a entidade de domínio
/// limpa e concentra aqui só o que é responsabilidade da UI (formatação,
/// estado "está rodando agora?", resolução de capa, etc.).
/// </summary>
public class GameViewModel : ObservableObject
{
    public Game Game { get; }

    public GameViewModel(Game game, TimeSpan totalPlaytime, DateTime? lastPlayedAt = null)
    {
        Game = game;
        _totalPlaytime = totalPlaytime;
        _lastPlayedAt = lastPlayedAt;
        CoverImage = LoadCover(game.CoverImagePath, CardCoverWidth);
    }

    /// <summary>
    /// ToggleHiddenMenuText não é um binding simples de texto fixo (é
    /// "Ocultar"/"Mostrar" dependendo do estado), então uma troca de idioma
    /// precisa notificar explicitamente pra reavaliar -- chamado pelo
    /// MainViewModel (o único que sabe quando o idioma mudou) pra todos os
    /// jogos carregados no momento, em vez de cada GameViewModel se
    /// inscrever direto em Loc.Instance.LanguageChanged (isso vazaria
    /// memória: a cada refresh da biblioteca os GameViewModel antigos são
    /// descartados, mas ficariam presos vivos pelo handler no Loc).
    /// </summary>
    public void RefreshLocalizedText()
    {
        RaisePropertyChanged(nameof(ToggleHiddenMenuText));
        RaisePropertyChanged(nameof(ToggleUninstalledMenuText));
        RaisePropertyChanged(nameof(ToggleFavoriteMenuText));
        RaisePropertyChanged(nameof(StatusLabel));
        RaisePropertyChanged(nameof(AutoScreenshotToggleText));
    }

    /// <summary>Notifica IsFavorite/ToggleFavoriteMenuText depois que MainViewModel.ToggleFavorite muda Game.IsFavorite por fora (Game não é INotifyPropertyChanged).</summary>
    public void RefreshFavoriteState()
    {
        RaisePropertyChanged(nameof(IsFavorite));
        RaisePropertyChanged(nameof(ToggleFavoriteMenuText));
    }

    /// <summary>
    /// Notifica IsUninstalled/ToggleUninstalledMenuText depois que
    /// MainViewModel.ToggleUninstalled muda Game.IsUninstalled por fora --
    /// diferente de Ocultar (nunca exposto na página de detalhes), esse
    /// toggle agora também tem um botão lá (ver GameDetailViewModel), que
    /// escuta PropertyChanged deste GameViewModel pra continuar refletindo
    /// o estado atual sem precisar fechar e reabrir a página.
    /// </summary>
    public void RefreshUninstalledState()
    {
        RaisePropertyChanged(nameof(IsUninstalled));
        RaisePropertyChanged(nameof(ToggleUninstalledMenuText));
    }

    /// <summary>
    /// Chamado pelo AutoScreenshotScheduler (via MainViewModel) sempre que
    /// AutoScreenshotEnabled/AutoScreenshotDisabledReason/AutoScreenshotStaleWarning
    /// mudam por fora (falha detectada sozinha, aviso de frame travado) --
    /// como Game não é INotifyPropertyChanged, a UI só reflete a mudança se
    /// alguém notificar explicitamente.
    /// </summary>
    public void RefreshAutoScreenshotState()
    {
        RaisePropertyChanged(nameof(AutoScreenshotEnabled));
        RaisePropertyChanged(nameof(AutoScreenshotDisabledReason));
        RaisePropertyChanged(nameof(AutoScreenshotStaleWarning));
        RaisePropertyChanged(nameof(AutoScreenshotToggleText));
    }

    public string Name => Game.Name;
    public string Platform => PlatformDisplay.GetLabel(Game.Platform);
    public bool IsManual => Game.Platform == CorePlatform.Manual;
    public bool IsHidden => Game.IsHidden;

    /// <summary>Notifica IsHidden/ToggleHiddenMenuText depois que a ocultação muda por fora (a página do jogo guarda este mesmo objeto, enquanto a biblioteca recarrega instâncias novas).</summary>
    public void RefreshHiddenState()
    {
        RaisePropertyChanged(nameof(IsHidden));
        RaisePropertyChanged(nameof(ToggleHiddenMenuText));
    }

    /// <summary>Texto do item de menu que alterna a ocultação — muda de sentido conforme o estado atual.</summary>
    public string ToggleHiddenMenuText => Loc.Instance[IsHidden ? "Game_ShowInLibrary" : "Game_HideFromLibrary"];

    public bool IsUninstalled => Game.IsUninstalled;

    /// <summary>Texto do item de menu que alterna "desinstalado" — muda de sentido conforme o estado atual.</summary>
    public string ToggleUninstalledMenuText => Loc.Instance[IsUninstalled ? "Game_MarkInstalled" : "Game_MarkUninstalled"];

    public GameStatus Status => Game.Status;
    public bool HasStatus => Game.Status != GameStatus.None;
    public string StatusLabel => GameStatusDisplay.GetLabel(Game.Status);
    public Brush StatusBrush => GameStatusDisplay.GetBrush(Game.Status);

    /// <summary>Notifica os campos de status depois que MainViewModel.SetStatus muda Game.Status por fora (Game não é INotifyPropertyChanged).</summary>
    public void RefreshStatusState()
    {
        RaisePropertyChanged(nameof(Status));
        RaisePropertyChanged(nameof(HasStatus));
        RaisePropertyChanged(nameof(StatusLabel));
        RaisePropertyChanged(nameof(StatusBrush));
    }

    public bool IsFavorite => Game.IsFavorite;

    /// <summary>Texto do item de menu que alterna favorito — muda de sentido conforme o estado atual.</summary>
    public string ToggleFavoriteMenuText => Loc.Instance[IsFavorite ? "Game_RemoveFavorite" : "Game_AddFavorite"];

    public bool AutoScreenshotEnabled => Game.AutoScreenshotEnabled;
    public string? AutoScreenshotDisabledReason => Game.AutoScreenshotDisabledReason;
    public bool AutoScreenshotStaleWarning => Game.AutoScreenshotStaleWarning;

    public string AutoScreenshotToggleText => Loc.Instance[AutoScreenshotEnabled ? "Detail_AutoScreenshotDisable" : "Detail_AutoScreenshotEnable"];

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

    private DateTime? _lastPlayedAt;

    /// <summary>
    /// Quando foi jogado pela última vez (UTC) -- null se nunca. Chave da
    /// ordenação "Jogados recentemente" (ver MainViewModel.ApplySort);
    /// com ordenação ao vivo, mudar isso reposiciona o card sozinho. Um
    /// jogo aberto agora conta como jogado agora, mesmo a sessão só sendo
    /// gravada quando ele fecha.
    /// </summary>
    public DateTime? LastPlayedAt
    {
        get => _lastPlayedAt;
        set => SetField(ref _lastPlayedAt, value);
    }

    /// <summary>Quando a sessão atual começou (UTC), só enquanto o jogo roda -- o menu da bandeja mostra "Rodando: X · 1h 12m" a partir disso.</summary>
    public DateTime? RunningSince { get; set; }

    private bool _isRunning;
    public bool IsRunning
    {
        get => _isRunning;
        set => SetField(ref _isRunning, value);
    }

    /// <summary>
    /// Largura (px) em que a capa do card fica na memória. A capa original (600x900 da Steam, mais ainda as da SteamGridDB)
    /// decodificada inteira custava ~2-6 MB por jogo, só pra desenhar um card de ~270 px: 400 px sobra, mesmo com o aumento do hover.
    /// A página do jogo carrega a sua própria versão grande (ver GameDetailViewModel.DetailCover).
    /// </summary>
    public const int CardCoverWidth = 400;

    /// <summary>Carrega a capa decodificada em, no máximo, <paramref name="maxWidth"/> px de largura (nunca amplia uma imagem menor); null se não existe ou não abre.</summary>
    public static ImageSource? LoadCover(string? path, int maxWidth)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            // Só a leitura do cabeçalho: decodificar numa largura maior que a da imagem ampliaria (e gastaria memória à toa).
            var naturalWidth = BitmapDecoder.Create(new Uri(path, UriKind.Absolute), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0].PixelWidth;
            if (naturalWidth > maxWidth)
                bitmap.DecodePixelWidth = maxWidth;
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
