// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// AvatarGroup (wisej.web.AvatarGroup.js): like the widget, the group hosts one Avatar per visible item (plus a "+N"
// overflow portrait) positioned with the overlap stride; each portrait is focusable and has its own tab stop and
// tooltip ("label · sublabel"). The portraits are internal children: they are recreated from Items and must not be
// changed by the application.
public partial class AvatarGroup
{
    private readonly Dictionary<AvatarItem, Avatar> _portraits = new(ReferenceEqualityComparer.Instance);
    private Avatar? _overflow;
    private ToolTip? _toolTip;
    private bool _syncing;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.Transparent;
    }

    /// <summary>The distance between the origins of adjacent portraits (at least eight exposed pixels each).</summary>
    internal static int Stride(int size, int overlap) => size - Math.Min(Math.Max(0, overlap), size - 8);

    /// <summary>The portrait controls in display order (the overflow portrait last), for tests.</summary>
    internal IReadOnlyList<Avatar> Portraits
    {
        get
        {
            List<Avatar> list = [];
            for (int i = 0; i < Math.Min(Items.Count, MaxVisible); i++)
            {
                if (_portraits.TryGetValue(Items[i], out Avatar? avatar))
                {
                    list.Add(avatar);
                }
            }

            if (_overflow is not null)
            {
                list.Add(_overflow);
            }

            return list;
        }
    }

    private void SyncPortraits()
    {
        if (Items is null || IsDisposed || _syncing)
        {
            return;
        }

        _syncing = true;
        SuspendLayout();
        try
        {
            int visible = Math.Min(Items.Count, MaxVisible);
            HashSet<AvatarItem> wanted = new(ReferenceEqualityComparer.Instance);
            for (int i = 0; i < visible; i++)
            {
                wanted.Add(Items[i]);
            }

            foreach (AvatarItem stale in _portraits.Keys.Where(k => !wanted.Contains(k)).ToArray())
            {
                Avatar removed = _portraits[stale];
                _portraits.Remove(stale);
                Controls.Remove(removed);
                removed.Dispose();
            }

            int hidden = Math.Max(0, Items.Count - MaxVisible);
            if (hidden == 0 && _overflow is not null)
            {
                Controls.Remove(_overflow);
                _overflow.Dispose();
                _overflow = null;
            }

            int size = AvatarSize, stride = Stride(size, Overlap);
            bool rtl = RightToLeft == RightToLeft.Yes;
            List<Avatar> ordered = [];
            for (int i = 0; i < visible + (hidden > 0 ? 1 : 0); i++)
            {
                Avatar avatar;
                if (i < visible)
                {
                    AvatarItem item = Items[i];
                    if (!_portraits.TryGetValue(item, out avatar!))
                    {
                        avatar = CreatePortrait();
                        _portraits[item] = avatar;
                    }

                    avatar.Text = item.Text;
                    avatar.Image = item.Image;
                    avatar.Shape = item.Shape;
                    avatar.Presence = item.Presence;
                    avatar.AutoColor = item.AutoColor;
                    avatar.InitialsOverride = null;
                    SetToolTip(avatar, string.Join(" · ", new[] { item.Label.Length > 0 ? item.Label : item.Text, item.SubLabel }.Where(s => s.Length > 0)));
                }
                else
                {
                    avatar = _overflow ??= CreatePortrait();
                    avatar.Text = "+" + hidden;
                    avatar.InitialsOverride = "+" + hidden;
                    avatar.Shape = AvatarShape.Circle;
                    avatar.AutoColor = false;
                    avatar.Presence = AvatarPresence.None;
                    avatar.Image = null;
                    SetToolTip(avatar, null);
                }

                avatar.OnlineText = OnlineText;
                avatar.AwayText = AwayText;
                avatar.BusyText = BusyText;
                avatar.OfflineText = OfflineText;
                avatar.AvatarSize = size;
                avatar.TabIndex = Math.Min(i + 1, 32000);
                avatar.Bounds = new Rectangle(rtl ? Width - size - i * stride : i * stride, 0, size, size);
                ordered.Add(avatar);
            }

            // Later portraits are drawn above earlier ones (z-index i + 1 in the widget).
            foreach (Avatar avatar in ordered)
            {
                Controls.SetChildIndex(avatar, 0);
            }
        }
        finally
        {
            ResumeLayout(false);
            _syncing = false;
        }
    }

    private Avatar CreatePortrait()
    {
        Avatar avatar = new() { TabStop = true };
        avatar.Click += OnPortraitClick;
        Controls.Add(avatar);
        return avatar;
    }

    private void SetToolTip(Avatar avatar, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            _toolTip?.SetToolTip(avatar, null);
            return;
        }

        _toolTip ??= new ToolTip();
        _toolTip.SetToolTip(avatar, text);
    }

    private void OnPortraitClick(object? sender, EventArgs e)
    {
        if (!Enabled || sender is not Avatar avatar)
        {
            return;
        }

        if (ReferenceEquals(avatar, _overflow))
        {
            if (Items.Count > MaxVisible)
            {
                OnOverflowClick(EventArgs.Empty);
            }

            return;
        }

        for (int i = 0; i < Math.Min(Items.Count, MaxVisible); i++)
        {
            if (_portraits.TryGetValue(Items[i], out Avatar? match) && ReferenceEquals(match, avatar))
            {
                OnItemClick(new AvatarItemEventArgs(Items[i], i));
                return;
            }
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SyncPortraits();
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        SyncPortraits();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (RightToLeft == RightToLeft.Yes)
        {
            SyncPortraits();
        }
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int count = Math.Min(Items.Count, MaxVisible) + (Items.Count > MaxVisible ? 1 : 0);
        return count == 0 ? new Size(0, AvatarSize) : new Size(AvatarSize + (count - 1) * Stride(AvatarSize, Overlap), AvatarSize);
    }

    private void DisposeNT()
    {
        _toolTip?.Dispose();
        _toolTip = null;
    }
}
