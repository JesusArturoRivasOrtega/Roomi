using Newtonsoft.Json;
using Roomi.Core.Helpers;

namespace Roomi.Data.Models;

public class GameModel
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("name")]
    public string Name { get; set; } = string.Empty;

    [JsonProperty("slug")]
    public string Slug { get; set; } = string.Empty;

    [JsonProperty("description")]
    public string Description { get; set; } = string.Empty;

    [JsonProperty("category")]
    public string Category { get; set; } = "classic";

    [JsonProperty("difficulty")]
    public string Difficulty { get; set; } = "easy";

    [JsonProperty("minPlayers")]
    public int MinPlayers { get; set; } = 1;

    [JsonProperty("maxPlayers")]
    public int MaxPlayers { get; set; } = 2;

    [JsonProperty("supportsOnline")]
    public bool SupportsOnline { get; set; } = true;

    [JsonProperty("supportsOffline")]
    public bool SupportsOffline { get; set; } = true;

    [JsonProperty("supportsAI")]
    public bool SupportsAI { get; set; }

    [JsonProperty("isActive")]
    public bool IsActive { get; set; } = true;

    // Tombstone para juegos eliminados por admin. Necesario porque los built-ins
    // se inyectan desde fallback; un DELETE normal no basta (volverían a aparecer
    // al recargar). Con este flag el doc queda en Firestore marcado como borrado
    // y el merge lo respeta.
    [JsonProperty("isDeleted")]
    public bool IsDeleted { get; set; } = false;

    [JsonProperty("coverImage")]
    public string CoverImage { get; set; } = string.Empty;

    // Foto custom de portada subida por el admin desde el movil, guardada como
    // base64. Si esta presente, tiene prioridad sobre CoverImage al renderizar.
    [JsonProperty("coverImageBase64")]
    public string CoverImageBase64 { get; set; } = string.Empty;

    [JsonProperty("coverColor")]
    public string CoverColor { get; set; } = "#7C3AED";

    [JsonIgnore]
    public string Color => CoverColor;

    [JsonProperty("icon")]
    public string Icon { get; set; } = "GX";

    [JsonProperty("iconImage")]
    public string IconImage { get; set; } = string.Empty;

    // Igual que CoverImageBase64 pero para el icono cuadrado.
    [JsonProperty("iconImageBase64")]
    public string IconImageBase64 { get; set; } = string.Empty;

    [JsonIgnore]
    public string IconImageSource => string.IsNullOrWhiteSpace(IconImage) ? CoverImage : IconImage;

    // Para que el XAML pueda mostrar la foto custom o caer al asset built-in
    // sin necesidad de logica condicional en cada plantilla.
    [JsonIgnore]
    public bool HasCustomCover => !string.IsNullOrWhiteSpace(CoverImageBase64);

    [JsonIgnore]
    public bool ShowDefaultCover => !HasCustomCover;

    [JsonIgnore]
    public bool HasCustomIcon => !string.IsNullOrWhiteSpace(IconImageBase64);

    [JsonIgnore]
    public bool ShowDefaultIcon => !HasCustomIcon;

    // Devuelve el base64 del icono si existe, sino el de la portada (lo mismo
    // que IconImageSource pero para fotos custom). Asi el icono pequeño tambien
    // usa la foto subida si solo se subio una.
    [JsonIgnore]
    public string PreferredIconBase64 =>
        !string.IsNullOrWhiteSpace(IconImageBase64) ? IconImageBase64 : CoverImageBase64;

    [JsonIgnore]
    public bool HasPreferredIconCustom => !string.IsNullOrWhiteSpace(PreferredIconBase64);

    [JsonIgnore]
    public bool ShowPreferredIconDefault => !HasPreferredIconCustom;

    [JsonProperty("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [JsonProperty("updatedAt")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public string PlayersText => MinPlayers == MaxPlayers
        ? (MinPlayers == 1 ? "1 jugador" : $"{MinPlayers} jugadores")
        : $"{MinPlayers}-{MaxPlayers} jugadores";

    [JsonIgnore]
    public string ModesText
    {
        get
        {
            var modes = new List<string>();
            if (SupportsOffline) modes.Add("Sin conexión");
            if (SupportsOnline) modes.Add("En línea");
            if (SupportsAI) modes.Add("IA");
            return string.Join(" - ", modes);
        }
    }

    [JsonIgnore]
    public string CategoryLabel => DisplayTextHelper.Category(Category);

    [JsonIgnore]
    public string DifficultyLabel => DisplayTextHelper.Difficulty(Difficulty);

    [JsonIgnore]
    public string ActiveActionText => IsActive ? "Pausar" : "Activar";
}
