namespace Xeno.Dockzi.Tests.SystemTests.Notes;

using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Xeno.Dockzi.NotesAddin;

[TestClass]
[DoNotParallelize]
[OSCondition(OperatingSystems.Windows)]
public class NoteEditorTests
{
  [TestMethod]
  [DataRow("- First", "- First\r\n- ")]
  [DataRow("* First", "* First\r\n* ")]
  [DataRow("+ First", "+ First\r\n+ ")]
  [DataRow("9. First", "9. First\r\n10. ")]
  [DataRow("12) First", "12) First\r\n13) ")]
  [DataRow("- Parent\r\n  - Child", "- Parent\r\n  - Child\r\n  - ")]
  [DataRow("1. Parent\n   2. Child", "1. Parent\n   2. Child\n   3. ")]
  [DataRow("```\r\n```\r\n- First", "```\r\n```\r\n- First\r\n- ")]
  [DataRow("* [ ] First", "* [ ] First\r\n* [ ] ")]
  [DataRow("* [x] Finished", "* [x] Finished\r\n* [ ] ")]
  [DataRow("+ [X] Finished", "+ [X] Finished\r\n+ [ ] ")]
  [DataRow("- [\t] First", "- [\t] First\r\n- [ ] ")]
  [DataRow("9. [x] Finished", "9. [x] Finished\r\n10. [ ] ")]
  [DataRow("12) [ ] First", "12) [ ] First\r\n13) [ ] ")]
  [DataRow("* Parent\n  * [x] Child", "* Parent\n  * [x] Child\n  * [ ] ")]
  [DataRow("1. Parent\r\n   2. [ ] Child", "1. Parent\r\n   2. [ ] Child\r\n   3. [ ] ")]
  [DataRow("*  [x]  Finished", "*  [x]  Finished\r\n*  [ ] ")]
  [DataRow("* [x]missing whitespace", "* [x]missing whitespace\r\n* ")]
  [DataRow("* [yes] invalid", "* [yes] invalid\r\n* ")]
  [DataRow("* ` [x] code `", "* ` [x] code `\r\n* ")]
  public void EnterContinuesListMarkerNumberAndIndentation(string text, string expected)
  {
    WithEditor(text, editor =>
    {
      editor.CaretIndex = editor.Text.Length;
      Assert.IsTrue(Press(editor, Key.Return));
      Assert.AreEqual(expected, editor.Text);
      Assert.AreEqual(expected.Length, editor.CaretIndex);

      editor.Undo();
      Assert.AreEqual(text, editor.Text);
    });
  }

  [TestMethod]
  [DataRow("Plain text")]
  [DataRow("```markdown\n- Code")]
  [DataRow("~~~\n1. Code")]
  [DataRow("    - Indented code")]
  [DataRow("[ ] Ordinary text")]
  [DataRow("```markdown\n* [ ] Code")]
  [DataRow("~~~\n1. [x] Code")]
  [DataRow("    * [ ] Indented code")]
  public void EnterLeavesOrdinaryTextAndCodeToNormalEditorBehavior(string text)
  {
    WithEditor(text, editor =>
    {
      editor.CaretIndex = editor.Text.Length;
      Assert.IsFalse(Press(editor, Key.Return));
      Assert.AreEqual(text, editor.Text);
    });
  }

  [TestMethod]
  [DataRow("- First\r\n- ", "- First\r\n")]
  [DataRow("1. First\r\n2. ", "1. First\r\n")]
  [DataRow("- Parent\n  * ", "- Parent\n")]
  [DataRow("* [ ]", "")]
  [DataRow("* [ ] ", "")]
  [DataRow("* [x]   ", "")]
  [DataRow("* [X]\t", "")]
  [DataRow("* First\r\n* [ ] ", "* First\r\n")]
  [DataRow("1. First\n2. [x] ", "1. First\n")]
  [DataRow("* Parent\n  * [ ] ", "* Parent\n")]
  public void EnterOnEmptyItemEndsList(string text, string expected)
  {
    WithEditor(text, editor =>
    {
      editor.CaretIndex = editor.Text.Length;
      Assert.IsTrue(Press(editor, Key.Return));
      Assert.AreEqual(expected, editor.Text);
      Assert.AreEqual(expected.Length, editor.CaretIndex);

      editor.Undo();
      Assert.AreEqual(text, editor.Text);
    });
  }

  [TestMethod]
  public void EnterOnlyContinuesAtLogicalLineEndWithoutASelection()
  {
    WithEditor("- First\r\nNext line", editor =>
    {
      editor.CaretIndex = 3;
      Assert.IsFalse(Press(editor, Key.Return));

      editor.Select(3, 4);
      Assert.IsFalse(Press(editor, Key.Return));

      editor.Select(7, 0);
      Assert.IsTrue(Press(editor, Key.Return));
      Assert.AreEqual("- First\r\n- \r\nNext line", editor.Text);
    });
  }

  [TestMethod]
  public void EnterTaskContinuationRequiresLineEndAndPreservesFollowingText()
  {
    WithEditor("* [x] First\r\nFollowing", editor =>
    {
      editor.CaretIndex = 8;
      Assert.IsFalse(Press(editor, Key.Return));
      editor.Select(6, 5);
      Assert.IsFalse(Press(editor, Key.Return));
      editor.Select(11, 0);
      Assert.IsTrue(Press(editor, Key.Return));
      Assert.AreEqual("* [x] First\r\n* [ ] \r\nFollowing", editor.Text);
    });
  }

  [TestMethod]
  public void EnterTaskContinuationThenEmptyItemExitCanBeUndoneSeparately()
  {
    WithEditor("* [x] Done", editor =>
    {
      editor.CaretIndex = editor.Text.Length;
      Assert.IsTrue(Press(editor, Key.Return));

      string continued = "* [x] Done\r\n* [ ] ";
      Assert.AreEqual(continued, editor.Text);
      Assert.IsTrue(Press(editor, Key.Return));
      Assert.AreEqual("* [x] Done\r\n", editor.Text);

      editor.Undo();
      Assert.AreEqual(continued, editor.Text);

      editor.Undo();
      Assert.AreEqual("* [x] Done", editor.Text);
    });
  }

  [TestMethod]
  public void ShiftTabDoesNotUnindentLineJustBeyondSelection()
  {
    WithEditor("  one\n  two\n  three", editor =>
    {
      editor.Select(2, 10);
      Unindent(editor);
      Assert.AreEqual("one\ntwo\n  three", editor.Text);
      Assert.AreEqual("one\ntwo\n", editor.SelectedText);

      Unindent(editor);
      Assert.AreEqual("one\ntwo\n  three", editor.Text);
      Assert.AreEqual("one\ntwo\n", editor.SelectedText);
    });
  }

  [TestMethod]
  [DataRow("  - First", 9, "- First", 7)]
  [DataRow(" - First", 8, "- First", 7)]
  [DataRow("\t- First", 8, "- First", 7)]
  [DataRow("  plain text", 5, "plain text", 3)]
  [DataRow("  1. First", 0, "1. First", 0)]
  [DataRow("- First", 3, "- First", 3)]
  [DataRow("", 0, "", 0)]
  public void ShiftTabUnindentsCurrentLineAndStopsAtLeftMargin(string text, int caret, string expected, int expectedCaret)
  {
    WithEditor(text, editor =>
    {
      editor.CaretIndex = caret;
      Unindent(editor);
      Assert.AreEqual(expected, editor.Text);
      Assert.AreEqual(expectedCaret, editor.CaretIndex);
      Assert.AreEqual(0, editor.SelectionLength);

      if (text != expected)
      {
        editor.Undo();
        Assert.AreEqual(text, editor.Text);
      }
    });
  }

  [TestMethod]
  [DataRow("\n")]
  [DataRow("\r\n")]
  public void ShiftTabUnindentsSelectedBlockAsOneUndoOperation(string newline)
  {
    string text = "  alpha" + newline + "    beta" + newline + "gamma";
    string expected = "alpha" + newline + "  beta" + newline + "gamma";
    WithEditor(text, editor =>
    {
      editor.SelectAll();
      Unindent(editor);
      Assert.AreEqual(expected, editor.Text);
      Assert.AreEqual(expected, editor.SelectedText);

      editor.Undo();
      Assert.AreEqual(text, editor.Text);
    });
  }

  [TestMethod]
  public void TabInsertsTwoSpacesAtCaretOrReplacesSelectionAndCanBeUndone()
  {
    WithEditor("word", editor =>
    {
      editor.CaretIndex = 2;
      Assert.IsTrue(Press(editor, Key.Tab));
      Assert.AreEqual("wo  rd", editor.Text);
      Assert.AreEqual(4, editor.CaretIndex);

      editor.Undo();
      Assert.AreEqual("word", editor.Text);

      editor.Select(1, 2);
      Assert.IsTrue(Press(editor, Key.Tab));
      Assert.AreEqual("w  d", editor.Text);
      Assert.AreEqual(3, editor.CaretIndex);
    });
  }

  private static bool Press(TextBox editor, Key key)
  {
    var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(editor), Environment.TickCount, key)
    {
      RoutedEvent = Keyboard.PreviewKeyDownEvent,
    };
    editor.RaiseEvent(args);
    return args.Handled;
  }

  private static void Unindent(TextBox editor)
  {
    var binding = editor.InputBindings.OfType<KeyBinding>().Single(item => item.Key == Key.Tab && item.Modifiers == ModifierKeys.Shift);
    var command = (RoutedCommand)binding.Command;
    Assert.IsTrue(command.CanExecute(null, editor));
    command.Execute(null, editor);
  }

  private static void WithEditor(string text, Action<TextBox> action)
  {
    Exception failure = null;
    var thread = new Thread(() =>
    {
      NoteWindow window = null;
      try
      {
        window = new NoteWindow(new Note(Guid.NewGuid(), text, default), source => new Note(Guid.NewGuid(), source, DateTime.UtcNow), true);
        window.Show();

        var editor = ((Grid)window.Content).Children.OfType<TextBox>().Single();
        action(editor);
      }
      catch (Exception ex)
      {
        failure = ex;
      }
      finally
      {
        window?.CloseWithoutSaving();
      }
    });

    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();

    if (failure != null)
      System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
  }
}
