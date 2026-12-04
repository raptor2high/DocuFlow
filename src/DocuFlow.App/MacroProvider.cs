using DocuFlow.Conversion.Documents;
using DocuFlow.Conversion.Imaging;
using DocuFlow.Conversion.Media;
using DocuFlow.Conversion.Pdf;
using DocuFlow.Core;
using DocuFlow.Infrastructure;
using DocuFlow.Tools;

namespace DocuFlow.App;

/// <summary>Runs a saved sequence as one normal DocuFlow job with one result per selected file.</summary>
internal sealed class MacroProvider(Func<OperationRegistry> registry) : IOperationProvider
{
    private const string ProviderId = "shortcuts.macro";
    private IReadOnlyDictionary<string, OperationDescriptor>? _catalog;
    public string Id => ProviderId;

    public IEnumerable<OperationDescriptor> GetOperations(FileSet files, OperationMode mode) => [];

    public OperationDescriptor Describe(ShortcutMacro macro) =>
        new($"macro.{macro.Id:N}", ProviderId, OperationMode.Tools, macro.Name, null, macro.Name, "",
            $"Running {macro.Name}", 0);

    private IReadOnlyDictionary<string, OperationDescriptor> Catalog => _catalog ??= BuildCatalog();

    public IReadOnlyList<MacroStepOption> Options => Catalog.Values
        .Select(op => new MacroStepOption(op.Id, StepLabel(op)))
        .OrderBy(op => op.Label, StringComparer.CurrentCultureIgnoreCase).ToArray();

    public bool Supports(ShortcutMacro macro) => macro.StepIds.All(Catalog.ContainsKey);

    private Dictionary<string, OperationDescriptor> BuildCatalog()
    {
        string[] samples = ["photo.jpg", "photo.png", "clip.mp4", "song.mp3", "document.pdf", "report.docx",
            "report.doc", "sheet.xls", "sheet.xlsx", "slides.ppt", "slides.pptx", "drawing.cdr"];
        var available = new Dictionary<string, OperationDescriptor>(StringComparer.Ordinal);
        foreach (string sample in samples)
        foreach (var mode in new[] { OperationMode.Convert, OperationMode.Tools })
        foreach (var op in registry().Query(new FileSet([sample]), mode))
            if (CanUse(op)) available.TryAdd(op.Id, op);
        return available;
    }

    // These options run without dialogs, leave the input alone, and produce at most one file.
    private static bool CanUse(OperationDescriptor op) => !op.NeedsInput && !op.RequiresLicense && !OperationRegistry.IsLocked(op) &&
        (op.ProviderId switch
        {
            ImageConversionProvider.ProviderId or ImageToolsProvider.ProviderId or DocumentProvider.ProviderId or
                MediaFoundationProvider.ProviderId => true,
            PdfProvider.ProviderId => op.Id == "convert.image.pdf",
            PdfToolsProvider.ProviderId => op.Id == "tool.pdf.compress" || op.Id.StartsWith("tool.pdf.rotate.", StringComparison.Ordinal),
            MediaEditingProvider.ProviderId => op.Id is "convert.video.gif" or "tool.video.snapshot",
            _ => false,
        });

    private static string StepLabel(OperationDescriptor op)
    {
        string topic = op.ProviderId switch
        {
            ImageConversionProvider.ProviderId or ImageToolsProvider.ProviderId or PdfProvider.ProviderId => "Image",
            PdfToolsProvider.ProviderId => "PDF",
            DocumentProvider.ProviderId => op.Id.StartsWith("convert.drawing.", StringComparison.Ordinal) ? "Drawing" : "Document",
            MediaFoundationProvider.ProviderId => op.Id.StartsWith("tool.audio.", StringComparison.Ordinal) ? "Audio" : "Media",
            MediaEditingProvider.ProviderId => "Video",
            _ => "File",
        };
        string label = op.Mode == OperationMode.Convert ? $"Convert to {op.Label}" :
            op.Group is { } group ? $"{group.Label} · {op.Label}" : op.Label;
        return $"{topic} · {label}";
    }

    public async Task ExecuteAsync(OperationDescriptor operation, FileSet files, OperationContext context,
        IProgress<FileOutcome> progress, CancellationToken ct)
    {
        if (context.Input is not ShortcutMacro macro || !Supports(macro))
            throw new InvalidOperationException("This shortcut contains a step that isn't available.");

        var steps = macro.StepIds.Select(id => Catalog[id]).ToArray();
        foreach (string source in files)
        {
            ct.ThrowIfCancellationRequested();
            try { progress.Report(await RunFileAsync(source, steps, context, ct).ConfigureAwait(false)); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { progress.Report(new(source, OutcomeStatus.Failed, Message: ex.Message)); }
        }
    }

    private async Task<FileOutcome> RunFileAsync(string source, OperationDescriptor[] steps, OperationContext context,
        CancellationToken ct)
    {
        if (!File.Exists(source)) return new(source, OutcomeStatus.Failed, Message: "Select an existing file.");

        // Intermediate files stay private. The final step writes to the configured destination for the original file.
        string? work = null;
        string current = source;
        var destination = new OutputOptions(OutputLocation.Folder, context.Output.DirectoryFor(source));
        string? lastSkip = null;
        try
        {
            for (int index = 0; index < steps.Length; index++)
            {
                ct.ThrowIfCancellationRequested();
                var step = steps[index];
                var input = new FileSet([current]);
                var registryInstance = registry();
                var allowed = registryInstance.Query(input, step.Mode).FirstOrDefault(op => op.Id == step.Id && CanUse(op));
                string stepName = $"Step {index + 1} ({StepLabel(step)})";
                if (allowed is null)
                {
                    if (AlreadyInFormat(step, current)) { lastSkip = $"Already {step.Label}."; continue; }
                    return new(source, OutcomeStatus.Failed, Message: $"{stepName} can't run on {Path.GetExtension(current)} files.");
                }

                bool lastStep = index == steps.Length - 1;
                int stepIndex = index;
                var output = destination;
                if (!lastStep)
                {
                    work ??= Directory.CreateTempSubdirectory("DocuFlow-macro-").FullName;
                    output = new(OutputLocation.Folder, Path.Combine(work, stepIndex.ToString()));
                }
                var result = new StepResult();
                await registryInstance.ProviderFor(allowed).ExecuteAsync(allowed, input, context with
                {
                    Output = output,
                    Input = null,
                    ReportFileFraction = value => context.ReportFileFraction?.Invoke((stepIndex + value) / steps.Length),
                }, result, ct).ConfigureAwait(false);

                if (result.Outcome is { Status: OutcomeStatus.Skipped } skipped) lastSkip = skipped.Message;
                else if (result.Outcome is { Status: OutcomeStatus.Canceled }) throw new OperationCanceledException(ct);
                else if (result.Outcome is not { Status: OutcomeStatus.Succeeded, Output: { } path } || !File.Exists(path))
                    return new(source, OutcomeStatus.Failed, Message: $"{stepName}: {result.Outcome?.Message ?? "No output was produced."}");
                else if (lastStep) return new(source, OutcomeStatus.Succeeded, path);
                else current = path;

                context.ReportFileFraction?.Invoke((index + 1d) / steps.Length);
            }

            if (current == source) return new(source, OutcomeStatus.Skipped, Message: lastSkip);
            // The last step was already satisfied. Publish the last file that actually changed.
            string saved = SafeOutput.Write(current, destination, null, null, stream =>
            {
                using var input = File.OpenRead(current);
                input.CopyToAsync(stream, ct).GetAwaiter().GetResult();
            }, temp => new FileInfo(temp).Length == new FileInfo(current).Length ? null : "The copy is incomplete.", ct);
            return new(source, OutcomeStatus.Succeeded, saved);
        }
        finally
        {
            if (work is not null)
                try { Directory.Delete(work, recursive: true); }
                catch (IOException ex) { Log.Warn($"Macro cleanup: {ex.Message}"); }
                catch (UnauthorizedAccessException ex) { Log.Warn($"Macro cleanup: {ex.Message}"); }
        }
    }

    private static bool AlreadyInFormat(OperationDescriptor op, string file)
    {
        if (op.ProviderId == ImageConversionProvider.ProviderId)
            return string.Equals(WicImageCodec.FormatOf(file)?.Name, op.Label, StringComparison.OrdinalIgnoreCase);
        if (op.ProviderId != MediaFoundationProvider.ProviderId || op.Mode != OperationMode.Convert) return false;
        string extension = Path.GetExtension(file).ToLowerInvariant();
        return op.Id == $"convert.media{extension}" || (op.Id == "convert.media.mp4" && extension == ".m4v");
    }

    private sealed class StepResult : IProgress<FileOutcome>
    {
        public FileOutcome? Outcome { get; private set; }
        public void Report(FileOutcome value) => Outcome = value;
    }
}
