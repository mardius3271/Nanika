using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Nanika.Services
{
    internal static class WindowPointerPolicy
    {
        public static bool IsControlInput(DependencyObject? source)
        {
            for (DependencyObject? current = source; current != null;)
            {
                if (current is ButtonBase or TextBoxBase) return true;
                DependencyObject? parent = current is Visual or Visual3D ? VisualTreeHelper.GetParent(current) : null;
                current = parent ?? (current is FrameworkContentElement content ? content.Parent : LogicalTreeHelper.GetParent(current));
            }
            return false;
        }

        public static int GetResizeEdges(Point point, double width, double height)
        {
            // Popups can route input through their owner with coordinates outside the window.
            if (!(point.X >= 0 && point.Y >= 0 && point.X <= width && point.Y <= height) || width <= 0 || height <= 0) return 0;
            const double border = 10;
            int edges = 0;
            if (point.X <= border) edges |= 1;
            else if (point.X >= width - border) edges |= 2;
            if (point.Y <= border) edges |= 4;
            else if (point.Y >= height - border) edges |= 8;
            return edges;
        }
    }
}
