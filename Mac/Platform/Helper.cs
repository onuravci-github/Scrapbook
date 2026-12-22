namespace Scrapbook.Core;

/// <summary>
/// One background thread for one service of macOS. Finder icons, Quick Look and the picture converter live in other processes, and a call
/// can wait for them without end (seen on a Mac without a graphics card). Then only this thread waits: whoever asked gets a substitute
/// after the limit, and until the service answers again everybody else gets it at once. The thread never keeps the app from ending.
/// </summary>
sealed class Helper(string name, int limitMs)
{
    readonly Queue<Action> jobs = new();
    Thread thread;
    long since;   // when the running job began, 0 = none
    bool told;

    bool Stuck => Interlocked.Read(ref since) is var t && t != 0 && Environment.TickCount64 - t > limitMs;

    /// <summary>The job's result, or <paramref name="otherwise"/> when it fails or takes too long. The caller waits; best not the UI thread.</summary>
    public T Ask<T>(Func<T> job, T otherwise = default)
    {
        if (Thread.CurrentThread == thread) return job();
        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (jobs)
        {
            if (Stuck) return otherwise;
            jobs.Enqueue(() =>
            {
                if (answer.Task.IsCompleted) return;   // nobody waits any more
                try { answer.TrySetResult(job()); }
                catch (Exception e) { Store.Log(name + ": " + e.Message); answer.TrySetResult(otherwise); }
            });
            if (thread == null) (thread = new Thread(Work) { IsBackground = true, Name = name }).Start();
            Monitor.Pulse(jobs);
        }
        while (!answer.Task.Wait(50))
            if (Stuck && answer.TrySetResult(otherwise))
                lock (jobs) if (!told) { told = true; Store.Log($"{name}: macOS has not answered for {limitMs / 1000} s, going on without it"); }
        return answer.Task.Result;
    }

    void Work()
    {
        while (true)
        {
            Action job;
            lock (jobs) { while (jobs.Count == 0) Monitor.Wait(jobs); job = jobs.Dequeue(); }
            Interlocked.Exchange(ref since, Environment.TickCount64);
            job();
            Interlocked.Exchange(ref since, 0);
        }
    }
}
