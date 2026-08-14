using GameLauncher.Core.Entities;

namespace GameLauncher.Core.Interfaces;

public interface IGameRepository
{
    /// <summary>Insere o jogo se não existir (por Platform + PlatformGameId), ou atualiza os dados se já existir.</summary>
    void Upsert(Game game);

    IReadOnlyList<Game> GetAll();

    Game? GetById(Guid id);

    /// <summary>Remove o jogo da biblioteca (não afeta a instalação real do jogo, só o registro no launcher).</summary>
    void Delete(Guid id);

    /// <summary>
    /// Oculta/desoculta o jogo — diferente de Upsert, que nunca toca em
    /// IsHidden (pra um rescan das plataformas não desfazer a ocultação
    /// sozinho ao reencontrar o jogo instalado).
    /// </summary>
    void SetHidden(Guid id, bool isHidden);
}
