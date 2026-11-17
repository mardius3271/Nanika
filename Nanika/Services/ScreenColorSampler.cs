using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Nanika.Character;

namespace Nanika.Services
{
    internal static class ScreenColorSampler
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Point { public int X; public int Y; }
        [DllImport("user32.dll")] private static extern bool GetPhysicalCursorPos(out Point point);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern uint GetPixel(IntPtr dc, int x, int y);
        [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        public static string SampleCursor()
        {
            // Use physical desktop coordinates, including monitors with negative origins.
            IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
            if (previous == IntPtr.Zero) throw new Win32Exception("화면 좌표 배율을 설정하지 못했습니다.");
            IntPtr dc = IntPtr.Zero;
            try
            {
                if (!GetPhysicalCursorPos(out var point)) throw new Win32Exception("마우스 위치를 읽지 못했습니다.");
                dc = GetDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) throw new Win32Exception("화면 색상을 읽지 못했습니다.");
                uint pixel = GetPixel(dc, point.X, point.Y);
                if (pixel == uint.MaxValue) throw new Win32Exception("이 위치의 색상을 읽을 수 없습니다.");
                return SavedColor.FromColorRef(pixel);
            }
            finally
            {
                if (dc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, dc);
                if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous);
            }
        }
    }
}
