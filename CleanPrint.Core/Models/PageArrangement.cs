using System;
using System.Collections.Generic;
using System.Linq;

namespace CleanPrint.Core.Models;

/// <summary>
/// The Page Manager's result (ver_0.24.0): a job's pages in a NEW order, some deleted, some new blank pages added — and the file renames that make it so. Free of files and UI so it
/// can be tested by simulation. <c>slots[k]</c> is what ends up as page k+1: the 0-based index of an existing page, or <see cref="NewPage"/> for a new blank page. An existing page
/// left out of the slots is deleted.
///
/// File names: every page takes the number of its new position and keeps its own spelling (digit count and extension, <see cref="PageRenumbering.RenumberedName"/>) — a captured job's
/// pages are page_001.png. New pages are .png with the job's digit count (that of its first page; 4 if it has none). The caller carries it out in this order, so nothing can collide:
/// (1) set the deleted files aside, (2) rename <see cref="Plan.Renames"/> in two steps (all to temporary names, then all to their targets), (3) write the new pages to
/// <see cref="Plan.NewPages"/>, (4) re-key everything keyed by page number with <see cref="Plan.NewNumberOf"/>, (5) delete the set-aside files.
/// </summary>
public static class PageArrangement
{
    public const int NewPage = -1;

    public sealed record Plan(
        IReadOnlyList<int> DeletedIndices,
        IReadOnlyList<(string From, string To)> Renames,
        IReadOnlyList<(int Slot, string FileName)> NewPages,
        IReadOnlyDictionary<int, int> OldToNewNumber)
    {
        /// <summary>An existing page's new number (1-based), or null if it was deleted.</summary>
        public int? NewNumberOf(int oldPageNumber) => OldToNewNumber.TryGetValue(oldPageNumber, out int n) ? n : null;

        public bool ChangesAnything => DeletedIndices.Count > 0 || Renames.Count > 0 || NewPages.Count > 0;
    }

    /// <summary>Why <paramref name="slots"/> can't be used, or null if it can: there must be at least one page, and an existing page may appear only once.</summary>
    public static string? Validate(int oldPageCount, IReadOnlyList<int> slots)
    {
        if (slots.Count == 0) return "A job needs at least one page.";
        var seen = new HashSet<int>();
        foreach (int s in slots)
        {
            if (s == NewPage) continue;
            if (s < 0 || s >= oldPageCount) return $"Page index {s} is not in the job.";
            if (!seen.Add(s)) return $"Page {s + 1} appears twice.";
        }
        return null;
    }

    /// <summary>The digit count a job's page names use: that of its first page_NNN name, or 4.</summary>
    public static int DigitWidth(IReadOnlyList<string> oldNames)
    {
        foreach (var name in oldNames)
        {
            int dot = name.LastIndexOf('.');
            string stem = dot >= 0 ? name[..dot] : name;
            if (stem.StartsWith("page_", StringComparison.OrdinalIgnoreCase) && stem.Length > 5 && stem[5..].All(char.IsDigit))
                return stem.Length - 5;
        }
        return 4;
    }

    public static Plan Build(IReadOnlyList<string> oldNames, IReadOnlyList<int> slots)
    {
        if (Validate(oldNames.Count, slots) is { } problem) throw new ArgumentException(problem, nameof(slots));

        int width = DigitWidth(oldNames);
        var kept = new HashSet<int>(slots.Where(s => s != NewPage));
        var deleted = Enumerable.Range(0, oldNames.Count).Where(i => !kept.Contains(i)).ToList();
        var renames = new List<(string, string)>();
        var newPages = new List<(int, string)>();
        var map = new Dictionary<int, int>();

        for (int k = 0; k < slots.Count; k++)
        {
            int s = slots[k];
            if (s == NewPage)
            {
                newPages.Add((k, "page_" + (k + 1).ToString("D" + width) + ".png"));
                continue;
            }
            map[s + 1] = k + 1;
            string from = oldNames[s];
            string to = PageRenumbering.RenumberedName(from, k + 1);
            if (!string.Equals(from, to, StringComparison.Ordinal)) renames.Add((from, to));
        }
        return new Plan(deleted, renames, newPages, map);
    }
}
