using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
namespace Spa.Host;

public class MainWindow : Window
{
    readonly ServerRunner _srv = new();
    readonly TextBlock _status = new() { FontSize = 16, FontWeight = FontWeight.SemiBold };
    readonly TextBlock _urls = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBox _log = new() { IsReadOnly = true, AcceptsReturn = true, FontFamily = new FontFamily("monospace"), Height = 200 };
    readonly TextBox _pw = new() { PasswordChar = '•', Watermark = "Mật khẩu quản trị (chỉ cần lần đầu)" };
    readonly Button _toggle = new() { Content = "▶ Khởi động máy chủ", Padding = new Thickness(14, 8) };

    public MainWindow()
    {
        Title = "Spa Manager — Máy chủ tại quầy"; Width = 560; Height = 560;
        _srv.Log += l => Dispatcher.UIThread.Post(() => { _log.Text += l + "\n"; _log.CaretIndex = _log.Text.Length; });
        var open = new Button { Content = "🌐 Mở trang quản lý", Padding = new Thickness(14, 8) };
        var folder = new Button { Content = "📁 Thư mục dữ liệu", Padding = new Thickness(14, 8) };
        _toggle.Click += (_, _) => Toggle(); open.Click += (_, _) => Open($"http://localhost:{_srv.Port}"); folder.Click += (_, _) => Open(ServerRunner.DataDir);
        var panel = new StackPanel { Margin = new Thickness(16), Spacing = 10 };
        panel.Children.Add(new TextBlock { Text = "🌸 Spa Manager", FontSize = 22, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#b0457a")) });
        panel.Children.Add(_status);
        if (ServerRunner.FirstRun) panel.Children.Add(_pw);
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _toggle, open, folder } });
        panel.Children.Add(new TextBlock { Text = "Địa chỉ cho điện thoại / máy khác (cùng mạng):", Margin = new Thickness(0, 8, 0, 0) });
        panel.Children.Add(_urls);
        panel.Children.Add(new TextBlock { Text = "Dùng ngoài Internet: đặt sau Cloudflare Tunnel / HTTPS (xem docs/TRIEN-KHAI.md). Điện thoại nên mở địa chỉ bằng trình duyệt rồi «Thêm vào màn hình chính».", TextWrapping = TextWrapping.Wrap, Opacity = .7 });
        panel.Children.Add(_log);
        Content = new ScrollViewer { Content = panel };
        Closing += (_, _) => _srv.Stop();
        Opened += (_, _) => { Refresh(); if (ServerRunner.FindServer() is not null && !ServerRunner.FirstRun) Toggle(); };
    }

    void Toggle()
    {
        try
        {
            if (_srv.Running) _srv.Stop();
            else
            {
                if (ServerRunner.FirstRun && string.IsNullOrWhiteSpace(_pw.Text)) { _status.Text = "⚠ Nhập mật khẩu quản trị trước (tài khoản: admin)"; return; }
                _srv.Start(_pw.Text);
            }
        }
        catch (Exception e) { _log.Text += "Lỗi: " + e.Message + "\n"; }
        Refresh();
    }
    void Refresh()
    {
        _toggle.Content = _srv.Running ? "⏹ Dừng máy chủ" : "▶ Khởi động máy chủ";
        _status.Text = _srv.Running ? "🟢 Máy chủ đang chạy" : (ServerRunner.FindServer() is null ? "🔴 Thiếu Spa.Server cạnh ứng dụng" : "⚪ Máy chủ đang tắt");
        _urls.Text = string.Join("\n", ServerRunner.LanAddresses(_srv.Port).DefaultIfEmpty("(chưa có mạng)"));
    }
    static void Open(string target) { try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { } }
}
