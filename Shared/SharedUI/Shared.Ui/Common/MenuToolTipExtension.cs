using System.Windows;
using System.Windows.Markup;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Services;

namespace Shared.Ui.Common
{
    public class MenuToolTipExtension(string key) : MarkupExtension
    {
        public override object? ProvideValue(IServiceProvider serviceProvider)
        {
            if (Application.Current is not IAssetEditorMain app)
                return null;

            return app.ServiceProvider.GetRequiredService<LocalizationManager>().GetToolTip(key);
        }
    }
}
