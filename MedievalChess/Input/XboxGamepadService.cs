using System.Diagnostics;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MedievalChess.Input;

/// <summary>
/// Globalna obsługa kontrolera Xbox (XInput) dla całej aplikacji WPF:
/// - D-Pad: nawigacja fokusowa po przyciskach, listach i suwakach ze złotą ramką
/// - Lewy drążek: płynny kursor w oknie gry (szachownica 3D + cały interfejs)
/// - Prawy drążek i LT/RT: przewijanie list oraz zoom kamery 3D
/// - LB + drążek: obrót kamery 3D (przeciąganie PPM)
/// - A: zatwierdź / LPM, B/Start: wstecz (Esc), X: PPM, Y: wyśrodkuj kursor
/// </summary>
public sealed class XboxGamepadService : IDisposable
{
    private const double LeftStickDeadzone = 0.22;
    private const double RightStickDeadzone = 0.25;
    private const double BaseCursorSpeedPxPerSec = 980.0;
    private const double InitialRepeatDelayMs = 340.0;
    private const double RepeatIntervalMs = 115.0;
    private const double WheelIntervalMs = 65.0;
    private const byte TriggerThreshold = 45;

    public static XboxGamepadService? Current { get; private set; }

    public event Action<bool>? ConnectionChanged;

    public bool IsConnected { get; private set; }
    public bool IsFocusNavigationMode { get; private set; }

    private readonly DispatcherTimer _pollTimer;
    private readonly Stopwatch _frameWatch = new();

    private uint _activeControllerIndex;
    private XInputButtons _previousButtons;
    private bool _isLeftMouseHeld;
    private bool _isRightMouseHeld;

    private double _cursorRemainderX;
    private double _cursorRemainderY;
    private Win32InputHelper.NativePoint _lastManagedCursorPos;

    private XInputButtons _heldDirection;
    private double _directionRepeatTimerMs;
    private double _wheelCooldownMs;
    private double _rumbleRemainingMs;

    private AdornerLayer? _currentAdornerLayer;
    private GamepadFocusAdorner? _currentAdorner;
    private UIElement? _adornedElement;

    public XboxGamepadService()
    {
        Current = this;

        _pollTimer = new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _pollTimer.Tick += OnPollTick;
    }

    public void Start()
    {
        _frameWatch.Restart();
        _pollTimer.Start();
    }

    public void Stop()
    {
        _pollTimer.Stop();
        ReleaseHeldMouseButtons();
        ClearFocusAdorner();
        StopVibration();
    }

    public void FocusFirstControlIn(DependencyObject container)
    {
        if (!IsConnected)
            return;

        UIElement? first = FindFirstFocusableElement(container);
        if (first is null)
            return;

        IsFocusNavigationMode = true;
        first.Focus();
        UpdateFocusAdorner();
    }

    private void OnPollTick(object? sender, EventArgs e)
    {
        double dtSec = Math.Clamp(_frameWatch.Elapsed.TotalSeconds, 0.004, 0.05);
        double dtMs = dtSec * 1000.0;
        _frameWatch.Restart();

        if (_rumbleRemainingMs > 0)
        {
            _rumbleRemainingMs -= dtMs;
            if (_rumbleRemainingMs <= 0)
                StopVibration();
        }

        if (!XInputNative.TryGetFirstConnectedState(out uint userIndex, out XInputState state))
        {
            SetConnected(false);
            ReleaseHeldMouseButtons();
            ClearFocusAdorner();
            return;
        }

        _activeControllerIndex = userIndex;
        SetConnected(true);

        Window? activeWindow = GetActiveApplicationWindow();
        if (activeWindow is null)
        {
            ReleaseHeldMouseButtons();
            ClearFocusAdorner();
            _previousButtons = (XInputButtons)state.Gamepad.Buttons;
            return;
        }

        // Jeśli użytkownik ruszył fizyczną myszką, schowaj ramkę fokusu pada
        if (IsFocusNavigationMode)
        {
            Win32InputHelper.NativePoint currentCursor = Win32InputHelper.GetCursorPosition();
            if (Math.Abs(currentCursor.X - _lastManagedCursorPos.X) > 4 ||
                Math.Abs(currentCursor.Y - _lastManagedCursorPos.Y) > 4)
            {
                IsFocusNavigationMode = false;
                ClearFocusAdorner();
                _lastManagedCursorPos = currentCursor;
            }
        }

        XInputButtons buttons = (XInputButtons)state.Gamepad.Buttons;
        XInputButtons pressed = buttons & ~_previousButtons;
        XInputButtons released = _previousButtons & ~buttons;

        HandleSticksAndTriggers(activeWindow, state.Gamepad, buttons, dtSec, dtMs);
        HandleDPad(activeWindow, buttons, pressed, dtMs);
        HandleActionButtons(activeWindow, pressed, released);

        if (IsFocusNavigationMode)
            UpdateFocusAdorner();

        _previousButtons = buttons;
    }

    private void HandleSticksAndTriggers(
        Window activeWindow,
        XInputGamepad pad,
        XInputButtons buttons,
        double dtSec,
        double dtMs)
    {
        // LB trzymany = prawy przycisk myszy (pozwala obracać kamerę 3D lewym lub prawym drążkiem)
        bool lbDown = buttons.HasFlag(XInputButtons.LeftShoulder);
        if (lbDown && !_isRightMouseHeld)
        {
            IsFocusNavigationMode = false;
            ClearFocusAdorner();
            Win32InputHelper.SendRightMouse(true);
            _isRightMouseHeld = true;
        }
        else if (!lbDown && _isRightMouseHeld)
        {
            Win32InputHelper.SendRightMouse(false);
            _isRightMouseHeld = false;
        }

        (double lx, double ly) = ApplyRadialDeadzone(pad.ThumbLX, pad.ThumbLY, LeftStickDeadzone);
        (double rx, double ry) = ApplyRadialDeadzone(pad.ThumbRX, pad.ThumbRY, RightStickDeadzone);

        // Gdy LB jest wciśnięty, prawy drążek może również sterować ruchem obrotu kamery
        double moveX = lx;
        double moveY = -ly;
        if (_isRightMouseHeld && Math.Abs(lx) < 0.01 && Math.Abs(ly) < 0.01)
        {
            moveX = rx;
            moveY = -ry;
        }

        if (Math.Abs(moveX) > 0.001 || Math.Abs(moveY) > 0.001)
        {
            IsFocusNavigationMode = false;
            ClearFocusAdorner();

            double speed = BaseCursorSpeedPxPerSec * Win32InputHelper.GetDpiScale(activeWindow);
            if (buttons.HasFlag(XInputButtons.RightShoulder))
                speed *= 0.42; // RB = tryb precyzyjny

            _cursorRemainderX += moveX * speed * dtSec;
            _cursorRemainderY += moveY * speed * dtSec;

            int stepX = (int)Math.Truncate(_cursorRemainderX);
            int stepY = (int)Math.Truncate(_cursorRemainderY);
            _cursorRemainderX -= stepX;
            _cursorRemainderY -= stepY;

            if (stepX != 0 || stepY != 0)
                _lastManagedCursorPos = Win32InputHelper.MoveCursorClamped(activeWindow, stepX, stepY);
        }

        // Przewijanie list / przybliżanie kamery 3D (Prawy drążek góra-dół lub LT / RT)
        _wheelCooldownMs = Math.Max(0, _wheelCooldownMs - dtMs);
        double scrollSignal = 0;

        if (!_isRightMouseHeld && Math.Abs(ry) > 0.15)
            scrollSignal = ry;
        else if (pad.RightTrigger > TriggerThreshold)
            scrollSignal = (pad.RightTrigger - TriggerThreshold) / (255.0 - TriggerThreshold);
        else if (pad.LeftTrigger > TriggerThreshold)
            scrollSignal = -(pad.LeftTrigger - TriggerThreshold) / (255.0 - TriggerThreshold);

        if (Math.Abs(scrollSignal) > 0.05 && _wheelCooldownMs <= 0)
        {
            int delta = (int)Math.Round(scrollSignal * 120.0);
            if (delta != 0)
            {
                Win32InputHelper.SendMouseWheel(delta);
                _wheelCooldownMs = WheelIntervalMs;
            }
        }
    }

    private void HandleDPad(Window activeWindow, XInputButtons buttons, XInputButtons pressed, double dtMs)
    {
        XInputButtons currentDir = buttons & (XInputButtons.DPadUp | XInputButtons.DPadDown | XInputButtons.DPadLeft | XInputButtons.DPadRight);

        if (currentDir == XInputButtons.None)
        {
            _heldDirection = XInputButtons.None;
            _directionRepeatTimerMs = 0;
            return;
        }

        if (pressed.HasFlag(XInputButtons.DPadUp)) TriggerDirection(activeWindow, XInputButtons.DPadUp, true);
        else if (pressed.HasFlag(XInputButtons.DPadDown)) TriggerDirection(activeWindow, XInputButtons.DPadDown, true);
        else if (pressed.HasFlag(XInputButtons.DPadLeft)) TriggerDirection(activeWindow, XInputButtons.DPadLeft, true);
        else if (pressed.HasFlag(XInputButtons.DPadRight)) TriggerDirection(activeWindow, XInputButtons.DPadRight, true);
        else if (_heldDirection != XInputButtons.None && currentDir.HasFlag(_heldDirection))
        {
            _directionRepeatTimerMs -= dtMs;
            if (_directionRepeatTimerMs <= 0)
            {
                TriggerDirection(activeWindow, _heldDirection, false);
                _directionRepeatTimerMs = RepeatIntervalMs;
            }
        }
    }

    private void TriggerDirection(Window activeWindow, XInputButtons dir, bool isInitialPress)
    {
        IsFocusNavigationMode = true;
        _lastManagedCursorPos = Win32InputHelper.GetCursorPosition();

        if (isInitialPress)
        {
            _heldDirection = dir;
            _directionRepeatTimerMs = InitialRepeatDelayMs;
        }

        IInputElement? focused = Keyboard.FocusedElement;

        // Rozwinięty ComboBox obsługujemy natywnymi klawiszami strzałek
        if (FindAncestorOrSelf<ComboBox>(focused as DependencyObject) is ComboBox openCombo && openCombo.IsDropDownOpen)
        {
            if (dir == XInputButtons.DPadUp) Win32InputHelper.SendKeyTap(Win32InputHelper.VkUp);
            else if (dir == XInputButtons.DPadDown) Win32InputHelper.SendKeyTap(Win32InputHelper.VkDown);
            return;
        }

        // Suwak (np. głośność): Lewo/Prawo zmienia wartość
        if (focused is Slider slider && (dir == XInputButtons.DPadLeft || dir == XInputButtons.DPadRight))
        {
            double step = slider.TickFrequency > 0
                ? slider.TickFrequency
                : Math.Max(1.0, (slider.Maximum - slider.Minimum) / 20.0);

            double delta = dir == XInputButtons.DPadRight ? step : -step;
            slider.Value = Math.Clamp(slider.Value + delta, slider.Minimum, slider.Maximum);
            return;
        }

        // Jeśli nic interaktywnego nie ma fokusu, ustaw go na pierwszej kontrolce
        if (focused is not FrameworkElement fe || !IsInteractiveControl(fe))
        {
            UIElement? first = FindFirstFocusableElement(activeWindow);
            first?.Focus();
            UpdateFocusAdorner();
            return;
        }

        FocusNavigationDirection navDir = dir switch
        {
            XInputButtons.DPadUp => FocusNavigationDirection.Up,
            XInputButtons.DPadDown => FocusNavigationDirection.Down,
            XInputButtons.DPadLeft => FocusNavigationDirection.Left,
            XInputButtons.DPadRight => FocusNavigationDirection.Right,
            _ => FocusNavigationDirection.Next
        };

        bool moved = fe.MoveFocus(new TraversalRequest(navDir));
        if (!moved)
        {
            FocusNavigationDirection fallback = dir is XInputButtons.DPadRight or XInputButtons.DPadDown
                ? FocusNavigationDirection.Next
                : FocusNavigationDirection.Previous;
            fe.MoveFocus(new TraversalRequest(fallback));
        }

        if (Keyboard.FocusedElement is FrameworkElement nextFe)
            nextFe.BringIntoView();

        UpdateFocusAdorner();
    }

    private void HandleActionButtons(Window activeWindow, XInputButtons pressed, XInputButtons released)
    {
        // A — zatwierdź (tryb D-Pad) albo lewy klik / przeciąganie (tryb kursora)
        if (pressed.HasFlag(XInputButtons.A))
        {
            PulseRumble(11000, 14000, 38);

            if (IsFocusNavigationMode)
            {
                ActivateFocusedElement();
            }
            else
            {
                Win32InputHelper.SendLeftMouse(true);
                _isLeftMouseHeld = true;
            }
        }

        if (released.HasFlag(XInputButtons.A) && _isLeftMouseHeld)
        {
            Win32InputHelper.SendLeftMouse(false);
            _isLeftMouseHeld = false;
        }

        // B lub Start — zamknij rozwinięty ComboBox albo wyślij Escape
        if (pressed.HasFlag(XInputButtons.B) || pressed.HasFlag(XInputButtons.Start))
        {
            if (FindAncestorOrSelf<ComboBox>(Keyboard.FocusedElement as DependencyObject) is ComboBox openCombo && openCombo.IsDropDownOpen)
            {
                openCombo.IsDropDownOpen = false;
                openCombo.Focus();
            }
            else
            {
                Win32InputHelper.SendKeyTap(Win32InputHelper.VkEscape);
            }
        }

        // X — prawy klik myszy (np. odznaczenie bierki)
        if (pressed.HasFlag(XInputButtons.X))
        {
            Win32InputHelper.SendRightMouse(true);
            Win32InputHelper.SendRightMouse(false);
        }

        // Y — szybkie wyśrodkowanie kursora na środku okna (szachownicy)
        if (pressed.HasFlag(XInputButtons.Y))
        {
            IsFocusNavigationMode = false;
            ClearFocusAdorner();
            _lastManagedCursorPos = Win32InputHelper.CenterCursorInWindow(activeWindow);
        }
    }

    private void ActivateFocusedElement()
    {
        IInputElement? focused = Keyboard.FocusedElement;
        if (focused is null)
            return;

        if (FindAncestorOrSelf<ComboBox>(focused as DependencyObject) is ComboBox combo)
        {
            if (!combo.IsDropDownOpen)
            {
                combo.IsDropDownOpen = true;
                return;
            }

            Win32InputHelper.SendKeyTap(Win32InputHelper.VkReturn);
            return;
        }

        if (focused is CheckBox checkBox)
        {
            checkBox.IsChecked = !(checkBox.IsChecked ?? false);
            return;
        }

        if (focused is RadioButton radioButton)
        {
            radioButton.IsChecked = true;
            return;
        }

        if (focused is ButtonBase button)
        {
            AutomationPeer? peer = UIElementAutomationPeer.CreatePeerForElement(button);
            if (peer?.GetPattern(PatternInterface.Invoke) is IInvokeProvider invokeProvider)
            {
                invokeProvider.Invoke();
                return;
            }

            if (button.Command?.CanExecute(button.CommandParameter) == true)
            {
                button.Command.Execute(button.CommandParameter);
                return;
            }
        }

        if (focused is ListBoxItem item)
        {
            item.IsSelected = true;
            Win32InputHelper.SendKeyTap(Win32InputHelper.VkReturn);
            return;
        }

        Win32InputHelper.SendKeyTap(Win32InputHelper.VkReturn);
    }

    private void UpdateFocusAdorner()
    {
        UIElement? focused = Keyboard.FocusedElement as UIElement;
        if (focused is null || !IsInteractiveControl(focused) || !focused.IsVisible)
        {
            ClearFocusAdorner();
            return;
        }

        if (ReferenceEquals(focused, _adornedElement))
            return;

        ClearFocusAdorner();

        AdornerLayer? layer = AdornerLayer.GetAdornerLayer(focused);
        if (layer is null)
            return;

        _currentAdorner = new GamepadFocusAdorner(focused);
        _currentAdornerLayer = layer;
        _adornedElement = focused;
        layer.Add(_currentAdorner);
    }

    private void ClearFocusAdorner()
    {
        if (_currentAdornerLayer is not null && _currentAdorner is not null)
        {
            try
            {
                _currentAdornerLayer.Remove(_currentAdorner);
            }
            catch
            {
                // Ignoruj gdy warstwa została już zwolniona
            }
        }

        _currentAdornerLayer = null;
        _currentAdorner = null;
        _adornedElement = null;
    }

    private void ReleaseHeldMouseButtons()
    {
        if (_isLeftMouseHeld)
        {
            Win32InputHelper.SendLeftMouse(false);
            _isLeftMouseHeld = false;
        }

        if (_isRightMouseHeld)
        {
            Win32InputHelper.SendRightMouse(false);
            _isRightMouseHeld = false;
        }
    }

    private void SetConnected(bool connected)
    {
        if (IsConnected == connected)
            return;

        IsConnected = connected;
        ConnectionChanged?.Invoke(connected);
    }

    private void PulseRumble(ushort leftMotor, ushort rightMotor, double durationMs)
    {
        XInputNative.SetVibration(_activeControllerIndex, leftMotor, rightMotor);
        _rumbleRemainingMs = durationMs;
    }

    private void StopVibration()
    {
        XInputNative.SetVibration(_activeControllerIndex, 0, 0);
        _rumbleRemainingMs = 0;
    }

    private static (double X, double Y) ApplyRadialDeadzone(short rawX, short rawY, double deadzone)
    {
        double nx = rawX / 32767.0;
        double ny = rawY / 32767.0;
        double magnitude = Math.Sqrt(nx * nx + ny * ny);

        if (magnitude <= deadzone)
            return (0.0, 0.0);

        double clampedMag = Math.Min(1.0, (magnitude - deadzone) / (1.0 - deadzone));
        // Nieliniowa krzywa przyspieszenia: precyzja przy małym wychyleniu, szybkość przy pełnym
        double curvedMag = Math.Pow(clampedMag, 1.75);

        return ((nx / magnitude) * curvedMag, (ny / magnitude) * curvedMag);
    }

    private static Window? GetActiveApplicationWindow()
    {
        if (Application.Current is null)
            return null;

        foreach (Window win in Application.Current.Windows)
        {
            if (win.IsActive && win.IsVisible)
                return win;
        }

        return null;
    }

    private static bool IsInteractiveControl(UIElement element) =>
        element is ButtonBase
            or ComboBox
            or ComboBoxItem
            or Slider
            or ListBoxItem
            or TabItem
            or TextBox;

    private static UIElement? FindFirstFocusableElement(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is UIElement ui)
            {
                if (ui.Visibility != Visibility.Visible || !ui.IsEnabled)
                    continue;

                if (ui.Focusable && IsInteractiveControl(ui))
                    return ui;
            }

            UIElement? nested = FindFirstFocusableElement(child);
            if (nested is not null)
                return nested;
        }

        return null;
    }

    private static T? FindAncestorOrSelf<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
                return match;

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    public void Dispose()
    {
        Stop();
        if (ReferenceEquals(Current, this))
            Current = null;
    }
}