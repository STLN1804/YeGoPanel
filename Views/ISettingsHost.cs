using System.Collections.ObjectModel;
using YeGoPanel.Models;
using YeGoPanel.Services;

namespace YeGoPanel.Views;

/// <summary>Bridge between the settings modal and the main window (which owns live state and persistence).</summary>
public interface ISettingsHost
{
    AppSettings Settings { get; }
    ObservableCollection<ShortcutItem> Shortcuts { get; }
    ShortcutIconService Icons { get; }
    bool IsFullscreen { get; }
    string DataDir { get; }

    void NotifySettingsChanged();
    (bool ok, string? error) SaveShortcut(ShortcutConfig config, string? editingId);
    bool DeleteShortcut(string id);
    bool MoveShortcut(string id, int delta);
    (bool ok, string? error) SetAutoStart(bool enabled);
    void ResetAllSettings();
    void ToggleFullscreen();
    void OpenDataFolder();
    void ExitApp();
    void RequestCloseSettings();
}
