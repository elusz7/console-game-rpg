using ConsoleGameEntities.Helpers;
using Microsoft.Extensions.Logging;

namespace ConsoleGameEntities.Interfaces.Attributes;

public interface IDamageResolverConfigurable
{
    void ConfigureDamageResolver(ILogger<DamageResolver> logger);
}