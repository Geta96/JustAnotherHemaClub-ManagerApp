using CommunityToolkit.Mvvm.ComponentModel;
using JustAnotherHemaClub.Models;
using JustAnotherHemaClub.Services;

namespace JustAnotherHemaClub.ViewModels;

public partial class TournamentRow : ObservableObject
{
    public Tournament Tournament { get; }

    public TournamentRow(Tournament tournament) => Tournament = tournament;

    public string Id => Tournament.Id;
    public string Name => string.IsNullOrWhiteSpace(Tournament.Name) ? Translations.T("Tournaments_Unnamed") : Tournament.Name;
    public int FencerCount => Tournament.Fencers.Count(f => !f.IsWithdrawn);
    public string FencerCountText => $"{FencerCount} {(FencerCount == 1 ? Translations.T("Tournaments_FencerSingular") : Translations.T("Tournaments_FencerPlural"))}";
    public string CreatedAtText => Tournament.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd");

    public string StateText => Tournament.State switch
    {
        TournamentState.Setup                 => Translations.T("Tournaments_State_Setup"),
        TournamentState.PoolsInProgress       => Translations.T("Tournaments_State_PoolsInProgress"),
        TournamentState.PoolsClosed           => Translations.T("Tournaments_State_PoolsClosed"),
        TournamentState.EliminationInProgress => Translations.T("Tournaments_State_EliminationInProgress"),
        TournamentState.Finished              => Translations.T("Tournaments_State_Finished"),
        _                                     => Translations.T("Tournaments_State_Unknown")
    };

    public string StateBadgeColor => Tournament.State switch
    {
        TournamentState.Setup    => "#8A8A8A",
        TournamentState.Finished => "#1F8A2E",
        _                        => "#476FB5"
    };
}
