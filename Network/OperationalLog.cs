using System.Globalization;
using System.Text;

namespace OnlineChessGame.Network;

/// <summary>A bounded operational sink. Never pass requests, tokens or exception messages.</summary>
public interface IOperationalLog
{
    void Log(string message);
}

public static class OperationalLog
{
    // Escape delimiters and format/control characters, including bidi and terminal escapes.
    public static string Safe(string? value, int limit = 96, bool field = true)
    {
        var text = new StringBuilder();
        foreach (char c in (value ?? "").Take(limit))
            text.Append(char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ||
                c is '\u2028' or '\u2029' || field && c is ('=' or '[' or ']' or '|' or '"' or '\\') ? '_' : c);
        return text.ToString();
    }

    public static void Write(IOperationalLog? sink, string message)
    {
        string safe = Safe(message, 1024, field: false);
        // Logging must never change admission, persistence or transport outcomes.
        try { Console.WriteLine(safe); } catch { }
        try { sink?.Log(safe); } catch { }
    }
}
