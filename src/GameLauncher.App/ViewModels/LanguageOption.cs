using GameLauncher.App.Localization;

namespace GameLauncher.App.ViewModels;

/// <summary>
/// Item de exibição pra ComboBox de idioma nas Configurações — o rótulo
/// (nome do idioma) é sempre mostrado no próprio idioma, não traduzido
/// (senão "Português" trocaria de nome ao mudar pra inglês).
/// </summary>
public record LanguageOption(string Label, AppLanguage Value)
{
    public override string ToString() => Label;
}
