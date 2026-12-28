using System.Globalization;
using System.Text.Json;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Reporting;
using HRMS.Domain.Attendance;
using HRMS.Domain.Audit;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Identity;
using HRMS.Infrastructure.Persistence;
using HRMS.Infrastructure.Persistence.Interceptors;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Reporting;

internal sealed class AuditLogReader(HrmsDbContext db, ICurrentUser currentUser, CompanyClock clock) : IAuditLogReader
{
    private const string PageEntity = "Page"; // A refused page; its id is the address.

    private const string ReportEntity = "Report"; // A downloaded report; its id is the title.

    private static readonly string[] AccountEntities = [UserAudit.EntityName, PageEntity];

    private static readonly Dictionary<AuditRecordKind, string[]> EntitiesByKind = new()
    {
        [AuditRecordKind.Employees] = [nameof(Employee), nameof(Suspension)],
        [AuditRecordKind.Attendance] = [nameof(AttendanceSession)],
        [AuditRecordKind.Leave] = [nameof(LeaveRequest), nameof(LeaveBalance), nameof(LeaveType)],
        [AuditRecordKind.Organization] = [nameof(Department), nameof(Position)],
        [AuditRecordKind.Settings] = [nameof(WorkSettings), nameof(PublicHoliday)],
        [AuditRecordKind.Exports] = [ReportEntity],
        [AuditRecordKind.Accounts] = AccountEntities,
    };

    // Suspension and LeaveBalance are left out: they follow from a change to the employee or the request.
    private static readonly string[] HrActivityEntities =
    [
        nameof(Employee), nameof(LeaveRequest), nameof(LeaveType),
        nameof(Department), nameof(Position), nameof(PublicHoliday),
    ];

    public async Task<PagedList<AuditEntry>> ListAsync(AuditLogQuery query, CancellationToken cancellationToken = default)
    {
        var first = clock.StartOfDay(query.Period.From);
        var after = query.Period.To == DateOnly.MaxValue ? DateTime.MaxValue : clock.StartOfDay(query.Period.To.AddDays(1));
        var logs = VisibleLogs().Where(log => log.OccurredAtUtc >= first && log.OccurredAtUtc < after);

        if (EntitiesByKind.TryGetValue(query.Kind, out var entities))
        {
            logs = logs.Where(log => entities.Contains(log.EntityName));
        }

        if (query.Outcome is { } outcome)
        {
            logs = logs.Where(log => log.Outcome == outcome);
        }

        if (!string.IsNullOrWhiteSpace(query.DoneBy))
        {
            var text = query.DoneBy.Trim();

            // What the system did has no user. Without the first check it would belong to every employee who has no account.
            logs = logs.Where(log => log.ActorUserId != null
                && (db.Users.Any(u => u.Id == log.ActorUserId && u.Email!.Contains(text))
                    || db.Employees.IgnoreQueryFilters().Any(e =>
                        e.IdentityUserId == log.ActorUserId && (e.FirstNameEn + " " + e.LastNameEn).Contains(text))));
        }

        const int pageSize = IAuditLogReader.PageSize;
        var totalCount = await logs.CountAsync(cancellationToken);
        var page = Math.Clamp(query.Page, 1, PagedList<AuditEntry>.PageCountFor(totalCount, pageSize));
        var rows = await NewestFirst(logs).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);

        return new PagedList<AuditEntry>(await ToEntriesAsync(rows, cancellationToken), totalCount, page, pageSize);
    }

    public async Task<AuditEntry?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        var rows = await VisibleLogs().Where(log => log.Id == id).ToListAsync(cancellationToken);
        return (await ToEntriesAsync(rows, cancellationToken)).SingleOrDefault();
    }

    public async Task<IReadOnlyList<AuditEntry>> ListRecentHrActivityAsync(CancellationToken cancellationToken = default)
    {
        var logs = VisibleLogs().Where(log => HrActivityEntities.Contains(log.EntityName));
        return await ToEntriesAsync(
            await NewestFirst(logs).Take(IAuditLogReader.RecentCount).ToListAsync(cancellationToken), cancellationToken);
    }

    private IQueryable<AuditLog> VisibleLogs()
    {
        var logs = db.AuditLogs.AsNoTracking();
        return currentUser.HasPermission(Permissions.ViewAccountAudit)
            ? logs
            : logs.Where(log => !AccountEntities.Contains(log.EntityName));
    }

    // One save can write several entries at the same time; the id keeps their order.
    private static IOrderedQueryable<AuditLog> NewestFirst(IQueryable<AuditLog> logs) =>
        logs.OrderByDescending(log => log.OccurredAtUtc).ThenByDescending(log => log.Id);

    private bool ShowsValues(string entityName) =>
        currentUser.HasPermission(Permissions.ViewHrAuditValues)
        || AccountEntities.Contains(entityName)
        || entityName == nameof(WorkSettings);

    private async Task<List<AuditEntry>> ToEntriesAsync(List<AuditLog> logs, CancellationToken cancellationToken)
    {
        var rows = logs.ConvertAll(log => (Log: log, Changes: ReadChanges(log.ChangesJson)));
        var names = await LoadNamesAsync(rows, cancellationToken);

        return rows.ConvertAll(row =>
        {
            var showsValues = ShowsValues(row.Log.EntityName);
            return new AuditEntry(
                row.Log.Id,
                clock.ToCompanyTime(row.Log.OccurredAtUtc),
                row.Log.ActorUserId is { } actor ? names.Find(UserAudit.EntityName, actor) : null,
                row.Log.Action,
                row.Log.EntityName,
                RecordName(row.Log, row.Changes, names),
                row.Log.Outcome,
                row.Log.Source,
                row.Log.CorrelationId,
                row.Changes.ConvertAll(change => showsValues
                    ? new AuditFieldChange(
                        change.Field,
                        Readable(change.Field, change.Old, names),
                        Readable(change.Field, change.New, names),
                        change.IsHidden)
                    : new AuditFieldChange(change.Field, null, null, change.IsHidden)),
                showsValues);
        });
    }

    private static string? RecordName(AuditLog log, List<AuditFieldChange> changes, Names names) => log switch
    {
        { EntityId: null } or { EntityName: nameof(WorkSettings) } => null, // There is only one row of work settings.
        { EntityName: PageEntity or ReportEntity } => log.EntityId,

        // A record that is gone for good can still be named from its own entry.
        _ => names.Find(log.EntityName, log.EntityId)
            ?? names.Find(nameof(Employee), ValueOf(changes, "EmployeeId"))
            ?? ValueOf(changes, "NameEn")
            ?? $"No. {log.EntityId}",
    };

    private string? Readable(string field, string? value, Names names)
    {
        if (value is null)
        {
            return null;
        }

        if (EntityOfField(field) is { } entity)
        {
            return names.Find(entity, value) ?? $"No. {value}";
        }

        return field.EndsWith("Utc", StringComparison.Ordinal)
            && DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var time)
                ? clock.ToCompanyTime(time).ToString("s", CultureInfo.InvariantCulture)
                : value;
    }

    private static string? EntityOfField(string field) => field switch
    {
        "EmployeeId" or "ManagerEmployeeId" => nameof(Employee),
        "DepartmentId" => nameof(Department),
        "PositionId" => nameof(Position),
        "LeaveTypeId" => nameof(LeaveType),
        "IdentityUserId" => UserAudit.EntityName,
        _ => null,
    };

    private static string? ValueOf(List<AuditFieldChange> changes, string field) =>
        changes.Find(change => change.Field == field) is { } change ? change.New ?? change.Old : null;

    private static List<AuditFieldChange> ReadChanges(string? json)
    {
        if (json is null)
        {
            return [];
        }

        using var document = JsonDocument.Parse(json);
        return
        [
            .. document.RootElement.EnumerateObject().Select(field =>
            {
                var (old, @new) = (Text(field.Value.GetProperty("old")), Text(field.Value.GetProperty("new")));
                return new AuditFieldChange(
                    field.Name, old, @new, old == AuditTrail.HiddenValue || @new == AuditTrail.HiddenValue);
            }),
        ];

        static string? Text(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.String => value.GetString(),
            _ => value.GetRawText(),
        };
    }

    /// <summary>All names for the entries on one page, with one query for each kind of record instead of one for each entry.</summary>
    private async Task<Names> LoadNamesAsync(
        List<(AuditLog Log, List<AuditFieldChange> Changes)> rows, CancellationToken cancellationToken)
    {
        var names = new Names();
        foreach (var (log, changes) in rows)
        {
            names.Need(log.EntityName, log.EntityId);
            names.Need(UserAudit.EntityName, log.ActorUserId);
            foreach (var change in changes)
            {
                if (EntityOfField(change.Field) is { } entity)
                {
                    names.Need(entity, change.Old);
                    names.Need(entity, change.New);
                }
            }
        }

        // These records are named after their employee.
        await FindOwnersAsync(nameof(LeaveRequest), ids => db.LeaveRequests
            .Where(r => ids.Contains(r.Id)).Select(r => new Owned(r.Id, r.EmployeeId)));
        await FindOwnersAsync(nameof(LeaveBalance), ids => db.LeaveBalances
            .Where(b => ids.Contains(b.Id)).Select(b => new Owned(b.Id, b.EmployeeId)));
        await FindOwnersAsync(nameof(AttendanceSession), ids => db.AttendanceSessions
            .Where(s => ids.Contains(s.Id)).Select(s => new Owned(s.Id, s.EmployeeId)));
        await FindOwnersAsync(nameof(Suspension), ids => db.Suspensions
            .Where(s => ids.Contains(s.Id)).Select(s => new Owned(s.Id, s.EmployeeId)));

        // Deleted records keep their name here.
        await FindNamesAsync(nameof(Employee), ids => db.Employees.IgnoreQueryFilters()
            .Where(e => ids.Contains(e.Id)).Select(e => new Named(e.Id, e.FirstNameEn + " " + e.LastNameEn)));
        await FindNamesAsync(nameof(Department), ids => db.Departments.IgnoreQueryFilters()
            .Where(d => ids.Contains(d.Id)).Select(d => new Named(d.Id, d.NameEn)));
        await FindNamesAsync(nameof(Position), ids => db.Positions.IgnoreQueryFilters()
            .Where(p => ids.Contains(p.Id)).Select(p => new Named(p.Id, p.TitleEn)));
        await FindNamesAsync(nameof(LeaveType), ids => db.LeaveTypes.IgnoreQueryFilters()
            .Where(t => ids.Contains(t.Id)).Select(t => new Named(t.Id, t.NameEn)));
        await FindNamesAsync(nameof(PublicHoliday), ids => db.PublicHolidays
            .Where(h => ids.Contains(h.Id)).Select(h => new Named(h.Id, h.NameEn)));

        var userIds = names.TextIds(UserAudit.EntityName);
        if (userIds.Count > 0)
        {
            var users = await db.Users
                .Where(u => userIds.Contains(u.Id))
                .Select(u => new
                {
                    u.Id,
                    u.Email,
                    Employee = db.Employees.IgnoreQueryFilters()
                        .Where(e => e.IdentityUserId == u.Id)
                        .Select(e => e.FirstNameEn + " " + e.LastNameEn)
                        .SingleOrDefault(),
                })
                .ToListAsync(cancellationToken);
            users.ForEach(user => names.Add(UserAudit.EntityName, user.Id, user.Employee ?? user.Email!));
        }

        return names;

        async Task FindOwnersAsync(string entity, Func<List<int>, IQueryable<Owned>> query)
        {
            if (names.Ids(entity) is { Count: > 0 } ids)
            {
                (await query(ids).ToListAsync(cancellationToken)).ForEach(row => names.AddOwner(entity, row.Id, row.EmployeeId));
            }
        }

        async Task FindNamesAsync(string entity, Func<List<int>, IQueryable<Named>> query)
        {
            if (names.Ids(entity) is { Count: > 0 } ids)
            {
                (await query(ids).ToListAsync(cancellationToken)).ForEach(row => names.Add(entity, row.Id.ToString(CultureInfo.InvariantCulture), row.Name));
            }
        }
    }

    private sealed record Owned(int Id, int EmployeeId);

    private sealed record Named(int Id, string Name);

    /// <summary>The records that need a name, and the names found for them.</summary>
    private sealed class Names
    {
        private readonly HashSet<(string Entity, string Id)> _needed = [];
        private readonly Dictionary<(string Entity, string Id), string> _found = [];
        private readonly Dictionary<(string Entity, string Id), string> _owners = [];

        public void Need(string entity, string? id)
        {
            if (id is not null)
            {
                _needed.Add((entity, id));
            }
        }

        public List<string> TextIds(string entity) => [.. _needed.Where(record => record.Entity == entity).Select(record => record.Id)];

        public List<int> Ids(string entity) =>
            [.. TextIds(entity).Select(id => int.TryParse(id, CultureInfo.InvariantCulture, out var number) ? number : 0).Where(id => id > 0)];

        public void Add(string entity, string id, string name) => _found[(entity, id)] = name;

        public void AddOwner(string entity, int id, int employeeId)
        {
            var owner = employeeId.ToString(CultureInfo.InvariantCulture);
            _owners[(entity, id.ToString(CultureInfo.InvariantCulture))] = owner;
            Need(nameof(Employee), owner);
        }

        public string? Find(string entity, string? id) =>
            id is null ? null
            : _owners.TryGetValue((entity, id), out var owner) ? _found.GetValueOrDefault((nameof(Employee), owner))
            : _found.GetValueOrDefault((entity, id));
    }
}
