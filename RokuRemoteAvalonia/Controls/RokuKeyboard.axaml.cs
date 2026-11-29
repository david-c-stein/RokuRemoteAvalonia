using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System;
using System.Collections.Generic;

namespace RokuRemoteAvalonia.Controls
{
    public partial class RokuKeyboard : UserControl
    {
        public static readonly StyledProperty<string> TextProperty =
            AvaloniaProperty.Register<RokuKeyboard, string>(nameof(Text), "");

        public static readonly StyledProperty<string> TitleProperty =
            AvaloniaProperty.Register<RokuKeyboard, string>(nameof(Title), "Enter Text");

        public static readonly StyledProperty<bool> ShowOkCancelProperty =
            AvaloniaProperty.Register<RokuKeyboard, bool>(nameof(ShowOkCancel), true);

        public static readonly StyledProperty<bool> IsShiftActiveProperty =
            AvaloniaProperty.Register<RokuKeyboard, bool>(nameof(IsShiftActive), false);

        public static readonly StyledProperty<bool> IsCapsLockActiveProperty =
            AvaloniaProperty.Register<RokuKeyboard, bool>(nameof(IsCapsLockActive), false);

        public string Text
        {
            get => GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        public string Title
        {
            get => GetValue(TitleProperty);
            set => SetValue(TitleProperty, value);
        }

        public bool ShowOkCancel
        {
            get => GetValue(ShowOkCancelProperty);
            set => SetValue(ShowOkCancelProperty, value);
        }

        public bool IsShiftActive
        {
            get => GetValue(IsShiftActiveProperty);
            set => SetValue(IsShiftActiveProperty, value);
        }

        public bool IsCapsLockActive
        {
            get => GetValue(IsCapsLockActiveProperty);
            set => SetValue(IsCapsLockActiveProperty, value);
        }

        public string ShiftButtonText => IsCapsLockActive ? "⇪ LOCK" : IsShiftActive ? "⇧ ON" : "⇧";

        public event EventHandler<string>? TextChanged;
        public event EventHandler<string>? KeyPressed;
        public event EventHandler? OkClicked;
        public event EventHandler? CancelClicked;

        // Only the most recently shown keyboard reacts to physical keys (e.g. the search
        // dialog keyboard takes priority over the embedded direct-input keyboard).
        private static readonly List<RokuKeyboard> _activeKeyboards = new();
        private TopLevel? _topLevel;

        public RokuKeyboard()
        {
            InitializeComponent();
            DataContext = this;
            Focusable = true;
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);

            _topLevel = TopLevel.GetTopLevel(this);
            if (_topLevel != null)
            {
                // Tunnel so keys are seen before a focused Button/ComboBox elsewhere in the
                // window can act on them (e.g. Space clicking the keyboard toggle button).
                _topLevel.AddHandler(KeyDownEvent, OnPhysicalKeyDown, RoutingStrategies.Tunnel);
                _topLevel.AddHandler(TextInputEvent, OnPhysicalTextInput, RoutingStrategies.Tunnel);
            }

            _activeKeyboards.Remove(this);
            _activeKeyboards.Add(this);

            Dispatcher.UIThread.Post(() => Focus(), DispatcherPriority.Loaded);
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            if (_topLevel != null)
            {
                _topLevel.RemoveHandler(KeyDownEvent, OnPhysicalKeyDown);
                _topLevel.RemoveHandler(TextInputEvent, OnPhysicalTextInput);
                _topLevel = null;
            }

            _activeKeyboards.Remove(this);
            base.OnDetachedFromVisualTree(e);
        }

        private bool ShouldHandlePhysicalInput(RoutedEventArgs e)
        {
            if (e.Handled || !IsEffectivelyVisible || !IsEffectivelyEnabled) return false;
            if (_activeKeyboards.Count == 0 || _activeKeyboards[^1] != this) return false;

            // Let real text boxes keep receiving their own typing.
            if (e.Source is Visual source &&
                (source is TextBox || source.FindAncestorOfType<TextBox>() != null))
            {
                return false;
            }

            return true;
        }

        private void OnPhysicalKeyDown(object? sender, KeyEventArgs e)
        {
            if (!ShouldHandlePhysicalInput(e)) return;
            if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0) return;

            switch (e.Key)
            {
                case Key.Back:
                    SendBackspace();
                    break;
                case Key.Enter:
                    if (ShowOkCancel) OkClicked?.Invoke(this, EventArgs.Empty);
                    else SendEnter();
                    break;
                case Key.Escape:
                    if (!ShowOkCancel) return;
                    CancelClicked?.Invoke(this, EventArgs.Empty);
                    break;
                case Key.Tab:
                    SendTab();
                    break;
                case Key.Space:
                    // Handled here (and skipped in TextInput) so a focused button isn't clicked.
                    EmitText(" ");
                    break;
                default:
                    return;
            }

            e.Handled = true;
        }

        private void OnPhysicalTextInput(object? sender, TextInputEventArgs e)
        {
            if (!ShouldHandlePhysicalInput(e) || string.IsNullOrEmpty(e.Text)) return;

            var filtered = new System.Text.StringBuilder(e.Text.Length);
            foreach (char c in e.Text)
            {
                if (c != ' ' && !char.IsControl(c)) filtered.Append(c);
            }

            e.Handled = true;
            if (filtered.Length > 0)
            {
                EmitText(filtered.ToString());
            }
        }

        private void EmitText(string text)
        {
            if (ShowOkCancel)
            {
                // For dialog mode, accumulate text
                Text += text;
                TextChanged?.Invoke(this, Text);
            }
            else
            {
                // For direct input mode, send individual keypresses
                KeyPressed?.Invoke(this, text);
            }
        }

        private void OnKeyClick(object? sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Content is string key)
            {
                EmitText(ProcessKey(key));

                // Reset shift after key press (unless caps lock is active)
                if (IsShiftActive && !IsCapsLockActive)
                {
                    IsShiftActive = false;
                    OnPropertyChanged(nameof(IsShiftActive));
                    OnPropertyChanged(nameof(ShiftButtonText));
                }
            }
        }

        private string ProcessKey(string key)
        {
            // Handle shift/caps lock for letters
            if (key.Length == 1 && char.IsLetter(key[0]))
            {
                return (IsShiftActive || IsCapsLockActive) ? key.ToUpper() : key.ToLower();
            }

            // Handle shift for numbers/symbols
            if (IsShiftActive || IsCapsLockActive)
            {
                return key switch
                {
                    "1" => "!",
                    "2" => "@",
                    "3" => "#",
                    "4" => "$",
                    "5" => "%",
                    "6" => "^",
                    "7" => "&",
                    "8" => "*",
                    "9" => "(",
                    "0" => ")",
                    "-" => "_",
                    "=" => "+",
                    "[" => "{",
                    "]" => "}",
                    "\\" => "|",
                    ";" => ":",
                    "'" => "\"",
                    "," => "<",
                    "." => ">",
                    "/" => "?",
                    "`" => "~",
                    _ => key
                };
            }

            return key;
        }

        private void OnSpaceClick(object? sender, RoutedEventArgs e) => EmitText(" ");

        private void OnBackspaceClick(object? sender, RoutedEventArgs e) => SendBackspace();

        private void SendBackspace()
        {
            if (ShowOkCancel)
            {
                if (Text.Length > 0)
                {
                    Text = Text[..^1];
                    TextChanged?.Invoke(this, Text);
                }
            }
            else
            {
                KeyPressed?.Invoke(this, "Backspace");
            }
        }

        private void OnClearClick(object? sender, RoutedEventArgs e)
        {
            if (ShowOkCancel)
            {
                Text = "";
                TextChanged?.Invoke(this, Text);
            }
            else
            {
                KeyPressed?.Invoke(this, "Clear");
            }
        }

        private void OnEnterClick(object? sender, RoutedEventArgs e) => SendEnter();

        private void SendEnter()
        {
            if (ShowOkCancel)
            {
                Text += "\n";
                TextChanged?.Invoke(this, Text);
            }
            else
            {
                KeyPressed?.Invoke(this, "Enter");
            }
        }

        private void OnShiftClick(object? sender, RoutedEventArgs e)
        {
            if (IsCapsLockActive)
            {
                // Turn off caps lock
                IsCapsLockActive = false;
                IsShiftActive = false;
            }
            else if (IsShiftActive)
            {
                // Turn on caps lock
                IsCapsLockActive = true;
                IsShiftActive = false;
            }
            else
            {
                // Turn on shift
                IsShiftActive = true;
            }

            OnPropertyChanged(nameof(IsShiftActive));
            OnPropertyChanged(nameof(IsCapsLockActive));
            OnPropertyChanged(nameof(ShiftButtonText));
        }

        private void OnTabClick(object? sender, RoutedEventArgs e) => SendTab();

        private void SendTab()
        {
            if (ShowOkCancel)
            {
                Text += "\t";
                TextChanged?.Invoke(this, Text);
            }
            else
            {
                KeyPressed?.Invoke(this, "\t");
            }
        }

        private void OnOkClick(object? sender, RoutedEventArgs e)
        {
            OkClicked?.Invoke(this, EventArgs.Empty);
        }

        private void OnCancelClick(object? sender, RoutedEventArgs e)
        {
            CancelClicked?.Invoke(this, EventArgs.Empty);
        }

        protected virtual void OnPropertyChanged(string propertyName)
        {
            // Trigger UI updates for shift state changes
        }
    }
}