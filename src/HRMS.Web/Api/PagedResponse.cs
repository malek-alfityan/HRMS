using HRMS.Application.Common;

namespace HRMS.Web.Api;

/// <summary>One page of a long list.</summary>
/// <param name="Page">Counts from 1. A page past the end gives the last page, so this is the page you got.</param>
/// <param name="TotalCount">How many the whole list has.</param>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, int PageCount)
{
    public static PagedResponse<T> From<TItem>(PagedList<TItem> list, Func<TItem, T> convert) =>
        new([.. list.Items.Select(convert)], list.Page, list.PageSize, list.TotalCount, list.PageCount);
}
