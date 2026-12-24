namespace HRMS.Application.Common;

/// <summary>One page of a long list, and how many rows the whole list has.</summary>
/// <param name="Page">Counts from 1.</param>
public sealed record PagedList<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    public int PageCount => PageCountFor(TotalCount, PageSize);

    public int FirstRow => TotalCount == 0 ? 0 : ((Page - 1) * PageSize) + 1;

    public int LastRow => Math.Min(Page * PageSize, TotalCount);

    /// <summary>An empty list still has one (empty) page.</summary>
    public static int PageCountFor(int totalCount, int pageSize) => Math.Max(1, (totalCount + pageSize - 1) / pageSize);
}
