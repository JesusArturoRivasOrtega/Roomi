using System.Net.Http.Headers;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Roomi.Core.Constants;

namespace Roomi.Data.Firebase;

/// <summary>
/// Cliente para Firebase Realtime Database. Usa REST para escrituras y
/// Server-Sent Events (text/event-stream) para listeners en tiempo real,
/// que es la forma nativa de Firebase RTDB para streams. Mucho mas rapido
/// que el polling de 2s que tenia antes esta clase.
/// </summary>
public class FirebaseRealtimeService
{
    private readonly HttpClient _http;
    // Cliente dedicado para SSE. CRITICO: forzamos SocketsHttpHandler en lugar
    // del AndroidMessageHandler por defecto, porque el handler nativo Java de
    // Android (HttpURLConnection/OkHttp) NO entrega body chunked de manera
    // incremental — los eventos SSE quedan buferados y ReadLineAsync nunca
    // retorna hasta que el servidor cierre la conexion. SocketsHttpHandler es
    // pure-managed y maneja chunked correctamente en todas las plataformas.
    private readonly HttpClient _streamHttp = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(15),
        PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
        AllowAutoRedirect = true
    })
    {
        // Sin timeout: SSE mantiene la conexion abierta indefinidamente.
        Timeout = Timeout.InfiniteTimeSpan
    };
    private string? _token;

    public FirebaseRealtimeService(HttpClient http)
    {
        _http = http;
    }

    public void SetToken(string? token) => _token = token;

    // Habilitar/deshabilitar logs verbosos por listener. En produccion lo
    // dejamos en true para investigar reportes de sincronizacion; cuando
    // todo este estable basta con cambiar a false.
    private const bool VerboseListenLogs = true;
    private static void Log(string message)
    {
        if (VerboseListenLogs)
            System.Diagnostics.Debug.WriteLine($"[Realtime] {message}");
    }

    private string Url(string path) =>
        $"{FirebaseConstants.RealtimeBaseUrl}/{path}.json" +
        (_token != null ? $"?auth={_token}" : "");

    public async Task<T?> GetAsync<T>(string path)
    {
        try
        {
            var response = await _http.GetAsync(Url(path));
            if (!response.IsSuccessStatusCode) return default;
            var json = await response.Content.ReadAsStringAsync();
            if (json == "null") return default;
            return JsonConvert.DeserializeObject<T>(json);
        }
        catch { return default; }
    }

    public async Task<bool> SetAsync<T>(string path, T data)
    {
        try
        {
            var json = JsonConvert.SerializeObject(data);
            var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            var response = await _http.PutAsync(Url(path), content);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync();
                Log($"PUT {path} FAILED {(int)response.StatusCode}: {body}");
            }
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            Log($"PUT {path} EXCEPTION: {ex.Message}");
            return false;
        }
    }

    public async Task<bool> UpdateAsync(string path, Dictionary<string, object> fields)
    {
        try
        {
            var json = JsonConvert.SerializeObject(fields);
            var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            var request = new HttpRequestMessage(new HttpMethod("PATCH"), Url(path)) { Content = content };
            var response = await _http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync();
                Log($"PATCH {path} FAILED {(int)response.StatusCode}: {body}");
            }
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            Log($"PATCH {path} EXCEPTION: {ex.Message}");
            return false;
        }
    }

    public async Task<bool> DeleteAsync(string path)
    {
        try
        {
            var response = await _http.DeleteAsync(Url(path));
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>
    /// Suscripcion en tiempo real. Corre DOS loops en paralelo:
    ///
    /// 1) SSE (Server-Sent Events): baja latencia (~150 ms) cuando funciona.
    ///    Sobre Android con el handler nativo de Java, los streams chunked
    ///    pueden quedar buferados y no entregar eventos hasta cerrar la
    ///    conexion — por eso forzamos SocketsHttpHandler en _streamHttp.
    ///
    /// 2) Polling como red de seguridad. Aunque el SSE este roto o no entregue
    ///    eventos por culpa del runtime/dispositivo, el polling garantiza que
    ///    el caller reciba actualizaciones. La frecuencia del polling es
    ///    `max(300, intervalMs)` para no machacar Firebase mas alla de 3 reads/s.
    ///
    /// Los dos paths llaman a `onUpdate` con el ultimo estado. Aplicar el mismo
    /// estado dos veces tiene que ser idempotente del lado del caller (en este
    /// proyecto lo es: cada VM reconstruye su tablero/estado a partir del payload).
    /// </summary>
    public IDisposable Listen<T>(string path, Action<T?> onUpdate, int intervalMs = 1500)
    {
        var cts = new CancellationTokenSource();
        Log($"Listen START path={path} intervalMs={intervalMs}");
        _ = Task.Run(() => RunStreamLoopAsync(path, onUpdate, intervalMs, cts.Token));
        // Piso de 100 ms: para juegos en tiempo real (Air Hockey, Tanques) que
        // pasan intervalMs=50, dar 10 polls/seg es lo minimo aceptable para que
        // no se sienta a saltos cuando el SSE no entrega eventos en Android.
        // Para Lobby/Gato/Ajedrez/Timbiriche pasan intervalMs=1500 y el piso
        // no aplica (se usa el 1500 que pidio el caller).
        _ = Task.Run(() => RunPollingLoopAsync(path, onUpdate, Math.Max(100, intervalMs), cts.Token));
        return new ListenSubscription(path, cts);
    }

    private sealed class ListenSubscription(string path, CancellationTokenSource cts) : IDisposable
    {
        private int _disposed;
        public void Dispose()
        {
            if (System.Threading.Interlocked.Exchange(ref _disposed, 1) == 1) return;
            Log($"Listen STOP path={path}");
            try { cts.Cancel(); } catch { }
            cts.Dispose();
        }
    }

    private async Task RunPollingLoopAsync<T>(string path, Action<T?> onUpdate, int intervalMs, CancellationToken ct)
    {
        // Polling como red de seguridad. Solo notifica cuando el JSON crudo cambia
        // para no disparar callbacks redundantes (que llevan a redibujos inutiles
        // en MAUI).
        string? lastJson = null;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(intervalMs, ct);
                var response = await _http.GetAsync(Url(path), ct);
                if (!response.IsSuccessStatusCode)
                {
                    Log($"POLL {path} HTTP {(int)response.StatusCode}");
                    continue;
                }
                var json = await response.Content.ReadAsStringAsync(ct);
                if (json == lastJson) continue;
                lastJson = json;

                T? data;
                if (json == "null") { data = default; }
                else
                {
                    try { data = JsonConvert.DeserializeObject<T>(json); }
                    catch (Exception ex)
                    {
                        Log($"POLL {path} DESERIALIZE FAILED: {ex.Message}");
                        continue;
                    }
                }
                Log($"POLL {path} update ({json.Length} bytes)");
                try { onUpdate(data); }
                catch (Exception ex) { Log($"POLL {path} callback threw: {ex.Message}"); }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Log($"POLL {path} EX: {ex.Message}"); }
        }
    }

    private async Task RunStreamLoopAsync<T>(string path, Action<T?> onUpdate, int pollFallbackMs, CancellationToken ct)
    {
        // Estado local: en RTDB, los eventos SSE son incrementales relativos al
        // path subscrito. Reconstruimos el objeto en JSON y deserializamos al
        // tipo T cada vez que cambia.
        JToken? rootState = null;
        int consecutiveFailures = 0;
        // Si pasan mas de 45s sin un evento (Firebase manda keep-alive cada ~30s),
        // asumimos que el stream esta muerto y reconectamos. Esto cubre el caso
        // en que el handler de red tenia el stream bufereado y nunca entrego nada.
        var idleTimeout = TimeSpan.FromSeconds(45);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, Url(path));
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

                using var response = await _streamHttp.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

                if (!response.IsSuccessStatusCode)
                {
                    Log($"SSE {path} HTTP {(int)response.StatusCode} — relying on polling");
                    await Task.Delay(pollFallbackMs, ct);
                    continue;
                }

                Log($"SSE {path} connected");
                consecutiveFailures = 0;
                rootState = null;

                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var reader = new StreamReader(stream);

                string? currentEvent = null;
                while (!ct.IsCancellationRequested)
                {
                    // Idle-timeout: si no llega NADA (ni keep-alive) en idleTimeout,
                    // rompemos para reconectar. Esto rescata el caso en que el
                    // handler de Android tiene el stream bufereado.
                    var readTask = reader.ReadLineAsync(ct).AsTask();
                    var timeoutTask = Task.Delay(idleTimeout, ct);
                    var completed = await Task.WhenAny(readTask, timeoutTask);
                    if (completed == timeoutTask)
                    {
                        Log($"SSE {path} idle timeout, reconnecting");
                        break;
                    }

                    string? line;
                    try { line = await readTask; }
                    catch (OperationCanceledException) { return; }
                    if (line == null) break;

                    if (line.StartsWith("event:"))
                    {
                        currentEvent = line[6..].Trim();
                        continue;
                    }
                    if (line.StartsWith("data:"))
                    {
                        var payload = line[5..].Trim();
                        if (currentEvent == "put" || currentEvent == "patch")
                        {
                            Log($"SSE {path} event={currentEvent} ({payload.Length} bytes)");
                            ApplyEvent(currentEvent, payload, ref rootState, onUpdate);
                        }
                        // keep-alive y otros: ignorar
                    }
                    // Linea vacia separa eventos
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                // Back-off exponencial limitado a 8 s para no spamear ante caidas.
                consecutiveFailures++;
                var delay = Math.Min(8000, 250 * (int)Math.Pow(2, Math.Min(consecutiveFailures, 5)));
                Log($"SSE {path} EX (try #{consecutiveFailures}, retry in {delay}ms): {ex.Message}");
                try { await Task.Delay(delay, ct); }
                catch (OperationCanceledException) { return; }
            }
        }
    }

    private static void ApplyEvent<T>(string eventName, string payload, ref JToken? rootState, Action<T?> onUpdate)
    {
        try
        {
            var envelope = JObject.Parse(payload);
            var eventPath = envelope["path"]?.ToString() ?? "/";
            var data = envelope["data"];

            if (eventName == "put")
            {
                if (eventPath == "/" || string.IsNullOrEmpty(eventPath))
                {
                    rootState = data is JValue v && v.Value == null ? null : data;
                }
                else
                {
                    rootState ??= new JObject();
                    SetByPath(rootState, eventPath, data);
                }
            }
            else if (eventName == "patch")
            {
                if (data is JObject patchObj)
                {
                    rootState ??= new JObject();
                    var target = eventPath == "/" ? rootState : NavigateOrCreate(rootState, eventPath);
                    if (target is JObject obj)
                    {
                        foreach (var prop in patchObj.Properties())
                            obj[prop.Name] = prop.Value;
                    }
                }
            }

            if (rootState == null)
            {
                onUpdate(default);
            }
            else
            {
                try
                {
                    var typed = rootState.ToObject<T>();
                    onUpdate(typed);
                }
                catch (Exception ex)
                {
                    Log($"SSE deserialize<{typeof(T).Name}> FAILED: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            // Si el envelope viene mal formado, logueamos y seguimos.
            Log($"SSE ApplyEvent FAILED event={eventName}: {ex.Message}");
        }
    }

    private static void SetByPath(JToken root, string path, JToken? value)
    {
        var segments = path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            // Path raiz ya manejado en ApplyEvent.
            return;
        }

        JToken cursor = root;
        for (int i = 0; i < segments.Length - 1; i++)
        {
            var seg = segments[i];
            if (cursor is JObject obj)
            {
                if (obj[seg] is not JObject child)
                {
                    child = new JObject();
                    obj[seg] = child;
                }
                cursor = child;
            }
            else return;
        }

        if (cursor is JObject leaf)
        {
            var lastSeg = segments[^1];
            if (value is null || (value is JValue jv && jv.Value == null))
                leaf.Remove(lastSeg);
            else
                leaf[lastSeg] = value;
        }
    }

    private static JToken? NavigateOrCreate(JToken root, string path)
    {
        var segments = path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        JToken cursor = root;
        foreach (var seg in segments)
        {
            if (cursor is JObject obj)
            {
                if (obj[seg] is not JObject child)
                {
                    child = new JObject();
                    obj[seg] = child;
                }
                cursor = child;
            }
            else return null;
        }
        return cursor;
    }

}
