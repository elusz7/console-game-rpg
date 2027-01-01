using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;

namespace ConsoleGame.Diagnostics.Random;

public sealed class EnchantmentSuccessRandom(int seed) : IRandomProvider
{
    private readonly System.Random _random = new(seed);
    private bool _forceSuccess;
    private IRandomProvider? _runtimeRandom;
    public void UseRuntimeRandom(IRandomProvider random)
    {
        if (_forceSuccess) throw new InvalidOperationException("Pending forced enchantment roll.");
        _runtimeRandom = random ?? throw new ArgumentNullException(nameof(random));
    }
    public void ForceNextEnchantSuccess() => _forceSuccess = true;
    public int Next() => _runtimeRandom?.Next() ?? _random.Next();
    public int Next(int maxValue) => _runtimeRandom?.Next(maxValue) ?? _random.Next(maxValue);
    public int Next(int minValue, int maxValue) => _runtimeRandom?.Next(minValue, maxValue) ?? _random.Next(minValue, maxValue);
    public double NextDouble()
    {
        if (!_forceSuccess) return _runtimeRandom?.NextDouble() ?? _random.NextDouble();
        _forceSuccess = false;
        return 0.999999;
    }
}