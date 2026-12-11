using Microsoft.Copilot;

namespace Jolish.Services;

/// <summary>One live Copilot session for a multi-turn conversation; deleted when disposed.</summary>
internal sealed class ChatSession(CopilotClient client, CopilotSession session) : IAsyncDisposable
{
    public async Task<string> SendAsync(string prompt, Action<string> onDelta, CancellationToken ct)
    {
        try
        {
            return await CopilotService.SendStreamingAsync(session, prompt, onDelta, ct);
        }
        catch (OperationCanceledException)
        {
            await CopilotService.AbortQuietlyAsync(session);
            throw;
        }
    }

    public ValueTask DisposeAsync() => new(CopilotService.DeleteQuietlyAsync(client, session));
}
