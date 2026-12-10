using Microsoft.UI.Dispatching;
using SonyHub.Logic;

namespace SonyHub.WinUI.Services;

internal sealed class WinUiDispatcher : IUiDispatcher
{
    private readonly DispatcherQueue _queue;

    public WinUiDispatcher(DispatcherQueue queue)
    {
        _queue = queue;
    }

    public void Post(Action action)
    {
        if (_queue.HasThreadAccess)
        {
            action();
            return;
        }
        _queue.TryEnqueue(() => action());
    }
}
