using LayoutBundle;
using MSFSBlindAssist.DisplayLayouts;

// LayoutBundle <store folder> <output layouts folder>
//   Exit 0: every file loads and every known module has one, files copied. 1: a check failed, nothing copied. 2: wrong arguments.
// LayoutBundle --a350-display <store folder> <output folder>
//   Exit 0: the A350's display component loads in this build, its files copied. 1: it is missing or does not load, nothing copied.
bool component = args.Length == 3 && args[0] == "--a350-display";
if (!component && args.Length != 2)
{
    Console.Error.WriteLine("Usage: LayoutBundle <store folder> <output layouts folder>");
    Console.Error.WriteLine("       LayoutBundle --a350-display <store folder> <output folder>");
    return 2;
}

var result = component ? A350ComponentBundler.Bundle(args[1], args[2]) : LayoutBundler.Bundle(args[0], args[1], ModuleCatalog.All);
foreach (string line in result.Lines) Console.WriteLine(line);
return result.Ok ? 0 : 1;
