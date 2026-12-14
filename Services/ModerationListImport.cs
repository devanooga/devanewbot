namespace devanewbot.Services;

using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using devanewbot.Data;
using devanewbot.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

public class ModerationListImport(
    DevanewbotContext db,
    IHttpClientFactory httpClientFactory,
    IOptions<ModerationOptions> options)
{
    public async Task<ModerationList.Comparison> Preview(CancellationToken cancellationToken = default) =>
        ModerationList.Compare(
            await FetchList(cancellationToken),
            await Imported().AsNoTracking().ToListAsync(cancellationToken));

    public async Task Apply(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        var comparison = ModerationList.Compare(
            await FetchList(cancellationToken),
            await Imported().ToListAsync(cancellationToken));

        foreach (var change in comparison.Changes.Where(change => keys.Contains(change.Row.Key)))
        {
            if (change.Existing is null)
            {
                db.ModerationActions.Add(change.Row.ToAction());
            }
            else
            {
                change.Row.CopyTo(change.Existing);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private IQueryable<ModerationAction> Imported() =>
        db.ModerationActions.Where(action => action.Source == ModerationActionSource.Imported);

    private async Task<IReadOnlyList<ModerationListRow>> FetchList(CancellationToken cancellationToken)
    {
        using var client = httpClientFactory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, options.Value.ListUrl);
        request.Headers.UserAgent.ParseAdd("devanewbot");
        request.Headers.Accept.ParseAdd("application/vnd.github.raw+json");

        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return ModerationList.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
    }
}
