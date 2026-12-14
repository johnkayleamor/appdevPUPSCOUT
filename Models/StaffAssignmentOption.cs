namespace appdevPUPSCOUT.Models;

public class StaffAssignmentOption
{
    public ApplicationUser User { get; set; } = null!;
    public PersonnelAvailability Availability { get; set; }
    public int OpenTickets { get; set; }
    public int MaxOpenTickets { get; set; }
    public string DisplayName => $"{User.Email} - {Availability} ({OpenTickets}/{MaxOpenTickets} open)";
}
