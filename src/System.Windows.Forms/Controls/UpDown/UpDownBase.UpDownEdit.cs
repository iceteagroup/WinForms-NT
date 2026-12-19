// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.


namespace System.Windows.Forms;

public abstract partial class UpDownBase
{
    internal partial class UpDownEdit : TextBox
    {
        private readonly UpDownBase _parent;
        private bool _doubleClickFired;

        internal UpDownEdit(UpDownBase parent)
        {
            SetStyle(ControlStyles.FixedHeight | ControlStyles.FixedWidth, true);

            _parent = parent;
        }

        public override VisualStylesMode VisualStylesMode
        {
            get => VisualStylesMode.Classic;
            set
            {
            }
        }

        [AllowNull]
        public override string Text
        {
            get => base.Text;
            set
            {
                base.Text = value;
            }
        }

        // NT-TODO(Accessibility): UpDownEditAccessibleObject (UI Automation).
        protected override AccessibleObject CreateAccessibilityInstance()
            => new ControlAccessibleObject(this);

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Clicks == 2 && e.Button == MouseButtons.Left)
            {
                _doubleClickFired = true;
            }

            _parent.OnMouseDown(_parent.TranslateMouseEvent(this, e));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            MouseEventArgs me = _parent.TranslateMouseEvent(this, e);
            if (e.Button == MouseButtons.Left)
            {
                if (!_parent.ValidationCancelled && ClientRectangle.Contains(e.Location))
                {
                    if (!_doubleClickFired)
                    {
                        _parent.OnClick(me);
                        _parent.OnMouseClick(me);
                    }
                    else
                    {
                        _doubleClickFired = false;
                        _parent.OnDoubleClick(me);
                        _parent.OnMouseDoubleClick(me);
                    }
                }

                _doubleClickFired = false;
            }

            _parent.OnMouseUp(me);
        }

        // The context menu: Control.NTOnContextMenu shows the UpDownBase's ContextMenuStrip with the UpDownBase as
        // its SourceControl (the native edit forwarded WM_CONTEXTMENU to its parent).

        /// <summary>
        ///  Raises the <see cref="Control.KeyUp"/> event.
        /// </summary>
        protected override void OnKeyUp(KeyEventArgs e)
        {
            _parent.OnKeyUp(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            _parent.SetActiveControl(this);
            _parent.InvokeGotFocus(_parent, e);
            _parent.Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            _parent.InvokeLostFocus(_parent, e);
            _parent.Invalidate();
        }
    }
}
