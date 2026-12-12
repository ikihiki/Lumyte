using Lumyte.Documentation.Examples;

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

return await SampleProgramCatalog.RunAsync(args[1], args.Skip(2).ToArray());
