using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
namespace Spa.Host;

/// <summary>Chạy Spa.Server (cùng thư mục / thư mục "server") như tiến trình con; dữ liệu nằm ở thư mục người dùng.</summary>
public sealed class ServerRunner
{
    Process? _p;
    public event Action<string>? Log;
    public int Port { get; set; } = 5000;
    public bool Running => _p is { HasExited: false };
    public static string DataDir { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpaManager");
    public static string DbPath => Path.Combine(DataDir, "spa.db");
    public static bool FirstRun => !File.Exists(DbPath);

    public static string? FindServer()
    {
        var exe = OperatingSystem.IsWindows() ? "Spa.Server.exe" : "Spa.Server";
        foreach (var d in new[] { AppContext.BaseDirectory, Path.Combine(AppContext.BaseDirectory, "server") })
            if (File.Exists(Path.Combine(d, exe))) return Path.Combine(d, exe);
        return null;
    }

    public string Start(string? adminPassword)
    {
        if (Running) return "Đang chạy";
        var exe = FindServer() ?? throw new FileNotFoundException("Không tìm thấy Spa.Server cạnh ứng dụng");
        Directory.CreateDirectory(DataDir);
        var psi = new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        psi.Environment["SPA_DB"] = DbPath; psi.Environment["ASPNETCORE_URLS"] = $"http://0.0.0.0:{Port}";
        if (!string.IsNullOrEmpty(adminPassword)) psi.Environment["SPA_ADMIN_PASSWORD"] = adminPassword;
        _p = Process.Start(psi)!;
        _p.OutputDataReceived += (_, e) => { if (e.Data != null) Log?.Invoke(e.Data); };
        _p.ErrorDataReceived += (_, e) => { if (e.Data != null) Log?.Invoke(e.Data); };
        _p.BeginOutputReadLine(); _p.BeginErrorReadLine();
        return "Đã khởi động";
    }
    public void Stop() { try { if (Running) { _p!.Kill(true); _p.WaitForExit(3000); } } catch { } }

    public static List<string> LanAddresses(int port)
    {
        var l = new List<string>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback))
            foreach (var a in n.GetIPProperties().UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork))
                l.Add($"http://{a.Address}:{port}");
        return l;
    }
    public static string BackupDir => Path.Combine(DataDir, "backups");
}
