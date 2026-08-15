namespace GameLauncher.App.ViewModels;

/// <summary>
/// Item de exibição pro ComboBox de intervalo do screenshot automático —
/// rótulo já pronto (com unidade) e o TimeSpan real por trás. A opção
/// "5s (debug)" é só pra testar rápido sem esperar minutos; não some da
/// UI sozinha, mas o rótulo deixa claro que não é uma opção "de verdade".
/// </summary>
public record AutoScreenshotIntervalOption(string Label, TimeSpan Interval)
{
    public override string ToString() => Label;
}
