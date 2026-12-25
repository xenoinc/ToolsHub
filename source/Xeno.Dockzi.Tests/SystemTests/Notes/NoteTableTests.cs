namespace Xeno.Dockzi.Tests.SystemTests.Notes;

using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Documents;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Xeno.Dockzi.NotesAddin;

[TestClass]
[DoNotParallelize]
[OSCondition(OperatingSystems.Windows)]
public class NoteTableTests
{
  [TestMethod]
  public void PreviewEndsTableAtAnotherBlockAndRendersNestedTables()
  {
    RunSta(() =>
    {
      var document = MarkdownPreview.Render("| abc | def |\n| --- | --- |\n| bar | baz |\n> quote\n\n> | nested |\n> | --- |\n> | value |");
      Assert.HasCount(2, document.Blocks.OfType<Table>().Single().RowGroups.Single().Rows);

      var quotes = document.Blocks.OfType<Section>().ToArray();
      Assert.HasCount(2, quotes);
      Assert.AreEqual("quote", new TextRange(quotes[0].ContentStart, quotes[0].ContentEnd).Text.Trim());
      Assert.AreEqual("value", CellText(quotes[1].Blocks.OfType<Table>().Single().RowGroups.Single().Rows[1].Cells[0]));
    });
  }

  [TestMethod]
  [DataRow("| abc | defghi |\n:-: | -----------:\nbar | baz", "abc|defghi;bar|baz")]
  [DataRow("| abc | def |\n| --- | --- |\n| bar |\n| bar | baz | boo | ignored |", "abc|def;bar|;bar|baz")]
  [DataRow("| abc | def |\n| --- | --- |", "abc|def")]
  [DataRow("| f\\|oo |\n| --- |\n| b `\\|` az |\n| b **\\|** im |", "f|oo;b | az;b | im")]
  [DataRow("| abc | def |\n| --- | --- |\n| bar | baz |\nbar\n\nafter", "abc|def;bar|baz;bar|")]
  public void PreviewFollowsGfmTableExamples(string markdown, string expected)
  {
    RunSta(() =>
    {
      var table = MarkdownPreview.Render(markdown).Blocks.OfType<Table>().Single();
      string actual = string.Join(";", table.RowGroups.Single().Rows.Select(row => string.Join("|", row.Cells.Select(CellText))));

      Assert.AreEqual(expected, actual);

      foreach (var row in table.RowGroups.Single().Rows)
        Assert.HasCount(table.Columns.Count, row.Cells);
    });
  }

  [TestMethod]
  [DataRow("| abc | def |\n| --- |\n| bar |")]
  [DataRow("| abc | def |\n| bar | baz |")]
  [DataRow("```markdown\n| abc | def |\n| --- | --- |\n```")]
  public void PreviewLeavesInvalidTablesAndFencedCodeAsText(string markdown)
  {
    RunSta(() =>
    {
      var document = MarkdownPreview.Render(markdown);
      Assert.IsEmpty(document.Blocks.OfType<Table>());
      Assert.Contains("| abc | def |", new TextRange(document.ContentStart, document.ContentEnd).Text);
    });
  }

  [TestMethod]
  public void PreviewRendersHeaderAlignmentAndInlineFormatting()
  {
    RunSta(() =>
    {
      var table = MarkdownPreview.Render("| Task | Status | Count |\n| :--- | :---: | ---: |\n| **Notes** | _Ready_ | `12` |").Blocks.OfType<Table>().Single();
      Assert.HasCount(3, table.Columns);

      var rows = table.RowGroups.Single().Rows;
      Assert.HasCount(2, rows);
      Assert.AreEqual(FontWeights.SemiBold, rows[0].FontWeight);
      Assert.AreEqual(TextAlignment.Left, rows[1].Cells[0].TextAlignment);
      Assert.AreEqual(TextAlignment.Center, rows[1].Cells[1].TextAlignment);
      Assert.AreEqual(TextAlignment.Right, rows[1].Cells[2].TextAlignment);
      Assert.IsInstanceOfType<Bold>(((Paragraph)rows[1].Cells[0].Blocks.FirstBlock).Inlines.FirstInline);
      Assert.IsInstanceOfType<Italic>(((Paragraph)rows[1].Cells[1].Blocks.FirstBlock).Inlines.FirstInline);

      var code = (Run)((Paragraph)rows[1].Cells[2].Blocks.FirstBlock).Inlines.FirstInline;
      Assert.AreEqual("Consolas", code.FontFamily.Source);
      Assert.AreEqual("12", code.Text);
    });
  }

  private static string CellText(TableCell cell) => new TextRange(cell.ContentStart, cell.ContentEnd).Text.Trim();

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
