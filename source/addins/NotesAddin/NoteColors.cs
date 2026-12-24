namespace Xeno.Dockzi.NotesAddin;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

/// <summary>Header swatches sampled from the supplied sticky-note palette, with lighter paper colors.</summary>
internal sealed record NoteColor(string Name, Color HeaderColor)
{
  public Color PaperColor => Color.FromRgb(
    (byte)((HeaderColor.R + 0x2FD) / 4),
    (byte)((HeaderColor.G + 0x2FD) / 4),
    (byte)((HeaderColor.B + 0x2FD) / 4));
}

internal static class NoteColors
{
  /// <summary>Gets the predefined set of note colors.</summary>
  /// <remarks>The collection of default colors in display order.</remarks>
  public static IReadOnlyList<NoteColor> All { get; } = Array.AsReadOnly(
  [
    new NoteColor("Yellow", Color.FromRgb(235, 201, 30)),
    new NoteColor("Green", Color.FromRgb(126, 201, 116)),
    new NoteColor("Pink", Color.FromRgb(239, 157, 208)),
    new NoteColor("Purple", Color.FromRgb(212, 165, 255)),
    new NoteColor("Blue", Color.FromRgb(103, 190, 221)),
    new NoteColor("Light Gray", Color.FromRgb(188, 188, 188)),
    ////new NoteColor("Gray", Color.FromRgb(156, 156, 156)),
  ]);

  /// <summary>Finds a note color by name using a case-insensitive ordinal comparison.</summary>
  /// <remarks>If no match is found, the first configured color is returned.</remarks>
  /// <param name="name">Name of the note color to find.</param>
  /// <returns>The matching note color; otherwise, the first color in the collection.</returns>
  public static NoteColor Find(string name) =>
    All.FirstOrDefault(color => string.Equals(color.Name, name, StringComparison.OrdinalIgnoreCase))
    ?? All[0];
}
