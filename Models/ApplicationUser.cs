using Microsoft.AspNetCore.Identity;

namespace appdevPUPSCOUT.Models;

public class ApplicationUser : IdentityUser
{
    public bool IsDeactivated { get; set; }
    public PersonnelAvailability Availability { get; set; } = PersonnelAvailability.OffDuty;
    public int? MaxOpenTickets { get; set; }
    public DateTime? LastAssignedAt { get; set; }
}
