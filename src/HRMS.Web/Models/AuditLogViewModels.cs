using HRMS.Application.Common;
using HRMS.Application.Reporting;

namespace HRMS.Web.Models;

/// <param name="SeesAccounts">False for the HR Manager, whose log has no accounts and sign-ins, so nothing that failed.</param>
public sealed record AuditLogViewModel(PagedList<AuditEntry> Entries, AuditLogQuery Query, bool SeesAccounts);
