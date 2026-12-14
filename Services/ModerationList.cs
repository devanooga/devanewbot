namespace devanewbot.Services;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using devanewbot.Data.Models;

public record ModerationListRow(DateTime OccurredAt, string Action, string Reason, string Administrator)
{
    public string Key =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{OccurredAt.Ticks}\n{Action}\n{Reason}\n{Administrator}")));

    public ModerationActionKind Kind =>
        Action.StartsWith("Deactivat", StringComparison.OrdinalIgnoreCase) ? ModerationActionKind.Deactivated
        : Action.Contains("channel ban", StringComparison.OrdinalIgnoreCase) ? ModerationActionKind.ChannelBan
        : Action.StartsWith("Remove", StringComparison.OrdinalIgnoreCase) && Action.Contains("post", StringComparison.OrdinalIgnoreCase) ? ModerationActionKind.RemovedMessage
        : ModerationActionKind.Other;

    public static ModerationListRow From(ModerationAction action) =>
        new(action.OccurredAt, action.Action, action.Reason, action.Administrator);

    public ModerationAction ToAction() => new()
    {
        OccurredAt = OccurredAt,
        Kind = Kind,
        Source = ModerationActionSource.Imported,
        Action = Action,
        Reason = Reason,
        Administrator = Administrator
    };

    public void CopyTo(ModerationAction action)
    {
        action.OccurredAt = OccurredAt;
        action.Kind = Kind;
        action.Action = Action;
        action.Reason = Reason;
        action.Administrator = Administrator;
    }
}

public static partial class ModerationList
{
    public record Change(ModerationListRow Row, ModerationAction? Existing);

    public record Comparison(int ListRows, IReadOnlyList<Change> Changes)
    {
        public int AlreadyLogged => ListRows - Changes.Count;
    }

    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2})$")]
    private static partial Regex DatePattern { get; }

    [GeneratedRegex(@"^(\d{1,2}):(\d{2})\s*([AP]M)?\s*(E[SD]T)?$", RegexOptions.IgnoreCase)]
    private static partial Regex TimePattern { get; }

    public static IReadOnlyList<ModerationListRow> Parse(string markdown)
    {
        var rows = new List<ModerationListRow>();
        foreach (var line in markdown.Split('\n'))
        {
            var columns = line.Split('|').Select(column => column.Trim()).ToArray();
            if (columns.Length < 5 || !DatePattern.IsMatch(columns[0]))
            {
                continue;
            }

            rows.Add(new ModerationListRow(
                OccurredAt(columns[0], columns[1]),
                columns[2],
                // A few rows have an extra column between reason and administrator.
                string.Join("; ", columns[3..^1].Where(column => column.Length > 0)),
                columns[^1]));
        }

        return rows;
    }

    public static Comparison Compare(IReadOnlyList<ModerationListRow> listRows, IReadOnlyList<ModerationAction> imported)
    {
        var rows = listRows.Distinct().ToList();
        var logged = imported.Select(ModerationListRow.From).ToHashSet();
        var listed = rows.ToHashSet();
        var unlisted = imported.Where(action => !listed.Contains(ModerationListRow.From(action))).ToList();

        var changes = new List<Change>();
        foreach (var row in rows.Where(row => !logged.Contains(row)))
        {
            var existing = unlisted
                .Select(action => (Action: action, Similarity: Similarity(row, action)))
                .Where(candidate => candidate.Similarity > 0)
                .OrderByDescending(candidate => candidate.Similarity)
                .Select(candidate => candidate.Action)
                .FirstOrDefault();

            if (existing is not null)
            {
                unlisted.Remove(existing);
            }

            changes.Add(new Change(row, existing));
        }

        return new Comparison(rows.Count, changes);
    }

    // Reason and administrator repeat across unrelated entries ("spam" by the same mod), so a row only
    // counts as an edit of an entry when the time or the action text still lines up.
    private static int Similarity(ModerationListRow row, ModerationAction action)
    {
        var sameTime = row.OccurredAt == action.OccurredAt;
        var sameAction = row.Action == action.Action;
        if (!sameTime && !sameAction)
        {
            return 0;
        }

        var matching = new[] { sameTime, sameAction, row.Reason == action.Reason, row.Administrator == action.Administrator }.Count(same => same);
        return matching >= 2 ? matching : 0;
    }

    private static DateTime OccurredAt(string date, string time)
    {
        var day = DateTime.ParseExact(date, "yyyy-MM-dd", null);
        var match = TimePattern.Match(time);
        if (!match.Success)
        {
            return DateTime.SpecifyKind(day.AddHours(5), DateTimeKind.Utc);
        }

        var hour = int.Parse(match.Groups[1].Value);
        var meridiem = match.Groups[3].Value.ToUpperInvariant();
        if (hour < 12 && meridiem == "PM")
        {
            hour += 12;
        }
        else if (hour == 12 && meridiem == "AM")
        {
            hour = 0;
        }

        var offsetHours = match.Groups[4].Value.Equals("EDT", StringComparison.OrdinalIgnoreCase) ? 4 : 5;
        var local = day.AddHours(hour).AddMinutes(int.Parse(match.Groups[2].Value));
        return DateTime.SpecifyKind(local.AddHours(offsetHours), DateTimeKind.Utc);
    }
}
