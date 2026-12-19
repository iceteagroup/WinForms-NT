// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using AActionMode = Android.Views.ActionMode;
using AActionModeType = Android.Views.ActionModeType;
using AMenu = Android.Views.IMenu;
using AMenuItem = Android.Views.IMenuItem;
using ARect = Android.Graphics.Rect;
using AView = Android.Views.View;

namespace System.Windows.Forms.Platform.Android;

// Android's floating text toolbar (ActionMode.TYPE_FLOATING of the view, Android 6 and later: Cut, Copy, Paste, Select
// all, as the platform draws them) for the touch selection of text boxes (NTTouchSelection).
public sealed partial class AndroidPlatform : INTTextEditMenu
{
    // Main thread.
    private AActionMode? _editMode;
    private ARect _editRect = new();
    private NTEditActions _editActions;
    private Action<NTEditActions>? _editChosen;

    void INTTextEditMenu.ShowEditMenu(Rectangle selection, NTEditActions actions, Action<NTEditActions> chosen)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(23))
        {
            return;
        }

        // View pixels.
        float density = Density;
        ARect rect = new(
            (int)Math.Floor(selection.Left * density),
            (int)Math.Floor(selection.Top * density),
            (int)Math.Ceiling(selection.Right * density),
            (int)Math.Ceiling(selection.Bottom * density));
        RunOnMainThread(() =>
        {
            _editRect = rect;
            _editChosen = chosen;
            if (_editMode is not null && actions == _editActions)
            {
                _editMode.InvalidateContentRect();
                return;
            }

            _editActions = actions;
            _editMode?.Finish();
            _editMode = View.StartActionMode(new EditToolbar(this), AActionModeType.Floating);
        });
    }

    void INTTextEditMenu.HideEditMenu() => RunOnMainThread(() =>
    {
        _editMode?.Finish();
        _editMode = null;
    });

    private sealed class EditToolbar(AndroidPlatform platform) : AActionMode.Callback2
    {
        public override bool OnCreateActionMode(AActionMode? mode, AMenu? menu)
        {
            if (menu is null)
            {
                return false;
            }

            int order = 0;
            Add(NTEditActions.Cut, global::Android.Resource.Id.Cut, global::Android.Resource.String.Cut);
            Add(NTEditActions.Copy, global::Android.Resource.Id.Copy, global::Android.Resource.String.Copy);
            Add(NTEditActions.Paste, global::Android.Resource.Id.Paste, global::Android.Resource.String.Paste);
            Add(NTEditActions.SelectAll, global::Android.Resource.Id.SelectAll, global::Android.Resource.String.SelectAll);
            return true;

            void Add(NTEditActions action, int id, int title)
            {
                if (platform._editActions.HasFlag(action))
                {
                    menu.Add(0, id, order++, title);
                }
            }
        }

        public override bool OnPrepareActionMode(AActionMode? mode, AMenu? menu) => false;

        public override bool OnActionItemClicked(AActionMode? mode, AMenuItem? item)
        {
            NTEditActions action = item?.ItemId switch
            {
                global::Android.Resource.Id.Cut => NTEditActions.Cut,
                global::Android.Resource.Id.Copy => NTEditActions.Copy,
                global::Android.Resource.Id.Paste => NTEditActions.Paste,
                global::Android.Resource.Id.SelectAll => NTEditActions.SelectAll,
                _ => NTEditActions.None,
            };
            if (action == NTEditActions.None || platform._editChosen is not { } chosen)
            {
                return false;
            }

            platform.Post(() => chosen(action));
            if (action != NTEditActions.SelectAll)
            {
                mode?.Finish();
            }

            return true;
        }

        public override void OnDestroyActionMode(AActionMode? mode)
        {
            if (ReferenceEquals(platform._editMode, mode))
            {
                platform._editMode = null;
            }
        }

        public override void OnGetContentRect(AActionMode? mode, AView? view, ARect? outRect) => outRect?.Set(platform._editRect);
    }
}
