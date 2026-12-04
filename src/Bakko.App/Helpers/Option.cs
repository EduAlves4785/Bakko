namespace Bakko.App.Helpers;

/// <summary>Item de ComboBox: valor + texto exibido.</summary>
public sealed record Option<T>(T Value, string Label);
