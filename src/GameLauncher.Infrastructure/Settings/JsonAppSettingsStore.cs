using System.Text.Json;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.Settings;

/// <summary>
/// Configurações do app salvas como JSON simples — não é dado de jogo
/// (fica em SQLite), é preferência do usuário, então um arquivo texto é
/// mais fácil de inspecionar/editar manualmente se precisar.
/// </summary>
public class JsonAppSettingsStore : IAppSettingsStore
{
    private readonly string _filePath;

    public JsonAppSettingsStore(string filePath)
    {
        _filePath = filePath;
    }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_filePath))
                return new AppSettings();

            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_filePath, json);
    }
}
