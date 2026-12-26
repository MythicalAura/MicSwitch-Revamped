using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;

[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]

[assembly: InternalsVisibleTo("MicSwitch.Tests")]
// Required for Moq/Castle DynamicProxy to create proxies over generics with internal
// type arguments (e.g. IConfigProvider<MicSwitchConfig>) - see Moq's FAQ.
[assembly: InternalsVisibleTo("DynamicProxyGenAssembly2")]

[assembly: AssemblyProduct("MicSwitch-Revamped")]
[assembly: AssemblyVersion("0.1.4.0")]
[assembly: AssemblyFileVersion("0.1.4.0")]
[assembly: AssemblyMetadata("SquirrelAwareVersion", "1")]
[assembly: System.Runtime.Versioning.SupportedOSPlatformAttribute("Windows10.0.20348.0")]
