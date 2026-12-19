using System;
using System.Collections.Generic;
using System.Linq;

namespace CleanPrint.Core.Models;

/// <summary>
/// What happens to page numbers (1-based) when a page is inserted into a job or deleted from it. Pages are files named page_0001.png … in order, and
/// several things are keyed by page number — the annotations, the per-page split overrides, the undo history — so inserting or deleting a page must
/// move every one of them to the same new number the file gets. These are the rules, kept free of files and UI so they can be tested.
/// </summary>
public static class PageRenumbering
{
    public static string FileName(int pageNumber, string extension = ".png") => $"page_{pageNumber:D4}{extension}";

    /// <summary>A page's new number after a NEW page is inserted AT <paramref name="insertedPageNumber"/>: that page and everything after it move up one.</summary>
    public static int AfterInsert(int pageNumber, int insertedPageNumber) =>
        pageNumber >= insertedPageNumber ? pageNumber + 1 : pageNumber;

    /// <summary>A page's new number after page <paramref name="deletedPageNumber"/> is deleted: null for the deleted page itself, everything after it moves down one.</summary>
    public static int? AfterDelete(int pageNumber, int deletedPageNumber) =>
        pageNumber == deletedPageNumber ? null
        : pageNumber > deletedPageNumber ? pageNumber - 1
        : pageNumber;

    /// <summary>Re-keys a dictionary by page number. Entries whose page maps to null (the deleted page) are dropped.</summary>
    public static Dictionary<int, T> Remap<T>(IReadOnlyDictionary<int, T> source, Func<int, int?> map)
    {
        var result = new Dictionary<int, T>();
        foreach (var (key, value) in source)
            if (map(key) is int newKey) result[newKey] = value;
        return result;
    }

    /// <summary>
    /// The file renames that make room for a page inserted at <paramref name="insertedPageNumber"/>, in an order that never overwrites a file that hasn't moved
    /// yet: the LAST page moves first (up into the free slot at the end), then the one before it, and so on down. Pages before the insertion point stay put.
    /// </summary>
    public static List<(int From, int To)> PlanInsertRenames(int pageCount, int insertedPageNumber)
    {
        var plan = new List<(int, int)>();
        for (int page = pageCount; page >= insertedPageNumber; page--)
            plan.Add((page, page + 1));
        return plan;
    }

    /// <summary>
    /// The file renames that close the gap after page <paramref name="deletedPageNumber"/> was removed, in a collision-safe order: the page right after the gap moves
    /// first, then the next, and so on up.
    /// </summary>
    public static List<(int From, int To)> PlanDeleteRenames(int pageCount, int deletedPageNumber)
    {
        var plan = new List<(int, int)>();
        for (int page = deletedPageNumber + 1; page <= pageCount; page++)
            plan.Add((page, page - 1));
        return plan;
    }

    /// <summary>
    /// The renames that close the gap after deleting the page at <paramref name="deletedIndex"/> (0-based) from a job whose page files are <paramref name="orderedFileNames"/> (bare names,
    /// in page order) — for ANY job, not only a blank one (ver_0.23.6). Each later file takes the number of its NEW position (index + 1) but keeps its own spelling: a captured job's
    /// page_007.png (three digits, from the Watcher) becomes page_006.png, an opened page_0003.jpg becomes page_0002.jpg. Keeping the digit count matters: the page list is sorted by
    /// name, and page_0002 would sort before page_001. A name that isn't page_&lt;digits&gt;.ext is renumbered as page_NNNN with its extension. Files before the deleted one are untouched.
    /// The caller should rename in two steps (each to a temporary name, then to its target) so no target can collide with a file not yet moved.
    /// </summary>
    public static List<(string From, string To)> PlanDeleteRenamesByName(IReadOnlyList<string> orderedFileNames, int deletedIndex) =>
        PlanDeleteRenamesByName(orderedFileNames, new[] { deletedIndex });

    /// <summary>
    /// The same for deleting SEVERAL pages at once (ver_0.23.7): <paramref name="deletedIndices"/> are 0-based, any order, duplicates and out-of-range values ignored. Every surviving
    /// file after the first deleted one takes the number of its new position. Rename in two steps (temporary names first), as for one page.
    /// </summary>
    public static List<(string From, string To)> PlanDeleteRenamesByName(IReadOnlyList<string> orderedFileNames, IEnumerable<int> deletedIndices)
    {
        var deleted = new HashSet<int>(deletedIndices.Where(i => i >= 0 && i < orderedFileNames.Count));
        var plan = new List<(string, string)>();
        int newIndex = 0;
        for (int i = 0; i < orderedFileNames.Count; i++)
        {
            if (deleted.Contains(i)) continue;
            string from = orderedFileNames[i];
            string to = RenumberedName(from, newIndex + 1);
            if (newIndex != i && !string.Equals(from, to, StringComparison.Ordinal)) plan.Add((from, to));
            newIndex++;
        }
        return plan;
    }

    /// <summary>A page's new number after the pages numbered <paramref name="deletedPageNumbers"/> are deleted: null for a deleted page, otherwise moved down by how many deleted pages came before it.</summary>
    public static int? AfterDeleteMany(int pageNumber, IReadOnlyCollection<int> deletedPageNumbers) =>
        deletedPageNumbers.Contains(pageNumber) ? null : pageNumber - deletedPageNumbers.Count(d => d < pageNumber);

    /// <summary>The page (0-based) to show after deleting <paramref name="deletedIndices"/> from a job of <paramref name="oldPageCount"/> pages: the page that took the place of the FIRST
    /// deleted one, or the new last page if everything from there on went.</summary>
    public static int IndexToShowAfterDeleteMany(IReadOnlyCollection<int> deletedIndices, int oldPageCount)
    {
        int remaining = oldPageCount - deletedIndices.Distinct().Count(i => i >= 0 && i < oldPageCount);
        if (remaining <= 0 || deletedIndices.Count == 0) return 0;
        return Math.Min(deletedIndices.Min(), remaining - 1);
    }

    /// <summary>The file name <paramref name="fileName"/> would have as page <paramref name="newPageNumber"/>, keeping its digit count (at least) and extension.</summary>
    public static string RenumberedName(string fileName, int newPageNumber)
    {
        int dot = fileName.LastIndexOf('.');
        string ext = dot >= 0 ? fileName[dot..] : "";
        string stem = dot >= 0 ? fileName[..dot] : fileName;
        int width = 4;
        if (stem.StartsWith("page_", StringComparison.OrdinalIgnoreCase) && stem.Length > 5 && stem[5..].All(char.IsDigit))
            width = stem.Length - 5;
        return "page_" + newPageNumber.ToString("D" + width) + ext;
    }

    /// <summary>The page to show after deleting <paramref name="deletedIndex"/> (0-based) from a job that had <paramref name="oldPageCount"/> pages: the page that took its place,
    /// or the new last page if the last one was deleted.</summary>
    public static int IndexToShowAfterDelete(int deletedIndex, int oldPageCount) =>
        Math.Min(deletedIndex, Math.Max(0, oldPageCount - 2));
}
