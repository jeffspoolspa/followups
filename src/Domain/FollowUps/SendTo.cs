using static Domain.RuleBroken;

namespace Domain.FollowUps;

/// <summary>Where a follow-up goes: an email address, a phone number to text, or both. They carry the same link.</summary>
public sealed record SendTo(string? Email, string? Phone = null)
{
    /// <summary>As the office typed them. Refused rather than guessed at, because it can't be unsent.</summary>
    public static SendTo Checked(string? email, string? phone)
    {
        (email, phone) = (Typed(email), Typed(phone));
        Unless(email is not null || phone is not null, "Add an email address or a phone number.");
        Unless(email is null || (email.Split('@') is [{ Length: > 0 }, { Length: > 0 }] && !email.Any(char.IsWhiteSpace)), "That isn't an email address.");
        return new(email, phone is null ? null : PhoneIn(phone) ?? throw new RuleBroken("That isn't a ten-digit phone number."));
    }

    /// <summary>One North American number, always written the same way. Null if it isn't one.</summary>
    public static string? PhoneIn(string? typed)
    {
        if (typed is null || typed.Any(char.IsLetter)) return null;
        string digits = new([.. typed.Where(char.IsAsciiDigit)]);
        if (digits is ['1', ..] && digits.Length == 11) digits = digits[1..];
        return digits.Length == 10 && digits[0] >= '2' && digits[3] >= '2' ? $"({digits[..3]}) {digits[3..6]}-{digits[6..]}" : null;
    }

    public override string ToString() => string.Join(" and ", new[] { Email, Phone }.OfType<string>());

    private static string? Typed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
