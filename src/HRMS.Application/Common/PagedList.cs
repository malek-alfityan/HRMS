namespace HRMS.Application.Common;

/// <summary>One page of a long list, and how many rows the whole list has.</summary>
/// <param name="Page">Counts from 1.</param>
public sealed record PagedList<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    public int PageCount => PageCountFor(TotalCount, PageSize);

    public int FirstRow => TotalCount == 0 ? 0 : ((Page - 1) * PageSize) + 1;

    public int LastRow => Math.Min(Page * PageSize, TotalCount);

    /// <summary>One page of a list that is already here. A page number past the end gives the last page.</summary>
    public static PagedList<T> FromAll(IReadOnlyList<T> all, int page, int pageSize)
    {
        page = Math.Clamp(page, 1, PageCountFor(all.Count, pageSize));
        return new([.. all.Skip((page - 1) * pageSize).Take(pageSize)], all.Count, page, pageSize);
    }

    /// <summary>An empty list still has one (empty) page.</summary>
    public static int PageCountFor(int totalCount, int pageSize) => Math.Max(1, (totalCount + pageSize - 1) / pageSize);
}
