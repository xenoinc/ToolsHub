namespace Xeno.Dockzi.Tests.SystemTests.Notes;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Xeno.Dockzi.NotesAddin;

[TestClass]
[DoNotParallelize]
[OSCondition(OperatingSystems.Windows)]
public class NoteTaskListTests
{
  [TestMethod]
  public void CheckboxClicksStayInPreviewAndSaveOnlyTheirMarkerWithMetadata()
  {
    RunSta(() =>
    {
      string directory = Path.Combine(Path.GetTempPath(), "DockziTasks-" + Guid.NewGuid().ToString("N"));
      var store = new NoteStore(directory);
      var id = Guid.NewGuid();
      string original = "# Tasks \U0001F4DD\r\n\r\n* [ ] Same **title**\r\n* [X] Same **title**\r\n  * [ ] Nested\r\n";
      var metadata = new Dictionary<string, string> { ["Pinned"] = "False", ["NoteColor"] = "Blue", ["Custom"] = "Keep me" };
      var note = store.Save(id, original, metadata);
      int saves = 0;
      NoteWindow window = null;

      window = new NoteWindow(note, text =>
      {
        saves++;
        return store.Save(id, text, window.Metadata);
      });

      window.Show();

      try
      {
        var preview = ((Grid)window.Content).Children.OfType<FlowDocumentScrollViewer>().Single();
        var document = preview.Document;
        var boxes = Descendants<CheckBox>(document).ToArray();

        Assert.HasCount(3, boxes);

        boxes[1].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
        {
          RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent,
        });

        Assert.IsFalse(window.IsEditing);

        Click(boxes[1]);
        string expected = original.Replace("[X]", "[ ]", StringComparison.Ordinal);
        Assert.AreEqual(expected, store.Load(id).Text);
        Assert.AreEqual(expected, window.NoteText);
        Assert.AreSame(document, preview.Document);
        Assert.IsFalse(window.IsEditing);

        Click(boxes[2]);
        expected = expected.Replace("  * [ ] Nested", "  * [x] Nested", StringComparison.Ordinal);
        Assert.AreEqual(expected, store.Load(id).Text);

        Click(boxes[2]);
        Assert.AreEqual(original.Replace("[X]", "[ ]", StringComparison.Ordinal), store.Load(id).Text);
        Assert.AreEqual("Keep me", store.Load(id).Metadata["Custom"]);
        Assert.AreEqual("Blue", store.Load(id).Metadata["NoteColor"]);
        Assert.AreEqual(3, saves);
        Assert.IsTrue(boxes.All(box => box.IsEnabled && box.IsVisible));

        var peer = new ToggleButtonAutomationPeer(boxes[0]);
        ((IToggleProvider)peer.GetPattern(PatternInterface.Toggle)).Toggle();
        Assert.AreEqual(4, saves);
        Assert.Contains("* [x] Same", store.Load(id).Text);

        window.BeginEdit();
        Assert.AreEqual(store.Load(id).Text, window.NoteText);

        window.NoteText += "Unsaved edit";
        string unsaved = window.NoteText;
        Click(boxes[0]);
        Assert.AreEqual(unsaved, window.NoteText);
        Assert.AreEqual(4, saves);
      }
      finally
      {
        window.CloseWithoutSaving();
        if (Directory.Exists(directory))
          Directory.Delete(directory, recursive: true);
      }
    });
  }

  [TestMethod]
  [DataRow("[ ] Ordinary text")]
  [DataRow("* Text [x] in the middle")]
  [DataRow("* [x]missing whitespace")]
  [DataRow("* [yes] invalid")]
  [DataRow("* ` [x] code `")]
  [DataRow("```markdown\n* [ ] Code\n```")]
  [DataRow("* \\[ ] Escaped")]
  [DataRow("* First paragraph\n\n  [x] Later paragraph")]
  [DataRow("* First line\n  [x] Later line")]
  public void PreviewLeavesNonTaskMarkersLiteral(string text)
  {
    RunSta(() =>
    {
      var document = MarkdownPreview.Render(text, (_, _) => true);
      Assert.IsEmpty(Descendants<CheckBox>(document));
      Assert.Contains("[", new TextRange(document.ContentStart, document.ContentEnd).Text);
    });
  }

  [TestMethod]
  [DataRow("* [ ] First\n* [x] Second\n* [X] Third", 3)]
  [DataRow("1. [ ] First\n2. [x] Second\n   * [ ] Nested", 3)]
  [DataRow("> * [ ] Quoted\n>   * [x] Nested", 2)]
  [DataRow("*   [ ] Spaces\n* [\t] Tab", 2)]
  public void PreviewRendersGfmTasksAndReportsExactSourcePositions(string text, int count)
  {
    RunSta(() =>
    {
      int sourcePosition = -1;
      bool completed = false;
      var document = MarkdownPreview.Render(text, (position, state) =>
      {
        sourcePosition = position;
        completed = state;
        return true;
      });

      var boxes = Descendants<CheckBox>(document).ToArray();
      Assert.HasCount(count, boxes);

      foreach (var box in boxes)
      {
        bool original = box.IsChecked == true;
        Click(box);

        Assert.AreEqual('[', text[sourcePosition - 1]);
        Assert.AreEqual(']', text[sourcePosition + 1]);
        Assert.AreEqual(original, text[sourcePosition] is 'x' or 'X');
        Assert.AreEqual(!original, completed);
      }
    });
  }

  [TestMethod]
  public void PreviewRevertsRejectedChangesAndDisablesTasksWithoutSaveCallback()
  {
    RunSta(() =>
    {
      var disabled = Descendants<CheckBox>(MarkdownPreview.Render("* [ ] Task")).Single();
      Assert.IsFalse(disabled.IsEnabled);

      var box = Descendants<CheckBox>(MarkdownPreview.Render("* [X] Task", (_, _) => false)).Single();
      Click(box);
      Assert.IsTrue(box.IsChecked);

      Click(box);
      Assert.IsTrue(box.IsChecked);
    });
  }

  private static void Click(CheckBox box)
  {
    box.IsChecked = box.IsChecked != true;
    box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
  }

  private static IEnumerable<T> Descendants<T>(DependencyObject parent)
    where T : DependencyObject
  {
    foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
    {
      if (child is T match)
        yield return match;

      foreach (var descendant in Descendants<T>(child))
        yield return descendant;
    }
  }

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
}
