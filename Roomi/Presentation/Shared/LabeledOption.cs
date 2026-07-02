namespace Roomi.Presentation.Shared;

/// <summary>
/// Par etiqueta-valor para Pickers donde el valor persistido es un slug en
/// ingles (ej. "classic", "easy", "public") y queremos mostrar el texto en
/// español sin tocar la base de datos.
/// </summary>
public sealed class LabeledOption
{
    public string Label { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public override string ToString() => Label;
}
