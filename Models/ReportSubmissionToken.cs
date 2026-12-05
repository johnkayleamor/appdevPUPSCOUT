namespace appdevPUPSCOUT.Models;

// One row per accepted report form. The unique (UserId, Token) index makes
// duplicate posts fail without creating a second ticket.
public class ReportSubmissionToken
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
    public int? TicketId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
}
