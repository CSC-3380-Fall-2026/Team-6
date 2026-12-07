using Godot;

public partial class ScorePopup : Node2D
{
    private Label scoreLabel;
    private float elapsedTime;
    private const float Lifetime = 0.8f;

    // Sets up the points label displayed when a fish is sliced.
    public void Setup(int points)
    {
        scoreLabel = new Label();
        scoreLabel.Text = $"+{points}";
        scoreLabel.Position = new Vector2(-50, -20);
        scoreLabel.Size = new Vector2(100, 40);
        scoreLabel.HorizontalAlignment = HorizontalAlignment.Center;
        scoreLabel.VerticalAlignment = VerticalAlignment.Center;
        scoreLabel.AddThemeFontSizeOverride("font_size", 38);
        scoreLabel.AddThemeColorOverride("font_color", Colors.Gold);
        scoreLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        scoreLabel.AddThemeConstantOverride("outline_size", 5);

        AddChild(scoreLabel);
    }

    // Moves the popup upward and fades it out before removing it.
    public override void _Process(double delta)
    {
        float time = (float)delta;
        elapsedTime += time;

        Position += new Vector2(0, -60f) * time;

        float alpha = Mathf.Clamp(1f - elapsedTime / Lifetime, 0f, 1f);
        scoreLabel.Modulate = new Color(1f, 1f, 1f, alpha);

        if (elapsedTime >= Lifetime)
        {
            QueueFree();
        }
    }
}