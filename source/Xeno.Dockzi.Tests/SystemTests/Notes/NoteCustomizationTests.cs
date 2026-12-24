namespace Xeno.Dockzi.Tests.SystemTests.Notes;

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Xeno.Dockzi.NotesAddin;
using Xeno.Dockzi.Services;

[TestClass]
[DoNotParallelize]
[OSCondition(OperatingSystems.Windows)]
public class NoteCustomizationTests
{
  [TestMethod]
  [DataRow("Yellow", 235, 201, 30)]
  [DataRow("Green", 126, 201, 116)]
  [DataRow("Pink", 239, 157, 208)]
  [DataRow("Purple", 212, 165, 255)]
  [DataRow("Blue", 103, 190, 221)]
  [DataRow("Light Gray", 188, 188, 188)]
  ////[DataRow("Gray", 156, 156, 156)]
  public void ColorMenuUsesSamplePaletteAndPersistsCheckedSelection(string name, int red, int green, int blue)
  {
    RunSta(() => WithStore(store =>
    {
      var note = store.Save(Guid.NewGuid(), "# Color test\n\nSaved body");
      using var provider = new ServiceCollection().AddDockzi().BuildServiceProvider();
      using var manager = new NotesManager(store, provider.GetRequiredService<ISettingsService>(), provider.GetRequiredService<Lite.EventIpc.IEventAggregator>());
      manager.Open(note);
      var window = OpenNote();
      try
      {
        var colors = ColorMenu(window);
        Assert.AreEqual(6, colors.Items.Count);
        Assert.AreEqual("Yellow", colors.Items.OfType<MenuItem>().Single(item => item.IsChecked).Tag);

        var selected = colors.Items.OfType<MenuItem>().Single(item => Equals(item.Tag, name));
        var label = (StackPanel)selected.Header;
        var sample = label.Children.OfType<System.Windows.Shapes.Rectangle>().Single();
        var expected = Color.FromRgb((byte)red, (byte)green, (byte)blue);

        Assert.AreEqual(expected, ((SolidColorBrush)sample.Fill).Color);
        Assert.AreEqual(name, label.Children.OfType<TextBlock>().Single().Text);

        Header(window).Children.OfType<ToggleButton>().Single().IsChecked = true;
        window.BeginEdit();
        window.NoteText = "# Color test\n\nUnsaved body";
        selected.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        Assert.IsTrue(window.IsEditing);
        Assert.AreEqual("# Color test\n\nUnsaved body", window.NoteText);
        Assert.AreEqual(note.Text, store.Load(note.Id).Text);
        Assert.AreEqual(expected, ((SolidColorBrush)Header(window).Background).Color);
        Assert.AreEqual(name, colors.Items.OfType<MenuItem>().Single(item => item.IsChecked).Tag);
        Assert.IsTrue(window.SaveNote());

        var saved = store.Load(note.Id);
        Assert.AreEqual(name, saved.Metadata["NoteColor"]);
        Assert.AreEqual("True", saved.Metadata["Pinned"]);

        window.Close();
        manager.Open(saved);
        window = OpenNote();
        Assert.AreEqual(expected, ((SolidColorBrush)Header(window).Background).Color);
        Assert.AreEqual(name, ColorMenu(window).Items.OfType<MenuItem>().Single(item => item.IsChecked).Tag);
        Assert.IsTrue(window.Topmost);
      }
      finally
      {
        window.CloseWithoutSaving();
      }
    }));
  }

  [TestMethod]
  public void PinTogglesTopmostAndPersistsWithoutChangingNoteText()
  {
    RunSta(() => WithStore(store =>
    {
      var note = store.Save(Guid.NewGuid(), "# Pin test\n\nKeep this content");
      using var provider = new ServiceCollection().AddDockzi().BuildServiceProvider();
      using var manager = new NotesManager(store, provider.GetRequiredService<ISettingsService>(), provider.GetRequiredService<Lite.EventIpc.IEventAggregator>());
      manager.Open(note);
      var window = OpenNote();
      try
      {
        var header = Header(window);
        var pin = header.Children.OfType<ToggleButton>().Single();
        var glyph = (System.Windows.Shapes.Path)pin.Content;
        Assert.IsFalse(window.Topmost);
        Assert.AreEqual(Brushes.Transparent, glyph.Fill);

        pin.IsChecked = true;
        Assert.IsTrue(window.Topmost);
        Assert.AreEqual(window.Foreground, glyph.Fill);
        Assert.AreEqual(1, Grid.GetColumn(pin));
        Assert.IsTrue(window.SaveNote());
        Assert.AreEqual("True", store.Load(note.Id).Metadata["Pinned"]);

        window.Close();
        manager.Open(store.Load(note.Id));
        window = OpenNote();
        Assert.IsTrue(window.Topmost);

        pin = Header(window).Children.OfType<ToggleButton>().Single();
        Assert.AreEqual(true, pin.IsChecked);

        pin.IsChecked = false;
        Assert.IsFalse(window.Topmost);

        window.Close();
        Assert.AreEqual("False", store.Load(note.Id).Metadata["Pinned"]);
        Assert.AreEqual(note.Text, store.Load(note.Id).Text);
      }
      finally
      {
        window.CloseWithoutSaving();
      }
    }));
  }

  [TestMethod]
  public void UnknownLegacyColorFallsBackToYellow()
  {
    RunSta(() => WithStore(store =>
    {
      var note = store.Save(Guid.NewGuid(), "# Legacy color", new System.Collections.Generic.Dictionary<string, string> { ["NoteColor"] = "Unknown" });
      var window = new NoteWindow(note, _ => note);
      try
      {
        Assert.AreEqual("Yellow", ColorMenu(window).Items.OfType<MenuItem>().Single(item => item.IsChecked).Tag);
        Assert.AreEqual(Color.FromRgb(235, 201, 30), ((SolidColorBrush)Header(window).Background).Color);
      }
      finally
      {
        window.CloseWithoutSaving();
      }
    }));
  }

  private static MenuItem ColorMenu(NoteWindow window) => Header(window).Children.OfType<Button>().Single(button => button.ContextMenu != null)
    .ContextMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Colors"));

  private static Grid Header(NoteWindow window) => (Grid)((Grid)window.Content).Children[0];

  private static NoteWindow OpenNote() => PresentationSource.CurrentSources.OfType<System.Windows.Interop.HwndSource>()
    .Select(source => source.RootVisual).OfType<NoteWindow>().Single(window => window.IsVisible);

  private static void RunSta(Action action)
  {
    Exception failure = null;
    var thread = new Thread(() =>
    {
      try
      {
        action();
      }
      catch (Exception ex)
      {
        failure = ex;
      }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    if (failure != null)
      System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
  }

  private static void WithStore(Action<NoteStore> action)
  {
    string root = Path.Combine(Path.GetTempPath(), "DockziCustomizationTests-" + Guid.NewGuid().ToString("N"));
    try
    {
      action(new NoteStore(root));
    }
    finally
    {
      if (Directory.Exists(root))
        Directory.Delete(root, true);
    }
  }
}
