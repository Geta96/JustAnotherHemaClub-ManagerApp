using JustAnotherHemaClub.Models;

namespace JustAnotherHemaClub.Services;

public interface IGoogleSheetsService
{
    // ---- Config (app-wide settings stored on the "Config" sheet) ----

    /// <summary>
    /// Reads <c>MinSupportedAppVersion</c> from the <c>Config</c> sheet (column A = key,
    /// column B = value). Returns <c>null</c> when the sheet/key is missing or unparseable,
    /// so callers treat the gate as disabled rather than locking users out on a bad read.
    /// </summary>
    Task<int?> GetMinSupportedAppVersionAsync();

    Task<List<Fencer>> GetFencersAsync();
    Task AddFencerAsync(Fencer fencer);
    Task UpsertFencerAsync(Fencer fencer);

    Task<List<TrainingSession>> GetTrainingsAsync();
    Task UpsertTrainingAsync(TrainingSession training);
    Task DeleteTrainingAsync(string trainingId);

    Task<List<Payment>> GetAllPaymentsAsync();
    Task<List<Payment>> GetPaymentsAsync(int year, int month);
    Task MarkPaidAsync(Payment payment);

    Task<List<Expense>> GetExpensesAsync(DateTime from, DateTime to);
    Task AddExpenseAsync(Expense expense);

    Task<List<Income>> GetIncomesAsync(DateTime from, DateTime to);
    Task AddIncomeAsync(Income income);

    Task<List<MonthNote>> GetMonthNotesAsync();
    Task UpsertMonthNoteAsync(MonthNote note);

    Task<List<IndividualLesson>> GetIndividualLessonsAsync();
    Task UpsertIndividualLessonAsync(IndividualLesson lesson);

    Task<List<RecurringTrainingRule>> GetRecurringTrainingsAsync();
    Task UpsertRecurringTrainingAsync(RecurringTrainingRule rule);
    Task DeleteRecurringTrainingAsync(string ruleId);

    // ---- Price rules (per-interval pricing for monthly dues) ----
    Task<List<PriceRule>> GetPriceRulesAsync();
    Task UpsertPriceRuleAsync(PriceRule rule);
    Task DeletePriceRuleAsync(string ruleId);

    // ---- Student status history (per-fencer, append-only; mirrors PriceRule windows) ----
    Task<List<StudentStatusChange>> GetStudentStatusChangesAsync();
    Task UpsertStudentStatusChangeAsync(StudentStatusChange change);

    // ---- Tournaments (normalised + versioned) ----

    Task<List<Tournament>> GetTournamentHeadersAsync();
    Task<Tournament?> GetTournamentAsync(string tournamentId);
    Task<List<Match>> GetMatchesAsync(string tournamentId);

    Task UpsertTournamentHeaderAsync(Tournament tournament);
    Task DeleteTournamentAsync(string tournamentId);

    Task UpsertTournamentFencerAsync(string tournamentId, TournamentFencer fencer);
    Task DeleteTournamentFencerAsync(string tournamentId, string fencerId);

    Task UpsertPoolAsync(string tournamentId, Pool pool);
    Task UpsertMatchAsync(string tournamentId, Match match);
    Task DeleteMatchAsync(string tournamentId, string matchId);

    /// <summary>One HTTP call regardless of how many pools ? used by Start Tournament.</summary>
    Task AppendPoolsAsync(string tournamentId, IList<Pool> pools);

    /// <summary>One HTTP call regardless of how many matches ? used by Start Tournament.</summary>
    Task AppendMatchesAsync(string tournamentId, IList<Match> matches);

    Task SaveFinalStandingsAsync(string tournamentId, IList<string> orderedFencerIds);

    /// <summary>One HTTP call regardless of how many fencers ? used by Save Tournament for new tournaments.</summary>
    Task AppendTournamentFencersAsync(string tournamentId, IList<TournamentFencer> fencers);

    // ---- Payment requests ----
    Task<List<PaymentRequest>> GetPaymentRequestsAsync();
    Task UpsertPaymentRequestAsync(PaymentRequest request);

    // ---- News ----
    Task<List<NewsItem>> GetNewsAsync();
    Task AddNewsAsync(NewsItem news);
    Task UpsertNewsAsync(NewsItem news);
    Task DeleteNewsAsync(string newsId);

    // ---- Deleted recurring-training occurrences (tombstones) ----
    // Deleting a materialized TrainingSession row alone isn't enough to keep it
    // deleted: the recurring rule that generated it is still active and will
    // happily regenerate the exact same occurrence on the next materialization
    // pass (e.g. the next app launch). Recording a tombstone here is what the
    // materializer checks before recreating an occurrence.
    Task<List<string>> GetDeletedOccurrenceIdsAsync();
    Task AddDeletedOccurrenceAsync(string occurrenceId);
}
