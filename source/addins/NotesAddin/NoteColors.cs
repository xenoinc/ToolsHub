namespace Xeno.Dockzi.NotesAddin;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

/// <summary>Header swatches sampled from the supplied sticky-note palette, with lighter paper colors.</summary>
internal sealed record NoteColor(string Name, Color HeaderColor)
{
  public Color PaperColor => Color.FromRgb((byte)((HeaderColor.R + 765) / 4), (byte)((HeaderColor.G + 765) / 4), (byte)((HeaderColor.B + 765) / 4));
}

internal static class NoteColors
{
  public static IReadOnlyList<NoteColor> All { get; } = Array.AsReadOnly(new[]
  {
    new NoteColor("Yellow", Color.FromRgb(235, 201, 30)),
    new NoteColor("Green", Color.FromRgb(126, 201, 116)),
    new NoteColor("Pink", Color.FromRgb(239, 157, 208)),
    new NoteColor("Purple", Color.FromRgb(212, 165, 255)),
    new NoteColor("Blue", Color.FromRgb(103, 190, 221)),
    new NoteColor("Light Gray", Color.FromRgb(188, 188, 188)),
    new NoteColor("Gray", Color.FromRgb(156, 156, 156)),
  });

  public static NoteColor Find(string name) => All.FirstOrDefault(color => string.Equals(color.Name, name, StringComparison.OrdinalIgnoreCase)) ?? All[0];
}
