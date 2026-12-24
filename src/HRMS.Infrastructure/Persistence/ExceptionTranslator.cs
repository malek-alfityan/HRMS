using HRMS.Application.Common;
using HRMS.Domain.Common;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Persistence;

/// <summary>Recognizes business rule errors and the two database errors a user can fix; everything else is unexpected.</summary>
internal sealed class ExceptionTranslator : IExceptionTranslator
{
    // SQL Server error numbers for a broken unique index and a broken unique constraint.
    private const int DuplicateIndexKey = 2601;
    private const int DuplicateConstraintKey = 2627;

    public UserError? Translate(Exception exception) => exception switch
    {
        // The Domain writes its messages for users, so they are shown as they are.
        DomainException rule => new UserError(UserErrorKind.RuleViolation, rule.Message, rule.Field),

        DbUpdateConcurrencyException => new UserError(UserErrorKind.Conflict, UserMessages.RecordChangedByAnotherUser),

        DbUpdateException { InnerException: SqlException { Number: DuplicateIndexKey or DuplicateConstraintKey } } =>
            new UserError(UserErrorKind.Duplicate, UserMessages.DuplicateValue),

        _ => null,
    };
}
