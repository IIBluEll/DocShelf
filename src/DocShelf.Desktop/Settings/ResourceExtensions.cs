using Avalonia;
using Avalonia.Markup.Xaml.MarkupExtensions;

namespace DocShelf.Desktop
{
    internal static class ResourceExtensions
    {
        public static void SetResourceReference(this StyledElement element, AvaloniaProperty property, object key)
        {
            element.Bind(property, new DynamicResourceExtension(key));
        }
    }
}
