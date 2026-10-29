namespace Penguin.App.ViewModels;

/// <summary>
/// Item de exibição pro seletor "Jogos por linha" — guarda só quantas
/// colunas o usuário quer; a largura do card é calculada a partir da
/// largura real da grade (ver CalculateTileWidth), pra funcionar em
/// qualquer tamanho de janela/resolução.
/// </summary>
public record GamesPerRowOption(string Label, int Columns)
{
    public override string ToString() => Label;

    /// <summary>Margem de cada lado do card — igual ao Margin="8" dos cards em LibraryView.xaml.</summary>
    private const double TileMargin = 8;

    /// <summary>
    /// Largura que o ScrollViewer realmente reserva pra barra vertical: a
    /// medida do sistema (varia com a escala de DPI — 17,3 a 150%), não os
    /// 10 do estilo em App.xaml, que só afeta o desenho. Reservada sempre:
    /// se só descontasse quando a barra aparece, aparecer/sumir mudaria a
    /// largura útil e a grade ficaria oscilando.
    /// </summary>
    private static double ScrollBarReserve => System.Windows.SystemParameters.VerticalScrollBarWidth + 2;

    /// <summary>Piso só pra janelas minúsculas não gerarem largura zero/negativa — baixo de propósito, pra respeitar a quantidade de colunas escolhida mesmo em janela pequena.</summary>
    private const double MinTileWidth = 32;
    private const double FallbackTileWidth = 228;

    public static double CalculateTileWidth(double viewportWidth, int columns)
    {
        if (viewportWidth <= 0 || columns <= 0)
            return FallbackTileWidth;

        // Floor + a folga acima garantem que N cards cabem de fato na
        // linha (WrapPanel quebra a linha se sobrar menos de 1px).
        var cellWidth = Math.Floor((viewportWidth - ScrollBarReserve) / columns);
        return Math.Max(MinTileWidth, cellWidth - 2 * TileMargin);
    }
}
