namespace Xeno.Dockzi.SidebarAddin.Managers;

using System;
using Xeno.Dockzi.Services;
using Xeno.Dockzi.SidebarAddin.Domain;
using Xeno.Dockzi.SidebarAddin.Services;

public sealed class SidebarManager : IDisposable
{
  private readonly ISettingsService _settings;
  private readonly ISidebarWindowFactory _windows;

  private bool _disposed;
  private ISidebarWindow _window;

  public SidebarManager(ISettingsService settings, ISidebarWindowFactory windows)
  {
    _settings = settings;
    _windows = windows;
  }

  public string SettingBackground => _settings.GetString(Constants.AddinId, Constants.KeyBackground, string.Empty);

  public int SettingOpacity => _settings.GetInt(Constants.AddinId, Constants.KeyOpacity, 90);

  public ScreenArea SettingScreenArea => (ScreenArea)_settings.GetInt(Constants.AddinId, Constants.KeyScreenArea, (int)ScreenArea.Left);

  public int SettingScreenNumber => _settings.GetInt(Constants.AddinId, Constants.KeyScreenNumber, 1);

  public ScreenOrientation SettingScreenOrientation => (ScreenOrientation)_settings.GetInt(Constants.AddinId, Constants.KeyScreenOrientation, (int)ScreenOrientation.Vertical);

  public bool SettingsShowSidebar => _settings.GetBool(Constants.AddinId, Constants.KeyShowSidebars, true);

  public string SettingTintColor => _settings.GetString(Constants.AddinId, Constants.KeyTintColor, string.Empty);

  public void ApplySettings()
  {
    if (_window == null)
      return;
    _window.ApplySettings(SidebarAppearance.Load(_settings));
  }

  public void CloseSidebars()
  {
    var window = _window;
    _window = null;

    if (window == null)
      return;

    window.Closed -= OnClosed;
    window.Close();
  }

  public void Dispose()
  {
    if (_disposed)
      return;

    _disposed = true;
    CloseSidebars();
  }

  public void PreviewSettings(SidebarAppearance appearance) => _window?.ApplySettings(appearance);

  public void ShowSidebars()
  {
    ObjectDisposedException.ThrowIf(_disposed, this);

    if (_window != null)
      return;

    _window = _windows.Create();
    _window.Closed += OnClosed;
    _window.Show();
  }

  private void OnClosed(object sender, EventArgs args)
  {
    if (sender is ISidebarWindow window)
      window.Closed -= OnClosed;

    if (ReferenceEquals(sender, _window))
      _window = null;
  }
}
