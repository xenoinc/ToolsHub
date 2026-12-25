namespace Xeno.Dockzi.NotesAddin;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Input;
using Markdig;
using Markdig.Syntax;

/// <summary>Keyboard editing conveniences for Markdown source.</summary>
internal static partial class NoteEditorBehavior
{
  private const string TabReplacement = "  ";

  private static readonly RoutedCommand UnindentCommand = new("UnindentNote", typeof(NoteEditorBehavior));

  public static void Attach(TextBox editor)
  {
    AddFormattingCommand(editor, "ToggleNoteBold", Key.B, "**");
    AddFormattingCommand(editor, "ToggleNoteItalic", Key.I, "_");
    AddFormattingCommand(editor, "ToggleNoteUnderline", Key.U, "++");
    var strike = AddFormattingCommand(editor, "ToggleNoteStrikethrough", Key.Oem3, "~");

    // Tilde requires Shift on US keyboards; also accept Ctrl plus the physical tilde key.
    editor.InputBindings.Add(new KeyBinding(strike, Key.Oem3, ModifierKeys.Control | ModifierKeys.Shift));
    editor.InputBindings.Add(new KeyBinding(UnindentCommand, Key.Tab, ModifierKeys.Shift));
    editor.CommandBindings.Add(new CommandBinding(UnindentCommand, (_, args) =>
    {
      Unindent(editor);
      args.Handled = true;
    }));

    editor.PreviewKeyDown += (_, e) =>
    {
      if (Keyboard.Modifiers != ModifierKeys.None)
        return;

      if (e.Key == Key.Tab)
      {
        ReplaceSelection(editor, TabReplacement);
        e.Handled = true;
      }
      else if (e.Key == Key.Return && TryContinueList(editor))
      {
        e.Handled = true;
      }
    };
  }

  private static RoutedCommand AddFormattingCommand(TextBox editor, string name, Key key, string delimiter)
  {
    var command = new RoutedCommand(name, typeof(NoteEditorBehavior));

    editor.InputBindings.Add(new KeyBinding(command, key, ModifierKeys.Control));
    editor.CommandBindings.Add(new CommandBinding(command, (_, args) =>
    {
      ToggleFormatting(editor, delimiter);
      args.Handled = true;
    }, (_, args) =>
    {
      args.CanExecute = editor.IsEnabled && !editor.IsReadOnly;
      args.Handled = true;
    }));

    return command;
  }

  /// <summary>
  ///   Gets a regular expression that matches a Markdown list item at the start of a line, including optional leading
  ///   spaces or tabs, a list marker, required separator whitespace, and the remaining item text.
  /// </summary>
  /// <remarks>Capture groups: 1 = leading indentation, 2 = list marker, 3 = separator whitespace, 4 = list item content.</remarks>
  /// <returns>
  ///   A generated <see cref="Regex"/> that matches lines in the form: indentation, list marker
  ///   (-, +, *, or ordered marker), whitespace, and content.
  /// </returns>
  [GeneratedRegex(@"^([ \t]*)([-+*]|[0-9]+[.)])([ \t]+)(.*)$")]
  private static partial Regex IsCarrotAtStartOfLineRegex();

  private static void ReplaceSelection(TextBox editor, string replacement)
  {
    int start = editor.SelectionStart;
    editor.BeginChange();

    try
    {
      editor.SelectedText = replacement;
      editor.Select(start + replacement.Length, 0);
    }
    finally
    {
      editor.EndChange();
    }
  }

  [GeneratedRegex(@"^\[(?:[ \t]|[xX])\](?:[ \t]+|$)(.*)$")]
  private static partial Regex TaskItemRegex();

  private static void ToggleFormatting(TextBox editor, string delimiter)
  {
    string text = editor.Text;
    int start = editor.SelectionStart;
    int length = editor.SelectionLength;

    // Whitespace belongs outside emphasis delimiters so the generated Markdown renders correctly.
    if (length > 0)
    {
      int end = start + length;
      while (start < end && char.IsWhiteSpace(text[start]))
        start++;

      while (end > start && char.IsWhiteSpace(text[end - 1]))
        end--;

      length = end - start;
      if (length == 0)
        return;
    }

    string selected = text.Substring(start, length);
    int markerLength = delimiter.Length;
    string replacement;
    int innerStart;
    int innerLength;

    if (length >= markerLength * 2 && selected.StartsWith(delimiter, StringComparison.Ordinal) && selected.EndsWith(delimiter, StringComparison.Ordinal))
    {
      replacement = selected.Substring(markerLength, length - (markerLength * 2));
      innerStart = start;
      innerLength = replacement.Length;
    }
    else if (start >= markerLength &&
             start + length + markerLength <= text.Length &&
             text.AsSpan(start - markerLength, markerLength).SequenceEqual(delimiter.AsSpan()) &&
             text.AsSpan(start + length, markerLength).SequenceEqual(delimiter.AsSpan()))
    {
      start -= markerLength;
      length += markerLength * 2;
      replacement = selected;
      innerStart = start;
      innerLength = selected.Length;
    }
    else
    {
      replacement = delimiter + selected + delimiter;
      innerStart = start + markerLength;
      innerLength = selected.Length;
    }

    editor.LockCurrentUndoUnit();
    editor.BeginChange();

    try
    {
      editor.Select(start, length);
      editor.SelectedText = replacement;
      editor.Select(innerStart, innerLength);
    }
    finally
    {
      editor.EndChange();
      editor.LockCurrentUndoUnit();
    }
  }

  /// <summary>Attempt to continue a Markdown list item at the caret position by inserting the next list marker, or remove the marker when the current item is empty.</summary>
  /// <remarks>
  ///   Applies only when there is no selection and the caret is at the end of the current line. Does not
  ///   continue list-like text inside code blocks. Preserves indentation, increments ordered list numbers, and continues
  ///   task items as unchecked.
  /// </remarks>
  /// <param name="editor">The text editor containing the Markdown content, caret position, and selection to evaluate and update.</param>
  /// <returns><see langword="true"/> when the list operation is applied; otherwise, <see langword="false"/>.</returns>
  private static bool TryContinueList(TextBox editor)
  {
    if (editor.SelectionLength != 0)
      return false;

    string text = editor.Text;
    int caret = editor.CaretIndex;
    int end = text.IndexOfAny(['\r', '\n'], caret);

    if (end >= 0 && caret != end)
      return false;

    int start = caret == 0 ? 0 : text.LastIndexOfAny(['\r', '\n'], caret - 1) + 1;

    // If the caret is at the start of a line, don't continue a list.
    var match = IsCarrotAtStartOfLineRegex().Match(text.Substring(start, caret - start));

    if (!match.Success)
      return false;

    // Bullet-like source inside a fenced or indented code block stays ordinary text.
    int markerPosition = start + match.Groups[1].Length;
    if (Markdown.Parse(text).Descendants<CodeBlock>().Any(block => block.Lines.Count > 0 && block.Lines.Lines.Take(block.Lines.Count)
      .Any(line => line.Position <= markerPosition && line.Position + line.Slice.Length >= markerPosition)))
      return false;

    // If the list item is a task item, continue with an empty task item.
    string content = match.Groups[4].Value;
    var task = TaskItemRegex().Match(content);
    if (task.Success)
      content = task.Groups[1].Value;

    // If the list item is empty, remove the list marker instead of continuing the list.
    if (string.IsNullOrWhiteSpace(content))
    {
      editor.Select(start, caret - start);
      ReplaceSelection(editor, string.Empty);
      return true;
    }

    // If the list item is ordered, increment the number for the next item.
    string marker = match.Groups[2].Value;
    if (marker.Length > 1)
    {
      var number = BigInteger.Parse(marker.Substring(0, marker.Length - 1), CultureInfo.InvariantCulture);
      marker = (number + BigInteger.One).ToString(CultureInfo.InvariantCulture) + marker[marker.Length - 1];
    }

    // If the list item is a task item, continue with an empty task item.
    string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : text.Contains('\n') ? "\n" : Environment.NewLine;
    ReplaceSelection(editor, newline + match.Groups[1].Value + marker + match.Groups[3].Value + (task.Success ? "[ ] " : string.Empty));

    return true;
  }

  private static void Unindent(TextBox editor)
  {
    string text = editor.Text;
    int selectionStart = editor.SelectionStart;
    int selectionEnd = selectionStart + editor.SelectionLength;
    int lastIncluded = editor.SelectionLength > 0 ? selectionEnd - 1 : selectionStart;
    int lineStart = selectionStart == 0 ? 0 : text.LastIndexOfAny(new[] { '\r', '\n' }, selectionStart - 1) + 1;
    var removals = new List<(int Start, int Count)>();

    while (lineStart <= lastIncluded && lineStart < text.Length)
    {
      int count = text[lineStart] == '\t' ? 1 : text[lineStart] == ' '
        ? (lineStart + 1 < text.Length && text[lineStart + 1] == ' ' ? 2 : 1) : 0;

      if (count > 0)
        removals.Add((lineStart, count));

      int newline = text.IndexOfAny(['\r', '\n'], lineStart);
      if (newline < 0)
        break;

      lineStart = newline + (text[newline] == '\r' && newline + 1 < text.Length && text[newline + 1] == '\n' ? 2 : 1);
    }

    if (removals.Count == 0)
      return;

    int newStart = selectionStart - removals.Sum(removal => Math.Clamp(selectionStart - removal.Start, 0, removal.Count));
    int newEnd = selectionEnd - removals.Sum(removal => Math.Clamp(selectionEnd - removal.Start, 0, removal.Count));
    editor.BeginChange();
    try
    {
      foreach (var removal in removals.AsEnumerable().Reverse())
      {
        editor.Select(removal.Start, removal.Count);
        editor.SelectedText = string.Empty;
      }

      editor.Select(newStart, newEnd - newStart);
    }
    finally
    {
      editor.EndChange();
    }
  }
}
