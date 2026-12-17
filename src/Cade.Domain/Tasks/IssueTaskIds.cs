using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Cade.Domain.Tasks;

public static class IssueTaskIds
{
    public const string Marker = "-issue-";

    internal const int MaxNumberDigits = 9;

    public static TaskId For(string project, int number)
    {
        if (!TaskId.TryParse(project, out _))
        {
            throw new ArgumentException($"Project '{project}' must be lowercase words joined by '-'.", nameof(project));
        }

        if (number < 1)
        {
            throw new ArgumentException($"Issue number {number} must be at least 1.", nameof(number));
        }

        return TaskId.Parse(project + Marker + number.ToString(CultureInfo.InvariantCulture));
    }

    public static string? ReservedMessage(TaskId id) =>
        TryRead(id, out _, out _) ? $"Task id '{id.Value}' is reserved for issue tasks." : null;

    public static bool TryRead(TaskId id, [NotNullWhen(true)] out string? project, out int number)
    {
        project = null;
        number = 0;
        var value = id.Value;
        var marker = value.LastIndexOf(Marker, StringComparison.Ordinal);
        if (marker <= 0 || !TaskId.TryParse(value[..marker], out _))
        {
            return false;
        }

        var digits = value[(marker + Marker.Length)..];
        if (digits.Length is 0 or > MaxNumberDigits
            || digits[0] == '0'
            || !digits.All(char.IsAsciiDigit)
            || !int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out number))
        {
            number = 0;
            return false;
        }

        project = value[..marker];
        return true;
    }
}
