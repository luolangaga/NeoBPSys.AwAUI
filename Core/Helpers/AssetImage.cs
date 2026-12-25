namespace neo_bpsys_wpf.Core.Helpers;

/// <summary>Toolkit-independent image descriptor; rendering/decoding belongs to the AwAUI host.</summary>
public sealed record AssetImage(string FilePath, bool Grayscale = false, string? OverlayPath = null);
