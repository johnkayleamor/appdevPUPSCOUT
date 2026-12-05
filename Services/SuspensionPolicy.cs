using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Services;

public static class SuspensionPolicy
{
    // A user is suspended only while LockoutEnd is in the future.
    // An expired LockoutEnd means the suspension has ended.
    public static bool IsSuspended(ApplicationUser? user, DateTimeOffset now)
        => user?.LockoutEnd is not null && user.LockoutEnd > now;
}
