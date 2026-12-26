using System.Collections.ObjectModel;

namespace ConsoleGameEntities.Models.Combat;

public sealed class ActionLogger
{
    private static long _lastSequence;

    private Dictionary<long, string>? _actionItems;

    private IReadOnlyDictionary<long, string>? _readOnlyActionItems;

    public IReadOnlyDictionary<long, string> ActionItems
        => _readOnlyActionItems ??= new ReadOnlyDictionary<long, string>(GetOrCreateActionItems());

    private Dictionary<long, string> GetOrCreateActionItems()
        => _actionItems ??= new Dictionary<long, string>();

    public void Log(string action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);

        var sequence = Interlocked.Increment(ref _lastSequence);

        GetOrCreateActionItems().Add(sequence, action);
    }

    public void Clear()
    {
        _actionItems?.Clear();
    }
}