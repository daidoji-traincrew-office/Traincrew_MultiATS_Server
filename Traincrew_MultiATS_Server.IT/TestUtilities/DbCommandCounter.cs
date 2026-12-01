using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Traincrew_MultiATS_Server.IT.TestUtilities;

/// <summary>指定したDIスコープのDbContextだけを計測し、共有ホストのスケジューラーを除く。</summary>
public sealed class DbCommandCounter : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private readonly DbContext _context;
    private readonly IDisposable _listeners;
    private IDisposable? _commands;
    private int _count;

    public DbCommandCounter(DbContext context)
    {
        _context = context;
        _listeners = DiagnosticListener.AllListeners.Subscribe(this);
    }

    public int Count => Volatile.Read(ref _count);

    public void OnNext(DiagnosticListener listener)
    {
        if (listener.Name == "Microsoft.EntityFrameworkCore")
        {
            _commands = listener.Subscribe(this, name => name == RelationalEventId.CommandExecuted.Name);
        }
    }

    public void OnNext(KeyValuePair<string, object?> entry)
    {
        if (entry.Value is CommandExecutedEventData data && ReferenceEquals(data.Context, _context))
        {
            Interlocked.Increment(ref _count);
        }
    }

    public void OnCompleted() { }
    public void OnError(System.Exception error) { }

    public void Dispose()
    {
        _commands?.Dispose();
        _listeners.Dispose();
    }
}
