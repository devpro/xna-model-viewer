using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Showroom;

public enum Command
{
    None,
    NextHall,
    PreviousHall,
    Up,
    Down,
    Left,
    Right,
    Accept,
    Back,
    Menu,
    Tour,
    Hide,
    Viewer,
    FullScreen
}

/// <summary>
/// Turns the keyboard, the mouse and the game pad into the same few commands.
/// </summary>
public sealed class Controls
{
    private const float MouseTurn = 0.0032f;
    private const float StickTurn = 2.2f;
    private const float RepeatDelay = 0.4f;
    private const float RepeatTime = 0.12f;

    private static readonly (Keys Key, Command Command)[] s_keys =
    [
        (Keys.PageDown, Command.NextHall), (Keys.PageUp, Command.PreviousHall), (Keys.Up, Command.Up), (Keys.Down, Command.Down), (Keys.Left, Command.Left), (Keys.Right, Command.Right),
        (Keys.Enter, Command.Accept), (Keys.Back, Command.Back), (Keys.Escape, Command.Menu), (Keys.T, Command.Tour), (Keys.H, Command.Hide), (Keys.V, Command.Viewer), (Keys.F11, Command.FullScreen)
    ];

    private static readonly (Buttons Button, Command Command)[] s_buttons =
    [
        (Buttons.RightShoulder, Command.NextHall), (Buttons.LeftShoulder, Command.PreviousHall), (Buttons.DPadUp, Command.Up), (Buttons.DPadDown, Command.Down), (Buttons.DPadLeft, Command.Left),
        (Buttons.DPadRight, Command.Right), (Buttons.A, Command.Accept), (Buttons.B, Command.Back), (Buttons.Start, Command.Menu), (Buttons.Y, Command.Tour), (Buttons.X, Command.Hide), (Buttons.Back, Command.Viewer)
    ];

    private KeyboardState _keyboard;
    private KeyboardState _lastKeyboard;
    private GamePadState _pad;
    private GamePadState _lastPad;
    private MouseState _lastMouse;
    private float _held;

    /// <summary>
    /// Gets if the last command came from a game pad, so that the screen names the right buttons.
    /// </summary>
    public bool IsPad { get; private set; }

    public Vector3 Move { get; private set; }

    public Vector2 Turn { get; private set; }

    public bool IsFast { get; private set; }

    public List<Command> Commands { get; } = [];

    public static Command GetCommand(Keys key) => Array.Find(s_keys, pair => pair.Key == key).Command;

    public void Update(float seconds, bool isActive)
    {
        (_lastKeyboard, _lastPad) = (_keyboard, _pad);
        (_keyboard, _pad) = (Keyboard.GetState(), GamePad.GetState(PlayerIndex.One, GamePadDeadZone.Circular));
        var mouse = Mouse.GetState();
        Commands.Clear();
        (Move, Turn, IsFast) = (Vector3.Zero, Vector2.Zero, false);
        if (!isActive)
        {
            _lastMouse = mouse;
            return;
        }

        foreach (var (key, command) in s_keys)
        {
            if (_keyboard.IsKeyDown(key) && _lastKeyboard.IsKeyUp(key) && !(key == Keys.Enter && _keyboard.IsKeyDown(Keys.LeftAlt)))
            {
                Commands.Add(command);
                IsPad = false;
            }
        }

        foreach (var (button, command) in s_buttons)
        {
            if (_pad.IsButtonDown(button) && _lastPad.IsButtonUp(button))
            {
                Commands.Add(command);
                IsPad = true;
            }
        }

        Repeat(seconds);
        // accepts both WASD and ZQSD, because only the letters change place on a French keyboard
        var move = new Vector3(Axis([Keys.D], [Keys.A, Keys.Q]), Axis([Keys.E, Keys.Space], [Keys.C]), Axis([Keys.W, Keys.Z], [Keys.S]));
        var stick = new Vector3(_pad.ThumbSticks.Left.X, _pad.Triggers.Right - _pad.Triggers.Left, _pad.ThumbSticks.Left.Y);
        var turn = _pad.ThumbSticks.Right;
        if (stick != Vector3.Zero || turn != Vector2.Zero)
        {
            IsPad = true;
        }

        Move = move + stick;
        Turn = new Vector2(turn.X * MathF.Abs(turn.X), -turn.Y * MathF.Abs(turn.Y)) * StickTurn * seconds;
        if (mouse.LeftButton == ButtonState.Pressed || mouse.RightButton == ButtonState.Pressed)
        {
            Turn += new Vector2(mouse.X - _lastMouse.X, mouse.Y - _lastMouse.Y) * MouseTurn;
        }

        IsFast = _keyboard.IsKeyDown(Keys.LeftShift) || _pad.IsButtonDown(Buttons.LeftStick);
        _lastMouse = mouse;
    }

    private float Axis(Keys[] more, Keys[] less) => (more.Any(_keyboard.IsKeyDown) ? 1 : 0) - (less.Any(_keyboard.IsKeyDown) ? 1 : 0);

    // goes on through a list while the key stays down
    private void Repeat(float seconds)
    {
        var held = _keyboard.IsKeyDown(Keys.Up) || _pad.IsButtonDown(Buttons.DPadUp) ? Command.Up
            : _keyboard.IsKeyDown(Keys.Down) || _pad.IsButtonDown(Buttons.DPadDown) ? Command.Down : Command.None;
        if (held == Command.None)
        {
            _held = 0;
            return;
        }

        _held += seconds;
        if (_held > RepeatDelay)
        {
            _held -= RepeatTime;
            Commands.Add(held);
        }
    }
}
