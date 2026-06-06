namespace Winlight.Services;

public interface ISettingsStore
{
    WinlightSettings Load();

    void Save(WinlightSettings settings);
}
