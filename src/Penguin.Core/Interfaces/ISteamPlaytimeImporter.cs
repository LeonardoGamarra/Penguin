namespace Penguin.Core.Interfaces;

/// <summary>
/// Traz pro Penguin as horas que a Steam já tinha contado de cada jogo, pra a história não começar do zero.
/// Só vem o total acumulado (sem dia a dia), então entra como "tempo anterior ao Penguin": soma no total do jogo
/// mas não aparece no Calendário. Rodar de novo é seguro: o tempo importado é sempre "total da Steam menos o que
/// o Penguin mesmo mediu", então nada é contado em dobro.
/// </summary>
public interface ISteamPlaytimeImporter
{
    SteamPlaytimeImportResult Import();
}

/// <param name="SteamFound">False se não achou a Steam instalada ou nenhum arquivo de configuração de usuário.</param>
/// <param name="GamesUpdated">Jogos da biblioteca cujo tempo anterior mudou.</param>
/// <param name="Imported">Soma do tempo anterior importado, de todos os jogos da Steam da biblioteca.</param>
public sealed record SteamPlaytimeImportResult(bool SteamFound, int GamesUpdated, TimeSpan Imported);
