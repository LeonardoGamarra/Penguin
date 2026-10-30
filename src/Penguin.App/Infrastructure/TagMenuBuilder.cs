using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Penguin.App.Localization;
using Penguin.App.ViewModels;

namespace Penguin.App.Infrastructure;

/// <summary>
/// Monta o submenu "Tags" do clique direito numa screenshot (Memórias,
/// Calendário e página do jogo usam o mesmo): uma linha por tag, com um
/// check quando TODAS as screenshots-alvo já têm aquela tag; clicar liga
/// (se alguma ainda não tem) ou desliga (se todas já têm) em todas de
/// uma vez. Só lista as tags já criadas (criar é pelo botão "+ Tag" das Memórias).
/// Os itens são refeitos a cada abertura do submenu (SubmenuOpened), então
/// sempre refletem as tags e as ligações atuais.
/// </summary>
public static class TagMenuBuilder
{
    /// <summary>
    /// Chamado ao abrir o menu de clique direito de uma screenshot: o item "Tags" (marcado com
    /// Tag="TagsItem") só aparece se o usuário já criou alguma tag -- sem tags, não há o que escolher.
    /// </summary>
    public static void UpdateTagsItemVisibility(FrameworkElement owner, TagCatalog catalog)
    {
        if (owner.ContextMenu is not { } menu)
            return;

        foreach (var item in menu.Items.OfType<MenuItem>().Where(i => Equals(i.Tag, "TagsItem")))
            item.Visibility = catalog.Tags.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public static void Populate(MenuItem parent, TagCatalog catalog, IReadOnlyList<Guid> targetScreenshotIds, Window? owner) =>
        Populate(parent.Items, catalog, targetScreenshotIds, owner);

    /// <summary>Mesmo conteúdo, pra qualquer lista de itens (ex.: o menu do botão "+ Adicionar tag" da barra de seleção).</summary>
    public static void Populate(ItemCollection items, TagCatalog catalog, IReadOnlyList<Guid> targetScreenshotIds, Window? owner)
    {
        items.Clear();

        foreach (var tag in catalog.Tags)
        {
            var allHave = catalog.AllHave(tag, targetScreenshotIds);

            // O ponto colorido vai no Header (não em Icon): o MenuItem
            // troca o Icon pelo check quando IsChecked, e a cor sumiria
            // justo nas tags marcadas.
            var header = new StackPanel { Orientation = Orientation.Horizontal };
            header.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = tag.Brush, VerticalAlignment = VerticalAlignment.Center });
            // Cor de texto explícita: as telas têm um estilo implícito de
            // TextBlock (#DDDDDD) que vaza pro menu; o token do tema garante o
            // mesmo texto dos outros itens do menu escuro.
            var name = new TextBlock { Text = tag.Name, Margin = new Thickness(8, 0, 0, 0) };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            header.Children.Add(name);

            var item = new MenuItem { Header = header, IsChecked = allHave };
            var capturedTag = tag;
            item.Click += (_, _) => catalog.SetTag(capturedTag, targetScreenshotIds, assigned: !allHave);
            items.Add(item);
        }
    }

}
