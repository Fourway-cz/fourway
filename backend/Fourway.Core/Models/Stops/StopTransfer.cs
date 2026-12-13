namespace Fourway.Core.Models;

/// <summary>
/// Pěší nebo přestupní spojení mezi dvěma zastávkami (např. nástupiště téže stanice).
/// </summary>
/// <param name="FromStopId">Výchozí zastávka.</param>
/// <param name="ToStopId">Cílová zastávka.</param>
/// <param name="Seconds">Doba přesunu v sekundách.</param>
public readonly record struct StopTransfer(Guid FromStopId, Guid ToStopId, int Seconds);
