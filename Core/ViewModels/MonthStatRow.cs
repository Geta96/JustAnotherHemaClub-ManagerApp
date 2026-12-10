using System.Globalization;
using JustAnotherHemaClub.Services;

namespace JustAnotherHemaClub.ViewModels;

public class MonthStatRow
{
    public int Year { get; init; }
    public int Month { get; init; }
    public string Title => new DateTime(Year, Month, 1).ToString("yyyy MMMM",
        Translations.CurrentLanguage == AppLanguage.Hungarian ? new CultureInfo("hu-HU") : CultureInfo.InvariantCulture);

    public decimal Income { get; init; }
    public decimal Expenses { get; init; }
    public decimal Balance => Income - Expenses;

    public int Sessions { get; init; }
    public double AvgAttendance { get; init; }

    public string SessionsText =>
        $"{Sessions} " + (Sessions == 1 ? Translations.T("Stats_Session") : Translations.T("Stats_Sessions"));
    public string IncomeText => $"{Translations.T("Stats_In")} {Income:N0}";
    public string ExpensesText => $"{Translations.T("Stats_Out")} {Expenses:N0}";
}
