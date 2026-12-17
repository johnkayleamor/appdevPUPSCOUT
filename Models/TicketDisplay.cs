namespace appdevPUPSCOUT.Models;

public static class TicketDisplay
{
    public static string CommentAuthor(TicketComment comment, bool showEmail)
    {
        if (showEmail)
        {
            return comment.Author?.Email ?? comment.AuthorId;
        }

        return string.IsNullOrWhiteSpace(comment.AuthorRole) ? "User" : comment.AuthorRole;
    }

    public static string NoteAuthor(TicketNote note, Ticket ticket, bool showEmail)
    {
        if (showEmail)
        {
            return note.Author?.Email ?? note.AuthorId;
        }

        if (note.AuthorId == ticket.ReporterId) return "Reporter";
        if (!string.IsNullOrWhiteSpace(ticket.AssigneeId) && note.AuthorId == ticket.AssigneeId) return "Assignee";
        return "Staff";
    }
}
