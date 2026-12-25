namespace Xeno.Dockzi.NotesAddin;

using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

public sealed class NoteWindow : Window
{
  private readonly Func<bool> _confirmDelete;
  private readonly Action _delete;
  private readonly TextBox _editor;
  private readonly FlowDocumentScrollViewer _preview;
  private readonly Func<string, Note> _save;
  private readonly TextBlock _title;

  private readonly Dictionary<string, string> _metadata;
  private bool _settingsChanged;
  private bool _discardOnClose;
  private bool _hasSaved;
  private string _savedText;

  /// <summary>
  /// Initializes a new note window with editing, saving, preview, and optional deletion support.
  /// </summary>
  /// <remarks>If not provided, deletion confirmation uses a default warning dialog. When closing with unsaved
  /// changes, the window prompts to discard changes if saving fails.</remarks>
  /// <param name="note">The note to display and edit, including initial text and saved state.</param>
  /// <param name="save">A callback that persists note text and returns the saved note.</param>
  /// <param name="edit">true to open in edit mode with focus in the editor; false to open in preview mode.</param>
  /// <param name="delete">An optional callback that deletes the note.</param>
  /// <param name="confirmDelete">An optional callback that determines whether note deletion is confirmed.</param>
  public NoteWindow(
    Note note,
    Func<string, Note> save,
    bool edit = false,
    Action delete = null,
    Func<bool> confirmDelete = null)
  {
    _metadata = new Dictionary<string, string>(note.Metadata, StringComparer.OrdinalIgnoreCase);
    Topmost = _metadata.TryGetValue("Pinned", out var pinned) && bool.TryParse(pinned, out var isPinned) && isPinned;
    _save = save;
    _delete = delete;

    _confirmDelete = confirmDelete ?? (
      () => MessageBox.Show(
        this,
        "Are you sure you want to delete note?",
        "Delete note",
        MessageBoxButton.YesNo,
        MessageBoxImage.Warning,
        MessageBoxResult.No) == MessageBoxResult.Yes);

    _savedText = note.Text;
    _hasSaved = note.SavedUtc != default;

    Width = 360;
    Height = 380;
    MinWidth = 240;
    MinHeight = 180;

    // Ensure we're using the NoteIcon.ico
    Icon = BitmapFrame.Create(new Uri("pack://application:,,,/NotesAddin;component/Resources/NoteIcon.ico", UriKind.Absolute));
    NoteTaskbarIdentity.Attach(this);

    WindowStartupLocation = WindowStartupLocation.CenterScreen;
    WindowStyle = WindowStyle.None;
    ResizeMode = ResizeMode.CanResizeWithGrip;

    Background = new SolidColorBrush(Color.FromRgb(255, 246, 174));
    Foreground = new SolidColorBrush(Color.FromRgb(62, 53, 28));

    WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0) });

    var layout = new Grid();
    layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
    layout.RowDefinitions.Add(new RowDefinition());

    var selectedColor = NoteColors.Find(_metadata.TryGetValue("NoteColor", out var colorName) ? colorName : "Yellow");
    Background = new SolidColorBrush(selectedColor.PaperColor);
    var header = new Grid { Background = new SolidColorBrush(selectedColor.HeaderColor) };
    header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
    header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
    header.ColumnDefinitions.Add(new ColumnDefinition());
    header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });

    header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });

    var saveButton = new Button
    {
      Content = "\uE74E",
      FontFamily = new FontFamily("Segoe MDL2 Assets"),
      FontSize = 14,
      Background = Brushes.Transparent,
      BorderThickness = new Thickness(0),
      ToolTip = "Save (Ctrl+S)",
    };

    System.Windows.Automation.AutomationProperties.SetName(saveButton, "Save note");

    saveButton.Click += (_, _) => SaveNote();

    var pinGlyph = new System.Windows.Shapes.Path
    {
      Data = Geometry.Parse("M 6,2 L 14,2 L 13,7 L 16,10 L 16,12 L 4,12 L 4,10 L 7,7 Z M 10,12 L 10,19"),
      Stroke = Foreground,
      Fill = Topmost ? Foreground : Brushes.Transparent,
      StrokeThickness = 1.5,
      Width = 18,
      Height = 20,
      Stretch = Stretch.Uniform,
    };
    var pinButton = new System.Windows.Controls.Primitives.ToggleButton
    {
      Content = pinGlyph,
      IsChecked = Topmost,
      Background = Brushes.Transparent,
      BorderThickness = new Thickness(0),
      ToolTip = "Keep note on top",
    };
    System.Windows.Automation.AutomationProperties.SetName(pinButton, "Pin note on top");
    Grid.SetColumn(pinButton, 1);
    pinButton.Checked += (_, _) => SetPinned(true);
    pinButton.Unchecked += (_, _) => SetPinned(false);
    header.Children.Add(pinButton);

    void SetPinned(bool pinned)
    {
      Topmost = pinned;
      pinGlyph.Fill = pinned ? Foreground : Brushes.Transparent;
      _metadata["Pinned"] = pinned.ToString();
      _settingsChanged = true;
      UpdateTitle();
    }

    var moreButton = new Button
    {
      Content = "\uE712",
      FontFamily = new FontFamily("Segoe MDL2 Assets"),
      FontSize = 14,
      Background = Brushes.Transparent,
      BorderThickness = new Thickness(0),
      ToolTip = "Note options",
    };

    var deleteItem = new MenuItem
    {
      Header = "Delete",
      Icon = new TextBlock { Text = "\uE74D", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14 },
      IsEnabled = delete != null,
    };

    deleteItem.Click += (_, _) => DeleteNote();

    var menu = new ContextMenu { PlacementTarget = moreButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
    var colorsMenu = new MenuItem { Header = "Colors" };
    foreach (var color in NoteColors.All)
    {
      var sample = new System.Windows.Shapes.Rectangle
      {
        Width = 16,
        Height = 16,
        Fill = new SolidColorBrush(color.HeaderColor),
        Stroke = Brushes.DimGray,
        StrokeThickness = 0.5,
        Margin = new Thickness(0, 0, 8, 0),
      };
      var label = new StackPanel { Orientation = Orientation.Horizontal };
      label.Children.Add(sample);
      label.Children.Add(new TextBlock { Text = color.Name, VerticalAlignment = VerticalAlignment.Center });
      var item = new MenuItem { Header = label, Tag = color.Name, IsCheckable = true, IsChecked = color == selectedColor };
      System.Windows.Automation.AutomationProperties.SetName(item, color.Name);
      item.Click += (_, _) =>
      {
        Background = new SolidColorBrush(color.PaperColor);
        header.Background = new SolidColorBrush(color.HeaderColor);
        _metadata["NoteColor"] = color.Name;
        _settingsChanged = true;
        foreach (MenuItem choice in colorsMenu.Items)
          choice.IsChecked = Equals(choice.Tag, color.Name);
        UpdateTitle();
      };
      colorsMenu.Items.Add(item);
    }

    menu.Items.Add(colorsMenu);
    menu.Items.Add(new Separator());
    menu.Items.Add(deleteItem);

    moreButton.ContextMenu = menu;
    System.Windows.Automation.AutomationProperties.SetName(moreButton, "Note options");
    Grid.SetColumn(moreButton, 3);

    moreButton.Click += (_, _) => menu.IsOpen = true;
    Closed += (_, _) => menu.IsOpen = false;

    _title = new TextBlock
    {
      VerticalAlignment = VerticalAlignment.Center,
      TextAlignment = TextAlignment.Center,
      TextTrimming = TextTrimming.CharacterEllipsis,
      FontWeight = FontWeights.SemiBold,
    };

    _title.MouseLeftButtonDown += (_, e) =>
    {
      if (e.ButtonState == MouseButtonState.Pressed)
        DragMove();
    };

    Grid.SetColumn(_title, 2);
    var closeButton = new Button
    {
      Content = "×",
      FontSize = 22,
      Background = Brushes.Transparent,
      BorderThickness = new Thickness(0),
      ToolTip = "Close note",
    };

    System.Windows.Automation.AutomationProperties.SetName(closeButton, "Close note");

    Grid.SetColumn(closeButton, 4);

    closeButton.Click += (_, _) => Close();

    header.Children.Add(saveButton);
    header.Children.Add(moreButton);
    header.Children.Add(_title);
    header.Children.Add(closeButton);

    layout.Children.Add(header);

    _editor = new TextBox
    {
      Text = note.Text,
      AcceptsReturn = true,
      AcceptsTab = false,
      TextWrapping = TextWrapping.Wrap,
      VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
      FontFamily = new FontFamily("Consolas"),
      FontSize = 14,
      Background = Brushes.Transparent,
      BorderThickness = new Thickness(0),
      Padding = new Thickness(20, 16, 20, 20),
    };

    NoteEditorBehavior.Attach(_editor);
    _editor.TextChanged += (_, _) => UpdateTitle();
    _preview = new FlowDocumentScrollViewer
    {
      IsToolBarVisible = false,
      VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
      Background = Brushes.Transparent,
      Focusable = true,
    };

    _preview.PreviewMouseLeftButtonDown += (_, e) =>
    {
      // Interactive preview controls handle their own clicks; the note body opens the editor.
      if (e.OriginalSource is DependencyObject source && FindPreviewControl(source))
        return;

      BeginEdit();
      e.Handled = true;
    };

    Grid.SetRow(_editor, 1);
    Grid.SetRow(_preview, 1);
    layout.Children.Add(_preview);
    layout.Children.Add(_editor);
    Content = layout;

    PreviewKeyDown += (_, e) =>
    {
      if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
      {
        SaveNote();
        e.Handled = true;
      }
      else if (e.Key == Key.F2 && _preview.Visibility == Visibility.Visible)
      {
        BeginEdit();
        e.Handled = true;
      }
      else if (e.Key == Key.Escape)
      {
        e.Handled = true;
        if (e.IsRepeat)
          return;

        if (IsEditing)
        {
          _editor.Text = _savedText;
          _editor.IsUndoEnabled = false;
          _editor.IsUndoEnabled = true;

          UpdateTitle();
          ShowPreview();
        }
        else
        {
          // Escape dismisses a new, discarded draft without creating a saved note.
          _discardOnClose = true;
          Close();
        }
      }
    };

    Closing += (_, e) =>
    {
      if (!_discardOnClose && (_editor.Text != _savedText || !_hasSaved || _settingsChanged) && !SaveNote())
      {
        e.Cancel = MessageBox.Show(this, "The note could not be saved. Close and discard these changes?", "Unsaved note", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes;
      }
    };

    UpdateTitle();

    if (edit)
    {
      _preview.Visibility = Visibility.Collapsed;
      Loaded += (_, _) =>
      {
        _editor.Focus();
        _editor.CaretIndex = _editor.Text.Length;
      };
    }
    else
    {
      ShowPreview();
    }
  }

  public IReadOnlyDictionary<string, string> Metadata => _metadata;

  public bool IsEditing => _editor.Visibility == Visibility.Visible;

  public string NoteText
  {
    get => _editor.Text;
    set => _editor.Text = value;
  }

  public string SavedTitle => Note.GetTitle(_savedText);

  public void BeginEdit()
  {
    _preview.Visibility = Visibility.Collapsed;
    _editor.Visibility = Visibility.Visible;
    _editor.Focus();
  }

  public void CloseWithoutSaving()
  {
    _discardOnClose = true;
    Close();
  }

  public bool DeleteNote()
  {
    if (_delete == null || !_confirmDelete()) return false;
    try
    {
      _delete();
      if (IsVisible)
        CloseWithoutSaving();

      return true;
    }
    catch (Exception ex)
    when (ex is IOException || ex is UnauthorizedAccessException)
    {
      MessageBox.Show(this, ex.Message, "Unable to delete note", MessageBoxButton.OK, MessageBoxImage.Error);
      return false;
    }
  }

  public bool SaveNote() => PersistNote(refreshPreview: true);

  private bool PersistNote(bool refreshPreview)
  {
    try
    {
      var saved = _save(_editor.Text);
      _savedText = saved.Text;
      _hasSaved = true;
      _settingsChanged = false;

      UpdateTitle();

      if (refreshPreview)
        ShowPreview();
      return true;
    }
    catch (Exception ex)
    when (ex is IOException || ex is UnauthorizedAccessException)
    {
      MessageBox.Show(this, ex.Message, "Unable to save note", MessageBoxButton.OK, MessageBoxImage.Error);
      return false;
    }
  }

  private static bool FindPreviewControl(DependencyObject source)
  {
    while (source != null)
    {
      if (source is System.Windows.Controls.Primitives.ScrollBar or System.Windows.Controls.Primitives.ButtonBase)
        return true;

      source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
    }

    return false;
  }

  private void ShowPreview()
  {
    string previewText = _editor.Text;
    _preview.Document = MarkdownPreview.Render(previewText, (position, completed) =>
    {
      // Source positions remain stable because only the character inside [ ] is replaced.
      if (IsEditing ||
          _editor.Text != previewText ||
          position < 1 ||
          position + 1 >= previewText.Length ||
          previewText[position - 1] != '[' ||
          previewText[position + 1] != ']')
      {
        return false;
      }

      string original = _editor.Text;
      _editor.Select(position, 1);
      _editor.SelectedText = completed ? "x" : " ";

      if (!PersistNote(refreshPreview: false))
      {
        _editor.Text = original;
        UpdateTitle();
        return false;
      }

      previewText = _editor.Text;
      return true;
    });

    _editor.Visibility = Visibility.Collapsed;
    _preview.Visibility = Visibility.Visible;
    _preview.Focus();
  }

  private void UpdateTitle()
  {
    Title = Note.GetTitle(_editor.Text);
    _title.Text = Title + (_editor.Text != _savedText || !_hasSaved || _settingsChanged ? " *" : string.Empty);
  }
}
