using System;
using System.Linq;
using appdevPUPSCOUT.Models;


public class ReportViewModel
{
    public int Id { get; set; }
    public string TrackingNumber { get; set; } = "";
    public string Category { get; set; } = "";
    public string Location { get; set; } = "";
    public string Equipment { get; set; } = "";

 
    public string? Status { get; set; }

    public DateTime? CreatedUtc { get; set; }

    public static ReportViewModel FromTicket(Ticket ticket)
    {
        var location = string.Join(" - ", new[]
        {
            ticket.Room?.Floor?.Building?.Name,
            ticket.Room?.Floor?.Name,
            ticket.Room?.Name
        }.Where(part => !string.IsNullOrWhiteSpace(part)));

        return new ReportViewModel
        {
            Id = ticket.Id,
            TrackingNumber = ticket.TrackingNumber,
            Category = ticket.Category.ToString(),
            Location = location,
            Equipment = EquipmentKey.DisplayName(ticket),
            Status = ticket.Status.ToString(),
            CreatedUtc = ticket.CreatedAt
        };
    }
}
