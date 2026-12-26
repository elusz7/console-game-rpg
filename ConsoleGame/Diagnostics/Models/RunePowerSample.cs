using ConsoleGameEntities.Models.Runes;

namespace ConsoleGame.Diagnostics.Models;

public readonly record struct RunePowerSample(Rune Rune, int Tier, int Power);