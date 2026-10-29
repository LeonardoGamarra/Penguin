using System.Collections.ObjectModel;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Penguin.App.Infrastructure;
using Penguin.Core.Entities;
using Penguin.Core.Interfaces;

namespace Penguin.App.ViewModels;

/// <summary>Uma cor da paleta de tags (hex "#RRGGBB" + o pincel já pronto pra desenhar).</summary>
public record TagSwatch(string Hex, Brush Brush);

/// <summary>Paleta fixa oferecida ao criar/editar uma tag -- poucas cores bem distintas, em vez de um seletor de cor livre.</summary>
public static class TagPalette
{
    public static IReadOnlyList<TagSwatch> Swatches { get; } = new[]
    {
        "#3B82F6", "#8B7CF6", "#E0558A", "#E5484D", "#E8650A",
        "#C58A00", "#5FA00C", "#1F9D6B", "#0E9F94", "#64748B",
    }.Select(hex => new TagSwatch(hex, ToBrush(hex))).ToList();

    public static string DefaultHex => Swatches[0].Hex;

    /// <summary>True se a cor é clara o bastante pra o texto branco perder contraste.</summary>
    public static bool IsLight(string hex)
    {
        var c = TryParse(hex);
        return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255 > 0.62;
    }

    /// <summary>Opção extra no fim da paleta: abre o seletor de cor livre (Hex "custom" não é uma cor de verdade).</summary>
    public const string CustomHex = "custom";
    public static TagSwatch CustomSwatch { get; } = new(CustomHex, System.Windows.Media.Brushes.Transparent);

    public static Brush ToBrush(string hex)
    {
        var brush = new SolidColorBrush(TryParse(hex));
        brush.Freeze();
        return brush;
    }

    private static System.Windows.Media.Color TryParse(string hex)
    {
        if (hex.Length == 7 && hex[0] == '#'
            && byte.TryParse(hex.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber, null, out var r)
            && byte.TryParse(hex.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber, null, out var g)
            && byte.TryParse(hex.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber, null, out var b))
        {
            return System.Windows.Media.Color.FromRgb(r, g, b);
        }

        return System.Windows.Media.Color.FromRgb(0x64, 0x74, 0x8B);
    }
}

/// <summary>Uma tag como a UI enxerga: nome, cor e o pincel dela. A instância é única por tag (o TagCatalog atualiza no lugar), então dá pra comparar por referência.</summary>
public class TagViewModel : ObservableObject
{
    public Guid Id { get; }

    private string _name;
    public string Name
    {
        get => _name;
        private set => SetField(ref _name, value);
    }

    private string _colorHex;
    public string ColorHex
    {
        get => _colorHex;
        private set
        {
            SetField(ref _colorHex, value);
            Brush = TagPalette.ToBrush(value);
            TextBrush = TagPalette.IsLight(value) ? System.Windows.Media.Brushes.Black : System.Windows.Media.Brushes.White;
            RaisePropertyChanged(nameof(TextBrush));
        }
    }

    /// <summary>Cor do texto sobre a etiqueta: preto se a cor da tag é clara, branco senão.</summary>
    public Brush TextBrush { get; private set; } = System.Windows.Media.Brushes.White;

    private Brush _brush;
    public Brush Brush
    {
        get => _brush;
        private set => SetField(ref _brush, value);
    }

    public TagViewModel(Tag tag)
    {
        Id = tag.Id;
        _name = tag.Name;
        _colorHex = tag.Color;
        _brush = TagPalette.ToBrush(tag.Color);
        TextBrush = TagPalette.IsLight(tag.Color) ? System.Windows.Media.Brushes.Black : System.Windows.Media.Brushes.White;
    }

    internal void Update(Tag tag)
    {
        Name = tag.Name;
        ColorHex = tag.Color;
    }
}

/// <summary>
/// Fonte única das tags e de quais screenshots têm quais -- compartilhada
/// por Memórias, Calendário e página do jogo (as três mostram e editam
/// as mesmas tags). Guarda tudo em memória e só vai ao banco pra gravar.
/// Quem mostra screenshots (um view model por tela) chama ApplyTo ao
/// montar cada miniatura e de novo sempre que Changed dispara.
/// </summary>
public class TagCatalog : ObservableObject
{
    public const int MaxNameLength = 24;

    private readonly ITagRepository _repository;
    private readonly Dictionary<Guid, TagViewModel> _byId = new();
    private Dictionary<Guid, HashSet<Guid>> _assignments = new();

    /// <summary>Todas as tags, em ordem alfabética.</summary>
    public ObservableCollection<TagViewModel> Tags { get; } = new();

    /// <summary>Disparado depois de qualquer mudança: tag criada/renomeada/recolorida/apagada ou tag ligada/desligada de screenshots.</summary>
    public event EventHandler? Changed;

    private readonly IAppSettingsStore? _settingsStore;

    /// <summary>Últimas cores livres usadas (mais recente primeiro, máx. 3), oferecidas junto da paleta ao criar uma tag.</summary>
    public List<string> RecentCustomColors { get; }

    public TagCatalog(ITagRepository repository, IAppSettingsStore? settingsStore = null)
    {
        _repository = repository;
        _settingsStore = settingsStore;
        RecentCustomColors = settingsStore?.Load().RecentCustomTagColors?.Take(3).ToList() ?? new List<string>();
        Reload();
    }

    /// <summary>Relê tudo do banco (tags e ligações) -- na construção; as mudanças feitas pelo próprio app já atualizam a memória direto.</summary>
    public void Reload()
    {
        _assignments = _repository.GetAssignments()
            .ToDictionary(p => p.Key, p => p.Value.ToHashSet());

        SyncTags(_repository.GetAll());
    }

    /// <summary>Alinha Tags com a lista do banco mantendo as MESMAS instâncias de TagViewModel (quem guarda uma referência continua válido).</summary>
    private void SyncTags(IReadOnlyList<Tag> fromDatabase)
    {
        var keep = fromDatabase.Select(t => t.Id).ToHashSet();
        foreach (var gone in _byId.Keys.Where(id => !keep.Contains(id)).ToList())
        {
            Tags.Remove(_byId[gone]);
            _byId.Remove(gone);
        }

        for (var i = 0; i < fromDatabase.Count; i++)
        {
            var tag = fromDatabase[i];
            if (_byId.TryGetValue(tag.Id, out var existing))
            {
                existing.Update(tag);
                var currentIndex = Tags.IndexOf(existing);
                if (currentIndex != i)
                    Tags.Move(currentIndex, i);
            }
            else
            {
                var created = new TagViewModel(tag);
                _byId[tag.Id] = created;
                Tags.Insert(i, created);
            }
        }
    }

    /// <summary>Troca o conteúdo de target pelas tags atuais da screenshot (ordem alfabética), sem recriar a coleção -- o que a UI está ligada.</summary>
    public void ApplyTo(Guid screenshotId, ObservableCollection<TagViewModel> target)
    {
        var wanted = TagsOf(screenshotId);
        if (target.SequenceEqual(wanted))
            return;

        target.Clear();
        foreach (var tag in wanted)
            target.Add(tag);
    }

    public IReadOnlyList<TagViewModel> TagsOf(Guid screenshotId)
    {
        if (!_assignments.TryGetValue(screenshotId, out var ids) || ids.Count == 0)
            return Array.Empty<TagViewModel>();

        return Tags.Where(t => ids.Contains(t.Id)).ToList();
    }

    /// <summary>True se TODAS as screenshots dadas já têm a tag (e há pelo menos uma).</summary>
    public bool AllHave(TagViewModel tag, IReadOnlyCollection<Guid> screenshotIds) =>
        screenshotIds.Count > 0 && screenshotIds.All(id => _assignments.TryGetValue(id, out var ids) && ids.Contains(tag.Id));

    /// <summary>Quantas screenshots usam a tag -- mostrado na confirmação de apagar a tag.</summary>
    public int CountScreenshotsWith(TagViewModel tag) => _assignments.Count(p => p.Value.Contains(tag.Id));

    /// <summary>Liga (assigned = true) ou desliga a tag das screenshots dadas.</summary>
    public void SetTag(TagViewModel tag, IEnumerable<Guid> screenshotIds, bool assigned)
    {
        var ids = screenshotIds.Distinct().ToList();
        if (ids.Count == 0)
            return;

        if (assigned)
        {
            _repository.AddToScreenshots(tag.Id, ids);
            foreach (var id in ids)
            {
                if (!_assignments.TryGetValue(id, out var set))
                    _assignments[id] = set = new HashSet<Guid>();
                set.Add(tag.Id);
            }
        }
        else
        {
            _repository.RemoveFromScreenshots(tag.Id, ids);
            foreach (var id in ids)
            {
                if (_assignments.TryGetValue(id, out var set) && set.Remove(tag.Id) && set.Count == 0)
                    _assignments.Remove(id);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Guarda uma cor livre usada numa tag nova entre as 3 últimas (ignora as da paleta fixa) e persiste.</summary>
    public void RememberCustomColor(string hex)
    {
        if (TagPalette.Swatches.Any(s => string.Equals(s.Hex, hex, StringComparison.OrdinalIgnoreCase)))
            return;

        RecentCustomColors.RemoveAll(c => string.Equals(c, hex, StringComparison.OrdinalIgnoreCase));
        RecentCustomColors.Insert(0, hex);
        if (RecentCustomColors.Count > 3)
            RecentCustomColors.RemoveRange(3, RecentCustomColors.Count - 3);

        if (_settingsStore is null)
            return;

        var settings = _settingsStore.Load();
        settings.RecentCustomTagColors = RecentCustomColors.ToList();
        _settingsStore.Save(settings);
    }

    /// <summary>Valida e cria. Devolve null se deu certo, ou a chave de Loc da mensagem de erro.</summary>
    public string? TryCreate(string name, string colorHex, out TagViewModel? created)
    {
        created = null;
        name = name.Trim();

        var error = ValidateName(name, ignoring: null);
        if (error is not null)
            return error;

        var tag = new Tag { Name = name, Color = colorHex };
        _repository.Add(tag);
        SyncTags(_repository.GetAll());
        created = _byId[tag.Id];

        Changed?.Invoke(this, EventArgs.Empty);
        return null;
    }

    /// <summary>Valida e renomeia. Devolve null se deu certo, ou a chave de Loc da mensagem de erro.</summary>
    public string? TryRename(TagViewModel tag, string name)
    {
        name = name.Trim();
        if (name == tag.Name)
            return null;

        var error = ValidateName(name, ignoring: tag);
        if (error is not null)
            return error;

        _repository.Update(new Tag { Id = tag.Id, Name = name, Color = tag.ColorHex });
        SyncTags(_repository.GetAll());

        Changed?.Invoke(this, EventArgs.Empty);
        return null;
    }

    public void Recolor(TagViewModel tag, string colorHex)
    {
        if (colorHex == tag.ColorHex)
            return;

        _repository.Update(new Tag { Id = tag.Id, Name = tag.Name, Color = colorHex });
        SyncTags(_repository.GetAll());

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Delete(TagViewModel tag)
    {
        _repository.Delete(tag.Id);

        foreach (var id in _assignments.Keys.ToList())
        {
            if (_assignments[id].Remove(tag.Id) && _assignments[id].Count == 0)
                _assignments.Remove(id);
        }

        SyncTags(_repository.GetAll());
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Tira da memória as ligações de screenshots que acabaram de ser
    /// apagadas (o banco já limpa as dele) -- mantém CountScreenshotsWith
    /// certo. Não dispara Changed de propósito: as miniaturas dessas
    /// screenshots estão sumindo, não há o que redesenhar, e apagar várias
    /// de uma vez não pode refazer a galeria a cada uma.
    /// </summary>
    public void ForgetScreenshots(IEnumerable<Guid> screenshotIds)
    {
        foreach (var id in screenshotIds)
            _assignments.Remove(id);
    }

    private string? ValidateName(string name, TagViewModel? ignoring)
    {
        if (name.Length == 0)
            return "Tags_NameRequired";

        if (name.Length > MaxNameLength)
            return "Tags_NameTooLong";

        if (Tags.Any(t => !ReferenceEquals(t, ignoring) && string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)))
            return "Tags_NameDuplicate";

        return null;
    }
}

/// <summary>Um chip de filtro por tag na galeria de Memórias: a tag + se o filtro dela está ligado. Ligar/desligar avisa quem montou o chip (MemoriesViewModel).</summary>
public class TagFilterItem : ObservableObject
{
    public TagViewModel Tag { get; }

    private bool _isActive;
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value)
                return;

            SetField(ref _isActive, value);
            ActiveChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? ActiveChanged;

    public TagFilterItem(TagViewModel tag, bool isActive)
    {
        Tag = tag;
        _isActive = isActive;
    }
}

