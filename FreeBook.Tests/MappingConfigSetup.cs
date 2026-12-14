using System.Runtime.CompilerServices;
using Infrastructure.IRepository.ServiceRepository;

namespace FreeBook.Tests;

internal static class MappingConfigSetup
{
    [ModuleInitializer]
    public static void Init() => MappingConfig.Register();
}
