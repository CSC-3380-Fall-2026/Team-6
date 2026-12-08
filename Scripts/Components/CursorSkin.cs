using Godot;

// gives crosshair different picture while this scene is open
// puts normal crosshair back when scene closes
// the crosshair itself lives in Cursor autoload, which is shared by every scene
// this only changes how it looks
public partial class CursorSkin : Node
{
    [Export] private Texture2D _picture;
    [Export] private float _scale = 1f; 
    [Export] private Vector2 _hotspot = new Vector2(-1f, -1f);
    [Export] private bool _pixelArt = true; // keeps pixel art crisp when scaled up

    private const string CrosshairPath = "/root/Cursor/CursorNode/Crosshair";
    private const float UseMiddle = -1f;

    private Sprite2D _crosshair;

    // crosshair's normal look, so it can be put back
    private Texture2D _normalTexture;
    private Vector2 _normalScale;
    private bool _normalCentered;
    private Vector2 _normalOffset;
    private CanvasItem.TextureFilterEnum _normalFilter;

    public override void _Ready()
    {
        _crosshair = GetNodeOrNull<Sprite2D>(CrosshairPath);
        if (_crosshair == null || _picture == null)
        {
            GD.PushWarning("CursorSkin: pick a Picture in the Inspector (and the Cursor autoload must be running)");
            return;
        }

        _normalTexture = _crosshair.Texture;
        _normalScale = _crosshair.Scale;
        _normalCentered = _crosshair.Centered;
        _normalOffset = _crosshair.Offset;
        _normalFilter = _crosshair.TextureFilter;

        _crosshair.Texture = _picture;
        _crosshair.Scale = Vector2.One * _scale;
        if (_pixelArt)
        {
            _crosshair.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
        }

        if (_hotspot.X == UseMiddle && _hotspot.Y == UseMiddle)
        {
            _crosshair.Centered = true;
            _crosshair.Offset = Vector2.Zero;
        }
        else
        {
            // draw the picture so the hotspot pixel lands on the pointer
            _crosshair.Centered = false;
            _crosshair.Offset = -_hotspot;
        }
    }

    public override void _ExitTree()
    {
        // the Cursor autoload outlives this scene, so put its normal look back
        if (_crosshair == null || !IsInstanceValid(_crosshair) || _picture == null)
        {
            return;
        }

        _crosshair.Texture = _normalTexture;
        _crosshair.Scale = _normalScale;
        _crosshair.Centered = _normalCentered;
        _crosshair.Offset = _normalOffset;
        _crosshair.TextureFilter = _normalFilter;
    }
}