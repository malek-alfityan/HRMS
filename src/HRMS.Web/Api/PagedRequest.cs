using System.ComponentModel.DataAnnotations;

namespace HRMS.Web.Api;

/// <summary>Which page of a long list to get.</summary>
public abstract record PagedRequest
{
    public const int MaxPageSize = 100;

    [Range(1, int.MaxValue, ErrorMessage = "The page must be 1 or more.")]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize, ErrorMessage = "The page size must be between 1 and 100.")]
    public int PageSize { get; init; } = 10;
}
