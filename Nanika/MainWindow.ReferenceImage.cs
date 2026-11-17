using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Nanika.Services;

namespace Nanika
{
    public partial class MainWindow
    {
        private Window? referenceImageWindow;
        private MenuItem CreateReferenceImageMenu()
        {
            var item = new MenuItem { Header = "참고 이미지 띄우기" };
            item.Click += (_, _) => OpenReferenceImage();
            return item;
        }

        private void OpenReferenceImage()
        {
            if (referenceImageWindow != null) { referenceImageWindow.WindowState = WindowState.Normal; referenceImageWindow.Activate(); return; }
            var window = new Window { Owner = this, Title = "참고 이미지", Width = 560, Height = 620, MinWidth = 360, MinHeight = 300,
                Topmost = true, AllowDrop = true, WindowStartupLocation = WindowStartupLocation.CenterScreen };
            referenceImageWindow = window;
            var root = new DockPanel { Margin = new Thickness(8) }; window.Content = root;
            var controls = new StackPanel(); DockPanel.SetDock(controls, Dock.Top); root.Children.Add(controls);
            var status = new TextBlock { Text = "이미지를 열거나 이 창에 파일 하나를 끌어놓으세요.", TextWrapping = TextWrapping.Wrap };
            DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
            var image = new Image { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var scroll = new ScrollViewer { Content = image, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            root.Children.Add(scroll);
            var row = new WrapPanel(); controls.Children.Add(row);
            void Button(string label, Action action)
            {
                var button = new Button { Content = label, Margin = new Thickness(3), Padding = new Thickness(5) };
                button.Click += (_, _) => action(); row.Children.Add(button);
            }
            var recent = new ComboBox { ItemsSource = memory.RecentReferenceImages.ToArray(), Margin = new Thickness(3), ToolTip = "최근 이미지 경로를 선택한 뒤 최근 열기를 누르세요." };
            controls.Children.Add(recent);
            var options = new WrapPanel(); controls.Children.Add(options);
            var top = new CheckBox { Content = "항상 위", IsChecked = true, Margin = new Thickness(4) };
            var locked = new CheckBox { Content = "위치·크기 잠금", Margin = new Thickness(4) };
            options.Children.Add(top); options.Children.Add(locked);
            top.Checked += (_, _) => window.Topmost = true; top.Unchecked += (_, _) => window.Topmost = false;
            var zoom = new Slider { Minimum = 0.05, Maximum = 4, Value = 1, Width = 150, Margin = new Thickness(5) };
            var opacity = new Slider { Minimum = 0.2, Maximum = 1, Value = 1, Width = 150, Margin = new Thickness(5) };
            var zoomRow = new WrapPanel(); controls.Children.Add(zoomRow);
            zoomRow.Children.Add(new TextBlock { Text = "확대", VerticalAlignment = VerticalAlignment.Center }); zoomRow.Children.Add(zoom);
            zoomRow.Children.Add(new TextBlock { Text = "창 불투명도", VerticalAlignment = VerticalAlignment.Center }); zoomRow.Children.Add(opacity);
            BitmapImage? bitmap = null;
            void ResizeImage() { if (bitmap != null) { image.Width = bitmap.PixelWidth * zoom.Value; image.Height = bitmap.PixelHeight * zoom.Value; } }
            zoom.ValueChanged += (_, _) => ResizeImage(); opacity.ValueChanged += (_, _) => window.Opacity = opacity.Value;
            void Fit()
            {
                if (bitmap == null) return;
                zoom.Value = Math.Clamp(Math.Min(Math.Max(1, scroll.ViewportWidth - 4) / bitmap.PixelWidth,
                    Math.Max(1, scroll.ViewportHeight - 4) / bitmap.PixelHeight), zoom.Minimum, zoom.Maximum);
                ResizeImage();
            }
            void Load(string path)
            {
                try
                {
                    var loaded = ReferenceImageLoader.Load(path);
                    bitmap = loaded; image.Source = bitmap;
                    window.Title = "참고 이미지 — " + Path.GetFileName(path);
                    ResizeImage(); window.UpdateLayout(); Fit();
                    var updated = ReferenceImageLoader.Remember(memory.RecentReferenceImages, path);
                    bool saved = SaveSetting(() => memory.RecentReferenceImages, value => memory.RecentReferenceImages = value, updated);
                    recent.ItemsSource = memory.RecentReferenceImages.ToArray();
                    status.Text = $"{Path.GetFileName(path)} · 표시용 {bitmap.PixelWidth}×{bitmap.PixelHeight} · 원본은 수정하지 않습니다." + (saved ? "" : " 최근 목록 저장 실패.");
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException or FormatException)
                { status.Text = "이미지를 열지 못했습니다. 기존 이미지는 유지합니다.\n" + ex.Message; }
            }
            Button("이미지 열기", () =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "이미지|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff", CheckFileExists = true };
                if (dialog.ShowDialog(window) == true) Load(dialog.FileName);
            });
            Button("최근 열기", () => { if (recent.SelectedItem is string path) Load(path); });
            Button("창에 맞추기", Fit);
            Button("최근 목록 지우기", () =>
            {
                if (SaveSetting(() => memory.RecentReferenceImages, value => memory.RecentReferenceImages = value, new System.Collections.Generic.List<string>()))
                    recent.ItemsSource = memory.RecentReferenceImages.ToArray();
            });
            window.PreviewDragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            window.Drop += (_, e) =>
            {
                e.Handled = true;
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length == 1) Load(files[0]);
                else status.Text = "이미지 파일 하나만 놓아 주세요.";
            };
            HwndSource? source = null;
            IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
            {
                if (message == 0x0112 && locked.IsChecked == true && ((wParam.ToInt64() & 0xFFF0) is 0xF010 or 0xF000)) handled = true;
                return IntPtr.Zero;
            }
            window.SourceInitialized += (_, _) => { source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle); source?.AddHook(Hook); };
            locked.Checked += (_, _) => window.ResizeMode = ResizeMode.NoResize;
            locked.Unchecked += (_, _) => window.ResizeMode = ResizeMode.CanResize;
            window.Closed += (_, _) => { source?.RemoveHook(Hook); image.Source = null; bitmap = null; referenceImageWindow = null; };
            window.Show();
        }
    }
}
