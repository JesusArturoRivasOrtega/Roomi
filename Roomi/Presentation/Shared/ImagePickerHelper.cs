namespace Roomi.Presentation.Shared;

/// <summary>
/// Helper compartido para abrir el MediaPicker, leer la foto elegida con un
/// limite de tamaño y devolverla como base64. Lo usan EditProfilePage,
/// UsersCrud (admin) y GamesCrud (admin) para no duplicar la lógica.
/// </summary>
public static class ImagePickerHelper
{
    // 650 KB cabe holgadamente en un documento de Firestore (limite 1 MB) y aun
    // deja espacio para los demas campos. Subir mas grande se reemplaza por una
    // alerta al usuario.
    public const int DefaultMaxBytes = 650 * 1024;

    public sealed class PickResult
    {
        public string? Base64 { get; init; }
        public string? Error { get; init; }
        public bool Cancelled { get; init; }
    }

    public static async Task<PickResult> PickPhotoAsBase64Async(
        string title = "Selecciona una foto",
        int maxBytes = DefaultMaxBytes)
    {
        try
        {
            var pick = await MediaPicker.Default.PickPhotoAsync(new MediaPickerOptions
            {
                Title = title
            });

            if (pick == null)
                return new PickResult { Cancelled = true };

            await using var input = await pick.OpenReadAsync();
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            int read;

            while ((read = await input.ReadAsync(buffer)) > 0)
            {
                if (output.Length + read > maxBytes)
                {
                    var kb = maxBytes / 1024;
                    return new PickResult
                    {
                        Error = $"La imagen supera el limite de {kb} KB. Elige una foto mas pequeña."
                    };
                }

                output.Write(buffer, 0, read);
            }

            return new PickResult { Base64 = Convert.ToBase64String(output.ToArray()) };
        }
        catch (Exception ex)
        {
            return new PickResult { Error = $"No se pudo cargar la foto: {ex.Message}" };
        }
    }
}
