using System.Text.RegularExpressions;

namespace RommFrontend.Core.Reports;

/// <summary>
/// Takes what is personal out of text before it can be put in a report: the player's folders, names, computer name, server
/// address, passwords and tokens, email addresses and private network addresses. A report is meant to say what went wrong,
/// not who or where, and the player sees the result before anything is sent.
/// </summary>
public sealed partial class Redactor
{
    private readonly List<(string Find, string Replace)> _literals = [];

    /// <param name="serverUrl">The RomM server's address (the whole address and its host are both removed).</param>
    /// <param name="secrets">Passwords and API tokens.</param>
    /// <param name="names">RomM user names and similar (removed as whole words).</param>
    /// <param name="profileFolder">The player's profile folder, such as C:\Users\steve (shown as "~").</param>
    /// <param name="osUser">The operating system user name.</param>
    /// <param name="machine">This computer's name.</param>
    public Redactor(string? serverUrl, IEnumerable<string?> secrets, IEnumerable<string?> names, string? profileFolder, string? osUser, string? machine)
    {
        // Longest first, so a whole address goes before the host inside it and a folder before the user name inside it.
        List<(string, string)> items = new();
        if (!string.IsNullOrWhiteSpace(profileFolder))
        {
            items.Add((profileFolder.TrimEnd('\\', '/'), "~"));
            items.Add((profileFolder.TrimEnd('\\', '/').Replace('\\', '/'), "~"));
        }
        if (!string.IsNullOrWhiteSpace(serverUrl))
        {
            string trimmed = serverUrl.Trim().TrimEnd('/');
            items.Add((trimmed, "[server]"));
            if (Uri.TryCreate(trimmed.Contains("://") ? trimmed : "http://" + trimmed, UriKind.Absolute, out Uri? uri))
            {
                items.Add((uri.Authority, "[server]"));
                items.Add((uri.Host, "[server]"));
            }
        }
        foreach (string? secret in secrets)
            if (secret is { Length: >= 4 }) items.Add((secret, "[secret]"));

        foreach ((string? find, string? replace) in items.Where(i => i.Item1.Length > 0).OrderByDescending(i => i.Item1.Length))
            _literals.Add((find, replace));

        _words = names.Append(osUser).Append(machine)
            .Where(n => n is { Length: >= 3 })
            .Select(n => n!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(n => n.Length)
            .ToList();
        _machine = machine;
    }

    private readonly List<string> _words;
    private readonly string? _machine;

    /// <summary>The text with the personal parts replaced by short labels such as [server]. Null or blank stays null.</summary>
    public string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string result = text;

        foreach ((string? find, string? replace) in _literals)
            result = result.Replace(find, replace, StringComparison.OrdinalIgnoreCase);

        result = Credentials().Replace(result, "//[credentials]@");
        result = Bearer().Replace(result, "$1 [token]");
        result = Email().Replace(result, "[email]");
        result = PrivateAddress().Replace(result, "[address]");

        foreach (string name in _words)
        {
            string label = string.Equals(name, _machine, StringComparison.OrdinalIgnoreCase) ? "[computer]" : "[user]";
            result = Regex.Replace(result, $@"(?<![\p{{L}}\p{{N}}_]){Regex.Escape(name)}(?![\p{{L}}\p{{N}}_])", label, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        return result;
    }

    [GeneratedRegex(@"//[^/\s:@]+:[^/\s@]+@")]
    private static partial Regex Credentials();

    [GeneratedRegex(@"\b(Bearer|Basic|Token)\s+[A-Za-z0-9._~+/=\-]{8,}", RegexOptions.IgnoreCase)]
    private static partial Regex Bearer();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();

    [GeneratedRegex(@"\b(?:10\.\d{1,3}|192\.168|172\.(?:1[6-9]|2\d|3[01]))\.\d{1,3}\.\d{1,3}\b")]
    private static partial Regex PrivateAddress();
}
