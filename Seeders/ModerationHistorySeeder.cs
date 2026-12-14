namespace devanewbot.Seeders;

using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using devanewbot.Data;
using devanewbot.Data.Models;
using devanewbot.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

public class ModerationHistorySeeder(DevanewbotContext db, ILogger<ModerationHistorySeeder> logger) : ISeeder
{
    public async Task Seed(CancellationToken cancellationToken = default)
    {
        if (await db.ModerationActions.AnyAsync(action => action.Source == ModerationActionSource.Imported, cancellationToken))
        {
            return;
        }

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("administrative-actions.md")!;
        using var reader = new StreamReader(stream);
        var actions = ModerationList.Parse(await reader.ReadToEndAsync(cancellationToken)).Select(row => row.ToAction()).ToList();

        db.ModerationActions.AddRange(actions);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Imported {Count} moderation actions from administrative-actions.md", actions.Count);
    }
}
