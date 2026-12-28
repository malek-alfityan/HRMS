using System.ComponentModel.DataAnnotations;
using System.Globalization;

using HRMS.Application.Common;
using HRMS.Domain.Common;
using HRMS.Infrastructure.Persistence.Seeding;

namespace HRMS.Web.Services;

/// <summary>
/// "HRMS.Web --setup": asks a few questions in the console window, then prepares an empty production database.
/// The passwords are never shown, logged or kept in a file.
/// </summary>
/// <param name="readPassword">Reads one line without showing it. Null when there is no more input.</param>
public sealed class SetupCommand(IServiceProvider services, TextReader input, TextWriter output, Func<string?> readPassword)
{
    public const string Argument = "--setup";

    private const string DateFormat = "yyyy-MM-dd";

    public static SetupCommand ForConsole(IServiceProvider services) =>
        new(services, Console.In, Console.Out, () => Console.IsInputRedirected ? Console.In.ReadLine() : ReadHiddenLine());

    /// <returns>The exit code of the program: 0 only when the setup was done.</returns>
    public async Task<int> RunAsync()
    {
        switch (await services.GetSetupStateAsync())
        {
            case SetupState.NeedsMigrations:
                output.WriteLine("The database is missing or not up to date. Apply the migrations first, then run the setup again.");
                return 1;
            case SetupState.AlreadyDone:
                output.WriteLine("This database already has accounts, so nothing was changed. The Admin adds the others in the system.");
                return 1;
        }

        try
        {
            var answers = await AskAsync();
            await services.RunFirstSetupAsync(answers);
        }
        catch (EndOfStreamException)
        {
            output.WriteLine("The setup was stopped. Nothing was saved.");
            return 1;
        }
        catch (DomainException error)
        {
            output.WriteLine($"{error.Message} Nothing was saved. Please run the setup again.");
            return 1;
        }

        output.WriteLine();
        output.WriteLine("Done. Added: the roles, the leave types, the Human Resources department and the two accounts.");
        output.WriteLine("Both users choose a new password at the first sign-in.");
        return 0;
    }

    private async Task<FirstSetupInput> AskAsync()
    {
        output.WriteLine("First setup of HRMS. Nothing is saved before the last answer.");
        output.WriteLine();
        output.WriteLine("1. The Admin, who manages the accounts and the work hours");
        var adminEmail = Ask("Email", IsEmail, UserMessages.AccountEmailNotValid);
        var adminPassword = await AskPasswordAsync();

        output.WriteLine();
        output.WriteLine("2. The first HR Manager, who adds the other employees");
        var firstName = Ask("First name (English)", _ => true, string.Empty);
        var lastName = Ask("Last name (English)", _ => true, string.Empty);
        var hrEmail = Ask(
            "Work email",
            text => IsEmail(text) && !string.Equals(text, adminEmail, StringComparison.OrdinalIgnoreCase),
            "Please enter a valid email address, different from the Admin's.");
        var hireDate = Ask($"Hire date ({DateFormat})", text => ParseDate(text) is not null, "Please enter a date such as 2024-03-31.");

        return new FirstSetupInput(
            adminEmail, adminPassword, firstName, lastName, hrEmail, ParseDate(hireDate)!.Value, await AskPasswordAsync());
    }

    private string Ask(string question, Func<string, bool> isValid, string problem)
    {
        while (true)
        {
            output.Write($"   {question}: ");
            var answer = (input.ReadLine() ?? throw new EndOfStreamException()).Trim();
            if (answer.Length > 0 && isValid(answer))
            {
                return answer;
            }

            output.WriteLine($"   {(answer.Length == 0 ? "Please enter a value." : problem)}");
        }
    }

    private async Task<string> AskPasswordAsync()
    {
        while (true)
        {
            var password = AskHidden("Temporary password (not shown)");
            if (!await services.IsPasswordAllowedAsync(password))
            {
                output.WriteLine("   Use at least 8 characters, with an uppercase letter, a lowercase letter, a number and a symbol.");
            }
            else if (AskHidden("The same password again") != password)
            {
                output.WriteLine("   The two passwords are not the same.");
            }
            else
            {
                return password;
            }
        }
    }

    private string AskHidden(string question)
    {
        output.Write($"   {question}: ");
        var answer = readPassword() ?? throw new EndOfStreamException();
        output.WriteLine();
        return answer;
    }

    private static bool IsEmail(string text) => new EmailAddressAttribute().IsValid(text);

    private static DateOnly? ParseDate(string text) =>
        DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static string ReadHiddenLine()
    {
        var typed = new List<char>();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                return new string([.. typed]);
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (typed.Count > 0)
                {
                    typed.RemoveAt(typed.Count - 1);
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                typed.Add(key.KeyChar);
            }
        }
    }
}
