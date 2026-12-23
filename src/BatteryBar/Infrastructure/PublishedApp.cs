using System.Reflection;
using System.Runtime.InteropServices;
using BatteryBar.Core.Updates;

namespace BatteryBar.Infrastructure;

/// <summary>The executable this process was started from and how it was published.</summary>
internal static class PublishedApp
{
#pragma warning disable IL3000 // Location is empty for an assembly bundled in the executable: exactly what these ask.
    private static readonly bool IsSingleFile = typeof(PublishedApp).Assembly.Location.Length == 0;
    private static readonly bool IsSelfContained = typeof(object).Assembly.Location.Length == 0;
#pragma warning restore IL3000

    /// <summary>Null when running from a build output, which no release can replace.</summary>
    public static string? Executable { get; } = IsSingleFile ? Environment.ProcessPath : null;

    /// <summary>The release asset with this same flavor, or null when there is none.</summary>
    public static string? PackageName { get; } = Executable is null
        ? null
        : UpdatePackage.NameFor(RuntimeInformation.ProcessArchitecture, IsSelfContained);

    /// <summary>Tried for real: access lists and controlled folder access are hard to predict.</summary>
    public static bool IsFolderWritable()
    {
        if (Executable is null)
        {
            return false;
        }

        try
        {
            using var probe = new FileStream(
                ExecutableSwap.StagedPath(Executable), FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// A self-contained executable opens itself by path to load each assembly the first time it is needed. Once another
    /// file takes its place those loads fail, so everything still in the bundle has to be loaded before.
    /// </summary>
    public static void LoadBundledAssemblies()
    {
        if (!IsSelfContained)
        {
            return;
        }

        var seen = new HashSet<string>();
        var pending = new Queue<Assembly>([typeof(PublishedApp).Assembly]);
        while (pending.TryDequeue(out var assembly))
        {
            foreach (var reference in assembly.GetReferencedAssemblies().Where(r => seen.Add(r.FullName)))
            {
                try
                {
                    pending.Enqueue(Assembly.Load(reference));
                }
                catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException)
                {
                    // Some framework assemblies reference optional ones that are not shipped.
                }
            }
        }
    }
}
