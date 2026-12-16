namespace Xeno.Dockzi.SidebarAddin.Domain;

using Xeno.Dockzi.Services;
using DockScreenArea = Xeno.Dockzi.SidebarAddin.Domain.ScreenArea;

public sealed record SidebarAppearance(DockScreenArea ScreenArea, int ScreenNumber, int Opacity, bool OnTop, bool AutoHide)
{
  public static SidebarAppearance Load(ISettingsService settings) => new(
    (DockScreenArea)settings.GetInt(Constants.AddinId, Constants.KeyScreenArea, (int)DockScreenArea.Left),
    settings.GetInt(Constants.AddinId, Constants.KeyScreenNumber, 1),
    settings.GetInt(Constants.AddinId, Constants.KeyOpacity, 90),
    settings.GetBool(Constants.AddinId, "OnTop", true),
    settings.GetBool(Constants.AddinId, "AutoHide", true));
}
