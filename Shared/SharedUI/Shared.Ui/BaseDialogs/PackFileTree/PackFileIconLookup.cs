using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shared.Core.ErrorHandling;
using Shared.Core.Plugins;

namespace Shared.Ui.BaseDialogs.PackFileTree
{
    /// <summary>The icons plugins registered for file extensions (<see cref="IPluginRegistrar.AddFileIcon"/>), for the
    /// pack tree. Each image is loaded the first time a file needs it.</summary>
    public sealed class PackFileIconLookup
    {
        private readonly ILogger _logger = Logging.Create<PackFileIconLookup>();

        // Longest extension first, so ".anm.meta.xml" beats ".xml"; for the same extension, the first registered
        private readonly List<FileIconRegistration> _icons;
        private readonly ConcurrentDictionary<string, ImageSource?> _loaded = new();
        private readonly Func<Uri, ImageSource> _load;

        public PackFileIconLookup(IEnumerable<FileIconRegistration> icons) : this(icons, LoadImage)
        {
        }

        internal PackFileIconLookup(IEnumerable<FileIconRegistration> icons, Func<Uri, ImageSource> load)
        {
            _load = load;
            _icons = [];
            foreach (var icon in icons)
            {
                var existing = _icons.FirstOrDefault(x => x.Extension == icon.Extension);
                if (existing != null)
                {
                    _logger.Here().Warning($"Plugin '{icon.PluginId}' registered an icon for '{icon.Extension}', which plugin '{existing.PluginId}' already has; using the first");
                    continue;
                }
                _icons.Add(icon);
            }
            _icons = [.. _icons.OrderByDescending(x => x.Extension.Length)];
        }

        public bool IsEmpty => _icons.Count == 0;

        /// <summary>The icon for a file of this name, or null when no plugin registered one or it failed to load.</summary>
        public ImageSource? Find(string fileName)
        {
            foreach (var icon in _icons)
            {
                if (fileName.EndsWith(icon.Extension, StringComparison.OrdinalIgnoreCase))
                    return _loaded.GetOrAdd(icon.Icon, uri => TryLoad(uri, icon));
            }
            return null;
        }

        ImageSource? TryLoad(string uri, FileIconRegistration icon)
        {
            try
            {
                EnsurePackScheme();
                return _load(new Uri(uri, UriKind.Absolute));
            }
            catch (Exception e)
            {
                _logger.Here().Error($"Plugin '{icon.PluginId}': the icon for '{icon.Extension}' at '{uri}' failed to load, showing the plain file icon: {e.Message}");
                return null;
            }
        }

        // A pack:// Uri can only be made once WPF has registered the scheme, which a running app has done; a test
        // with no Application hasn't
        static void EnsurePackScheme()
        {
            if (UriParser.IsKnownScheme(System.IO.Packaging.PackUriHelper.UriSchemePack) == false)
                _ = System.Windows.Application.ResourceAssembly;
        }

        static ImageSource LoadImage(Uri uri)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = uri;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
    }
}
