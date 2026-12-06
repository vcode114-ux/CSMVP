using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using CSMVP.Models;

namespace CSMVP.Services;

/// <summary>
/// Web 指定名字服务：内置一个极简 HTTP 服务器（TcpListener，避免 HttpListener 需要 URL ACL/管理员权限）。
/// 页面功能：从名单指定名字（可多个名额）、设置一个备选名字、查看/清空当前指派。
/// 状态持久化到插件配置目录 web-assign.json。
/// 下课显示完成后由 MvpService 调用 ClearAssigned() 清除名额（备选名字保留）。
/// </summary>
public class WebAssignService : IDisposable
{
    private readonly MvpSettingsService _settingsService;
    private readonly RosterService _roster;
    private readonly string _statePath;
    private readonly object _stateGate = new();

    private TcpListener? _listener;
    private Thread? _thread;
    private volatile bool _running;
    private int _boundPort;

    private List<string> _assigned = new();
    private string _backup = "";

    public WebAssignService(MvpSettingsService settingsService, RosterService roster, string configFolder)
    {
        _settingsService = settingsService;
        _roster = roster;
        _statePath = Path.Combine(configFolder, "web-assign.json");
        LoadState();
    }

    /// <summary>服务器实际监听端口（启动后才有值）。</summary>
    public int BoundPort => _boundPort;

    /// <summary>是否正在运行。</summary>
    public bool IsRunning => _running;

    /// <summary>当前指派的名字（快照）。</summary>
    public IReadOnlyList<string> Assigned
    {
        get
        {
            lock (_stateGate)
            {
                return _assigned.ToList();
            }
        }
    }

    /// <summary>备选名字（只有一个）。</summary>
    public string Backup
    {
        get
        {
            lock (_stateGate)
            {
                return _backup;
            }
        }
        set
        {
            lock (_stateGate)
            {
                var trimmed = (value ?? "").Trim();
                if (_backup == trimmed)
                {
                    return;
                }

                _backup = trimmed;
            }

            SaveState();
            Log.Info($"web 备选名字已更新：{(string.IsNullOrEmpty(value?.Trim()) ? "<空>" : value!.Trim())}");
        }
    }

    /// <summary>
    /// 解析下课时应显示的 web 名字：有指派 → 用指派（最后一个），否则用备选；都没有返回 null。
    /// 仅在 WebAssignEnabled 时调用。
    /// </summary>
    public string? ResolveBreakingName()
    {
        lock (_stateGate)
        {
            if (_assigned.Count > 0)
            {
                return _assigned[^1];
            }
            return string.IsNullOrWhiteSpace(_backup) ? null : _backup;
        }
    }

    /// <summary>下课显示完成后清除所有指派名额（备选名字保留）。</summary>
    public void ClearAssigned()
    {
        lock (_stateGate)
        {
            if (_assigned.Count == 0)
            {
                return;
            }
            _assigned.Clear();
        }
        SaveState();
        Log.Info("下课显示完成，已清除 web 指派名额。");
    }

    /// <summary>按设置启动/重启/停止服务。</summary>
    public void ApplySettings()
    {
        var settings = _settingsService.Settings;
        if (!settings.WebAssignEnabled)
        {
            Stop();
            return;
        }

        if (_running && _boundPort == settings.WebPort)
        {
            return;
        }

        Stop();
        Start(settings.WebPort);
    }

    private void Start(int port)
    {
        try
        {
            _listener = new TcpListener(IPAddress.Any, port);
            _listener.Start();
            _boundPort = port;
            _running = true;
            _thread = new Thread(AcceptLoop)
            {
                IsBackground = true,
                Name = "CSMVP-WebAssign"
            };
            _thread.Start();
            Log.Info($"web 指定服务已启动：http://localhost:{port}/ （局域网用本机 IP 也能访问）");
        }
        catch (Exception ex)
        {
            _running = false;
            _listener = null;
            Log.Error($"web 指定服务启动失败（端口 {port}）", ex);
        }
    }

    private void Stop()
    {
        if (!_running && _listener == null)
        {
            return;
        }

        _running = false;
        try
        {
            _listener?.Stop();
        }
        catch
        {
            // 忽略
        }
        _listener = null;
        _boundPort = 0;
        Log.Info("web 指定服务已停止。");
    }

    private void AcceptLoop()
    {
        while (_running)
        {
            TcpListener? listener = _listener;
            if (listener == null)
            {
                break;
            }

            try
            {
                var client = listener.AcceptTcpClient();
                _ = Task.Run(() => HandleClient(client));
            }
            catch (SocketException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception ex)
            {
                Log.Error("web 服务 accept 失败", ex);
            }
        }
    }

    private void HandleClient(TcpClient client)
    {
        try
        {
            using (client)
            {
                client.ReceiveTimeout = 5000;
                client.SendTimeout = 5000;
                var stream = client.GetStream();

                var head = ReadHead(stream);
                if (head == null)
                {
                    return;
                }

                var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
                var requestLine = lines[0].Split(' ');
                if (requestLine.Length < 2)
                {
                    return;
                }

                var method = requestLine[0].ToUpperInvariant();
                var path = requestLine[1].Split('?')[0];

                var contentLength = 0;
                for (var i = 1; i < lines.Length; i++)
                {
                    var idx = lines[i].IndexOf(':');
                    if (idx <= 0)
                    {
                        continue;
                    }
                    var key = lines[i][..idx].Trim();
                    if (string.Equals(key, "Content-Length", StringComparison.OrdinalIgnoreCase))
                    {
                        int.TryParse(lines[i][(idx + 1)..].Trim(), out contentLength);
                    }
                }

                var body = "";
                if (contentLength > 0)
                {
                    contentLength = Math.Min(contentLength, 64 * 1024);
                    var buf = new byte[contentLength];
                    var read = 0;
                    while (read < contentLength)
                    {
                        var n = stream.Read(buf, read, contentLength - read);
                        if (n <= 0)
                        {
                            break;
                        }
                        read += n;
                    }
                    body = Encoding.UTF8.GetString(buf, 0, read);
                }

                HandleRoute(stream, method, path, body);
            }
        }
        catch (Exception ex)
        {
            Log.Error("web 请求处理失败", ex);
        }
    }

    private void HandleRoute(NetworkStream stream, string method, string path, string body)
    {
        if (method == "GET" && (path == "/" || path == "/index.html"))
        {
            var html = RenderPage();
            WriteResponse(stream, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html));
            return;
        }

        if (method == "GET" && path == "/api/state")
        {
            WriteResponse(stream, 200, "application/json; charset=utf-8",
                Encoding.UTF8.GetBytes(BuildStateJson()));
            return;
        }

        if (method == "POST")
        {
            var name = ExtractField(body, "name");
            switch (path)
            {
                case "/api/assign":
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        WriteJson(stream, 400, "{\"ok\":false,\"error\":\"name is required\"}");
                        return;
                    }
                    name = name.Trim();
                    lock (_stateGate)
                    {
                        if (!_assigned.Contains(name, StringComparer.OrdinalIgnoreCase))
                        {
                            _assigned.Add(name);
                        }
                    }
                    SaveState();
                    Log.Info($"web 指派名字：{name}");
                    WriteJson(stream, 200, "{\"ok\":true}");
                    return;

                case "/api/remove":
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        WriteJson(stream, 400, "{\"ok\":false,\"error\":\"name is required\"}");
                        return;
                    }
                    lock (_stateGate)
                    {
                        _assigned.RemoveAll(a => string.Equals(a, name.Trim(), StringComparison.OrdinalIgnoreCase));
                    }
                    SaveState();
                    WriteJson(stream, 200, "{\"ok\":true}");
                    return;

                case "/api/clear":
                    ClearAssigned();
                    WriteJson(stream, 200, "{\"ok\":true}");
                    return;

                case "/api/backup":
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        WriteJson(stream, 400, "{\"ok\":false,\"error\":\"name is required\"}");
                        return;
                    }
                    lock (_stateGate)
                    {
                        _backup = name.Trim();
                    }
                    SaveState();
                    Log.Info($"web 备选名字：{_backup}");
                    WriteJson(stream, 200, "{\"ok\":true}");
                    return;
            }
        }

        WriteJson(stream, 404, "{\"ok\":false,\"error\":\"not found\"}");
    }

    private static string ExtractField(string body, string field)
    {
        if (string.IsNullOrEmpty(body))
        {
            return "";
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty(field, out var value))
            {
                return value.ToString();
            }
        }
        catch
        {
            // 不是 JSON，走表单解析
        }

        foreach (var pair in body.Split('&'))
        {
            var idx = pair.IndexOf('=');
            if (idx <= 0)
            {
                continue;
            }
            var key = Uri.UnescapeDataString(pair[..idx]);
            if (string.Equals(key, field, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(pair[(idx + 1)..].Replace("+", " "));
            }
        }

        return "";
    }

    private string BuildStateJson()
    {
        string[] assigned;
        string backup;
        lock (_stateGate)
        {
            assigned = _assigned.ToArray();
            backup = _backup;
        }

        var names = _roster.Names;
        var sb = new StringBuilder();
        sb.Append('{');
        sb.Append("\"ok\":true,");
        sb.Append("\"assigned\":").Append(JsonSerializer.Serialize(assigned)).Append(',');
        sb.Append("\"backup\":").Append(JsonSerializer.Serialize(backup)).Append(',');
        sb.Append("\"names\":").Append(JsonSerializer.Serialize(names)).Append(',');
        sb.Append("\"port\":").Append(_boundPort);
        sb.Append('}');
        return sb.ToString();
    }

    private string RenderPage()
    {
        // 页面内联，端口/名单通过 /api/state 获取。
        return """
<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>CSMVP · 名字指定</title>
<style>
  * { box-sizing: border-box; }
  body { margin: 0; padding: 16px; font-family: "Microsoft YaHei UI", system-ui, sans-serif;
         background: #17130a; color: #f2ead6; }
  h1 { font-size: 20px; margin: 0 0 4px; color: #ffc81e; letter-spacing: 2px; }
  .sub { color: #a89a72; font-size: 13px; margin-bottom: 16px; }
  .card { background: #241c0c; border: 1px solid #4a3c17; border-radius: 10px;
          padding: 14px; margin-bottom: 14px; }
  .card h2 { font-size: 14px; margin: 0 0 10px; color: #ffd963; }
  .row { display: flex; gap: 8px; margin-bottom: 8px; flex-wrap: wrap; }
  input[type=text] { flex: 1; min-width: 160px; padding: 9px 12px; border-radius: 8px;
    border: 1px solid #5a4a1e; background: #14100a; color: #fff; font-size: 15px; outline: none; }
  input[type=text]:focus { border-color: #ffc81e; }
  button { padding: 9px 16px; border-radius: 8px; border: 1px solid #6a551f;
    background: #3a2f12; color: #ffe9a8; font-size: 14px; cursor: pointer; }
  button:active { background: #4d3f18; }
  button.primary { background: #ffc81e; border-color: #ffc81e; color: #241705; font-weight: 700; }
  button.danger { background: #4a1f1f; border-color: #7a3535; color: #ffb0b0; }
  .chips { display: flex; flex-wrap: wrap; gap: 6px; }
  .chip { display: inline-flex; align-items: center; gap: 6px; padding: 6px 10px;
    background: #3a2f12; border: 1px solid #6a551f; border-radius: 999px; font-size: 14px; }
  .chip .x { cursor: pointer; color: #ff9b9b; font-weight: 700; padding: 0 2px; }
  .chip.assigned { background: #5a4413; border-color: #ffc81e; color: #ffe9a8; }
  .empty { color: #8a7c58; font-size: 13px; }
  .status { font-size: 13px; color: #9ad0a0; min-height: 18px; margin-top: 6px; }
  .roster { display: flex; flex-wrap: wrap; gap: 6px; max-height: 260px; overflow-y: auto; }
  .roster button { padding: 7px 12px; font-size: 14px; }
  .note { font-size: 12px; color: #8a7c58; margin-top: 6px; line-height: 1.6; }
</style>
</head>
<body>
<h1>CSMVP · 名字指定</h1>
<div class="sub">指定的名字会在<b>下课</b>时显示，显示完成后自动清除名额。</div>

<div class="card">
  <h2>当前指派（下课显示，可多个）</h2>
  <div class="chips" id="assigned"></div>
  <div class="row" style="margin-top:10px">
    <input type="text" id="assignInput" placeholder="输入或点下方名单选择名字">
    <button class="primary" onclick="assign()">指定</button>
    <button class="danger" onclick="clearAll()">清空全部</button>
  </div>
  <div class="status" id="status1"></div>
</div>

<div class="card">
  <h2>备选名字（只有一个，未指派时下课显示）</h2>
  <div class="row">
    <input type="text" id="backupInput" placeholder="备选名字">
    <button class="primary" onclick="saveBackup()">保存备选</button>
  </div>
  <div class="status" id="status2"></div>
  <div class="note">备选名字不会被自动清除；指派名额在下课显示完成后清除。</div>
</div>

<div class="card">
  <h2>名单（点击指定）</h2>
  <div class="roster" id="roster"></div>
  <div class="empty" id="rosterEmpty" style="display:none">名单为空，请在插件设置里导入名单 txt。</div>
</div>

<script>
let state = { assigned: [], backup: "", names: [] };

async function api(path, data) {
  const opts = data
    ? { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(data) }
    : { method: "GET" };
  const res = await fetch(path, opts);
  return res.json();
}

function esc(s) {
  return String(s).replace(/[&<>"']/g, c =>
    ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
}

function render() {
  const box = document.getElementById("assigned");
  if (state.assigned.length === 0) {
    box.innerHTML = '<span class="empty">暂无指派</span>';
  } else {
    box.innerHTML = state.assigned.map(n =>
      '<span class="chip assigned">' + esc(n) +
      '<span class="x" onclick="removeName(\'' + encodeURIComponent(n) + '\')">×</span></span>').join("");
  }

  document.getElementById("backupInput").value = state.backup || "";

  const roster = document.getElementById("roster");
  const empty = document.getElementById("rosterEmpty");
  if (!state.names || state.names.length === 0) {
    roster.innerHTML = "";
    empty.style.display = "block";
  } else {
    empty.style.display = "none";
    roster.innerHTML = state.names.map(n =>
      '<button onclick="assignName(\'' + encodeURIComponent(n) + '\')">' + esc(n) + "</button>").join("");
  }
}

async function refresh() {
  try {
    const s = await api("/api/state");
    if (s && s.ok) { state = s; render(); }
  } catch (e) { /* 忽略 */ }
}

function msg(id, text) {
  const el = document.getElementById(id);
  el.textContent = text;
  setTimeout(() => { if (el.textContent === text) el.textContent = ""; }, 2500);
}

async function assignName(enc) {
  const name = decodeURIComponent(enc);
  const r = await api("/api/assign", { name: name });
  msg("status1", r.ok ? "已指定：" + name : "失败");
  refresh();
}

async function assign() {
  const input = document.getElementById("assignInput");
  const name = input.value.trim();
  if (!name) { msg("status1", "请输入名字"); return; }
  const r = await api("/api/assign", { name: name });
  msg("status1", r.ok ? "已指定：" + name : "失败");
  if (r.ok) input.value = "";
  refresh();
}

async function removeName(enc) {
  await api("/api/remove", { name: decodeURIComponent(enc) });
  refresh();
}

async function clearAll() {
  await api("/api/clear", {});
  msg("status1", "已清空");
  refresh();
}

async function saveBackup() {
  const name = document.getElementById("backupInput").value.trim();
  if (!name) { msg("status2", "请输入备选名字"); return; }
  const r = await api("/api/backup", { name: name });
  msg("status2", r.ok ? "备选已保存：" + name : "失败");
  refresh();
}

refresh();
setInterval(refresh, 3000);
</script>
</body>
</html>
""";
    }

    private static void WriteJson(NetworkStream stream, int status, string json)
    {
        WriteResponse(stream, status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));
    }

    private static void WriteResponse(NetworkStream stream, int status, string contentType, byte[] body)
    {
        var reason = status switch
        {
            200 => "OK",
            400 => "Bad Request",
            404 => "Not Found",
            _ => "Error"
        };
        var head = $"HTTP/1.1 {status} {reason}\r\n" +
                   $"Content-Type: {contentType}\r\n" +
                   $"Content-Length: {body.Length}\r\n" +
                   "Connection: close\r\n" +
                   "Cache-Control: no-store\r\n" +
                   "\r\n";
        var headBytes = Encoding.ASCII.GetBytes(head);
        stream.Write(headBytes, 0, headBytes.Length);
        stream.Write(body, 0, body.Length);
        stream.Flush();
    }

    private static string? ReadHead(NetworkStream stream)
    {
        var ms = new MemoryStream();
        var single = new byte[1];
        while (ms.Length < 16 * 1024)
        {
            var n = stream.Read(single, 0, 1);
            if (n <= 0)
            {
                return null;
            }
            ms.WriteByte(single[0]);
            if (ms.Length >= 4)
            {
                var arr = ms.GetBuffer();
                var len = (int)ms.Length;
                if (arr[len - 4] == '\r' && arr[len - 3] == '\n' && arr[len - 2] == '\r' && arr[len - 1] == '\n')
                {
                    return Encoding.UTF8.GetString(arr, 0, len);
                }
            }
        }
        return null;
    }

    private void LoadState()
    {
        try
        {
            if (!File.Exists(_statePath))
            {
                return;
            }
            using var doc = JsonDocument.Parse(File.ReadAllText(_statePath, Encoding.UTF8));
            if (doc.RootElement.TryGetProperty("assigned", out var assigned) &&
                assigned.ValueKind == JsonValueKind.Array)
            {
                _assigned = assigned.EnumerateArray().Select(v => v.ToString())
                    .Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
            }
            if (doc.RootElement.TryGetProperty("backup", out var backup))
            {
                _backup = backup.ToString();
            }
        }
        catch (Exception ex)
        {
            Log.Error("读取 web 指派状态失败", ex);
        }
    }

    private void SaveState()
    {
        try
        {
            string[] assigned;
            string backup;
            lock (_stateGate)
            {
                assigned = _assigned.ToArray();
                backup = _backup;
            }
            var json = JsonSerializer.Serialize(new { assigned, backup },
                new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_statePath, json, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            Log.Error("保存 web 指派状态失败", ex);
        }
    }

    public void Dispose()
    {
        Stop();
    }
}
