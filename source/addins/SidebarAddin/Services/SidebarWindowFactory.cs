namespace Xeno.Dockzi.SidebarAddin.Services;

using System;
using Xeno.Dockzi.Services;
using Xeno.Dockzi.SidebarAddin.Domain;
using Xeno.Dockzi.SidebarAddin.ViewModels;
using Xeno.Dockzi.SidebarAddin.Views;

public sealed class SidebarWindowFactory : ISidebarWindowFactory
{
  private readonly IPreferencesDialogService _preferences;
  private readonly ISettingsService _settings;
  private readonly ToolbarViewModel _model;

  public SidebarWindowFactory(ToolbarViewModel model, ISettingsService settings, IPreferencesDialogService preferences)
  {
    _model = model;
    _settings = settings;
    _preferences = preferences;
  }

  public ISidebarWindow Create()
  {
    _model.ApplyAppearance(SidebarAppearance.Load(_settings));
    return new SidebarWindow(new ToolbarView(_model, _preferences));
  }

  private sealed class SidebarWindow : ISidebarWindow
  {
    private readonly ToolbarView _view;

    public SidebarWindow(ToolbarView view)
    {
      _view = view;
      _view.Closed += OnClosed;
    }

    public event EventHandler Closed;

    public void ApplySettings(SidebarAppearance appearance) => _view.ApplySettings(appearance);

    public void Close() => _view.Close();

    public void Show() => _view.Show();

    private void OnClosed(object sender, EventArgs args)
    {
      _view.Closed -= OnClosed;
      Closed?.Invoke(this, args);
    }
  }
}
