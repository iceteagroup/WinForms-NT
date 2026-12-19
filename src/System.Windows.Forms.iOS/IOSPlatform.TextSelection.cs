// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform.iOS;

// The touch selection of text boxes (NTTouchSelection) on iOS: WinForms-NT's handles, and UIKit's edit menu, which acts
// on the text box through its text input (WinFormsView.TextInput.cs) and offers what UIKit decides.
public sealed partial class IOSPlatform : INTTextEditMenu
{
    void INTTextEditMenu.ShowEditMenu(Rectangle selection, NTEditActions actions, Action<NTEditActions> chosen)
    {
        if (!View.IsFirstResponder)
        {
            ShowKeyboard(reload: true);
        }

        View.ShowEditMenu(new CoreGraphics.CGPoint(selection.Left + (selection.Width / 2.0), selection.Top));
    }

    void INTTextEditMenu.HideEditMenu() => View.HideEditMenu();
}
