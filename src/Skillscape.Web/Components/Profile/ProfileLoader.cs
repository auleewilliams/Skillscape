using Skillscape.Core.Entities;

namespace Skillscape.Web.Components.Profile;

/// <summary>Tracks one profile page's latest read, including retries and changes of route.</summary>
internal sealed class ProfileLoader : IDisposable
{
    private CancellationTokenSource? _pending;

    internal TeamMember? Member { get; private set; }
    internal bool Loading => _pending is not null;
    internal bool Failed { get; private set; }
    internal bool NotFound => !Loading && !Failed && Member is null;

    internal async Task LoadAsync(Guid memberId, ILogger logger, Func<CancellationToken, Task<TeamMember?>> read)
    {
        _pending?.Cancel();
        using var request = new CancellationTokenSource();
        _pending = request;
        Member = null;
        Failed = false;
        try
        {
            var member = await read(request.Token);
            if (!request.IsCancellationRequested)
            {
                Member = member;
            }
        }
        catch (Exception) when (request.IsCancellationRequested)
        {
            // A superseded read must not change the state of the current profile.
        }
        catch (Exception error)
        {
            logger.LogError(error, "Could not load member {MemberId}.", memberId);
            Failed = true;
        }
        finally
        {
            if (_pending == request)
            {
                _pending = null;
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => _pending?.Cancel();
}
