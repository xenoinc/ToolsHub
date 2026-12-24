namespace Xeno.Dockzi.NotesAddin;

using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Input;
using Markdig;
using Markdig.Syntax;

/// <summary>Keyboard editing conveniences for Markdown source.</summary>
internal static class NoteEditorBehavior
{
  private const string TabReplacement = "  ";

  private static readonly RoutedCommand UnindentCommand = new("UnindentNote", typeof(NoteEditorBehavior));

  public static void Attach(TextBox editor)
  {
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
      int newline = text.IndexOfAny(new[] { '\r', '\n' }, lineStart);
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

  private static bool TryContinueList(TextBox editor)
  {
    if (editor.SelectionLength != 0)
      return false;

    string text = editor.Text;
    int caret = editor.CaretIndex;
    int end = text.IndexOfAny(new[] { '\r', '\n' }, caret);
    if (end >= 0 && caret != end)
      return false;

    int start = caret == 0 ? 0 : text.LastIndexOfAny(new[] { '\r', '\n' }, caret - 1) + 1;
    var match = Regex.Match(text.Substring(start, caret - start), @"^([ \t]*)([-+*]|[0-9]+[.)])([ \t]+)(.*)$");
    if (!match.Success)
      return false;

    // Bullet-like source inside a fenced or indented code block stays ordinary text.
    int markerPosition = start + match.Groups[1].Length;
    if (Markdown.Parse(text).Descendants<CodeBlock>().Any(block => block.Lines.Count > 0 && block.Lines.Lines.Take(block.Lines.Count)
      .Any(line => line.Position <= markerPosition && line.Position + line.Slice.Length >= markerPosition)))
      return false;

    if (string.IsNullOrWhiteSpace(match.Groups[4].Value))
    {
      editor.Select(start, caret - start);
      ReplaceSelection(editor, string.Empty);
      return true;
    }

    string marker = match.Groups[2].Value;
    if (marker.Length > 1)
    {
      var number = BigInteger.Parse(marker.Substring(0, marker.Length - 1), CultureInfo.InvariantCulture);
      marker = (number + BigInteger.One).ToString(CultureInfo.InvariantCulture) + marker[marker.Length - 1];
    }

    string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : text.Contains('\n') ? "\n" : Environment.NewLine;
    ReplaceSelection(editor, newline + match.Groups[1].Value + marker + match.Groups[3].Value);
    return true;
  }
}
