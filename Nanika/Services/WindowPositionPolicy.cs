using System;
using System.Windows;

namespace Nanika.Services
{
    internal static class WindowPositionPolicy
    {
        public static bool HasHome(double? left, double? top) =>
            left.HasValue && top.HasValue && double.IsFinite(left.Value) && double.IsFinite(top.Value);

        public static bool CanDrag(bool locked, double dx, double dy) => !locked &&
            double.IsFinite(dx) && double.IsFinite(dy) && (Math.Abs(dx) > 5 || Math.Abs(dy) > 5);

        public static Point ClampHome(double left, double top, double width, double height, Rect workArea)
        {
            if (!HasHome(left, top) || !double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0 ||
                workArea.IsEmpty || !double.IsFinite(workArea.Left) || !double.IsFinite(workArea.Top) ||
                !double.IsFinite(workArea.Width) || !double.IsFinite(workArea.Height) || workArea.Width <= 0 || workArea.Height <= 0)
                throw new ArgumentException("창 위치 또는 작업 영역이 올바르지 않습니다.");
            return new Point(Math.Clamp(left, workArea.Left, Math.Max(workArea.Left, workArea.Right - width)),
                Math.Clamp(top, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - height)));
        }
    }
}
