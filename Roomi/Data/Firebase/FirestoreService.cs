using System.Net.Http.Headers;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Roomi.Core.Constants;

namespace Roomi.Data.Firebase;

/// <summary>
/// Cliente REST para Firestore. Traduce entre objetos C# y el formato tipado de Firestore.
/// </summary>
public class FirestoreService
{
    private readonly HttpClient _http;
    private string? _idToken;
    // Callback opcional: cuando una request devuelve 401 (token expirado), llamamos
    // este delegate para refrescar el token con Firebase Auth y reintentar. El propio
    // AuthService lo cablea para evitar dependencia circular en el DI.
    private Func<Task<bool>>? _tokenRefresher;

    public FirestoreService(HttpClient http)
    {
        _http = http;
    }

    public void SetToken(string? token)
    {
        _idToken = token;
        if (token != null)
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        else
            _http.DefaultRequestHeaders.Authorization = null;
    }

    public void SetTokenRefresher(Func<Task<bool>> refresher) => _tokenRefresher = refresher;

    // Si la respuesta es 401, llama al refresher (si está configurado) y devuelve true
    // para que el caller reintente la request. Devuelve false si no hace falta reintentar
    // o si el refresh falla.
    private async Task<bool> TryRefreshOn401Async(HttpResponseMessage response)
    {
        if (response.StatusCode != System.Net.HttpStatusCode.Unauthorized) return false;
        if (_tokenRefresher == null) return false;
        try { return await _tokenRefresher(); }
        catch { return false; }
    }

    private string DocumentUrl(string collection, string docId) =>
        $"{FirebaseConstants.FirestoreBaseUrl}/{collection}/{docId}";

    private string CollectionUrl(string collection) =>
        $"{FirebaseConstants.FirestoreBaseUrl}/{collection}";

    // ── Leer un documento ──────────────────────────────────────────────────
    public async Task<T?> GetDocumentAsync<T>(string collection, string docId) where T : class
    {
        try
        {
            var response = await _http.GetAsync(DocumentUrl(collection, docId));
            if (!response.IsSuccessStatusCode && await TryRefreshOn401Async(response))
            {
                response.Dispose();
                response = await _http.GetAsync(DocumentUrl(collection, docId));
            }
            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync();
            var doc = JObject.Parse(json);
            return FromFirestoreDocument<T>(doc);
        }
        catch { return null; }
    }

    // Devuelve (found, document). found=false SOLO si el servidor respondió 404.
    // Cualquier otro fallo (red, 401, parseo) devuelve found=true con doc null para
    // que el caller NO asuma "usuario nuevo" y NO sobreescriba datos existentes.
    public async Task<(bool Found, T? Doc)> TryGetDocumentAsync<T>(string collection, string docId) where T : class
    {
        // 3 intentos con back-off: cubre la race en la que la Authorization header
        // recién se acaba de fijar y la primera petición sale antes de aplicar.
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                var response = await _http.GetAsync(DocumentUrl(collection, docId));
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                    return (false, null);

                if (!response.IsSuccessStatusCode)
                {
#if DEBUG
                    var errBody = await response.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"[Firestore] TryGet {collection}/{docId} HTTP {(int)response.StatusCode} (attempt {attempt + 1}): {errBody}");
#endif
                    await Task.Delay(150 * (attempt + 1));
                    continue;
                }

                var json = await response.Content.ReadAsStringAsync();
                var doc = JObject.Parse(json);
                var parsed = FromFirestoreDocument<T>(doc);
                if (parsed == null)
                {
#if DEBUG
                    System.Diagnostics.Debug.WriteLine($"[Firestore] TryGet {collection}/{docId} parsed null. Body: {json}");
#endif
                    await Task.Delay(150 * (attempt + 1));
                    continue;
                }
                return (true, parsed);
            }
            catch (Exception ex)
            {
#if DEBUG
                System.Diagnostics.Debug.WriteLine($"[Firestore] TryGet {collection}/{docId} EX (attempt {attempt + 1}): {ex.Message}");
#endif
                await Task.Delay(150 * (attempt + 1));
            }
        }
        return (true, null);
    }

    // ── Listar colección ──────────────────────────────────────────────────
    public async Task<List<T>> GetCollectionAsync<T>(string collection, string? filter = null) where T : class
    {
        try
        {
            var url = CollectionUrl(collection);
            if (filter != null) url += $"?{filter}";
            var response = await _http.GetAsync(url);
            if (!response.IsSuccessStatusCode && await TryRefreshOn401Async(response))
            {
                response.Dispose();
                response = await _http.GetAsync(url);
            }
            if (!response.IsSuccessStatusCode) return new();

            var json = await response.Content.ReadAsStringAsync();
            var root = JObject.Parse(json);
            var docs = root["documents"] as JArray;
            if (docs == null) return new();

            var list = new List<T>();
            foreach (var doc in docs)
            {
                var item = FromFirestoreDocument<T>(doc as JObject);
                if (item != null) list.Add(item);
            }
            return list;
        }
        catch { return new(); }
    }

    // ── Crear / sobreescribir documento ────────────────────────────────────
    // NOTA: PATCH sin updateMask reemplaza el documento completo (comportamiento correcto).
    // Usar "?updateMask.fieldPaths=*" causa que Firestore interprete * como nombre de campo
    // literal y no actualice ningún campo real en documentos existentes.
    public async Task<bool> SetDocumentAsync<T>(string collection, string docId, T data) where T : class
    {
        try
        {
            var firestoreDoc = ToFirestoreDocument(data);

            // Construye un nuevo StringContent en cada intento porque HttpClient
            // dispose el content tras enviarlo.
            HttpContent NewContent() => new StringContent(firestoreDoc, Encoding.UTF8, "application/json");

            var response = await _http.PatchAsync(DocumentUrl(collection, docId), NewContent());
            if (!response.IsSuccessStatusCode && await TryRefreshOn401Async(response))
            {
                response.Dispose();
                response = await _http.PatchAsync(DocumentUrl(collection, docId), NewContent());
            }

#if DEBUG
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync();
                System.Diagnostics.Debug.WriteLine($"[Firestore] SetDocument FAILED {(int)response.StatusCode} — {collection}/{docId}: {body}");
            }
#endif
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Firestore] SetDocument EXCEPTION — {collection}/{docId}: {ex.Message}");
            return false;
        }
    }

    // ── Actualizar campos específicos ───────────────────────────────────────
    public async Task<bool> UpdateFieldsAsync(string collection, string docId, Dictionary<string, object> fields)
    {
        try
        {
            var fieldsJson = new JObject();
            foreach (var kv in fields)
                fieldsJson[kv.Key] = ToFirestoreValue(kv.Value);

            var doc = new JObject { ["fields"] = fieldsJson };
            var mask = string.Join("&", fields.Keys.Select(k => $"updateMask.fieldPaths={Uri.EscapeDataString(k)}"));
            var url = $"{DocumentUrl(collection, docId)}?{mask}";
            var docJson = doc.ToString();

            HttpContent NewContent() => new StringContent(docJson, Encoding.UTF8, "application/json");

            var response = await _http.PatchAsync(url, NewContent());
            if (!response.IsSuccessStatusCode && await TryRefreshOn401Async(response))
            {
                response.Dispose();
                response = await _http.PatchAsync(url, NewContent());
            }

#if DEBUG
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync();
                System.Diagnostics.Debug.WriteLine($"[Firestore] UpdateFields FAILED {(int)response.StatusCode} — {collection}/{docId}: {body}");
            }
#endif
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Firestore] UpdateFields EXCEPTION — {collection}/{docId}: {ex.Message}");
            return false;
        }
    }

    // ── Eliminar documento ─────────────────────────────────────────────────
    public async Task<bool> DeleteDocumentAsync(string collection, string docId)
    {
        try
        {
            var response = await _http.DeleteAsync(DocumentUrl(collection, docId));
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    // ── Ejecutar query ─────────────────────────────────────────────────────
    public async Task<List<T>> QueryAsync<T>(string collection, List<FirestoreFilter> filters) where T : class
    {
        try
        {
            var url = $"{FirebaseConstants.FirestoreBaseUrl}:runQuery";
            var query = BuildStructuredQuery(collection, filters);
            var content = new StringContent(query, Encoding.UTF8, "application/json");
            var response = await _http.PostAsync(url, content);
            if (!response.IsSuccessStatusCode) return new();

            var json = await response.Content.ReadAsStringAsync();
            var results = JArray.Parse(json);
            var list = new List<T>();
            foreach (var result in results)
            {
                var doc = result["document"] as JObject;
                if (doc != null)
                {
                    var item = FromFirestoreDocument<T>(doc);
                    if (item != null) list.Add(item);
                }
            }
            return list;
        }
        catch { return new(); }
    }

    // ── Conversión Firestore → C# ──────────────────────────────────────────
    private static readonly JsonSerializerSettings _readSettings = new()
    {
        Converters = { new FlexibleDateTimeConverter() },
        Culture = System.Globalization.CultureInfo.InvariantCulture
    };

    private T? FromFirestoreDocument<T>(JObject? doc) where T : class
    {
        if (doc == null) return null;
        var fields = doc["fields"] as JObject;
        if (fields == null) return null;

        var plain = new JObject();
        foreach (var field in fields)
            plain[field.Key] = FromFirestoreValue(field.Value as JObject);

        // Extraer id del nombre del documento
        var name = doc["name"]?.ToString();
        if (name != null && plain["id"] == null)
        {
            var id = name.Split('/').Last();
            plain["id"] = id;
        }

        return JsonConvert.DeserializeObject<T>(plain.ToString(), _readSettings);
    }

    private JToken? FromFirestoreValue(JObject? value)
    {
        if (value == null) return null;
        if (value["stringValue"] != null) return value["stringValue"];
        if (value["integerValue"] != null) return value["integerValue"];
        if (value["doubleValue"] != null) return value["doubleValue"];
        if (value["booleanValue"] != null) return value["booleanValue"];
        if (value["timestampValue"] != null) return value["timestampValue"];
        if (value["nullValue"] != null) return null;
        if (value["arrayValue"] != null)
        {
            var arr = new JArray();
            var values = value["arrayValue"]?["values"] as JArray;
            if (values != null)
                foreach (var v in values)
                    arr.Add(FromFirestoreValue(v as JObject) ?? JValue.CreateNull());
            return arr;
        }
        if (value["mapValue"] != null)
        {
            var map = new JObject();
            var mapFields = value["mapValue"]?["fields"] as JObject;
            if (mapFields != null)
                foreach (var f in mapFields)
                    map[f.Key] = FromFirestoreValue(f.Value as JObject);
            return map;
        }
        return null;
    }

    // ── Conversión C# → Firestore ──────────────────────────────────────────
    private string ToFirestoreDocument<T>(T data)
    {
        var json = JsonConvert.SerializeObject(data);
        var plain = JObject.Parse(json);
        var fields = new JObject();
        foreach (var prop in plain)
            fields[prop.Key] = ToFirestoreValue(prop.Value);
        return new JObject { ["fields"] = fields }.ToString();
    }

    private JObject ToFirestoreValue(object? value)
    {
        if (value == null || (value is JValue jv && jv.Type == JTokenType.Null))
            return new JObject { ["nullValue"] = "NULL_VALUE" };

        if (value is JToken token)
        {
            return token.Type switch
            {
                JTokenType.String => new JObject { ["stringValue"] = token.ToString() },
                JTokenType.Integer => new JObject { ["integerValue"] = token.ToString() },
                JTokenType.Float => new JObject { ["doubleValue"] = token.ToObject<double>() },
                JTokenType.Boolean => new JObject { ["booleanValue"] = token.ToObject<bool>() },
                JTokenType.Null => new JObject { ["nullValue"] = "NULL_VALUE" },
                // Importante: las fechas DEBEN ir como timestampValue ISO-8601.
                // Si caen al default, ToString() usa la cultura del dispositivo
                // (ej. es-MX → "21/5/2026 5:15:20 p. m.") y rompe la deserialización.
                JTokenType.Date => new JObject { ["timestampValue"] = token.ToObject<DateTime>().ToUniversalTime().ToString("o", System.Globalization.CultureInfo.InvariantCulture) },
                JTokenType.Array => ArrayToFirestore(token as JArray),
                JTokenType.Object => MapToFirestore(token as JObject),
                _ => new JObject { ["stringValue"] = token.ToString() }
            };
        }

        return value switch
        {
            string s => new JObject { ["stringValue"] = s },
            int i => new JObject { ["integerValue"] = i.ToString() },
            long l => new JObject { ["integerValue"] = l.ToString() },
            double d => new JObject { ["doubleValue"] = d },
            bool b => new JObject { ["booleanValue"] = b },
            DateTime dt => new JObject { ["timestampValue"] = dt.ToString("o") },
            _ => new JObject { ["stringValue"] = value.ToString() }
        };
    }

    private JObject ArrayToFirestore(JArray? arr)
    {
        var values = new JArray();
        if (arr != null)
            foreach (var item in arr)
                values.Add(ToFirestoreValue(item));
        return new JObject { ["arrayValue"] = new JObject { ["values"] = values } };
    }

    private JObject MapToFirestore(JObject? obj)
    {
        var fields = new JObject();
        if (obj != null)
            foreach (var prop in obj)
                fields[prop.Key] = ToFirestoreValue(prop.Value);
        return new JObject { ["mapValue"] = new JObject { ["fields"] = fields } };
    }

    private string BuildStructuredQuery(string collection, List<FirestoreFilter> filters)
    {
        var query = new JObject
        {
            ["structuredQuery"] = new JObject
            {
                ["from"] = new JArray { new JObject { ["collectionId"] = collection } },
                ["where"] = filters.Count == 1
                    ? BuildFilter(filters[0])
                    : new JObject
                    {
                        ["compositeFilter"] = new JObject
                        {
                            ["op"] = "AND",
                            ["filters"] = new JArray(filters.Select(f => BuildFilter(f)))
                        }
                    }
            }
        };
        return query.ToString();
    }

    private JObject BuildFilter(FirestoreFilter f) => new()
    {
        ["fieldFilter"] = new JObject
        {
            ["field"] = new JObject { ["fieldPath"] = f.Field },
            ["op"] = f.Op,
            ["value"] = ToFirestoreValue(f.Value)
        }
    };
}

// Acepta DateTime en ISO-8601 (formato nuevo) o en formato locale español
// (ej. "21/5/2026 5:15:20 p. m.") que quedó guardado en docs antiguos por el
// bug en ToFirestoreValue antes del fix. Tras este fix, los docs se reescriben
// como timestampValue ISO al primer Save, pero los viejos siguen siendo legibles.
internal class FlexibleDateTimeConverter : Newtonsoft.Json.Converters.IsoDateTimeConverter
{
    private static readonly System.Globalization.CultureInfo[] _cultures =
    {
        System.Globalization.CultureInfo.InvariantCulture,
        new("es-MX"),
        new("es-ES"),
        new("en-US")
    };

    public override object? ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
    {
        if (reader.TokenType == JsonToken.Date) return reader.Value;
        if (reader.TokenType == JsonToken.Null) return null;
        var s = reader.Value?.ToString();
        if (string.IsNullOrWhiteSpace(s)) return null;

        // ISO primero
        if (DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind, out var iso))
            return iso;

        // Locale español / otros (docs viejos con "21/5/2026 5:15:20 p. m.")
        foreach (var c in _cultures)
            if (DateTime.TryParse(s, c, System.Globalization.DateTimeStyles.AssumeLocal, out var parsed))
                return parsed;

        // Último recurso: no romper el login si la fecha es ilegible.
        return DateTime.UtcNow;
    }
}

public class FirestoreFilter
{
    public string Field { get; set; } = string.Empty;
    public string Op { get; set; } = "EQUAL";
    public object Value { get; set; } = string.Empty;
}
