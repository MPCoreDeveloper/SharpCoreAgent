using System.Globalization;
using SharpCoreAgent.Application;
using SharpCoreAgent.Application.Transcript;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// <c>/undo</c>: restores the most recent completed checkpoint that changed a file, and says what moved.
/// </summary>
/// <remarks>
/// A failed restore leaves the checkpoint in place, so the operation is retryable — which is why the summary
/// distinguishes "restored" from "left alone; the checkpoint is kept". The listing is capped at twenty paths:
/// a big turn can touch a hundred files, and the answer to "did my edit go away" is the count, not the list.
/// </remarks>
internal static class TuiUndo
{
    /// <summary>How many paths the answer lists before it summarises the rest.</summary>
    public const int ListLimit = 20;

    /// <summary>
    /// Restores the last checkpoint into the transcript.
    /// </summary>
    /// <param name="journal">The process-local checkpoint history.</param>
    /// <param name="transcript">Where the answer goes.</param>
    public static void Run(ITurnCheckpointJournal journal, TranscriptBuilder transcript)
    {
        ArgumentNullException.ThrowIfNull(journal);
        ArgumentNullException.ThrowIfNull(transcript);

        var undo = journal.UndoLast();
        if (!undo.HadCheckpoint)
        {
            transcript.AddNotice(
                NoticeKind.Info,
                "undo: nothing to undo; no completed turn in this process changed a file");
            return;
        }

        var summary = string.Create(
            CultureInfo.InvariantCulture,
            $"undo: restored {undo.Restored.Count} file(s), removed {undo.Removed.Count} created file(s)");
        transcript.AddNotice(
            NoticeKind.Info,
            undo.Failures.Count == 0
                ? summary
                : $"{summary} · {undo.Failures.Count} file(s) left alone; the checkpoint is kept");

        var shown = 0;
        foreach (var path in undo.Restored)
        {
            if (shown++ == ListLimit)
            {
                transcript.AddNotice(NoticeKind.Info, "  … more files restored");
                break;
            }

            transcript.AddNotice(NoticeKind.Info, $"  restored {path}");
        }

        foreach (var path in undo.Removed)
        {
            if (shown++ == ListLimit)
            {
                transcript.AddNotice(NoticeKind.Info, "  … more files removed");
                break;
            }

            transcript.AddNotice(NoticeKind.Info, $"  removed  {path}");
        }
    }
}
