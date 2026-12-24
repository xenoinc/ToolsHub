namespace Xeno.Dockzi.Tests.SystemTests.Notes;

using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Xeno.Dockzi.NotesAddin;

[TestClass]
[DoNotParallelize]
[OSCondition(OperatingSystems.Windows)]
public class NoteFormattingTests
{
  [TestMethod]
  public void FormattingIsDisabledWhenReadOnlyAndIgnoresWhitespaceSelections()
  {
    WithEditor(" \t ", editor =>
    {
      editor.SelectAll();
      Format(editor, Key.B);
      Assert.AreEqual(" \t ", editor.Text);

      editor.IsReadOnly = true;
      Assert.IsFalse(Command(editor, Key.B).CanExecute(null, editor));

      var tilde = editor.InputBindings.OfType<KeyBinding>().Single(binding => binding.Key == Key.Oem3 && binding.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift));
      Assert.AreSame(Command(editor, Key.Oem3), tilde.Command);
    });
  }

  [TestMethod]
  [DataRow(Key.B, "**")]
  [DataRow(Key.I, "_")]
  [DataRow(Key.U, "++")]
  [DataRow(Key.Oem3, "~")]
  public void FormattingKeepsSurroundingWhitespaceOutsideMarkers(Key key, string marker)
  {
    WithEditor("  hello  ", editor =>
    {
      editor.SelectAll();
      Format(editor, key);
      Assert.AreEqual("  " + marker + "hello" + marker + "  ", editor.Text);
      Assert.AreEqual("hello", editor.SelectedText);

      Format(editor, key);
      Assert.AreEqual("  hello  ", editor.Text);
    });
  }

  [TestMethod]
  [DataRow(Key.B, "**")]
  [DataRow(Key.I, "_")]
  [DataRow(Key.U, "++")]
  [DataRow(Key.Oem3, "~")]
  public void FormattingRemovesMarkersIncludedInSelection(Key key, string marker)
  {
    WithEditor("Before " + marker + "hello" + marker + " after", editor =>
    {
      editor.Select(7, 5 + (marker.Length * 2));
      Format(editor, key);
      Assert.AreEqual("Before hello after", editor.Text);
      Assert.AreEqual("hello", editor.SelectedText);
    });
  }

  [TestMethod]
  public void FormattingSupportsNestedBoldAndItalics()
  {
    WithEditor("hello", editor =>
    {
      editor.SelectAll();
      Format(editor, Key.B);
      Format(editor, Key.I);
      Assert.AreEqual("**_hello_**", editor.Text);

      Format(editor, Key.I);
      Format(editor, Key.B);
      Assert.AreEqual("hello", editor.Text);
    });
  }

  [TestMethod]
  [DataRow(Key.B, "**")]
  [DataRow(Key.I, "_")]
  [DataRow(Key.U, "++")]
  [DataRow(Key.Oem3, "~")]
  public void FormattingTogglesSelectionAndSupportsUndoRedo(Key key, string marker)
  {
    WithEditor("Before hello after", editor =>
    {
      editor.Select(7, 5);
      Format(editor, key);
      string formatted = "Before " + marker + "hello" + marker + " after";
      Assert.AreEqual(formatted, editor.Text);
      Assert.AreEqual("hello", editor.SelectedText);

      Format(editor, key);
      Assert.AreEqual("Before hello after", editor.Text);
      Assert.AreEqual("hello", editor.SelectedText);
      Assert.IsTrue(editor.IsUndoEnabled, "Undo disabled");
      Assert.IsTrue(editor.CanUndo, "No undo unit after formatting");

      editor.Undo();
      Assert.AreEqual(formatted, editor.Text);

      editor.Redo();
      Assert.AreEqual("Before hello after", editor.Text);
    });
  }

  [TestMethod]
  [DataRow(Key.B, "**")]
  [DataRow(Key.I, "_")]
  [DataRow(Key.U, "++")]
  [DataRow(Key.Oem3, "~")]
  public void FormattingWithoutSelectionPlacesCaretInsidePairedMarkers(Key key, string marker)
  {
    WithEditor("word", editor =>
    {
      editor.CaretIndex = 2;
      Format(editor, key);
      Assert.AreEqual("wo" + marker + marker + "rd", editor.Text);
      Assert.AreEqual(2 + marker.Length, editor.CaretIndex);
      Assert.AreEqual(0, editor.SelectionLength);

      Format(editor, key);
      Assert.AreEqual("word", editor.Text);
      Assert.AreEqual(2, editor.CaretIndex);
    });
  }

  [TestMethod]
  public void PreviewKeepsCodeAndEscapedMarkersLiteral()
  {
    RunSta(() =>
    {
      var document = MarkdownPreview.Render("`**code** ++literal++ ~literal~`\n\n```text\n++code++ ~code~\n```\n\n\\~literal\\~ \\+\\+literal\\+\\+");
      string text = new TextRange(document.ContentStart, document.ContentEnd).Text;
      Assert.Contains("**code** ++literal++ ~literal~", text);
      Assert.Contains("++code++ ~code~", text);
      Assert.Contains("~literal~ ++literal++", text);
      Assert.IsEmpty(document.Blocks.OfType<Paragraph>().SelectMany(paragraph => paragraph.Inlines.OfType<Span>()));
    });
  }

  [TestMethod]
  public void PreviewRendersAllFormattingIncludingSingleTildeAndDoubleTildeStrike()
  {
    RunSta(() =>
    {
      var document = MarkdownPreview.Render("**bold** _italic_ ++underlined++ ~strike through~ ~~also struck~~");
      var paragraph = (Paragraph)document.Blocks.FirstBlock;
      Assert.HasCount(1, paragraph.Inlines.OfType<Bold>());
      Assert.HasCount(1, paragraph.Inlines.OfType<Italic>());
      Assert.HasCount(1, paragraph.Inlines.OfType<Underline>());
      Assert.HasCount(2, paragraph.Inlines.OfType<Span>().Where(span => span.TextDecorations?.Any(decoration => decoration.Location == TextDecorationLocation.Strikethrough) == true));
      Assert.AreEqual("bold italic underlined strike through also struck", new TextRange(document.ContentStart, document.ContentEnd).Text.Trim());
    });
  }

  private static RoutedCommand Command(TextBox editor, Key key) => (RoutedCommand)editor.InputBindings.OfType<KeyBinding>()
    .Single(binding => binding.Key == key && binding.Modifiers == ModifierKeys.Control).Command;

  private static void Format(TextBox editor, Key key)
  {
    var command = Command(editor, key);
    Assert.IsTrue(command.CanExecute(null, editor));

    command.Execute(null, editor);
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

  private static void WithEditor(string text, Action<TextBox> action)
  {
    RunSta(() =>
    {
      var note = new Note(Guid.NewGuid(), text, DateTime.UtcNow);
      var window = new NoteWindow(note, source => note with { Text = source }, edit: true);
      window.Show();

      try
      {
        action(((Grid)window.Content).Children.OfType<TextBox>().Single());
      }
      finally
      {
        window.CloseWithoutSaving();
      }
    });
  }
}
