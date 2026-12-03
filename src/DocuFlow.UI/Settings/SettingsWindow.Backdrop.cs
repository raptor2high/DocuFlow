namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyBackdrop();
    }

    private void ApplyBackdrop()
    {
        bool acrylic = WindowBackdrop.Apply(this);
        BackdropTint.Opacity = acrylic ? 0.64 : 1;
        NavigationTint.Opacity = acrylic ? 0.46 : 1;
    }
}
