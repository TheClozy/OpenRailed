using global::Android.OS;
using System.Runtime.ExceptionServices;

namespace OpenRailed.Mobile;

internal sealed class AudioLifecycleThread : IDisposable
{
    private readonly HandlerThread thread = new("Game audio lifecycle");
    private readonly Handler handler;

    public AudioLifecycleThread()
    {
        thread.Start();
        handler = new Handler(thread.Looper!);
    }

    public void Invoke(Action action)
    {
        using var completed = new ManualResetEventSlim();
        Exception? failure = null;
        if (!handler.Post(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                completed.Set();
            }
        })) throw new InvalidOperationException("The audio lifecycle thread is unavailable.");
        completed.Wait();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    public void Dispose()
    {
        thread.QuitSafely();
        thread.Join();
        handler.Dispose();
        thread.Dispose();
    }
}
