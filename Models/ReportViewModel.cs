using System;


public class ReportViewModel
{
    public string TrackingNumber { get; set; } = "";
    public string Category { get; set; } = "";
    public string Location { get; set; } = "";
    public string Equipment { get; set; } = "";

 
    public string? Status { get; set; }

    public DateTime? CreatedUtc { get; set; }
}
