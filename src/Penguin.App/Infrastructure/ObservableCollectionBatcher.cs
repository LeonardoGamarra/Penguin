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

    /// <summary>
    /// Faz target ficar igual a desired (mesmos itens, mesma ordem) mexendo o
    /// MÍNIMO: remove o que sobrou, move e insere só o que mudou de lugar.
    /// Diferente de Clear + Add, os itens que já estavam (e seus elementos
    /// visuais) ficam como estão -- é o que evita refazer a grade inteira
    /// quando só um item entra, sai ou muda de filtro.
    /// </summary>
    public static void SyncOrdered<T>(ObservableCollection<T> target, IReadOnlyList<T> desired) where T : class
    {
        var wanted = new HashSet<T>(desired, ReferenceEqualityComparer.Instance as IEqualityComparer<T>);
        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(target[i]))
                target.RemoveAt(i);
        }

        for (var i = 0; i < desired.Count; i++)
        {
            if (i < target.Count && ReferenceEquals(target[i], desired[i]))
                continue;

            var current = -1;
            for (var j = i + 1; j < target.Count; j++)
            {
                if (ReferenceEquals(target[j], desired[i]))
                {
                    current = j;
                    break;
                }
            }

            if (current >= 0)
                target.Move(current, i);
            else
                target.Insert(i, desired[i]);
        }
    }

    /// <summary>
    /// Igual a SyncOrdered, mas o que precisa ENTRAR (ou mudar de lugar) é
    /// feito em lotes, cedendo a UI entre eles -- o que sai é removido na hora.
    /// É o que deixa um filtro que volta a mostrar centenas de miniaturas
    /// (ex.: "Todas") aparecer aos poucos em vez de congelar a tela.
    /// shouldStop cancela se um novo ajuste foi pedido no meio do caminho.
    /// </summary>
    public static async Task SyncOrderedStaggered<T>(ObservableCollection<T> target, IReadOnlyList<T> desired, Func<bool> shouldStop, int batchSize = DefaultBatchSize) where T : class
    {
        var wanted = new HashSet<T>(desired, ReferenceEqualityComparer.Instance as IEqualityComparer<T>);
        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(target[i]))
                target.RemoveAt(i);
        }

        var changes = 0;
        for (var i = 0; i < desired.Count; i++)
        {
            if (i < target.Count && ReferenceEquals(target[i], desired[i]))
                continue;

            var current = -1;
            for (var j = i + 1; j < target.Count; j++)
            {
                if (ReferenceEquals(target[j], desired[i]))
                {
                    current = j;
                    break;
                }
            }

            if (current >= 0)
                target.Move(current, i);
            else
                target.Insert(i, desired[i]);

            if (++changes % batchSize == 0)
            {
                await Dispatcher.Yield(DispatcherPriority.Background);
                if (shouldStop())
                    return;
            }
        }
    }

    public static async Task AddRangeStaggered<T>(ObservableCollection<T> target, IReadOnlyList<T> items, int batchSize = DefaultBatchSize, Func<bool>? shouldStop = null)
    {
        for (var offset = 0; offset < items.Count; offset += batchSize)
        {
            if (offset > 0 && shouldStop?.Invoke() == true)
                return;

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
