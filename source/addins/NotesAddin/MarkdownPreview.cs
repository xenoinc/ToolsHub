namespace Xeno.Dockzi.NotesAddin;

using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

using MarkdownTable = Markdig.Extensions.Tables.Table;
using MarkdownTableCell = Markdig.Extensions.Tables.TableCell;
using MarkdownTableRow = Markdig.Extensions.Tables.TableRow;
using Table = System.Windows.Documents.Table;
using TableCell = System.Windows.Documents.TableCell;
using TableRow = System.Windows.Documents.TableRow;

/// <summary>Renders CommonMark, GFM tables, and interactive task lists into native text; HTML and remote images never execute or load.</summary>
public static class MarkdownPreview
{
  private static readonly MarkdownPipeline Pipeline = CreatePipeline();

  public static FlowDocument Render(string text, Func<int, bool, bool> toggleTask = null)
  {
    var document = new FlowDocument
    {
      FontFamily = new FontFamily("Segoe UI"),
      FontSize = 15,
      Foreground = new SolidColorBrush(Color.FromRgb(62, 53, 28)),
      PagePadding = new Thickness(22, 16, 22, 20),
    };

    AddBlocks(document.Blocks, Markdown.Parse(text, Pipeline), toggleTask);
    return document;
  }

  private static void AddBlocks(BlockCollection target, ContainerBlock source, Func<int, bool, bool> toggleTask)
  {
    foreach (var block in source)
    {
      if (block is MarkdownTable table)
      {
        target.Add(RenderTable(table, toggleTask));
      }
      else if (block is ListBlock list)
      {
        var rendered = new System.Windows.Documents.List
        {
          MarkerStyle = !list.IsOrdered && list.Cast<ListItemBlock>()
                                              .All(item => item.FirstOrDefault() is ParagraphBlock paragraph && paragraph.Inline?.FirstChild is TaskList)
            ? TextMarkerStyle.None
            : list.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
          Margin = new Thickness(0, 4, 0, 10),
          Padding = new Thickness(24, 0, 0, 0),
        };

        if (list.IsOrdered && int.TryParse(list.OrderedStart, out int start) && start > 0)
          rendered.StartIndex = start;

        foreach (ListItemBlock item in list.Cast<ListItemBlock>())
        {
          var entry = new ListItem();
          AddBlocks(entry.Blocks, item, toggleTask);
          rendered.ListItems.Add(entry);
        }

        target.Add(rendered);
      }
      else if (block is QuoteBlock quote)
      {
        var section = new Section
        {
          BorderBrush = Brushes.DarkGoldenrod,
          BorderThickness = new Thickness(3, 0, 0, 0),
          Padding = new Thickness(12, 2, 0, 2),
          Margin = new Thickness(0, 8, 0, 12),
          FontStyle = FontStyles.Italic,
        };

        AddBlocks(section.Blocks, quote, toggleTask);
        target.Add(section);
      }
      else if (block is CodeBlock code)
      {
        target.Add(new Paragraph(new Run(code.Lines.ToString()))
        {
          FontFamily = new FontFamily("Consolas"),
          FontSize = 13,
          Background = new SolidColorBrush(Color.FromArgb(25, 120, 90, 0)),
          Padding = new Thickness(10),
          Margin = new Thickness(0, 6, 0, 12),
        });
      }
      else if (block is ThematicBreakBlock)
      {
        target.Add(new Paragraph { BorderBrush = Brushes.DarkGoldenrod, BorderThickness = new Thickness(0, 0, 0, 1), Margin = new Thickness(0, 8, 0, 12) });
      }
      else if (block is LeafBlock leaf)
      {
        var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 10) };
        if (block is HeadingBlock heading)
        {
          paragraph.FontSize = heading.Level switch { 1 => 26, 2 => 22, 3 => 19, _ => 16 };
          paragraph.FontWeight = FontWeights.SemiBold;
          paragraph.Margin = new Thickness(0, 8, 0, 12);
        }

        if (leaf.Inline != null)
          AddInlines(paragraph.Inlines, leaf.Inline, toggleTask);

        target.Add(paragraph);
      }
    }
  }

  private static void AddInlines(InlineCollection target, ContainerInline source, Func<int, bool, bool> toggleTask)
  {
    foreach (var inline in source)
    {
      switch (inline)
      {
        case TaskList task:
          var checkBox = new CheckBox
          {
            IsChecked = task.Checked,
            IsEnabled = toggleTask != null,
            Margin = new Thickness(0, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Toggle task completion",
          };

          System.Windows.Automation.AutomationProperties.SetName(checkBox, "Task completion");
          bool restoring = false;

          void TaskChanged(object sender, RoutedEventArgs args)
          {
            if (restoring)
              return;

            bool completed = checkBox.IsChecked == true;
            if (toggleTask == null || !toggleTask(task.Span.Start + 1, completed))
            {
              restoring = true;
              checkBox.IsChecked = task.Checked;
              restoring = false;
            }
            else
              task.Checked = completed;
          }

          checkBox.Checked += TaskChanged;
          checkBox.Unchecked += TaskChanged;
          target.Add(new InlineUIContainer(checkBox) { BaselineAlignment = BaselineAlignment.Center });
          break;

        case LiteralInline literal:
          target.Add(new Run(literal.Content.ToString()));
          break;

        case CodeInline code:
          target.Add(new Run(code.Content) { FontFamily = new FontFamily("Consolas"), Background = new SolidColorBrush(Color.FromArgb(25, 120, 90, 0)) });
          break;

        case LineBreakInline:
          target.Add(new LineBreak());
          break;

        case EmphasisInline emphasis:
          Span span = emphasis.DelimiterChar switch
          {
            '~' => new Span { TextDecorations = TextDecorations.Strikethrough },
            '+' => new Underline(),
            _ => emphasis.DelimiterCount >= 2 ? new Bold() : new Italic(),
          };

          AddInlines(span.Inlines, emphasis, toggleTask);
          target.Add(span);
          break;

        case LinkInline link:
          var label = new Span { Foreground = Brushes.SteelBlue, ToolTip = link.Url };
          AddInlines(label.Inlines, link, toggleTask);
          target.Add(label);
          break;

        case AutolinkInline link:
          target.Add(new Run(link.Url) { Foreground = Brushes.SteelBlue });
          break;

        case ContainerInline container:
          var nested = new Span();
          AddInlines(nested.Inlines, container, toggleTask);
          target.Add(nested);
          break;
      }
    }
  }

  private static MarkdownPipeline CreatePipeline()
  {
    var builder = new MarkdownPipelineBuilder()
      .DisableHtml()
      .UsePipeTables(new PipeTableOptions { UseGfmRules = true })
      .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough | EmphasisExtraOptions.Subscript | EmphasisExtraOptions.Inserted);
    builder.InlineParsers.Insert(0, new GfmTaskListParser());
    return builder.Build();
  }

  private static Table RenderTable(MarkdownTable source, Func<int, bool, bool> toggleTask)
  {
    var table = new Table
    {
      CellSpacing = 0,
      Margin = new Thickness(0, 6, 0, 12),
    };

    int columnCount = source.ColumnDefinitions.Count;
    for (int column = 0; column < columnCount; column++)
      table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });

    var rows = new TableRowGroup();
    table.RowGroups.Add(rows);

    foreach (MarkdownTableRow sourceRow in source.Cast<MarkdownTableRow>())
    {
      var row = new TableRow();
      if (sourceRow.IsHeader)
      {
        row.FontWeight = FontWeights.SemiBold;
        row.Background = new SolidColorBrush(Color.FromArgb(28, 62, 53, 28));
      }

      for (int column = 0; column < columnCount; column++)
      {
        var cell = new TableCell
        {
          BorderBrush = new SolidColorBrush(Color.FromArgb(80, 62, 53, 28)),
          BorderThickness = new Thickness(column == 0 ? 1 : 0, rows.Rows.Count == 0 ? 1 : 0, 1, 1),
          Padding = new Thickness(7, 5, 7, 5),
          TextAlignment = source.ColumnDefinitions[column].Alignment switch
          {
            TableColumnAlign.Center => TextAlignment.Center,
            TableColumnAlign.Right => TextAlignment.Right,
            _ => TextAlignment.Left,
          },
        };

        if (column < sourceRow.Count)
          AddBlocks(cell.Blocks, (MarkdownTableCell)sourceRow[column], toggleTask);

        if (cell.Blocks.Count == 0)
          cell.Blocks.Add(new Paragraph());

        foreach (var block in cell.Blocks)
          block.Margin = new Thickness(0);

        row.Cells.Add(cell);
      }

      rows.Rows.Add(row);
    }

    return table;
  }

  private sealed class GfmTaskListParser : InlineParser
  {
    public GfmTaskListParser() => OpeningCharacters = new[] { '[' };

    public override bool Match(InlineProcessor processor, ref StringSlice slice)
    {
      if (processor.Block is not ParagraphBlock paragraph
        || paragraph.Parent is not ListItemBlock item
        || item.FirstOrDefault() != paragraph
        || processor.GetSourcePosition(slice.Start) != paragraph.Span.Start
        || (slice.PeekChar(1) is not 'x' and not 'X' && !char.IsWhiteSpace(slice.PeekChar(1)))
        || slice.PeekChar(2) != ']'
        || (slice.PeekChar(3) != '\0' && !char.IsWhiteSpace(slice.PeekChar(3))))
        return false;

      int position = processor.GetSourcePosition(slice.Start, out int line, out int column);
      processor.Inline = new TaskList
      {
        Span = new SourceSpan(position, position + 2),
        Line = line,
        Column = column,
        Checked = slice.PeekChar(1) is 'x' or 'X',
      };

      slice.Start += 3;
      return true;
    }
  }
}
