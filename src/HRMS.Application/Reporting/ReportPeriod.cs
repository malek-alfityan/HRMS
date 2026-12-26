namespace HRMS.Application.Reporting;

/// <summary>The period of the dashboard and the reports, both days included.</summary>
public readonly record struct ReportPeriod(DateOnly From, DateOnly To)
{
    /// <summary>One day shows the hours worked; a longer period shows the hours that are missing.</summary>
    public bool IsOneDay => From == To;

    /// <summary>What the user typed. Without dates it is this month until today; dates the wrong way round are swapped.</summary>
    public static ReportPeriod Create(DateOnly? from, DateOnly? to, DateOnly today)
    {
        var last = to ?? today;
        var first = from ?? new DateOnly(last.Year, last.Month, 1);
        return first <= last ? new ReportPeriod(first, last) : new ReportPeriod(last, first);
    }
}
