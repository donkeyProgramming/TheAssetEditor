using System.Reflection;

namespace Shared.Core.Services
{
    public static class ApplicationVersion
    {
        /// <summary>The running program's version without trailing zeros, such as 0.79 or 0.79.1</summary>
        public static Version GetCurrent()
        {
            var version = Assembly.GetEntryAssembly()?.GetName().Version;
            if (version == null)
                throw new Exception("Current version is unknown.");

            if (version.Build == 0 && version.Revision == 0)
                return new Version(version.Major, version.Minor);

            return new Version(version.Major, version.Minor, version.Build);
        }
    }
}
