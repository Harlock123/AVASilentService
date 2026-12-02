namespace AVASilentService.Engine;

/// <summary>
/// The gamepad, read through SDL2 (the keyboard and mouse are handled event by event in the view). The stick steers and
/// rings the speed, the D-pad orders depth and trains the scope, A fires, B the gun, X picks a target, Y the chart.
/// </summary>
public sealed class InputHandler : IDisposable
{
    private readonly ControllerManager _controller = new();

    public void Update() => _controller.Update();

    public bool IsControllerConnected => _controller.IsConnected;

    /// <summary>The stick across, from −1 to 1: the helm.</summary>
    public float Helm => Math.Abs(_controller.LeftStickX) < 0.25f ? 0 : _controller.LeftStickX;
    public bool StickUp => _controller.LeftStickY < -0.6f;
    public bool StickDown => _controller.LeftStickY > 0.6f;
    public bool PadUp => _controller.DPadUp;
    public bool PadDown => _controller.DPadDown;
    public bool PadLeft => _controller.DPadLeft;
    public bool PadRight => _controller.DPadRight;
    public bool Fire => _controller.ButtonA || _controller.RightTrigger > 0.5f;
    public bool Gun => _controller.ButtonB;
    public bool NextTarget => _controller.ButtonX;
    public bool Chart => _controller.ButtonY;
    public bool Slower => _controller.LeftBumper;
    public bool Faster => _controller.RightBumper;
    public bool Start => _controller.ButtonStart;
    public bool Back => _controller.ButtonBack;

    public void Dispose() => _controller.Dispose();
}
