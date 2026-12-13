using System.Text;

namespace appdevPUPSCOUT.Models;

// One shared key for a real equipment row or a typed "Other" equipment name.
// Real equipment uses the ID. Other equipment uses the normalized name.
public readonly record struct EquipmentKey(int? EquipmentId, string? OtherNameNormalized)
{
    public bool IsOther => EquipmentId is null;

    public static EquipmentKey ForEquipment(int equipmentId) => new(equipmentId, null);

    public static EquipmentKey ForOther(string? otherName) => new(null, NormalizeOtherName(otherName));

    public static EquipmentKey FromTicket(Ticket ticket)
    {
        if (ticket.EquipmentId is int equipmentId)
        {
            return ForEquipment(equipmentId);
        }

        return new EquipmentKey(null,
            ticket.OtherEquipmentNameNormalized ?? NormalizeOtherName(ticket.OtherEquipmentName));
    }

    public static string CleanOtherName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;

        var normalized = value.Normalize(NormalizationForm.FormC);
        var builder = new StringBuilder(normalized.Length);
        var lastWasSpace = false;

        foreach (var character in normalized.Trim())
        {
            if (char.IsWhiteSpace(character))
            {
                if (!lastWasSpace && builder.Length > 0)
                {
                    builder.Append(' ');
                    lastWasSpace = true;
                }

                continue;
            }

            builder.Append(character);
            lastWasSpace = false;
        }

        return builder.ToString().TrimEnd();
    }

    public static string NormalizeOtherName(string? value)
        => CleanOtherName(value).ToLowerInvariant();

    public static bool IsValidOtherName(string? value)
    {
        var cleaned = CleanOtherName(value);
        if (cleaned.Length is < 3 or > 60) return false;

        const string allowedPunctuation = ".,'\"-_/&()#+:;?!@%*[]{}";

        foreach (var character in cleaned)
        {
            if (char.IsControl(character) || character is '<' or '>') return false;
            if (char.IsLetterOrDigit(character) || character == ' ' || allowedPunctuation.Contains(character))
            {
                continue;
            }

            return false;
        }

        return true;
    }

    public static string DisplayBaseName(Ticket ticket)
    {
        if (ticket.EquipmentId is int)
        {
            return string.IsNullOrWhiteSpace(ticket.Equipment?.Name)
                ? "Unknown equipment"
                : ticket.Equipment!.Name;
        }

        var otherName = CleanOtherName(ticket.OtherEquipmentName);
        return string.IsNullOrWhiteSpace(otherName) ? "Other" : otherName;
    }

    public static string DisplayName(Ticket ticket)
        => ticket.EquipmentId is null
            ? $"{DisplayBaseName(ticket)} (other)"
            : DisplayBaseName(ticket);
}
