using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Roshiq.Core.Diagnostics;

namespace Roshiq.Core.Streaming;

/// <summary>Строка блока «Скоро» для страницы OBS.</summary>
public sealed record ObsTimer(string Name, string Time, bool Urgent = false, bool Ready = false);

/// <summary>Строка списка (предметы, советы) для страницы OBS.</summary>
public sealed record ObsRow(string Title, string Detail, string Badge = "");

/// <summary>Последнее уведомление-карточка. Id растёт с каждым новым — страница по нему понимает, что пришло новое.</summary>
public sealed record ObsToast(long Id, string Header, string Text, bool Warning, long UntilMs);

/// <summary>То же, что сейчас показывает оверлей, в виде, удобном для браузерного источника OBS.</summary>
public sealed record ObsState
{
    public bool Visible { get; init; }
    public bool Expanded { get; init; }
    public string Header { get; init; } = "ROSHIQ";
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string GoldTitle { get; init; } = "";
    public string GoldValue { get; init; } = "";
    /// <summary>0…1; меньше 0 — полоски золота нет.</summary>
    public double GoldProgress { get; init; } = -1;
    public string SoonTitle { get; init; } = "";
    public IReadOnlyList<ObsTimer> Timers { get; init; } = Array.Empty<ObsTimer>();
    public string RowsTitle { get; init; } = "";
    public IReadOnlyList<ObsRow> Rows { get; init; } = Array.Empty<ObsRow>();
    public ObsToast? Toast { get; init; }
    public static readonly ObsState Empty = new();
}

/// <summary>
/// 0.36, режим для стримеров: оверлей отдельным источником для OBS. Окна оверлея скрыты от захвата экрана
/// (зрители их не видят), а эта страница на http://127.0.0.1:&lt;порт&gt;/ показывает то же самое на прозрачном фоне —
/// её добавляют в OBS как «Браузер» и ставят куда угодно. Слушает только loopback, никаких данных не принимает.
/// </summary>
public sealed class ObsSource : IDisposable
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly int _port;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private volatile string _stateJson = Serialize(ObsState.Empty);

    public ObsSource(int port) { _port = port; }

    public int Port => _port;
    public bool IsRunning => _listener != null;
    public string? LastError { get; private set; }
    public string Url => $"http://127.0.0.1:{_port}/";

    public static string Serialize(ObsState state) => JsonSerializer.Serialize(state, Json);

    /// <summary>Новое состояние (вызывается с потока интерфейса, раз в полсекунды).</summary>
    public void Publish(ObsState state) => _stateJson = Serialize(state);

    public string CurrentJson => _stateJson;

    public bool Start()
    {
        if (_listener != null) return true;
        try
        {
            _cts = new CancellationTokenSource();
            _listener = new TcpListener(IPAddress.Loopback, _port);
            _listener.Start();
            var token = _cts.Token;
            _ = Task.Run(() => AcceptLoop(token));
            LastError = null;
            Log.Info($"OBS: страница оверлея на {Url}");
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Log.Warn($"OBS: не удалось открыть порт {_port}: {ex.Message}");
            try { _listener?.Stop(); } catch { }
            _listener = null;
            return false;
        }
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        if (_listener != null) Log.Info("OBS: страница оверлея выключена");
        _listener = null;
    }

    public void Dispose() => Stop();

    private async Task AcceptLoop(CancellationToken ct)
    {
        var listener = _listener;
        while (!ct.IsCancellationRequested && listener != null)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException ex) { LastError = ex.Message; break; }
            _ = Task.Run(() => Handle(client, ct), ct);
        }
    }

    private async Task Handle(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 3000;
                var stream = client.GetStream();
                var buf = new byte[8192];
                int len = 0;
                while (len < buf.Length)
                {
                    int n = await stream.ReadAsync(buf.AsMemory(len), ct).ConfigureAwait(false);
                    if (n <= 0) break;
                    len += n;
                    if (Encoding.ASCII.GetString(buf, 0, len).Contains("\r\n\r\n", StringComparison.Ordinal)) break;
                }
                var resp = Route(Encoding.ASCII.GetString(buf, 0, len), _port, _stateJson);
                await stream.WriteAsync(resp.ToBytes(), ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LastError = ex.Message;
            }
        }
    }

    /// <summary>Ответ на запрос: код, тип и тело.</summary>
    public sealed record Response(int Status, string ContentType, string Body)
    {
        public byte[] ToBytes()
        {
            var body = Encoding.UTF8.GetBytes(Body);
            var reason = Status switch { 200 => "OK", 403 => "Forbidden", 405 => "Method Not Allowed", _ => "Not Found" };
            var head = $"HTTP/1.1 {Status} {reason}\r\nContent-Type: {ContentType}\r\nContent-Length: {body.Length}\r\n" +
                       "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n";
            return Encoding.ASCII.GetBytes(head).Concat(body).ToArray();
        }
    }

    /// <summary>
    /// Разбор запроса (публично для тестов). Только GET; заголовок Host — 127.0.0.1 или localhost (защита от подмены
    /// DNS: чужой сайт не прочитает страницу). «/» — страница для OBS, «/state» — текущее состояние в JSON.
    /// </summary>
    public static Response Route(string request, int port, string stateJson)
    {
        var lines = request.Split("\r\n");
        var first = lines.Length > 0 ? lines[0].Split(' ') : Array.Empty<string>();
        if (first.Length < 2) return new Response(404, "text/plain; charset=utf-8", "not found");
        if (first[0] != "GET") return new Response(405, "text/plain; charset=utf-8", "GET only");
        var host = lines.Skip(1).FirstOrDefault(l => l.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))?[5..].Trim() ?? "";
        if (!IsLocalHost(host, port)) return new Response(403, "text/plain; charset=utf-8", "forbidden");
        var path = first[1];
        int q = path.IndexOf('?');
        if (q >= 0) path = path[..q];
        return path switch
        {
            "/" or "/obs" or "/index.html" => new Response(200, "text/html; charset=utf-8", Page),
            "/state" => new Response(200, "application/json; charset=utf-8", stateJson),
            _ => new Response(404, "text/plain; charset=utf-8", "not found"),
        };
    }

    public static bool IsLocalHost(string host, int port) =>
        host.Equals($"127.0.0.1:{port}", StringComparison.OrdinalIgnoreCase)
        || host.Equals($"localhost:{port}", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Страница для OBS. Параметры адреса: ?panel=0 — без панели (только карточки), ?toasts=0 — без карточек,
    /// ?scale=1.3 — крупнее, ?align=left — карточки слева.
    /// </summary>
    public const string Page = """
<!doctype html>
<html><head><meta charset="utf-8"><title>ROSHIQ — OBS</title>
<style>
html,body{margin:0;background:transparent;overflow:hidden;font-family:"Inter","Segoe UI",Arial,sans-serif;color:#eef1f5}
#wrap{position:absolute;top:12px;right:12px;width:340px;transform-origin:top right;display:flex;flex-direction:column;gap:10px}
body.left #wrap{right:auto;left:12px;transform-origin:top left}
.card{background:rgba(14,17,23,.86);border:1px solid rgba(255,255,255,.10);border-radius:12px;padding:12px 14px;box-shadow:0 6px 24px rgba(0,0,0,.35)}
.hd{display:flex;align-items:center;gap:8px;font-size:11px;letter-spacing:.08em;text-transform:uppercase;color:#9aa4b2;font-weight:700}
.hd i{width:8px;height:8px;border-radius:50%;background:#ff8a3d}
.t{font-size:17px;font-weight:700;margin-top:6px;line-height:1.25}
.d{font-size:13px;color:#c3cad4;margin-top:3px;line-height:1.35}
.gold{display:flex;justify-content:space-between;font-size:12px;color:#ffd27a;margin-top:8px}
.bar{height:4px;border-radius:2px;background:rgba(255,255,255,.08);margin-top:4px;overflow:hidden}
.bar b{display:block;height:100%;background:#ffc857}
.sec{font-size:10.5px;letter-spacing:.08em;text-transform:uppercase;color:#7f8996;margin-top:10px;font-weight:700}
.row{display:flex;justify-content:space-between;gap:8px;font-size:13px;margin-top:4px}
.row span{color:#c3cad4;text-align:right}
.tm{display:flex;justify-content:space-between;font-size:13px;margin-top:3px}
.tm.u{color:#ffc857}.tm.r{color:#7ee081}
#toast{animation:in .25s ease-out}
@keyframes in{from{opacity:0;transform:translateY(-6px)}to{opacity:1;transform:none}}
#toast.off{display:none}
#toast.w{border-color:rgba(255,200,87,.55)}
.hide{display:none}
</style></head>
<body>
<div id="wrap">
  <div class="card off" id="toast"><div class="hd"><i></i><span id="th"></span></div><div class="d" id="tt" style="font-size:14px;color:#eef1f5"></div></div>
  <div class="card hide" id="panel">
    <div class="hd"><i></i><span id="h">ROSHIQ</span></div>
    <div class="t" id="title"></div><div class="d" id="detail"></div>
    <div id="goldBox" class="hide"><div class="gold"><span id="gt"></span><span id="gv"></span></div><div class="bar"><b id="gb"></b></div></div>
    <div id="soonBox" class="hide"><div class="sec" id="st"></div><div id="timers"></div></div>
    <div id="rowsBox" class="hide"><div class="sec" id="rt"></div><div id="rows"></div></div>
  </div>
</div>
<script>
var p=new URLSearchParams(location.search),showPanel=p.get('panel')!=='0',showToasts=p.get('toasts')!=='0';
var sc=parseFloat(p.get('scale')||'1');if(sc>0&&sc<4)document.getElementById('wrap').style.transform='scale('+sc+')';
if(p.get('align')==='left')document.body.classList.add('left');
function $(i){return document.getElementById(i)}
function esc(s){return String(s||'').replace(/[&<>"]/g,function(c){return{'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;'}[c]})}
var lastToast=0,toastTimer=null;
function apply(s){
  var panel=$('panel');
  panel.classList.toggle('hide',!(showPanel&&s.visible&&(s.title||s.detail)));
  $('h').textContent=s.header||'ROSHIQ';$('title').textContent=s.title||'';$('detail').textContent=s.detail||'';
  var g=s.goldProgress>=0&&s.goldTitle;$('goldBox').classList.toggle('hide',!g);
  if(g){$('gt').textContent=s.goldTitle;$('gv').textContent=s.goldValue||'';$('gb').style.width=Math.round(Math.min(1,s.goldProgress)*100)+'%'}
  var tm=s.timers||[];$('soonBox').classList.toggle('hide',!tm.length);$('st').textContent=s.soonTitle||'';
  $('timers').innerHTML=tm.map(function(t){return '<div class="tm'+(t.urgent?' u':'')+(t.ready?' r':'')+'"><b>'+esc(t.name)+'</b><span>'+esc(t.time)+'</span></div>'}).join('');
  var rows=s.expanded?(s.rows||[]):[];$('rowsBox').classList.toggle('hide',!rows.length);$('rt').textContent=s.rowsTitle||'';
  $('rows').innerHTML=rows.map(function(r){return '<div class="row"><b>'+esc(r.title)+'</b><span>'+esc(r.detail)+'</span></div>'}).join('');
  var t=s.toast,box=$('toast');
  if(showToasts&&t&&t.id!==lastToast&&t.untilMs>Date.now()){
    lastToast=t.id;$('th').textContent=t.header||'ROSHIQ';$('tt').textContent=t.text||'';box.classList.toggle('w',!!t.warning);
    box.classList.remove('off');clearTimeout(toastTimer);toastTimer=setTimeout(function(){box.classList.add('off')},Math.max(1500,t.untilMs-Date.now()));
  }
}
function poll(){fetch('/state',{cache:'no-store'}).then(function(r){return r.json()}).then(apply).catch(function(){}).finally(function(){setTimeout(poll,400)})}
poll();
</script>
</body></html>
""";
}
