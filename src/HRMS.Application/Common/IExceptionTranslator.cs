namespace HRMS.Application.Common;

/// <summary>
/// Decides whether an exception is something the user can act on. Defined here so the Web project can show
/// database conflicts properly without knowing anything about EF Core; Infrastructure implements it.
/// </summary>
public interface IExceptionTranslator
{
    /// <returns>The error to show, or null for an unexpected failure whose details must stay in the logs.</returns>
    UserError? Translate(Exception exception);
}
