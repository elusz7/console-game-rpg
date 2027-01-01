using ConsoleGameEntities.Helpers;
using Microsoft.Extensions.Logging;

namespace ConsoleGameEntities.Interfaces.Capabilities;

public interface IDamageResolverConfigurable
{
    void ConfigureDamageResolver(ILogger<DamageResolver> logger);
}