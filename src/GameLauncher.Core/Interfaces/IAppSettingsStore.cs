using GameLauncher.Core.Entities;

namespace GameLauncher.Core.Interfaces;

public interface IAppSettingsStore
{
    AppSettings Load();

    void Save(AppSettings settings);
}
