using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Penguin.App.Localization;
using Penguin.Core.Entities;

namespace Penguin.App.ViewModels;

/// <summary>Rótulo (traduzido) e cor de cada GameStatus -- mesma ideia de PlatformDisplay.</summary>
public static class GameStatusDisplay
{
    public static string GetLabel(GameStatus status) => Loc.Instance[status switch
    {
        GameStatus.Playing => "GameStatus_Playing",
        GameStatus.Backlog => "GameStatus_Backlog",
        GameStatus.Completed => "GameStatus_Completed",
        GameStatus.Dropped => "GameStatus_Dropped",
        GameStatus.WithFriends => "GameStatus_WithFriends",
        _ => "GameStatus_None",
    }];

    private static readonly Brush PlayingBrush = Frozen(0x3B, 0x82, 0xF6);
    private static readonly Brush BacklogBrush = Frozen(0x8B, 0x7C, 0xF6);
    private static readonly Brush CompletedBrush = Frozen(0xE0, 0xA8, 0x00);
    private static readonly Brush DroppedBrush = Frozen(0xE5, 0x48, 0x4D);
    private static readonly Brush WithFriendsBrush = Frozen(0x14, 0xB8, 0xA6);
    private static readonly Brush NoneBrush = Frozen(0x55, 0x55, 0x55);

    /// <summary>Cor do selo no card -- escolhidas pra não colidir com o verde de "Rodando" nem o laranja de "Desinstalado".</summary>
    public static Brush GetBrush(GameStatus status) => status switch
    {
        GameStatus.Playing => PlayingBrush,
        GameStatus.Backlog => BacklogBrush,
        GameStatus.Completed => CompletedBrush,
        GameStatus.Dropped => DroppedBrush,
        GameStatus.WithFriends => WithFriendsBrush,
        _ => NoneBrush,
    };

    /// <summary>Todas as opções na ordem de exibição (a primeira, "sem status", limpa) -- usadas pelos chips da página do jogo.</summary>
    public static IReadOnlyList<GameStatusItem> BuildOptions() =>
        Enum.GetValues<GameStatus>().Select(s => new GameStatusItem(GetLabel(s), s)).ToList();

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

/// <summary>Item de exibição pros chips de status (rótulo + valor).</summary>
public record GameStatusItem(string Label, GameStatus Status)
{
    public override string ToString() => Label;

    /// <summary>Cor do ponto ao lado do rótulo nas listas (a mesma do selo no card).</summary>
    public Brush Brush => GameStatusDisplay.GetBrush(Status);
}

/// <summary>Opção do filtro de status do popup -- Value nulo é "Todos".</summary>
public record GameStatusFilterItem(string Label, GameStatus? Value)
{
    public override string ToString() => Label;
}
