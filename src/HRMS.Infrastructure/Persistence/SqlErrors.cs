using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Persistence;

/// <summary>Names for the SQL Server error numbers that the code reacts to.</summary>
internal static class SqlErrors
{
    // A broken unique index and a broken unique constraint.
    private const int DuplicateIndexKey = 2601;
    private const int DuplicateConstraintKey = 2627;

    public static bool IsDuplicateKey(this DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: DuplicateIndexKey or DuplicateConstraintKey };
}
