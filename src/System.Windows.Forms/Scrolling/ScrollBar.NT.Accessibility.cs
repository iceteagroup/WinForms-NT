// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The accessible objects of a scroll bar and of its parts, as the native SCROLLBAR gave them through OLEACC and the
// upstream providers (ScrollBarAccessibleObject, ScrollBarFirstLineButtonAccessibleObject,
// ScrollBarFirstPageButtonAccessibleObject, ScrollBarThumbAccessibleObject, ScrollBarLastPageButtonAccessibleObject,
// ScrollBarLastLineButtonAccessibleObject): the arrows, the page areas on each side of the thumb (shown only when the
// thumb is not at that end, as upstream decides it) and the thumb, with their bounds from the managed scroll bar.
// The part names are those of the English OLEACC proxy.
public partial class ScrollBar
{
    internal class ScrollBarAccessibleObject : ControlAccessibleObject
    {
        private readonly ScrollBar _owner;
        private ScrollBarFirstLineButtonAccessibleObject? _firstLine;
        private ScrollBarFirstPageButtonAccessibleObject? _firstPage;
        private ScrollBarThumbAccessibleObject? _thumb;
        private ScrollBarLastPageButtonAccessibleObject? _lastPage;
        private ScrollBarLastLineButtonAccessibleObject? _lastLine;

        public ScrollBarAccessibleObject(ScrollBar owner) : base(owner) => _owner = owner;

        internal ScrollBarFirstLineButtonAccessibleObject FirstLineButtonAccessibleObject => _firstLine ??= new(_owner);

        internal ScrollBarFirstPageButtonAccessibleObject FirstPageButtonAccessibleObject => _firstPage ??= new(_owner);

        internal ScrollBarThumbAccessibleObject ThumbAccessibleObject => _thumb ??= new(_owner);

        internal ScrollBarLastPageButtonAccessibleObject LastPageButtonAccessibleObject => _lastPage ??= new(_owner);

        internal ScrollBarLastLineButtonAccessibleObject LastLineButtonAccessibleObject => _lastLine ??= new(_owner);

        /// <summary>The largest value a user can reach (Maximum - LargeChange + 1).</summary>
        internal int UIMaximum => _owner.Maximum - _owner.LargeChange + 1;

        private IEnumerable<ScrollBarChildAccessibleObject> Parts()
        {
            yield return FirstLineButtonAccessibleObject;
            if (FirstPageButtonAccessibleObject.IsDisplayed)
            {
                yield return FirstPageButtonAccessibleObject;
            }

            yield return ThumbAccessibleObject;
            if (LastPageButtonAccessibleObject.IsDisplayed)
            {
                yield return LastPageButtonAccessibleObject;
            }

            yield return LastLineButtonAccessibleObject;
        }

        public override int GetChildCount() => _owner.IsHandleCreated ? Parts().Count() : 0;

        public override AccessibleObject? GetChild(int index)
            => _owner.IsHandleCreated && index >= 0 ? Parts().ElementAtOrDefault(index) : null;
    }

    /// <summary>A part of a scroll bar.</summary>
    internal abstract class ScrollBarChildAccessibleObject : AccessibleObject
    {
        protected ScrollBarChildAccessibleObject(ScrollBar owningScrollBar) => OwningScrollBar = owningScrollBar;

        internal ScrollBar OwningScrollBar { get; }

        internal ScrollBarAccessibleObject ParentInternal => (ScrollBarAccessibleObject)OwningScrollBar.AccessibilityObject;

        public override AccessibleObject? Parent => ParentInternal;

        /// <summary>The part of the managed scroll bar (see NTScrollBar.GetPartBounds), in physical order.</summary>
        private protected abstract int Part { get; }

        internal virtual bool IsDisplayed => OwningScrollBar.Visible;

        private bool Horizontal => OwningScrollBar._scrollOrientation == ScrollOrientation.HorizontalScroll;

        private protected bool Mirrored => Horizontal && OwningScrollBar.RightToLeft == RightToLeft.Yes;

        public override Rectangle Bounds
        {
            get
            {
                if (!OwningScrollBar.IsHandleCreated || !IsDisplayed)
                {
                    return Rectangle.Empty;
                }

                Rectangle part = OwningScrollBar.NTEngine.GetPartBounds(Part);
                return part.IsEmpty ? Rectangle.Empty : OwningScrollBar.RectangleToScreen(part);
            }
        }

        public override AccessibleStates State
            => OwningScrollBar.IsHandleCreated && !IsDisplayed ? AccessibleStates.Invisible : AccessibleStates.None;

        public override AccessibleRole Role => AccessibleRole.PushButton;

        public override string? DefaultAction => SR.AccessibleActionPress;

        /// <summary>The scroll request of the part (a line or a page toward the minimum or the maximum).</summary>
        private protected virtual ScrollEventType? Request => null;

        public override void DoDefaultAction()
        {
            if (OwningScrollBar.IsHandleCreated && IsDisplayed && Request is { } request)
            {
                OwningScrollBar.NTEngine.NTRequest(request);
            }
        }

        private protected string ByOrientation(string vertical, string horizontal) => Horizontal ? horizontal : vertical;

        // The physical decrement side is the maximum of a mirrored horizontal scroll bar.
        private protected ScrollEventType Toward(bool physicalDecrement, bool page)
            => (physicalDecrement != Mirrored)
                ? page ? ScrollEventType.LargeDecrement : ScrollEventType.SmallDecrement
                : page ? ScrollEventType.LargeIncrement : ScrollEventType.SmallIncrement;
    }

    internal sealed class ScrollBarFirstLineButtonAccessibleObject : ScrollBarChildAccessibleObject
    {
        public ScrollBarFirstLineButtonAccessibleObject(ScrollBar owningScrollBar) : base(owningScrollBar)
        {
        }

        private protected override int Part => 0;

        public override string? Name => ByOrientation(SR.NTAccScrollBarLineUp, SR.NTAccScrollBarColumnLeft);

        private protected override ScrollEventType? Request => Toward(physicalDecrement: true, page: false);
    }

    internal sealed class ScrollBarFirstPageButtonAccessibleObject : ScrollBarChildAccessibleObject
    {
        public ScrollBarFirstPageButtonAccessibleObject(ScrollBar owningScrollBar) : base(owningScrollBar)
        {
        }

        private protected override int Part => 1;

        public override string? Name => ByOrientation(SR.NTAccScrollBarPageUp, SR.NTAccScrollBarPageLeft);

        internal override bool IsDisplayed
            => base.IsDisplayed && (Mirrored ? ParentInternal.UIMaximum > OwningScrollBar.Value : OwningScrollBar.Minimum != OwningScrollBar.Value);

        private protected override ScrollEventType? Request => Toward(physicalDecrement: true, page: true);
    }

    internal sealed class ScrollBarThumbAccessibleObject : ScrollBarChildAccessibleObject
    {
        public ScrollBarThumbAccessibleObject(ScrollBar owningScrollBar) : base(owningScrollBar)
        {
        }

        private protected override int Part => 2;

        public override string? Name => SR.NTAccScrollBarPosition;

        public override AccessibleRole Role => AccessibleRole.Indicator;

        public override string? DefaultAction => null;
    }

    internal sealed class ScrollBarLastPageButtonAccessibleObject : ScrollBarChildAccessibleObject
    {
        public ScrollBarLastPageButtonAccessibleObject(ScrollBar owningScrollBar) : base(owningScrollBar)
        {
        }

        private protected override int Part => 3;

        public override string? Name => ByOrientation(SR.NTAccScrollBarPageDown, SR.NTAccScrollBarPageRight);

        internal override bool IsDisplayed
            => base.IsDisplayed && (Mirrored ? OwningScrollBar.Minimum != OwningScrollBar.Value : ParentInternal.UIMaximum > OwningScrollBar.Value);

        private protected override ScrollEventType? Request => Toward(physicalDecrement: false, page: true);
    }

    internal sealed class ScrollBarLastLineButtonAccessibleObject : ScrollBarChildAccessibleObject
    {
        public ScrollBarLastLineButtonAccessibleObject(ScrollBar owningScrollBar) : base(owningScrollBar)
        {
        }

        private protected override int Part => 4;

        public override string? Name => ByOrientation(SR.NTAccScrollBarLineDown, SR.NTAccScrollBarColumnRight);

        private protected override ScrollEventType? Request => Toward(physicalDecrement: false, page: false);
    }
}
