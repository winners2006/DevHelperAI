using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;

namespace DeskGuide;

public partial class App : Application
{
    public App()
    {
        // The interface is static. Avoid allocating a separate GPU rendering context.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
    }
}
