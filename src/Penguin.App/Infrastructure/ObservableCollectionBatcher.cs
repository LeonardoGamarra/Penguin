using System.Collections.ObjectModel;
using System.Windows.Threading;

namespace Penguin.App.Infrastructure;

/// <summary>
/// Adiciona itens a uma ObservableCollection em lotes pequenos, cedendo o
/// controle pro loop de mensagens da UI (prioridade Background) entre
/// cada lote -- usado pra popular grades com centenas de miniaturas
/// (página de detalhes com muitas screenshots, galeria de Memórias) sem
/// travar a UI numa única passada de layout gigante.
///
/// As grades dessas telas usam WrapPanel, que não faz virtualização de UI
/// (ao contrário de um ListBox/ItemsControl com VirtualizingStackPanel):
/// adicionar centenas de itens de uma vez força o WPF a montar, medir e
/// organizar TODOS os elementos visuais de forma síncrona antes de
/// desenhar o primeiro frame -- é isso que travava a tela por um instante
/// (e por que nunca dava pra ver as miniaturas "aparecendo" aos poucos:
/// quando o frame finalmente desenhava, já estava tudo montado).
/// Espalhar isso em lotes, com um Dispatcher.Yield entre cada um, deixa a
/// grade crescer visivelmente em vez de congelar até o fim.
/// </summary>
public static class ObservableCollectionBatcher
{
    private const int DefaultBatchSize = 20;

    public static async Task AddRangeStaggered<T>(ObservableCollection<T> target, IReadOnlyList<T> items, int batchSize = DefaultBatchSize)
    {
        for (var offset = 0; offset < items.Count; offset += batchSize)
        {
            var end = Math.Min(offset + batchSize, items.Count);
            for (var i = offset; i < end; i++)
                target.Add(items[i]);

            // O primeiro lote é adicionado de forma síncrona (antes do
            // primeiro await) -- é isso que evita qualquer flicker de
            // "sem screenshots" logo na abertura, já que a coleção não
            // fica vazia nem por um instante se houver pelo menos um item.
            if (end < items.Count)
                await Dispatcher.Yield(DispatcherPriority.Background);
        }
    }
}
