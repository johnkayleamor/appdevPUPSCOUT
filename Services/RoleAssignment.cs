using Microsoft.AspNetCore.Identity;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Services;

public static class RoleAssignment
{
    public const string AdminRole = "Admin";

    // A user should have one role. For legacy multi-role users, Admin wins
    // so the last-active-admin check stays safe.
    public static string GetSingleRole(IReadOnlyList<string> roles)
    {
        if (roles.Count == 0)
        {
            return string.Empty;
        }

        if (roles.Count == 1)
        {
            return roles[0];
        }

        if (roles.Contains(AdminRole, StringComparer.Ordinal))
        {
            return AdminRole;
        }

        return roles.OrderBy(item => item, StringComparer.Ordinal).First();
    }

    // Replace every current role with one role, so each user has exactly one.
    public static async Task<IReadOnlyList<string>> SetSingleRoleAsync(
        UserManager<ApplicationUser> userManager,
        ApplicationUser user,
        string role,
        bool updateSecurityStamp = true)
    {
        var oldRoles = (await userManager.GetRolesAsync(user)).ToList();

        if (oldRoles.Count > 0)
        {
            var removeResult = await userManager.RemoveFromRolesAsync(user, oldRoles);
            EnsureSuccess(removeResult, "remove old roles");
        }

        var addResult = await userManager.AddToRoleAsync(user, role);
        EnsureSuccess(addResult, "add the new role");

        if (updateSecurityStamp)
        {
            await userManager.UpdateSecurityStampAsync(user);
        }

        // Guard: a user must never keep two roles.
        var finalRoles = await userManager.GetRolesAsync(user);
        if (finalRoles.Count != 1 || !string.Equals(finalRoles[0], role, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"User {user.Id} must have exactly one role after the change.");
        }

        return oldRoles;
    }

    private static void EnsureSuccess(IdentityResult result, string action)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not {action}: {string.Join("; ", result.Errors.Select(error => error.Description))}");
        }
    }
}
