namespace Penguin.Core.Entities;

/// <summary>
/// Em que pé está o usuário com um jogo -- marcado à mão (nada é inferido
/// sozinho, nem a partir de campanha concluída ou tempo jogado). Os valores
/// numéricos são gravados no banco: nunca reordenar nem reaproveitar.
/// </summary>
public enum GameStatus
{
    /// <summary>Sem status -- o padrão de todo jogo.</summary>
    None = 0,

    Playing = 1,

    /// <summary>Comprado/instalado, mas ainda não começou.</summary>
    Backlog = 2,

    Completed = 3,

    Dropped = 4,

    /// <summary>Só joga em grupo, com os amigos.</summary>
    WithFriends = 5,
}
