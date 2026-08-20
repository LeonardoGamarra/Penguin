using Penguin.Core.Entities;

namespace Penguin.Core.Interfaces;

public interface IAppSettingsStore
{
    AppSettings Load();

    void Save(AppSettings settings);
}
