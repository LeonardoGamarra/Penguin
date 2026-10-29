namespace Penguin.App.ViewModels;

public enum LibrarySortOption
{
    NameAscending,
    PlaytimeDescending,
    RecentlyPlayed,
    RecentlyAdded,
}

/// <summary>Item de exibição pra ComboBox de ordenação (rótulo em PT-BR + valor do enum).</summary>
public record SortOptionItem(string Label, LibrarySortOption Value)
{
    public override string ToString() => Label;
}

/// <summary>Item de exibição pra ComboBox de filtro de plataforma — null = "Todas".</summary>
public record PlatformFilterItem(string Label, Core.Entities.Platform? Value)
{
    public override string ToString() => Label;
}
