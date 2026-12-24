using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace
{
    private sealed record PictureRevision(BitmapSource Preview, int Width, int Height, CropEdit? Crop,
        IReadOnlyList<PictureMark> Annotations, string Description, string Detail);
    private readonly List<PictureRevision> _revisions = [];
    private int _revisionIndex;
    private PictureRevision? _savedRevision;
    private bool _showBefore;
    private readonly Func<BitmapSource> _loadOriginal;
    private readonly int _originalWidth;
    private readonly int _originalHeight;

    internal event Action? PictureStateChanged;
    private PictureRevision? CurrentRevision => _revisionIndex == 0 ? null : _revisions[_revisionIndex - 1];
    private BitmapSource CurrentPreview => CurrentRevision?.Preview ?? _picture;
    private IReadOnlyList<PictureMark> CurrentAnnotations => CurrentRevision?.Annotations ?? [];
    internal bool HasUnsavedChanges => !ReferenceEquals(CurrentRevision, _savedRevision) &&
        (_revisionIndex != 0 || _savedRevision is not null);

    private void CommitCrop(CropEdit edit)
    {
        BitmapSource preview;
        try { preview = RenderCrop(CurrentPreview, edit, preview: true); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException or OutOfMemoryException)
        {
            MessageBox.Show(Window.GetWindow(this), "DocuFlow could not apply this crop. Try a smaller selection.",
                "Crop picture", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var marks = CropAnnotations(CurrentAnnotations, edit);
        AddRevision(new PictureRevision(preview, edit.Bounds.Width, edit.Bounds.Height, edit, marks,
            "Cropped picture", $"{edit.Bounds.Width:N0} × {edit.Bounds.Height:N0} px"));
        _selectedAnnotation = null;
        bool keepCropPanel = _quickTool == QuickTool.Crop;
        CloseQuickTool();
        if (keepCropPanel) _quickTool = QuickTool.Crop;
        _zoom = null;
        CanvasViewport.ScrollToHome();
        RefreshPicture();
        CanvasViewport.Focus();
    }

    private void AddRevision(PictureRevision revision)
    {
        if (_revisionIndex < _revisions.Count) _revisions.RemoveRange(_revisionIndex, _revisions.Count - _revisionIndex);
        _revisions.Add(revision);
        _revisionIndex++;
    }

    private void RefreshPicture()
    {
        CanvasPicture.Source = _showBefore ? _picture : CurrentPreview;
        _pixelWidth = _showBefore ? _originalWidth : CurrentRevision?.Width ?? _originalWidth;
        _pixelHeight = _showBefore ? _originalHeight : CurrentRevision?.Height ?? _originalHeight;
        PictureDimensions.Text = Dimensions;
        ArrangePicture();
        UndoButton.IsEnabled = _revisionIndex > 0;
        RedoButton.IsEnabled = _revisionIndex < _revisions.Count;
        BeforeButton.IsEnabled = _revisionIndex > 0 && _tool != "Crop";
        if (_stepIndicator is not null) _stepIndicator.Text = StepIndicatorText;
        RenderInspector();
        PictureStateChanged?.Invoke();
    }

    private void ChangeRevision(int step)
    {
        FinishPendingAnnotation();
        CancelAnnotationDrag();
        int next = _revisionIndex + step;
        if (next < 0 || next > _revisions.Count) return;
        if (_tool == "Crop") CloseQuickTool();
        _showBefore = false;
        _selectedAnnotation = null;
        _revisionIndex = next;
        RefreshPicture();
    }

    private void OnUndo(object sender, RoutedEventArgs e) => ChangeRevision(-1);
    private void OnRedo(object sender, RoutedEventArgs e) => ChangeRevision(1);

    internal void ShowBefore(bool show)
    {
        if (show)
        {
            FinishPendingAnnotation();
            CancelAnnotationDrag();
        }
        if (show && (_tool == "Crop" || _revisionIndex == 0)) return;
        if (_showBefore == show) return;
        _showBefore = show;
        CanvasPicture.Source = show ? _picture : CurrentPreview;
        _pixelWidth = show ? _originalWidth : CurrentRevision?.Width ?? _originalWidth;
        _pixelHeight = show ? _originalHeight : CurrentRevision?.Height ?? _originalHeight;
        PictureDimensions.Text = Dimensions;
        ArrangePicture();
    }

    private void OnBeforeDown(object sender, MouseButtonEventArgs e)
    {
        if (BeforeButton.CaptureMouse()) ShowBefore(true);
        e.Handled = true;
    }

    private void OnBeforeUp(object sender, MouseButtonEventArgs e)
    {
        BeforeButton.ReleaseMouseCapture();
        ShowBefore(false);
        e.Handled = true;
    }

    private void OnBeforeLostCapture(object sender, MouseEventArgs e) => ShowBefore(false);

    internal bool HandleCropKey(Key key)
    {
        if (_tool != "Crop") return false;
        if (key == Key.Escape)
        {
            CloseQuickTool();
            CanvasViewport.Focus();
            return true;
        }
        if (key == Key.Enter && Keyboard.FocusedElement is not System.Windows.Controls.Button)
        {
            ApplyCrop();
            return true;
        }
        return false;
    }

    internal bool SaveCopyBeforeClose(Window owner) => OpenExport(saveCopy: true, closeOwner: owner) && !HasUnsavedChanges;

    private bool OpenExport(bool saveCopy, Window? closeOwner = null)
    {
        FinishPendingAnnotation();
        CancelAnnotationDrag();
        ShowBefore(false);
        var revision = CurrentRevision;
        var edits = _revisions.Take(_revisionIndex).Select(item => item.Crop).OfType<CropEdit>().ToArray();
        var marks = CurrentAnnotations;
        int width = _pixelWidth, height = _pixelHeight;
        BitmapSource RenderFullImage()
        {
            var image = _loadOriginal();
            foreach (var crop in edits) image = RenderCrop(image, crop, preview: false);
            return CompositeAnnotations(image, marks, width, height);
        }

        var preview = CompositeAnnotations(CurrentPreview, marks, width, height);
        var dialog = new ImageExportPreviewWindow(DocumentName, preview, width, height,
            FilePath, RenderFullImage)
        {
            Owner = closeOwner ?? Window.GetWindow(this),
        };
        if (saveCopy) dialog.StartSaveCopy(closeIfPickerCancelled: closeOwner is not null);
        if (dialog.ShowDialog() != true) return false;
        _savedRevision = revision;
        PictureStateChanged?.Invoke();
        CanvasStatus.Text = $"Saved {System.IO.Path.GetFileName(dialog.SavedPath)}";
        return true;
    }
}
