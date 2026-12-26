using System.Threading;

namespace ConsoleGame.Diagnostics.Random;

// Register one instance alongside the diagnostic random provider. Each simulation
// owns its stream. Nested scopes must be disposed in reverse creation order.
public sealed class DiagnosticRandomContext
{
    private readonly AsyncLocal<SimulationScope?> _current = new();

    public SimulationScope? Current => _current.Value;

    public SimulationScope BeginSimulation(int seed)
    {
        _current.Value?.EnsureActive();
        var scope = new SimulationScope(this, _current.Value, seed, isEvent: false);
        _current.Value = scope;
        return scope;
    }

    // Event scopes suspend the parent generator; draws still count toward the
    // owning simulation. A nested independent simulation retains its own count.
    public SimulationScope BeginEvent(int seed)
    {
        var parent = Current ?? throw new InvalidOperationException("An event requires an active diagnostic simulation.");
        parent.EnsureActive();
        var scope = new SimulationScope(this, parent, seed, isEvent: true);
        _current.Value = scope;
        return scope;
    }

    public sealed class SimulationScope : IDisposable
    {
        private readonly DiagnosticRandomContext _owner;
        private readonly SimulationScope? _previous;
        private readonly int _threadId = Environment.CurrentManagedThreadId;
        private bool _disposed;

        internal SimulationScope(DiagnosticRandomContext owner, SimulationScope? previous, int seed, bool isEvent)
        {
            IsEvent = isEvent;
            _owner = owner;
            _previous = previous;
            Seed = seed;
            Generator = new System.Random(seed);
        }

        public int Seed { get; }
        public bool IsEvent { get; }
        internal SimulationScope SimulationRoot => IsEvent ? _previous!.SimulationRoot : this;
        public long DrawCount { get; private set; }
        internal System.Random Generator { get; }

        internal void EnsureActive()
        {
            if (_disposed || !ReferenceEquals(_owner.Current, this))
                throw new InvalidOperationException("The diagnostic random simulation scope is not active.");

            if (_threadId != Environment.CurrentManagedThreadId)
                throw new InvalidOperationException("A diagnostic random simulation must execute on its owning thread.");
        }

        internal void RecordDraw()
        {
            DrawCount = checked(DrawCount + 1);
            if (IsEvent) _previous!.RecordDraw();
        }

        public void Dispose()
        {
            if (_disposed) return;

            EnsureActive();
            _owner._current.Value = _previous;
            _disposed = true;
        }
    }
}
