#if !LUMYTE_BROWSER_HOST
using Lumyte.Documentation.Examples;
#endif

#if LUMYTE_HELPER_HOST
return await SampleProgramCatalog.RunAsync("features/development/cef-helper.md#workflow", args);
#elif LUMYTE_PROBE_HOST
return await SampleProgramCatalog.RunAsync("features/development/cef-probe.md#workflow", args);
#elif LUMYTE_BROWSER_HOST
if (!OperatingSystem.IsBrowser())
{
    throw new PlatformNotSupportedException("The Browser host requires WebAssembly.");
}

await Lumyte.Documentation.Runner.BrowserSampleHost.StartAsync(args);
return 0;
#else

if (args is ["--list"])
{
    foreach (string id in SampleProgramCatalog.Keys)
    {
        Console.WriteLine(id);
    }

    return 0;
}

if (args.Length < 2 || args[0] != "--id" || !SampleProgramCatalog.Keys.Contains(args[1], StringComparer.Ordinal))
{
    Console.Error.WriteLine("Usage: --list | --id <document#example>");
    return 1;
}

string[] sampleArguments = args.Skip(2).ToArray();
#if !LUMYTE_AOT_HOST
if (SampleProgramCatalog.BrowserKeys.Contains(args[1], StringComparer.Ordinal))
{
    if (sampleArguments.FirstOrDefault() != "--verify")
    {
        return await Lumyte.Documentation.Runner.BrowserSampleServer.RunAsync(args[1], sampleArguments);
    }

    if (SampleProgramCatalog.BrowserOnlyKeys.Contains(args[1], StringComparer.Ordinal))
    {
        Console.Error.WriteLine("This sample must run in Browser; use its page controls.");
        return 1;
    }

    sampleArguments = sampleArguments.Skip(1).ToArray();
}

#endif
return await SampleProgramCatalog.RunAsync(args[1], sampleArguments);

#endif
