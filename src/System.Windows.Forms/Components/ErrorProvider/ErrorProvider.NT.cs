// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The native parts of ErrorProvider: the error window (a WS_CHILD NativeWindow of the controls' parent whose region
// is made of the icons, with a TOOLTIPS_CLASS window for the error texts) and the icon region.
//
// WinForms-NT: each error icon is a small windowless control attached to the parent as a child window that is not part
// of its Controls collection (Control.NTAddChildWindow): it paints above the parent's children and receives the mouse,
// so a managed ToolTip shows the error text while the mouse is over the icon.
public partial class ErrorProvider
{
    /// <summary>ScaleHelper.ScaleSmallIconToDpi: the icon at the small icon size (SM_CXSMICON) of the DPI.</summary>
    private static Icon NTScaleSmallIconToDpi(Icon icon, int dpi)
    {
        Size size = ScaleHelper.ScaleToDpi(SystemInformation.SmallIconSize, dpi);
        return icon.Width == size.Width && icon.Height == size.Height ? icon : new Icon(icon, size.Width, size.Height);
    }

    /// <summary>The error windows (one per parent), for tests.</summary>
    internal IEnumerable<ErrorWindow> NTErrorWindows => _windows.Values;

    /// <summary>The icon shown next to the controls, at the DPI of the parent.</summary>
    internal sealed class IconRegion
    {
        private readonly Icon _icon;
        private Bitmap? _bitmap;

        public IconRegion(Icon icon, int currentDpi)
        {
            _icon = NTScaleSmallIconToDpi(icon, currentDpi);
        }

        public Icon Icon => _icon;

        /// <summary>The icon as a 32bpp bitmap (drawn by the icon windows).</summary>
        public Bitmap Bitmap => _bitmap ??= _icon.ToBitmap();

        public Size Size => _icon.Size;

        public void Dispose()
        {
            _bitmap?.Dispose();
            _bitmap = null;
        }
    }

    /// <summary>
    ///  There is one ErrorWindow for each control parent: it shows the icons of the items whose control is a child of
    ///  that parent, blinks them, and shows the error texts in a tooltip.
    /// </summary>
    internal sealed class ErrorWindow
    {
        private readonly List<ControlItem> _items = [];
        private readonly Dictionary<ControlItem, NTErrorIcon> _icons = [];
        private readonly Control _parent;
        private readonly ErrorProvider _provider;
        private Timer? _timer;
        private ToolTip? _toolTip;

        public ErrorWindow(ErrorProvider provider, Control parent)
        {
            _provider = provider;
            _parent = parent;
        }

        internal List<ControlItem> ControlItems => _items;

        internal Control Parent => _parent;

        /// <summary>The tooltip that shows the error texts (TOOLTIPS_CLASS window).</summary>
        internal ToolTip? ToolTip => _toolTip;

        /// <summary>The icon window of an item, for tests.</summary>
        internal Control? GetIconWindow(ControlItem item) => _icons.TryGetValue(item, out NTErrorIcon? icon) ? icon : null;

        internal bool IsBlinking => _timer?.Enabled == true;

        /// <summary>This is called when a control would like to show an error icon.</summary>
        public void Add(ControlItem item)
        {
            _items.Add(item);
            if (!EnsureCreated())
            {
                return;
            }

            NTErrorIcon icon = new(this, item);
            _icons[item] = icon;
            icon.Bounds = item.GetIconBounds(_provider.Region.Size);
            _parent.NTAddChildWindow(icon);
            _toolTip!.SetToolTip(icon, item.Error);

            Update(timerCaused: false);
        }

        /// <summary>Called to get rid of any resources the Object may have.</summary>
        public void Dispose() => EnsureDestroyed();

        /// <summary>Make sure the tooltip exists.</summary>
        private bool EnsureCreated()
        {
            if (_toolTip is not null)
            {
                return true;
            }

            if (!_parent.IsHandleCreated)
            {
                return false;
            }

            // TTS_ALWAYSTIP, TTDT_INITIAL = 0: the error text shows at once, also in an inactive window.
            _toolTip = new ToolTip { ShowAlways = true, InitialDelay = 0 };
            _toolTip.Popup += OnToolTipPopup;
            return true;
        }

        /// <summary>Destroy the timer, the tooltip and the icon windows.</summary>
        private void EnsureDestroyed()
        {
            _timer?.Dispose();
            _timer = null;

            foreach (NTErrorIcon icon in _icons.Values)
            {
                _parent.NTRemoveChildWindow(icon);
                icon.Dispose();
            }

            _icons.Clear();

            if (_toolTip is not null)
            {
                _toolTip.Popup -= OnToolTipPopup;
                _toolTip.Dispose();
                _toolTip = null;
            }

            _parent.Invalidate(true);
        }

        /// <summary>This is called when an error icon is flashing, and the view needs to be updated.</summary>
        private void OnTimer(object? sender, EventArgs e)
        {
            int blinkPhase = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                blinkPhase += _items[i].BlinkPhase;
            }

            if (blinkPhase == 0 && _provider.BlinkStyle != ErrorBlinkStyle.AlwaysBlink)
            {
                Debug.Assert(_timer is not null);
                _timer.Stop();
            }

            Update(timerCaused: true);
        }

        /// <summary>TTN_SHOW: an icon whose tooltip is shown stops blinking.</summary>
        private void OnToolTipPopup(object? sender, PopupEventArgs e)
        {
            foreach (KeyValuePair<ControlItem, NTErrorIcon> pair in _icons)
            {
                pair.Key.ToolTipShown = pair.Value == e.AssociatedControl;
            }

            Update(timerCaused: false);
        }

        /// <summary>This is called when a control no longer needs to display an error icon.</summary>
        public void Remove(ControlItem item)
        {
            _items.Remove(item);

            if (_icons.Remove(item, out NTErrorIcon? icon))
            {
                _toolTip?.SetToolTip(icon, null);
                _parent.NTRemoveChildWindow(icon);
                icon.Dispose();
            }

            if (_items.Count == 0)
            {
                EnsureDestroyed();
            }
            else
            {
                Update(timerCaused: false);
            }
        }

        /// <summary>
        ///  Start the blinking process. The timer will fire until there are no more icons that need to blink.
        /// </summary>
        public void StartBlinking()
        {
            if (_timer is null)
            {
                _timer = new Timer();
                _timer.Tick += OnTimer;
            }

            _timer.Interval = _provider.BlinkRate;
            _timer.Start();
            Update(timerCaused: false);
        }

        public void StopBlinking()
        {
            _timer?.Stop();
            Update(timerCaused: false);
        }

        /// <summary>
        ///  Moves the icons, decides which ones are visible in this blink phase and updates the tooltip texts.
        /// </summary>
        public void Update(bool timerCaused)
        {
            Size size = _provider.Region.Size;
            Control? currentTip = _toolTip?.NTCurrentTool;

            for (int i = 0; i < _items.Count; i++)
            {
                ControlItem item = _items[i];
                if (!_icons.TryGetValue(item, out NTErrorIcon? icon))
                {
                    continue;
                }

                if (currentTip is not null || !item.ToolTipShown)
                {
                    item.ToolTipShown = currentTip == icon;
                }

                bool showIcon = true;
                if (!item.ToolTipShown)
                {
                    switch (_provider.BlinkStyle)
                    {
                        case ErrorBlinkStyle.NeverBlink:
                            // always show icon
                            break;
                        case ErrorBlinkStyle.BlinkIfDifferentError:
                            showIcon = (item.BlinkPhase == 0) || (item.BlinkPhase > 0 && (item.BlinkPhase & 1) == (i & 1));
                            break;
                        case ErrorBlinkStyle.AlwaysBlink:
                            showIcon = ((i & 1) == 0) == _provider.ShowIcon;
                            break;
                    }
                }

                icon.Bounds = item.GetIconBounds(size);
                icon.SetIconVisible(showIcon);

                // TTM_SETTOOLINFO (TTF_RTLREADING follows RightToLeft through the tooltip's owner).
                if (_toolTip is not null && _toolTip.GetToolTip(icon) != item.Error)
                {
                    _toolTip.SetToolTip(icon, item.Error);
                }

                if (timerCaused && item.BlinkPhase > 0)
                {
                    item.BlinkPhase--;
                }
            }

            if (timerCaused)
            {
                _provider.ShowIcon = !_provider.ShowIcon;
            }
        }

        internal void PaintIcon(Graphics g, Rectangle bounds)
        {
            if (_provider.Icon == DefaultIcon)
            {
                NTStockGlyphs.Draw(g, NTStockGlyph.Error, bounds, Color.Red);
                return;
            }

            Bitmap bitmap = _provider.Region.Bitmap;
            g.DrawImage(bitmap, bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }
    }

    /// <summary>The window of one error icon.</summary>
    internal sealed class NTErrorIcon : Control
    {
        private readonly ErrorWindow _window;
        private bool _iconVisible = true;

        internal NTErrorIcon(ErrorWindow window, ControlItem item)
        {
            _window = window;
            Item = item;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Color.Transparent;
            TabStop = false;
        }

        internal ControlItem Item { get; }

        /// <summary>Whether the icon is drawn in the current blink phase (the window region of Windows).</summary>
        internal bool IconVisible => _iconVisible;

        internal void SetIconVisible(bool visible)
        {
            if (_iconVisible != visible)
            {
                _iconVisible = visible;
                Invalidate();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs pevent)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_iconVisible)
            {
                _window.PaintIcon(e.Graphics, ClientRectangle);
            }
        }
    }
}
