using Microsoft.JSInterop;

namespace SevenPos.UI.Login;

/// <summary>
/// Remembers which branch this terminal (this browser) works for, in localStorage.
/// A stand-in for device registration (DISPOSITIVOS in ER rev. 2). It only decides
/// which names the login screen lists: every user still needs their own PIN.
/// </summary>
public class TerminalBranchStore(IJSRuntime js)
{
    private const string Key = "sevenpos.terminalBranchId";

    public async Task<Guid?> GetAsync()
    {
        try
        {
            return Guid.TryParse(await js.InvokeAsync<string?>("localStorage.getItem", Key), out var id) ? id : null;
        }
        catch (Exception e) when (e is JSException or InvalidOperationException or TaskCanceledException)
        {
            return null; // storage blocked or the connection is closing: ask again
        }
    }

    public async Task SetAsync(Guid? branchId)
    {
        try
        {
            if (branchId is { } id) await js.InvokeVoidAsync("localStorage.setItem", Key, id.ToString());
            else await js.InvokeVoidAsync("localStorage.removeItem", Key);
        }
        catch (Exception e) when (e is JSException or InvalidOperationException or TaskCanceledException)
        {
            // Not remembered: the login screen will ask for the branch next time.
        }
    }
}
