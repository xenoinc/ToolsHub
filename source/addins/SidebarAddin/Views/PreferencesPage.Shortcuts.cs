namespace Xeno.Dockzi.SidebarAddin.Views;

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using Xeno.Dockzi.SidebarAddin.ViewModels;

/// <summary>Shortcuts Add-in Preference Page.</summary>
public partial class PreferencesPage
{
  private readonly List<Bitmap> _shortcutBitmaps = new();
  private ToolbarViewModel _launchers;
  private bool _loadingShortcuts;
  private string _selectedShortcutId;
  private Button _shortcutBrowse;
  private TextBox _shortcutCommand;
  private ImageList _shortcutImages;
  private ListView _shortcutList;
  private TextBox _shortcutName;
  private PictureBox _shortcutPreview;
  private bool _shortcutRefreshQueued;
  private Button _shortcutSave;
  private Label _shortcutStatus;

  private static Bitmap CreateShortcutBitmap(LauncherIcon icon, int size)
  {
    if (icon.Image is not BitmapSource source)
    {
      using var fallback = SystemIcons.Application.ToBitmap();
      return new Bitmap(fallback, new Size(size, size));
    }

    var encoder = new PngBitmapEncoder();
    encoder.Frames.Add(BitmapFrame.Create(source));
    using var stream = new MemoryStream();
    encoder.Save(stream);
    stream.Position = 0;
    using var bitmap = new Bitmap(stream);
    return new Bitmap(bitmap, new Size(size, size));
  }

  private void BrowseShortcut(object sender, EventArgs args)
  {
    using var picker = new OpenFileDialog
    {
      Title = "Choose shortcut command",
      Filter = "Applications and shortcuts|*.exe;*.lnk;*.url;*.bat;*.cmd|All files|*.*",
      CheckFileExists = true,
      DereferenceLinks = false,
    };

    if (picker.ShowDialog(this) == DialogResult.OK)
      _shortcutCommand.Text = picker.FileName;
  }

  private void InitializeShortcutTabs()
  {
    components ??= new System.ComponentModel.Container();
    var tabs = new TabControl { Name = "SidebarTabs", Dock = DockStyle.Fill };
    var general = new TabPage("General") { AutoScroll = true, Padding = new Padding(3) };
    var shortcuts = new TabPage("Shortcuts") { Padding = new Padding(6) };

    general.Controls.Add(flowLayoutPanel1);
    tabs.TabPages.AddRange(new[] { general, shortcuts });
    Controls.Add(tabs);

    var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
    layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
    layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
    layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
    shortcuts.Controls.Add(layout);

    _shortcutImages = new ImageList(components) { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };

    _shortcutList = new ListView
    {
      Name = "ShortcutList",
      Dock = DockStyle.Fill,
      View = View.Details,
      FullRowSelect = true,
      GridLines = true,
      HideSelection = false,
      MultiSelect = false,
      SmallImageList = _shortcutImages,
      ShowItemToolTips = true,
      MinimumSize = new Size(0, 90),
    };

    _shortcutList.Columns.Add("Icon", 44);
    _shortcutList.Columns.Add("Name", 120);
    _shortcutList.Columns.Add("Cmd", 220);
    _shortcutList.SelectedIndexChanged += OnShortcutSelected;
    _shortcutList.SizeChanged += (_, _) => ResizeShortcutColumns();
    layout.Controls.Add(_shortcutList, 0, 0);

    var editor = new TableLayoutPanel
    {
      Name = "ShortcutEditor",
      Dock = DockStyle.Fill,
      AutoSize = true,
      ColumnCount = 3,
      RowCount = 5,
      Padding = new Padding(0, 6, 0, 0),
      Margin = Padding.Empty,
    };

    editor.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
    editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
    editor.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

    for (int row = 0; row < 5; row++)
      editor.RowStyles.Add(new RowStyle(SizeType.AutoSize));

    _shortcutPreview = new PictureBox { Name = "ShortcutIcon", Size = new Size(32, 32), SizeMode = PictureBoxSizeMode.Zoom };
    _shortcutName = new TextBox { Name = "ShortcutName", Dock = DockStyle.Fill };
    _shortcutCommand = new TextBox { Name = "ShortcutCommand", Dock = DockStyle.Fill };
    _shortcutBrowse = new Button { Name = "BrowseShortcut", Text = "...", AutoSize = true, MinimumSize = new Size(32, 0) };
    _shortcutBrowse.Click += BrowseShortcut;
    _shortcutSave = new Button { Name = "SaveShortcut", Text = "Save", AutoSize = true, Anchor = AnchorStyles.Right };
    _shortcutSave.Click += SaveShortcut;
    _shortcutStatus = new Label { Name = "ShortcutStatus", AutoSize = true, Dock = DockStyle.Fill };

    editor.Controls.Add(new Label { Text = "Icon", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
    editor.Controls.Add(_shortcutPreview, 1, 0);
    editor.Controls.Add(new Label { Text = "Name", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
    editor.Controls.Add(_shortcutName, 1, 1);
    editor.SetColumnSpan(_shortcutName, 2);
    editor.Controls.Add(new Label { Text = "Command", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
    editor.Controls.Add(_shortcutCommand, 1, 2);
    editor.Controls.Add(_shortcutBrowse, 2, 2);
    editor.Controls.Add(_shortcutSave, 1, 3);
    editor.SetColumnSpan(_shortcutSave, 2);
    editor.Controls.Add(_shortcutStatus, 0, 4);
    editor.SetColumnSpan(_shortcutStatus, 3);
    layout.Controls.Add(editor, 0, 1);

    ((INotifyCollectionChanged)_launchers.Items).CollectionChanged += OnShortcutsChanged;
    HandleCreated += (_, _) => ReloadShortcuts();

    Disposed += (_, _) =>
    {
      ((INotifyCollectionChanged)_launchers.Items).CollectionChanged -= OnShortcutsChanged;
      _shortcutPreview.Image?.Dispose();
      foreach (var bitmap in _shortcutBitmaps)
        bitmap.Dispose();
    };

    ReloadShortcuts();
  }

  private void OnShortcutsChanged(object sender, NotifyCollectionChangedEventArgs args)
  {
    if (!IsHandleCreated || IsDisposed || _shortcutRefreshQueued)
      return;

    // A save replaces the observable collection in several steps; refresh after it completes.
    _shortcutRefreshQueued = true;
    BeginInvoke(new Action(() =>
    {
      _shortcutRefreshQueued = false;
      if (!IsDisposed)
        ReloadShortcuts();
    }));
  }

  private void OnShortcutSelected(object sender, EventArgs args)
  {
    if (_loadingShortcuts)
      return;

    _selectedShortcutId = _shortcutList.SelectedItems.Count == 0 ? null : _shortcutList.SelectedItems[0].Tag as string;

    var selected = _launchers.Items.FirstOrDefault(icon => icon.Item.Id == _selectedShortcutId);

    _shortcutName.Enabled = _shortcutCommand.Enabled = _shortcutBrowse.Enabled = _shortcutSave.Enabled = selected != null;
    _shortcutName.Text = selected?.Title ?? string.Empty;
    _shortcutCommand.Text = selected?.Item.Target ?? string.Empty;

    var previous = _shortcutPreview.Image;

    _shortcutPreview.Image = selected == null ? null : CreateShortcutBitmap(selected, 32);

    previous?.Dispose();
    _shortcutStatus.Text = selected == null ? "No shortcuts are docked. Drop an app onto the sidebar to add one." : string.Empty;
  }

  private void ReloadShortcuts()
  {
    _loadingShortcuts = true;
    _shortcutList.BeginUpdate();
    try
    {
      _shortcutList.Items.Clear();
      _shortcutImages.Images.Clear();
      foreach (var bitmap in _shortcutBitmaps)
        bitmap.Dispose();
      _shortcutBitmaps.Clear();

      foreach (var icon in _launchers.Items)
      {
        var bitmap = CreateShortcutBitmap(icon, 16);
        _shortcutBitmaps.Add(bitmap);
        _shortcutImages.Images.Add(bitmap);

        var row = new ListViewItem(string.Empty, _shortcutImages.Images.Count - 1) { Tag = icon.Item.Id, ToolTipText = icon.Item.Target };
        row.SubItems.Add(icon.Title);
        row.SubItems.Add(icon.Item.Target);
        _shortcutList.Items.Add(row);

        if (icon.Item.Id == _selectedShortcutId)
          row.Selected = true;
      }

      if (_shortcutList.SelectedItems.Count == 0 && _shortcutList.Items.Count > 0)
        _shortcutList.Items[0].Selected = true;
    }
    finally
    {
      _shortcutList.EndUpdate();
      _loadingShortcuts = false;
    }

    OnShortcutSelected(this, EventArgs.Empty);
    ResizeShortcutColumns();
  }

  private void ResizeShortcutColumns()
  {
    int available = Math.Max(0, _shortcutList.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4);
    int iconWidth = _shortcutImages.ImageSize.Width + 28;
    int nameWidth = Math.Max(0, (available - iconWidth) / 3);
    _shortcutList.Columns[0].Width = iconWidth;
    _shortcutList.Columns[1].Width = nameWidth;
    _shortcutList.Columns[2].Width = Math.Max(0, available - iconWidth - nameWidth);
  }

  private void SaveShortcut(object sender, EventArgs args)
  {
    if (!_launchers.Update(_selectedShortcutId, _shortcutName.Text, _shortcutCommand.Text))
    {
      _shortcutStatus.Text = _launchers.Error;
      return;
    }

    ReloadShortcuts();
    _shortcutStatus.Text = "Shortcut saved.";
  }
}
