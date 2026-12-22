using System.Reflection;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// Finds the A350's display component beside the app and refuses one built for another version of it. The component is closed: the
/// release and preview builds put it there (tools/LayoutBundle), a build from the public source has none, and the A350 then says
/// its displays are not available. Everything else of the A350 works without it.
/// </summary>
public static class A350EngineLoader
{
    public const string FolderName = "a350-display", FileName = "A350DisplayEngine.dll";

    public const string Missing = "this build of MSFSBA has no A350 display component";
    public const string OtherVersion = "the A350 display component is for another version of MSFSBA";
    public const string Unreadable = "the A350 display component could not be loaded";

    /// <summary>The component's folder beside the app.</summary>
    public static string DefaultFolder => Path.Combine(AppContext.BaseDirectory, FolderName);

    /// <summary>The component in <paramref name="folder"/>; throws <see cref="A350EngineException"/> with why there is none to
    /// use.</summary>
    public static IA350DisplayEngineFactory Load(string folder)
    {
        string path = Path.GetFullPath(Path.Combine(folder, FileName));
        if (!File.Exists(path)) throw new A350EngineException(Missing);
        try
        {
            // LoadFrom: the component's own libraries lie beside it.
            var assembly = Assembly.LoadFrom(path);
            Check(assembly.GetCustomAttribute<A350EngineContractAttribute>()?.Version);
            var type = assembly.GetExportedTypes().Single(t => t.IsClass && !t.IsAbstract && typeof(IA350DisplayEngineFactory).IsAssignableFrom(t));
            var factory = (IA350DisplayEngineFactory)Activator.CreateInstance(type)!;
            factory.CheckLibraries();
            return factory;
        }
        catch (Exception ex) when (ex is not A350EngineException)
        {
            throw new A350EngineException(Unreadable, ex);
        }
    }

    /// <summary>Refuses a component whose contract is not this build's, or that names none.</summary>
    internal static void Check(int? version)
    {
        if (version != A350EngineContract.Version) throw new A350EngineException(OtherVersion);
    }
}
