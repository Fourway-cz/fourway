namespace Fourway.Import.Pipeline;

public interface IImportSource
{
    string Name { get; }

    Task<ImportSourceResult> RunAsync(CancellationToken cancellationToken = default);
}
