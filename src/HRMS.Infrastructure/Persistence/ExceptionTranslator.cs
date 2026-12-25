using HRMS.Application.Common;
using HRMS.Domain.Common;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Persistence;

/// <summary>Recognizes business rule errors and the two database errors a user can fix; everything else is unexpected.</summary>
internal sealed class ExceptionTranslator : IExceptionTranslator
{
    public UserError? Translate(Exception exception) => exception switch
    {
        // The Domain writes its messages for users, so they are shown as they are.
        DomainException rule => new UserError(UserErrorKind.RuleViolation, rule.Message, rule.Field),

        DbUpdateConcurrencyException => new UserError(UserErrorKind.Conflict, UserMessages.RecordChangedByAnotherUser),

        DbUpdateException update when update.IsDuplicateKey() =>
            new UserError(UserErrorKind.Duplicate, UserMessages.DuplicateValue),

        _ => null,
    };
}
