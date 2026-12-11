using System;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class LogService : IDisposable
{
    private const int MaxEntries = 2_000;
    private const int UiBatchSize = 256;
    private readonly Channel<LogEntry> _fileQueue = Channel.CreateUnbounded<LogEntry>(new UnboundedChannelOptions
    {
        SingleReader = true,
        AllowSynchronousContinuations = false
    });
    private readonly ConcurrentQueue<LogEntry> _uiQueue = new();
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _fileWriter;
    private int _uiFlushScheduled;
    private int _disposed;

    public ObservableCollection<LogEntry> Entries { get; } = [];
    public event EventHandler<LogEntry>? EntryAdded;

    public LogService() => _fileWriter = Task.Run(FileWriterLoopAsync);

    public void Info(string message) => Write("INFO", message);
    public void Warning(string message) => Write("WARN", message);
    public void Error(string message) => Write("ERRO", message);
    public void Debug(string message) => Write("DEBUG", message);

    public void Write(string level, string message)
    {
        if (Volatile.Read(ref _disposed) != 0) return;

        var entry = new LogEntry(DateTime.Now, level, message);
        _fileQueue.Writer.TryWrite(entry);
        _uiQueue.Enqueue(entry);
        ScheduleUiFlush();
    }

    private void ScheduleUiFlush()
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        if (Interlocked.Exchange(ref _uiFlushScheduled, 1) != 0) return;

        try { dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(FlushUi)); }
        catch { Interlocked.Exchange(ref _uiFlushScheduled, 0); }
    }

    private void FlushUi()
    {
        if (Application.Current?.Dispatcher.CheckAccess() != true)
        {
            Interlocked.Exchange(ref _uiFlushScheduled, 0);
            ScheduleUiFlush();
            return;
        }

        var processed = 0;
        while (processed++ < UiBatchSize && _uiQueue.TryDequeue(out var entry))
        {
            Entries.Add(entry);
            while (Entries.Count > MaxEntries) Entries.RemoveAt(0);
            try { EntryAdded?.Invoke(this, entry); }
            catch { /* A log subscriber must never interrupt the UI pump. */ }
        }

        Interlocked.Exchange(ref _uiFlushScheduled, 0);
        if (!_uiQueue.IsEmpty) ScheduleUiFlush();
    }

    private async Task FileWriterLoopAsync()
    {
        try
        {
            while (await _fileQueue.Reader.WaitToReadAsync(_stopping.Token).ConfigureAwait(false))
            {
                if (!_fileQueue.Reader.TryRead(out var first)) continue;
                var batch = new[] { first }.ToList();

                // Coalesce bursts into one disk write without delaying logs noticeably.
                await Task.Delay(40, _stopping.Token).ConfigureAwait(false);
                while (batch.Count < UiBatchSize && _fileQueue.Reader.TryRead(out var entry)) batch.Add(entry);

                foreach (var group in batch.GroupBy(entry => entry.Timestamp.Date))
                {
                    try
                    {
                        AppPaths.EnsureCreated();
                        var path = Path.Combine(AppPaths.LogDirectory, $"rikeoware-{group.Key:yyyy-MM-dd}.log");
                        var text = string.Join(Environment.NewLine, group.Select(entry => entry.Display)) + Environment.NewLine;
                        File.AppendAllText(path, text);
                    }
                    catch { /* Logging must never prevent the app from operating. */ }
                }
            }
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested) { }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _fileQueue.Writer.TryComplete();
        try
        {
            if (!_fileWriter.Wait(TimeSpan.FromSeconds(2)))
            {
                _stopping.Cancel();
                _fileWriter.Wait(TimeSpan.FromSeconds(1));
            }
        }
        catch { _stopping.Cancel(); }
        _stopping.Dispose();
    }
}
