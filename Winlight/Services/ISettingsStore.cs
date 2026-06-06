using Winlight.Settings;

namespace Winlight.Services;

public interface ISettingsStore
{
    WinlightSettings Load();

    void Save(WinlightSettings settings);
}
