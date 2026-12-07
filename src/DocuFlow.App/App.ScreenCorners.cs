using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DocuFlow.Core;
using DocuFlow.Infrastructure;
using DocuFlow.Tools;
using DocuFlow.UI.ScreenCorners;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.DragDrop;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private DispatcherTimer? _cornerTimer;
    private CornerTargetWindow? _cornerWindow;
    private ScreenCorner? _dropCorner;
    private CornerAssignment? _dropAssignment;
    private bool _cancelledCornerDrag, _cornerAppNeedsReentry, _cornerActionPending;
    private long? _cornerReleasedAt;

    private static bool CornerSettingsChanged(AppSettings before, AppSettings after) =>
        before.ScreenCornersEnabled != after.ScreenCornersEnabled || before.CornerAppEnabled != after.CornerAppEnabled ||
        before.CornerApp != after.CornerApp || Enum.GetValues<ScreenCorner>().Any(c => before.AssignmentFor(c) != after.AssignmentFor(c));

    private void ApplyScreenCorners()
    {
        HideCorner();
        _cornerAppNeedsReentry = false;
        if (InputsSuspended || (!_settings.ScreenCornersEnabled && !_settings.CornerAppEnabled))
        {
            _cornerTimer?.Stop();
            return;
        }
        if (_cornerTimer is null)
        {
            _cornerTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(32) };
            _cornerTimer.Tick += (_, _) => UpdateCorner();
        }
        _cornerTimer.Start();
    }

    private bool CanUseCorners() => AutomaticInputAllowed() && !InputLockActive &&
        _interaction?.IsActive != true && !_textDialogOpen && !_cornerActionPending;

    private void UpdateCorner()
    {
        bool held = DragSessionDetector.DragButtonDown;
        if (!held) _cancelledCornerDrag = false;
        if (held && Win32.IsDown(Win32.VK_ESCAPE)) _cancelledCornerDrag = true;
        if (!CanUseCorners() || _cancelledCornerDrag)
        {
            HideCorner();
            return;
        }

        bool dragging = held && _detector?.HasNativeDrag == true;
        if (!dragging && !_settings.CornerAppEnabled && _dropCorner is null)
            return;
        if (!Win32.GetCursorPos(out var pointer))
        {
            HideCorner();
            return;
        }

        if (_dropCorner is not null && !held)
        {
            // The shell can deliver Drop just after the physical mouse-up is visible.
            _cornerReleasedAt ??= Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(_cornerReleasedAt.Value) < TimeSpan.FromMilliseconds(140)) return;
        }
        else _cornerReleasedAt = null;
        if (!dragging && !_settings.CornerAppEnabled)
        {
            HideCorner();
            return;
        }
        var monitor = ScreenInfo.MonitorAt(pointer);
        var work = monitor.WorkArea;
        double approachRadius = (dragging ? CornerTargetWindow.Radius + 28 : 48) * monitor.Scale;
        var approachedCorner = FindApproachedCorner(pointer, work, approachRadius);
        bool insideVisibleTarget = _cornerWindow?.Contains(pointer) == true;

        if (dragging)
        {
            _cornerAppNeedsReentry = true;
            var corner = approachedCorner ?? (insideVisibleTarget ? _dropCorner : null);
            if (_settings.ScreenCornersEnabled && corner is { } edgeCorner &&
                _settings.AssignmentFor(edgeCorner) is { Action: not CornerAction.Nothing } assignment)
            {
                _dropCorner = edgeCorner;
                _dropAssignment = assignment;
                var (glyph, label) = CornerDropLabel(assignment);
                PresentCorner(edgeCorner, monitor, glyph, label, drop: true);
                return;
            }
            HideCorner();
            return;
        }

        bool nearLauncher = approachedCorner == ScreenCorner.BottomRight;
        bool launcherVisible = _dropCorner is null && insideVisibleTarget;
        if (!nearLauncher && !launcherVisible) _cornerAppNeedsReentry = false;
        if (_settings.CornerAppEnabled && !_cornerAppNeedsReentry &&
            (launcherVisible || (nearLauncher && !held)))
        {
            _dropCorner = null;
            _dropAssignment = null;
            PresentCorner(ScreenCorner.BottomRight, monitor, "\uE8A7", $"Open {_settings.CornerApp.Name}", drop: false);
            _cornerWindow!.UpdateLauncherHover(pointer);
            return;
        }
        HideCorner();
    }

    private static ScreenCorner? FindApproachedCorner(Win32.POINT pointer, Win32.RECT work, double radius)
    {
        int left = pointer.X - work.Left, right = work.Right - 1 - pointer.X;
        int top = pointer.Y - work.Top, bottom = work.Bottom - 1 - pointer.Y;
        if (left < 0 || right < 0 || top < 0 || bottom < 0) return null;
        double x = Math.Min(left, right), y = Math.Min(top, bottom);
        if (x * x + y * y > radius * radius) return null;
        return (left <= right, top <= bottom) switch
        {
            (true, true) => ScreenCorner.TopLeft,
            (false, true) => ScreenCorner.TopRight,
            (true, false) => ScreenCorner.BottomLeft,
            _ => ScreenCorner.BottomRight,
        };
    }

    private void PresentCorner(ScreenCorner corner, MonitorDetails monitor, string glyph, string label, bool drop)
    {
        if (_cornerWindow is null)
        {
            _cornerWindow = new CornerTargetWindow();
            _cornerWindow.FilesDropped += ReceiveCornerDrop;
            _cornerWindow.LaunchRequested += LaunchCornerApp;
        }
        var work = monitor.WorkArea;
        int size = (int)Math.Round(CornerTargetWindow.Radius * monitor.Scale);
        int left = corner is ScreenCorner.TopLeft or ScreenCorner.BottomLeft ? work.Left : work.Right - size;
        int top = corner is ScreenCorner.TopLeft or ScreenCorner.TopRight ? work.Top : work.Bottom - size;
        _cornerWindow.Present(corner, new(left, top, left + size, top + size), glyph, label, drop);
    }

    private void HideCorner()
    {
        _dropCorner = null;
        _dropAssignment = null;
        _cornerReleasedAt = null;
        if (_cornerWindow?.IsVisible == true) _cornerWindow.Hide();
    }

    private static (string Glyph, string Label) CornerDropLabel(CornerAssignment assignment) => assignment.Action switch
    {
        CornerAction.OneDrive => ("\uE753", "Copy to OneDrive"),
        CornerAction.RemovableDrive => ("\uE88E", "Copy to USB"),
        CornerAction.Folder => ("\uE8B7", $"{(assignment.Move ? "Move to" : "Copy to")} {CornerFolderName(assignment.Folder!)}"),
        CornerAction.Print => ("\uE749", "Print"),
        _ => ("\uE72D", "Share"),
    };

    private bool ReceiveCornerDrop(string[] paths)
    {
        if (!CanUseCorners() || !_settings.ScreenCornersEnabled || _cancelledCornerDrag ||
            _dropCorner is not { } corner || _dropAssignment is not { } assignment ||
            assignment != _settings.AssignmentFor(corner) || _cornerWindow?.Contains(ScreenInfo.CursorPosition) != true)
            return false;
        FileSet files;
        try { files = new FileSet(paths.Where(Path.IsPathFullyQualified)); }
        catch (ArgumentException) { return false; }
        if (files.IsEmpty) return false;
        var anchor = ScreenInfo.CursorPosition;
        _cornerActionPending = true;
        Dispatcher.BeginInvoke(() =>
        {
            HideCorner();
            _ = RunCornerDropAsync(assignment, files, anchor);
        });
        return true;
    }

    private async Task RunCornerDropAsync(CornerAssignment assignment, FileSet files, Win32.POINT anchor)
    {
        try
        {
            if (assignment.Action is CornerAction.Print or CornerAction.Share)
            {
                string id = assignment.Action == CornerAction.Print ? PrintProvider.PrintId : "action.share";
                var operation = _registry.Query(files, OperationMode.Actions).FirstOrDefault(item => item.Id == id);
                if (operation is null)
                    throw new IOException("The print corner accepts photos and PDF files.");
                QueueCornerJob(operation, files, anchor);
                return;
            }

            string? folder;
            switch (assignment.Action)
            {
                case CornerAction.OneDrive:
                    folder = await Task.Run(CornerDestinations.OneDriveFolder) ??
                        throw new IOException("Set up OneDrive on this PC, then try the drop again.");
                    break;
                case CornerAction.RemovableDrive:
                    var drives = await Task.Run(() => DriveInfo.GetDrives().Where(CornerDestinations.IsReadyRemovable).ToArray());
                    if (drives.Length == 0) throw new IOException("Plug in a USB stick or memory card, then try the drop again.");
                    folder = drives.Length == 1 ? drives[0].Name : ChooseCornerDrive(drives);
                    if (folder is null) return;
                    if (!await Task.Run(() => CornerDestinations.IsReadyRemovable(new DriveInfo(folder))))
                        throw new IOException("The removable drive is no longer available.");
                    break;
                default:
                    folder = assignment.Folder;
                    break;
            }
            if (InputsSuspended) return;
            if (!await Task.Run(() => Directory.Exists(folder)))
                throw new IOException("The destination folder is unavailable. Reconnect it or choose another folder in Screen corners.");
            if (await Task.Run(() => files.Any(Directory.Exists)))
                throw new IOException("Drop the individual files you want to transfer. For a whole folder, use Copy to or Move to on the file wheel.");

            string destination = assignment.Action == CornerAction.OneDrive ? "OneDrive" : CornerFolderName(folder!);
            string verb = assignment.Move ? "Move" : "Copy";
            var transfer = new OperationDescriptor(
                (assignment.Move ? FileActionsProvider.MoveToPrefix : FileActionsProvider.CopyToPrefix) + FileActionsProvider.FolderSeparator + folder,
                FileActionsProvider.ProviderId, OperationMode.Actions, $"{verb} to {destination}", "\uE8B7",
                "%1", destination, $"{(assignment.Move ? "Moving" : "Copying")} to {destination}", 0,
                DoneTitle: $"{(assignment.Move ? "Moved" : "Copied")} to {destination}");
            var recycle = !assignment.Move && _settings.OfferUndo && await Task.Run(() =>
                Path.GetPathRoot(folder!) is [var letter, ':', '\\'] && char.IsAsciiLetter(letter) &&
                new DriveInfo(folder![..3]).DriveType == DriveType.Fixed);
            if (!InputsSuspended) QueueCornerJob(transfer, files, anchor, recycle ? _shell.Recycle : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            _toasts.ShowMessage(ToastKind.Error, "Screen corner couldn’t finish", ex.Message, anchor);
        }
        finally { _cornerActionPending = false; }
    }

    private void QueueCornerJob(OperationDescriptor operation, FileSet files, Win32.POINT anchor, Func<IReadOnlyList<string>, int>? recycle = null)
    {
        var job = _jobs!.Enqueue(operation, files, CreateContext());
        _toasts.ShowJob(job, anchor, _shell.Reveal, recycle);
        if (_settings.RevealWhenDone)
            job.Changed += finished =>
            {
                if (!finished.IsFinished) return;
                var outputs = finished.Outcomes.Where(outcome => outcome.Status == OutcomeStatus.Succeeded)
                    .Select(outcome => outcome.Output).OfType<string>().ToArray();
                if (outputs.Length > 0) _shell.Reveal(outputs);
            };
    }

    private string? ChooseCornerDrive(IReadOnlyList<DriveInfo> drives)
    {
        string? selected = null;
        var body = new StackPanel { Margin = new Thickness(16) };
        var picker = new Window
        {
            Title = "Choose a USB drive", Content = body, Width = 340, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = false,
        };
        picker.SetResourceReference(Window.BackgroundProperty, "Orbit.Surface");
        foreach (var drive in drives)
        {
            var button = new Button { Content = $"Copy to {drive.Name}", Margin = new Thickness(0, 0, 0, 6) };
            button.SetResourceReference(FrameworkElement.StyleProperty, "Orbit.Button.Standard");
            button.Click += (_, _) => { selected = drive.Name; picker.DialogResult = true; };
            body.Children.Add(button);
        }
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        cancel.SetResourceReference(FrameworkElement.StyleProperty, "Orbit.Button.Standard");
        body.Children.Add(cancel);
        return picker.ShowDialog() == true ? selected : null;
    }

    private async void LaunchCornerApp()
    {
        if (!_settings.CornerAppEnabled || !CanUseCorners() || _detector?.HasNativeDrag == true) return;
        var target = _settings.CornerApp;
        var anchor = ScreenInfo.CursorPosition;
        _cornerAppNeedsReentry = true;
        _cornerActionPending = true;
        HideCorner();
        try
        {
            await Task.Run(() =>
            {
                if (target.IsAppId)
                {
                    if (target.Target.Contains('!'))
                    {
                        var result = ClosedWindowTargets.Open(new(ClosedTargetKind.PackagedApp, target.Target, target.Name, ""));
                        if (result != ClosedTargetResult.Opened) throw new IOException("The app is unavailable.");
                        return;
                    }
                    Dispatcher.Invoke(() =>
                    {
                        var shellType = Type.GetTypeFromProgID("Shell.Application");
                        dynamic? shell = shellType is null ? null : Activator.CreateInstance(shellType);
                        dynamic? item = shell?.NameSpace("shell:AppsFolder")?.ParseName(target.Target);
                        if (item is null) throw new IOException("The app is unavailable.");
                        item.InvokeVerb("open");
                    });
                    return;
                }
                OpenLaunchItem(new(Guid.NewGuid(), target.IsFolder ? DockPinKind.Folder : DockPinKind.App,
                    target.Name[..Math.Min(target.Name.Length, 80)], target.Target));
            });
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException or
                                  System.Runtime.InteropServices.COMException)
        {
            _toasts.ShowAction(ToastKind.Error, $"Couldn’t open {target.Name}", "Check that it’s still installed or choose another target.",
                "Screen corners settings", () => OpenSettings("ScreenCorners"), anchor);
        }
        finally { _cornerActionPending = false; }
    }

    private static string CornerFolderName(string path) => Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } name ? name : path;

    private void CloseScreenCorners()
    {
        _cornerTimer?.Stop();
        _cornerWindow?.Close();
        _cornerWindow = null;
    }
}
