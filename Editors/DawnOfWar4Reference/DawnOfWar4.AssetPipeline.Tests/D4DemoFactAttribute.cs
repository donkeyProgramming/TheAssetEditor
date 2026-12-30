using Xunit;

namespace DawnOfWar4.AssetPipeline.Tests;

public sealed class D4DemoFactAttribute : FactAttribute
{
    public static string Root => Environment.GetEnvironmentVariable("DOW4_DEMO_ROOT")
        ?? @"C:\Program Files (x86)\Steam\steamapps\common\Warhammer 40,000 Dawn of War IV Demo";

    public D4DemoFactAttribute(params string[] requiredRelativePaths)
    {
        if (requiredRelativePaths.Length == 0)
        {
            if (!Directory.Exists(Root))
                Skip = "Set DOW4_DEMO_ROOT to the installed demo root.";
            return;
        }

        if (requiredRelativePaths.Any(relativePath => !File.Exists(Path.Combine(Root, relativePath))))
            Skip = "Set DOW4_DEMO_ROOT to the installed demo root containing the required sample files.";
    }
}
