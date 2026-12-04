using Microsoft.NET.HostModel.AppHost;

// Produces a genuine .NET apphost .exe that looks for its managed entry assembly at a
// *relative path* other than "right next to itself" - specifically so
// PartNumberGenerator.exe can sit at the root of a published build while every DLL it
// needs (and the identical exe the SDK's own publish step already produced) stays tucked
// away in app/, matching how the folder is laid out today. `dotnet publish` doesn't
// expose this as a plain CLI option; HostWriter.CreateAppHost is the same primitive the
// SDK uses internally to write every apphost it ever produces, just pointed somewhere
// other than the default.
//
// Rejected alternatives (see publish.sh for the full writeup):
// - Native AOT: cross-OS compilation (Linux host, Windows target) is unsupported.
// - PublishSingleFile: publishes fine cross-OS, but the resulting exe failed to load its
//   own bundled runtime under Wine - a bundle-reading incompatibility, not present here
//   since this technique produces an ordinary (non-bundled) apphost.
if (args.Length != 4)
{
    Console.Error.WriteLine("Usage: AppHostRewriter <apphost-template> <destination-exe> <relative-dll-path> <resource-source-exe>");
    return 1;
}

var (template, destination, relativeDllPath, resourceSource) = (args[0], args[1], args[2], args[3]);

if (!File.Exists(template))
{
    Console.Error.WriteLine($"Apphost template not found: {template}");
    return 1;
}

Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

HostWriter.CreateAppHost(
    appHostSourceFilePath: template,
    appHostDestinationFilePath: destination,
    appBinaryFilePath: relativeDllPath,
    windowsGraphicalUserInterface: true,
    assemblyToCopyResourcesFrom: File.Exists(resourceSource) ? resourceSource : null);

Console.WriteLine($"Wrote {destination} (loads {relativeDllPath})");
return 0;
