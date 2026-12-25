namespace VibeCast.Core;

public static class Aside
{
    /// <summary>
    /// Begins something on another thread and waits for its answer, but not for ever. For what may hold up its caller before it even returns a task, as Windows' Bluetooth does
    /// while a remote comes and goes: that once froze the picture for 12 seconds.
    /// </summary>
    public static Task<T> Run<T>(Func<Task<T>> what, TimeSpan patience) => Task.Run(what).WaitAsync(patience);
}
