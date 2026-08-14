using System.Globalization;

namespace GameLauncher.Infrastructure.Persistence;

/// <summary>
/// Datas são gravadas no banco como texto ISO-8601 ("O") sempre em UTC (ver
/// *Repository.BindXxxParameters / INSERT). <see cref="DateTime.Parse(string)"/> puro
/// NÃO preserva isso: para uma string com sufixo "Z" ele converte pro fuso local e
/// devolve Kind=Local com os ticks já deslocados pelo offset -- e como o operador
/// &lt;/&gt; do DateTime compara só os Ticks (ignora Kind), qualquer código que misture
/// esse valor com um DateTime Kind=Utc (como o recorte por dia em
/// SessionRepository.AggregateByDay) fica sistematicamente errado pelo offset do
/// fuso horário. Use <see cref="ParseUtc"/> em vez de DateTime.Parse ao ler colunas
/// de data do SQLite.
/// </summary>
internal static class SqliteDateTime
{
    public static DateTime ParseUtc(string value) =>
        DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
