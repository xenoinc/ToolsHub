namespace Xeno.Dockzi.SidebarAddin.Domain;

using System;
using System.Windows;

public static class DockLayout
{
  /// <summary>Centers a dock on a monitor edge, bounded by its working area (in pixels).</summary>
  public static Rect Calculate(Rect workArea, ScreenArea screenArea, double width, double height)
  {
    width = Math.Min(Math.Max(1, width), workArea.Width);
    height = Math.Min(Math.Max(1, height), workArea.Height);
    double left = workArea.Left + ((workArea.Width - width) / 2);
    double top = workArea.Top + ((workArea.Height - height) / 2);
    switch (screenArea)
    {
      case ScreenArea.Right:
        left = workArea.Right - width;
        break;

      case ScreenArea.Top:
        top = workArea.Top;
        break;

      case ScreenArea.Bottom:
        top = workArea.Bottom - height;
        break;

      default:
        left = workArea.Left;
        break;
    }

    return new Rect(left, top, width, height);
  }
}
