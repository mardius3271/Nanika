using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Nanika.Services;

namespace Nanika
{
    public partial class MainWindow
    {
        private void EndPositionGesture()
        {
            activeResizeEdges = 0;
            isWindowMouseGestureActive = false;
            isDragging = false;
            pettingCandidate = pettingDetected = false;
            pettingGestureId++;
            if (Mouse.Captured == this) Mouse.Capture(null);
            UpdateResizeCursor(0);
        }
        private MenuItem CreatePositionMenu()
        {
            var menu = new MenuItem { Header = "위치 관리" };
            var locked = new MenuItem { Header = "위치 잠금", IsCheckable = true, IsChecked = memory.PositionLocked,
                ToolTip = "드래그와 가장자리 크기 조절을 막습니다. 클릭·쓰다듬기·자리 복귀는 사용할 수 있습니다." };
            locked.Click += (_, _) =>
            {
                if (!SaveSetting(() => memory.PositionLocked, value => memory.PositionLocked = value, !memory.PositionLocked))
                { locked.IsChecked = memory.PositionLocked; return; }
                locked.IsChecked = memory.PositionLocked;
                EndPositionGesture();
            };
            var remember = new MenuItem { Header = "현재 자리를 기억", ToolTip = "기억한 자리는 일반 드래그로 바뀌지 않습니다." };
            var restore = new MenuItem { Header = "기억한 자리로 복귀",
                IsEnabled = WindowPositionPolicy.HasHome(memory.HomeLeft, memory.HomeTop),
                ToolTip = "잠금 중에도 복귀합니다. 화면 밖의 자리는 현재 기본 화면의 작업 영역 안으로 조정합니다." };
            remember.Click += (_, _) =>
            {
                if (!WindowPositionPolicy.HasHome(Left, Top)) return;
                if (SaveSetting(() => (memory.HomeLeft, memory.HomeTop),
                    value => { memory.HomeLeft = value.Item1; memory.HomeTop = value.Item2; }, ((double?)Left, (double?)Top)))
                {
                    restore.IsEnabled = true;
                    ShowDialogue("현재 자리를 기억했습니다. ‘위치 관리 → 기억한 자리로 복귀’로 돌아올 수 있어요.");
                }
            };
            restore.Click += (_, _) =>
            {
                if (!WindowPositionPolicy.HasHome(memory.HomeLeft, memory.HomeTop)) return;
                var target = WindowPositionPolicy.ClampHome(memory.HomeLeft!.Value, memory.HomeTop!.Value,
                    ActualWidth, ActualHeight, SystemParameters.WorkArea);
                if (!SaveSetting(() => (memory.WindowLeft, memory.WindowTop),
                    value => { memory.WindowLeft = value.Item1; memory.WindowTop = value.Item2; }, ((double?)target.X, (double?)target.Y))) return;
                EndPositionGesture();
                reactionMotion?.Stop();
                Left = target.X;
                Top = target.Y;
            };
            menu.Items.Add(locked); menu.Items.Add(remember); menu.Items.Add(restore);
            return menu;
        }
    }
}
