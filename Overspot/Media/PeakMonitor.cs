using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Overspot;

// The UI samples a snapshot of the meter. No audio buffers or COM interfaces cross threads.
internal sealed class PeakMonitor : IDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly Task worker;
    private readonly object gate = new();
    private MeterFrame latest;
    internal MeterFrame Frame { get { lock (gate) return latest; } }

    internal PeakMonitor()
    {
        worker = Task.Factory.StartNew(Run, CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private void Run()
    {
        var token = stop.Token;
        var filter = new PulseEnvelope();
        var clock = Stopwatch.StartNew();
        bool reported = false;
        while (!token.IsCancellationRequested)
        {
            try
            {
                bool found = CoreAudio.SamplePeaks(token, level =>
                {
                    double dt = clock.Elapsed.TotalSeconds;
                    clock.Restart();
                    filter.Push(level, dt);
                    lock (gate) latest = filter.Frame;
                });
                reported = false;
                if (found) continue;
            }
            catch (Exception ex)
            {
                if (!reported) Log.Error("meter", ex);
                reported = true;
            }
            lock (gate) latest = default;
            filter = new PulseEnvelope();
            token.WaitHandle.WaitOne(1500);
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        _ = worker.ContinueWith(_ => stop.Dispose(), TaskScheduler.Default);
    }
}
