/* Copyright Xeno Innovations, Inc. 2019
 * Date:    2019-4-6
 * Author:  Damian Suess
 * File:    AddinAssembly.cs
 * Description:
 *  Definition of our Sidebar add-in extension
 */

namespace Xeno.Dockzi.SidebarAddin;

public static class Constants
{
  public static string AddinId => "Sidebar";

  public static string KeyBackground => "BackgroundImage";

  public static string KeyLaunchers => "LauncherItems";

  public static string KeyOpacity => "Opacity";

  /// <summary>Gets the screen side: None, Left, top, bottom, right</summary>
  public static string KeyScreenArea => "ScreenArea";

  /// <summary>Gets the monitor "1" (main)</summary>
  public static string KeyScreenNumber => "ScreenNumber";

  /// <summary>Gets the screen orientation: Vertical, horizontal</summary>
  public static string KeyScreenOrientation => "ScreenOrientation";

  public static string KeyShortcuts => "Shortcuts";

  /// <summary>Gets setting show sidebar(s) when Dockzi starts.</summary>
  public static string KeyShowSidebars => "ShowSidebars";

  public static string KeyTintColor => "TintColor";
}
