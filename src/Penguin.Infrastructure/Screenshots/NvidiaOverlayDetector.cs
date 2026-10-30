using Microsoft.Win32;

namespace Penguin.Infrastructure.Screenshots;

/// <summary>Resultado da detecção: o que falta (ou não) pra captura via NVIDIA Overlay funcionar neste PC.</summary>
public enum NvidiaOverlayStatus
{
    /// <summary>Nenhuma placa NVIDIA instalada -- o modo não funciona.</summary>
    NoNvidiaGpu,

    /// <summary>Tem placa NVIDIA, mas não o app que traz o Overlay (NVIDIA app ou GeForce Experience).</summary>
    MissingNvidiaApp,

    /// <summary>Placa e app presentes: dá pra usar. Se o Overlay está ligado e o atalho é o padrão, só testando (ver <see cref="NvidiaOverlayAvailability.UsedBefore"/>).</summary>
    Available,
}

/// <param name="Status">O que foi encontrado.</param>
/// <param name="UsedBefore">Já existe a pasta Vídeos\NVIDIA com conteúdo: o Overlay já salvou algo neste PC, o que é um bom sinal de que está ligado.</param>
public sealed record NvidiaOverlayAvailability(NvidiaOverlayStatus Status, bool UsedBefore)
{
    public bool CanUse => Status == NvidiaOverlayStatus.Available;
}

/// <summary>
/// Descobre se o modo "NVIDIA Overlay" de captura tem como funcionar: placa NVIDIA + o app da NVIDIA que
/// fornece o Overlay. Só lê o registro e confere pastas (sem WMI, sem simular teclas), então é barato e
/// seguro de rodar sempre que a tela de Configurações abre. Não dá pra saber de fora se o Overlay está ligado
/// nem qual é o atalho -- por isso o resultado só distingue "impossível" de "possível".
/// </summary>
public static class NvidiaOverlayDetector
{
    private const string DisplayAdaptersKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    public static NvidiaOverlayAvailability Detect()
    {
        var hasGpu = ListDisplayAdapters().Any(adapter => IsNvidiaAdapter(adapter.ProviderName, adapter.Description));
        var hasApp = HasNvidiaApp(Directory.Exists);
        var usedBefore = HasOverlayOutput(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "NVIDIA"));
        return Classify(hasGpu, hasApp, usedBefore);
    }

    public static NvidiaOverlayAvailability Classify(bool hasNvidiaGpu, bool hasNvidiaApp, bool usedBefore) =>
        !hasNvidiaGpu ? new(NvidiaOverlayStatus.NoNvidiaGpu, UsedBefore: false)
        : !hasNvidiaApp ? new(NvidiaOverlayStatus.MissingNvidiaApp, UsedBefore: false)
        : new(NvidiaOverlayStatus.Available, usedBefore);

    /// <summary>Placa NVIDIA pelo fabricante do driver ou, na falta dele, pelo nome do adaptador.</summary>
    public static bool IsNvidiaAdapter(string? providerName, string? description) =>
        string.Equals(providerName?.Trim(), "NVIDIA", StringComparison.OrdinalIgnoreCase)
        || (description?.TrimStart().StartsWith("NVIDIA", StringComparison.OrdinalIgnoreCase) ?? false);

    /// <summary>O app que traz o Overlay: o "NVIDIA app" novo ou o GeForce Experience, nas pastas de instalação padrão.</summary>
    public static bool HasNvidiaApp(Func<string, bool> directoryExists)
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        return new[]
        {
            Path.Combine(programFiles, "NVIDIA Corporation", "NVIDIA app"),
            Path.Combine(programFiles, "NVIDIA Corporation", "NVIDIA GeForce Experience"),
            Path.Combine(programFilesX86, "NVIDIA Corporation", "NVIDIA GeForce Experience"),
        }.Any(directoryExists);
    }

    private static bool HasOverlayOutput(string nvidiaVideosRoot)
    {
        try
        {
            return Directory.Exists(nvidiaVideosRoot) && Directory.EnumerateFileSystemEntries(nvidiaVideosRoot).Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static IEnumerable<(string? ProviderName, string? Description)> ListDisplayAdapters()
    {
        using var classKey = Registry.LocalMachine.OpenSubKey(DisplayAdaptersKey);
        if (classKey is null)
            yield break;

        foreach (var subKeyName in classKey.GetSubKeyNames())
        {
            // As entradas de adaptador são "0000", "0001"...; as demais ("Configuration", "Properties") não são placas.
            if (!subKeyName.All(char.IsDigit))
                continue;

            using var adapter = classKey.OpenSubKey(subKeyName);
            if (adapter is null)
                continue;

            yield return (adapter.GetValue("ProviderName") as string, adapter.GetValue("DriverDesc") as string);
        }
    }
}
