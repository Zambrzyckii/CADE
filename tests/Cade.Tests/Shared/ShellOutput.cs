using System.Globalization;
using System.Text;

namespace Cade.Tests.Shared;

internal sealed class ShellOutput
{
    public Dictionary<(int Index, string Key), (int Code, string Value)> Reads { get; } = [];

    public Dictionary<int, (int Code, string Value)> Repeated { get; } = [];

    public static ShellOutput Parse(string stdout)
    {
        var output = new ShellOutput();
        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(' ');
            if (parts[0] == "K" && parts.Length == 5)
            {
                output.Reads[(int.Parse(parts[1], CultureInfo.InvariantCulture), parts[2])] =
                    (int.Parse(parts[3], CultureInfo.InvariantCulture), Decode(parts[4]));
            }
            else if (parts[0] == "R" && parts.Length == 4)
            {
                output.Repeated[int.Parse(parts[1], CultureInfo.InvariantCulture)] =
                    (int.Parse(parts[2], CultureInfo.InvariantCulture), Decode(parts[3]));
            }
        }

        return output;
    }

    private static string Decode(string base64) => Encoding.UTF8.GetString(Convert.FromBase64String(base64));
}
