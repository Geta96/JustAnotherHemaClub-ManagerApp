namespace JustAnotherHemaClub.Models;

/// <summary>
/// One change in a fencer's student status, effective from <see cref="EffectiveDate"/>
/// (inclusive) until superseded by the next change. Mirrors how <see cref="PriceRule"/>
/// windows prices over time, so dues for a given month always use the status that
/// was actually true during that month — never the fencer's current status.
/// </summary>
public class StudentStatusChange
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string FencerId { get; set; } = string.Empty;
    public bool IsStudent { get; set; }
    public DateTime EffectiveDate { get; set; } = DateTime.Today;
}