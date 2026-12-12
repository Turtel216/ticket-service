using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Ticketing.IntegrationTests;

/// <summary>
/// Runs <paramref name="interrupt"/> once, just before the first SaveChanges of the host it is added to:
/// after a request has read its rows, before it writes them back. Lets a test lose a race on purpose,
/// every time, instead of hoping two requests interleave.
/// </summary>
internal sealed class BeforeSaveInterceptor(Func<CancellationToken, Task> interrupt) : SaveChangesInterceptor
{
    private int _fired;

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _fired, 1) == 0)
        {
            await interrupt(cancellationToken);
        }

        return result;
    }
}
