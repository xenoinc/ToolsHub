/* Copyright Xeno Innovations, Inc. 2019
 * Date:    2019-4-9
 * Author:  Damian Suess
 * File:    PreferencesPage.cs
 * Description:
 *  Sidebar preferences page
 */

using System;
using System.ComponentModel;
using System.Windows.Forms;
using Xeno.Dockzi.ExtensionModel;
using Xeno.Dockzi.Services;
using Xeno.Dockzi.SidebarAddin.Domain;
using Xeno.Dockzi.SidebarAddin.Managers;
using Xeno.Dockzi.SidebarAddin.ViewModels;
using ScreenOrientation = Xeno.Dockzi.SidebarAddin.Domain.ScreenOrientation;

namespace Xeno.Dockzi.SidebarAddin.Views;

/// <summary>Preferences Page.</summary>
public partial class PreferencesPage : Form, IPreferencePageActions
{
  private readonly SidebarManager _manager;
  private readonly ISettingsService _settings;
  private bool _previewed;

  public PreferencesPage(SidebarManager manager, ISettingsService settings, ToolbarViewModel launchers)
  {
    _manager = manager;
    _settings = settings;
    _launchers = launchers;

    InitializeComponent();
    InitializeShortcutTabs();

    Text = "Sidebar";
    ComboScreenArea.Enabled = true;
    ComboScreenArea.Items[(int)ScreenArea.None] = "Left (default)";
    UpDownScreenNumber.Enabled = true;
    UpDownScreenNumber.Maximum = Math.Max(1, Screen.AllScreens.Length);
    ChkShowOnStart.Enabled = true;
    ChkOnTop.Enabled = true;
    ChkAutoHide.Enabled = true;

    OnLoadSettings();

    ComboScreenArea.SelectedIndexChanged += (sender, args) =>
    {
      ComboScreenOrientation.SelectedIndex = (int)SelectedScreenOrientation;
      MarkModified(sender, args);
    };

    ComboScreenOrientation.SelectedIndexChanged += MarkModified;
    UpDownScreenNumber.ValueChanged += MarkModified;
    OpacitySlider.ValueChanged += MarkModified;
    ChkShowOnStart.CheckedChanged += MarkModified;
    ChkOnTop.CheckedChanged += MarkModified;
    ChkAutoHide.CheckedChanged += MarkModified;

    Disposed += (_, _) =>
    {
      if (_previewed)
        _manager.ApplySettings();
    };

    IsModified = false;
  }

  [Browsable(false)]
  [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
  public bool IsModified { get; set; }

  private ScreenOrientation SelectedScreenOrientation =>
    (ScreenArea)ComboScreenArea.SelectedIndex is ScreenArea.Top or ScreenArea.Bottom
      ? ScreenOrientation.Horizontal
      : ScreenOrientation.Vertical;

  public bool OnSave()
  {
    _settings.SetValue(Constants.AddinId, Constants.KeyOpacity, OpacitySlider.Value);
    _settings.SetValue(Constants.AddinId, Constants.KeyScreenArea, ComboScreenArea.SelectedIndex);
    _settings.SetValue(Constants.AddinId, Constants.KeyScreenOrientation, (int)SelectedScreenOrientation);
    _settings.SetValue(Constants.AddinId, Constants.KeyScreenNumber, (int)UpDownScreenNumber.Value);
    _settings.SetValue(Constants.AddinId, Constants.KeyShowSidebars, ChkShowOnStart.Checked);
    _settings.SetValue(Constants.AddinId, "OnTop", ChkOnTop.Checked);
    _settings.SetValue(Constants.AddinId, "AutoHide", ChkAutoHide.Checked);
    _manager.ApplySettings();
    IsModified = false;

    return true;
  }

  private void MarkModified(object sender, EventArgs args)
  {
    IsModified = true;
    _previewed = true;
    _manager.PreviewSettings(new SidebarAppearance(
      (ScreenArea)ComboScreenArea.SelectedIndex,
      (int)UpDownScreenNumber.Value,
      OpacitySlider.Value,
      ChkOnTop.Checked,
      ChkAutoHide.Checked));
  }

  private void OnLoadSettings()
  {
    ComboScreenArea.SelectedIndex = Math.Clamp((int)_manager.SettingScreenArea, (int)ScreenArea.None, (int)ScreenArea.Bottom);
    ComboScreenOrientation.SelectedIndex = (int)SelectedScreenOrientation;
    UpDownScreenNumber.Value = Math.Clamp(_manager.SettingScreenNumber, UpDownScreenNumber.Minimum, UpDownScreenNumber.Maximum);
    OpacitySlider.Value = Math.Clamp(_manager.SettingOpacity, OpacitySlider.Minimum, OpacitySlider.Maximum);
    ChkAutoHide.Checked = _settings.GetBool(Constants.AddinId, "AutoHide", true);
    ChkOnTop.Checked = _settings.GetBool(Constants.AddinId, "OnTop", true);
    ChkShowOnStart.Checked = _manager.SettingsShowSidebar;
  }

  private void PreferencesPage_Load(object sender, EventArgs e)
  {
  }
}
