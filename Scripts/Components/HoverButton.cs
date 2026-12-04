using Godot;

public partial class HoverButton : Button
{
    private const float RestScale = 1f;
    private const float CenterDivisor = 2f;
    private const MouseButtonMask NoButtonMask = 0;

    [Export] private float hoverScale = 1.1f;
    [Export] private float time = 0.1f;
    [Export] public bool PlayClickSfx { get; set; } = true;
    private Tween tween;

    public override void _Ready()
    {
        MouseEntered += OnMouseEntered;
        MouseExited += () => ScaleTo(RestScale);
        FocusEntered += () => ScaleTo(hoverScale); // controller selection
        FocusExited += () => ScaleTo(RestScale);
        Pressed += OnButtonPressed;
    }

    private void OnMouseEntered()
    {
        ScaleTo(hoverScale);
        // CrosshairButtons sets ButtonMask = 0 and plays hover/click audio itself
        if (!Disabled && ButtonMask != NoButtonMask)
        {
            AudioManager.Instance?.PlaySFX(AudioManager.MenuHover);
        }
    }

    private void OnButtonPressed()
    {
        if (PlayClickSfx && !Disabled && ButtonMask != NoButtonMask)
        {
            AudioManager.Instance?.PlaySFX(AudioManager.MenuClick);
        }
    }

    private void ScaleTo(float s)
    {
        PivotOffset = Size / CenterDivisor; // grow from center
        tween?.Kill();
        tween = CreateTween();
        tween.TweenProperty(this, "scale", Vector2.One * s, time);
    }
}