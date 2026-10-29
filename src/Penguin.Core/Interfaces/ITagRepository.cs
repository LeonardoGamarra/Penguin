using Penguin.Core.Entities;

namespace Penguin.Core.Interfaces;

public interface ITagRepository
{
    /// <summary>Todas as tags, em ordem alfabética.</summary>
    IReadOnlyList<Tag> GetAll();

    /// <summary>Cria a tag. Lança se já existir outra com o mesmo nome (sem diferenciar maiúsculas).</summary>
    void Add(Tag tag);

    /// <summary>Atualiza nome e cor. Lança se o novo nome já for de outra tag.</summary>
    void Update(Tag tag);

    /// <summary>Remove a tag e todas as ligações dela com screenshots (as screenshots em si não são tocadas).</summary>
    void Delete(Guid tagId);

    /// <summary>Todas as ligações de uma vez (screenshot -> ids das tags dela) -- uma consulta só, pra montar a galeria inteira sem uma ida ao banco por screenshot.</summary>
    IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> GetAssignments();

    /// <summary>Liga a tag às screenshots dadas; as que já tinham a tag são ignoradas.</summary>
    void AddToScreenshots(Guid tagId, IEnumerable<Guid> screenshotIds);

    /// <summary>Desliga a tag das screenshots dadas; as que não tinham são ignoradas.</summary>
    void RemoveFromScreenshots(Guid tagId, IEnumerable<Guid> screenshotIds);
}
