namespace HRMS.Web.Models;

/// <summary>The line under a long list: what is shown, and the way to the other pages.</summary>
/// <param name="AddressOf">The address of a page, with the search and filters of the list.</param>
public sealed record PagerViewModel(
    int FirstRow, int LastRow, int TotalCount, int Page, int PageCount, string ItemName, string ItemsName, Func<int, string> AddressOf);
